#include <gtest/gtest.h>

#include <array>
#include <chrono>
#include <filesystem>
#include <future>
#include <iostream>
#include <thread>

#include "choreoos/network/node_server.hpp"
#include "choreoos/protocol/client.hpp"
#include "choreoos/protocol/codec.hpp"
#include "choreoos/protocol/command_codec.hpp"
#include "choreoos/runtime/config.hpp"
#include "choreoos/state/store.hpp"
#include "loopback_ports.hpp"

namespace choreoos::network {
namespace {

using choreoos::state::ChoreographyId;
using choreoos::state::Command;
using choreoos::state::CommandId;
using choreoos::state::CommandType;
using choreoos::state::CreateChoreographyPayload;
using choreoos::state::DancerId;
using choreoos::state::DancerPayload;
using choreoos::state::kCurrentSchemaVersion;
using choreoos::state::MusicalTick;
using choreoos::state::OverlapPolicy;
using choreoos::state::Position;
using choreoos::state::StageBounds;

std::filesystem::path fresh(const char* name) {
  auto dir = std::filesystem::temp_directory_path() / name;
  std::filesystem::remove_all(dir);
  return dir;
}

choreoos::runtime::NodeConfig node_config(const char* id, const char* leader,
                                          std::filesystem::path data, std::uint16_t port,
                                          std::vector<choreoos::runtime::PeerEndpoint> peers,
                                          bool elections = false, std::uint64_t seed = 1) {
  choreoos::runtime::NodeConfig config;
  config.id = id;
  config.leader_id = leader;
  config.data = std::move(data);
  config.host = "127.0.0.1";
  config.port = port;
  config.peers = std::move(peers);
  config.elections = elections;
  config.rng_seed = seed;
  return config;
}

choreoos::protocol::Frame command_frame(const Command& command) {
  choreoos::protocol::ClientCommand body;
  body.canonical = choreoos::protocol::canonical_command(command);
  choreoos::protocol::Frame frame;
  frame.type = choreoos::protocol::MessageType::ClientCommand;
  frame.correlation = 1;
  frame.payload = choreoos::protocol::encode(body).value();
  return frame;
}

choreoos::state::Result<choreoos::protocol::StatusResponse> status_of(std::uint16_t port) {
  choreoos::protocol::Frame frame;
  frame.type = choreoos::protocol::MessageType::StatusQuery;
  frame.payload = choreoos::protocol::encode_status_query().value();
  auto reply =
      choreoos::protocol::transact("127.0.0.1", port, frame, std::chrono::milliseconds(1000));
  if (!reply) {
    return reply.error();
  }
  return choreoos::protocol::decode_status_response(reply.value().payload);
}

TEST(ClusterTest, ReplicationFramesFromUnidentifiedConnectionsAreRejected) {
  const auto root = fresh("choreoos-tcp-gate");
  auto node = NodeServer::open(node_config("node-2", "node-1", root / "node-2", 19144,
                                           {{"node-1", "127.0.0.1", 19140}}, true, 3));
  ASSERT_TRUE(node);
  std::thread runner([&] { node.value()->run(); });

  // A stranger sends AppendEntries with an enormous term and no handshake. If
  // it reached the replica the term would be persisted and could depose a
  // leader or block elections for good.
  choreoos::protocol::AppendEntries forged;
  forged.term = 999999;
  forged.leader_id = "node-9";
  choreoos::protocol::Frame frame;
  frame.type = choreoos::protocol::MessageType::AppendEntries;
  frame.correlation = 7;
  frame.payload = choreoos::protocol::encode(forged).value();
  (void)choreoos::protocol::transact("127.0.0.1", 19144, frame, std::chrono::milliseconds(300));

  // A handshake claiming an id that is not a configured peer gains nothing.
  choreoos::protocol::Frame hello;
  hello.type = choreoos::protocol::MessageType::Handshake;
  hello.payload = choreoos::protocol::encode(choreoos::protocol::Handshake{"node-9", 1, 0}).value();
  (void)choreoos::protocol::transact("127.0.0.1", 19144, hello, std::chrono::milliseconds(200));

  auto status = status_of(19144);
  ASSERT_TRUE(status);
  EXPECT_LT(status.value().term, 1000u);
  EXPECT_GE(node.value()->metrics().rejected, 2u);
  node.value()->stop();
  runner.join();
}

TEST(ClusterTest, LaterDuplicateWaiterKeepsItsOwnMajorityDeadline) {
  const auto root = fresh("choreoos-tcp-waiter-deadlines");
  auto node = NodeServer::open(
      node_config("node-1", "node-1", root, 19149,
                  {{"node-2", "127.0.0.1", 19150}, {"node-3", "127.0.0.1", 19151}}));
  ASSERT_TRUE(node);
  std::thread runner([&] { node.value()->run(); });
  const auto show = ChoreographyId::parse("opening").value();
  const auto frame =
      command_frame({CommandId::parse("create").value(), show, CommandType::CreateChoreography,
                     kCurrentSchemaVersion, MusicalTick::from_count(0).value(),
                     CreateChoreographyPayload{show, StageBounds::from_mm(100000, 100000).value(),
                                               OverlapPolicy::Allowed, 5000}});
  auto first = std::async(std::launch::async, [&] {
    return choreoos::protocol::transact("127.0.0.1", 19149, frame, std::chrono::seconds(4));
  });
  std::this_thread::sleep_for(std::chrono::milliseconds(800));
  const auto started = std::chrono::steady_clock::now();
  auto second = choreoos::protocol::transact("127.0.0.1", 19149, frame, std::chrono::seconds(4));
  const auto elapsed = std::chrono::steady_clock::now() - started;
  auto earlier = first.get();
  EXPECT_TRUE(earlier);
  EXPECT_TRUE(second);
  EXPECT_GE(elapsed, std::chrono::milliseconds(1600));
  if (second) {
    auto response = choreoos::protocol::decode_client_response(second.value().payload);
    EXPECT_TRUE(response);
    if (response) {
      EXPECT_EQ(response.value().error_code, "Unavailable");
    }
  }
  node.value()->stop();
  runner.join();
}

TEST(ClusterTest, LargeStateUsesBoundedPagesAndLightweightStatus) {
  const auto root = fresh("choreoos-tcp-large-state");
  choreoos::state::Engine engine;
  const auto show = ChoreographyId::parse("opening").value();
  ASSERT_TRUE(
      engine.submit({CommandId::parse("create").value(), show, CommandType::CreateChoreography,
                     kCurrentSchemaVersion, MusicalTick::from_count(0).value(),
                     CreateChoreographyPayload{show, StageBounds::from_mm(100000, 100000).value(),
                                               OverlapPolicy::Allowed, 5000}}));
  auto state = engine.state();
  for (int i = 0; i < 14000; ++i) {
    const auto id = "d" + std::string(80, 'x') + std::to_string(i);
    state.dancers.emplace(
        id, choreoos::state::DancerState{Position::from_mm(1000, 1000).value(), true});
  }
  const auto expected = choreoos::state::canonical_state(state);
  ASSERT_GT(expected.size(), choreoos::protocol::kMaxFramePayload);
  {
    auto store = choreoos::state::FileEngine::open(root);
    ASSERT_TRUE(store);
    choreoos::storage::Snapshot snapshot{state.last_applied,
                                         state.term,
                                         choreoos::state::state_hash(state),
                                         {},
                                         choreoos::state::snapshot_payload(state)};
    ASSERT_TRUE(store.value().install_snapshot(snapshot));
  }
  auto node = NodeServer::open(node_config("node-1", "node-1", root, 19148, {}));
  ASSERT_TRUE(node);
  std::thread runner([&] { node.value()->run(); });
  auto status = status_of(19148);
  EXPECT_TRUE(status);
  if (status) {
    EXPECT_TRUE(status.value().canonical_state.empty());
    auto result = choreoos::protocol::fetch_state("127.0.0.1", 19148, status.value().state_hash,
                                                  std::chrono::seconds(5));
    EXPECT_TRUE(result);
    if (result) {
      EXPECT_EQ(result.value(), expected);
    }
    auto bounded = choreoos::protocol::fetch_state("127.0.0.1", 19148, status.value().state_hash,
                                                   std::chrono::seconds(5), 1024);
    EXPECT_FALSE(bounded);
    auto stale =
        choreoos::protocol::fetch_state("127.0.0.1", 19148, "stale-hash", std::chrono::seconds(5));
    EXPECT_FALSE(stale);
  }
  node.value()->stop();
  runner.join();
}

TEST(ClusterTest, ThreeTcpNodesCommitAndCatchUp) {
  const auto root = fresh("choreoos-tcp-cluster");
  const auto leader_dir = root / "node-1";
  const auto a_dir = root / "node-2";
  const auto b_dir = root / "node-3";
  auto leader = NodeServer::open(
      node_config("node-1", "node-1", leader_dir, 19121,
                  {{"node-2", "127.0.0.1", 19122}, {"node-3", "127.0.0.1", 19123}}));
  auto follower_a = NodeServer::open(
      node_config("node-2", "node-1", a_dir, 19122,
                  {{"node-1", "127.0.0.1", 19121}, {"node-3", "127.0.0.1", 19123}}));
  auto follower_b = NodeServer::open(
      node_config("node-3", "node-1", b_dir, 19123,
                  {{"node-1", "127.0.0.1", 19121}, {"node-2", "127.0.0.1", 19122}}));
  ASSERT_TRUE(leader);
  ASSERT_TRUE(follower_a);
  ASSERT_TRUE(follower_b);
  std::thread leader_thread([&] { leader.value()->run(); });
  std::thread follower_a_thread([&] { follower_a.value()->run(); });
  std::thread follower_b_thread([&] { follower_b.value()->run(); });

  Command create{CommandId::parse("c-create").value(),
                 ChoreographyId::parse("opening").value(),
                 CommandType::CreateChoreography,
                 kCurrentSchemaVersion,
                 MusicalTick::from_count(0).value(),
                 CreateChoreographyPayload{ChoreographyId::parse("opening").value(),
                                           StageBounds::from_mm(20000, 12000).value(),
                                           OverlapPolicy::Forbidden, 5000}};
  bool committed = false;
  for (int attempt = 0; attempt < 20 && !committed; ++attempt) {
    std::this_thread::sleep_for(std::chrono::milliseconds(100));
    auto reply = choreoos::protocol::transact("127.0.0.1", 19121, command_frame(create),
                                              std::chrono::milliseconds(2500));
    if (!reply) {
      continue;
    }
    auto decoded = choreoos::protocol::decode_client_response(reply.value().payload);
    committed = decoded && decoded.value().ok && decoded.value().index == 1;
  }
  EXPECT_TRUE(committed);

  std::string hash;
  for (int attempt = 0; attempt < 30 && hash.empty(); ++attempt) {
    auto first = status_of(19121);
    auto second = status_of(19122);
    auto third = status_of(19123);
    if (first && second && third && first.value().commit_index == 1 &&
        second.value().state_hash == first.value().state_hash &&
        third.value().state_hash == first.value().state_hash) {
      hash = first.value().state_hash;
    }
    std::this_thread::sleep_for(std::chrono::milliseconds(100));
  }
  EXPECT_FALSE(hash.empty());

  follower_b.value()->stop();
  follower_b_thread.join();
  follower_b.value().reset();

  Command add{
      CommandId::parse("c-alice").value(),
      ChoreographyId::parse("opening").value(),
      CommandType::AddDancer,
      kCurrentSchemaVersion,
      MusicalTick::from_count(1).value(),
      DancerPayload{DancerId::parse("alice").value(), Position::from_mm(1000, 1000).value()}};
  auto added = choreoos::protocol::transact("127.0.0.1", 19121, command_frame(add),
                                            std::chrono::milliseconds(2500));
  ASSERT_TRUE(added);
  auto added_body = choreoos::protocol::decode_client_response(added.value().payload);
  ASSERT_TRUE(added_body);
  EXPECT_TRUE(added_body.value().ok);

  follower_b = NodeServer::open(
      node_config("node-3", "node-1", b_dir, 19123,
                  {{"node-1", "127.0.0.1", 19121}, {"node-2", "127.0.0.1", 19122}}));
  ASSERT_TRUE(follower_b);
  follower_b_thread = std::thread([&] { follower_b.value()->run(); });

  bool caught_up = false;
  for (int attempt = 0; attempt < 40 && !caught_up; ++attempt) {
    auto first = status_of(19121);
    auto third = status_of(19123);
    caught_up = first && third && third.value().commit_index == first.value().commit_index &&
                third.value().state_hash == first.value().state_hash &&
                first.value().commit_index >= 2;
    std::this_thread::sleep_for(std::chrono::milliseconds(100));
  }
  EXPECT_TRUE(caught_up);

  leader.value()->stop();
  follower_a.value()->stop();
  follower_b.value()->stop();
  leader_thread.join();
  follower_a_thread.join();
  follower_b_thread.join();
}

using choreoos::runtime::ConsensusEngine;

void exercise_failover(ConsensusEngine engine) {
  const bool legacy = engine == ConsensusEngine::Legacy;
  const auto root = fresh(legacy ? "choreoos-tcp-failover" : "choreoos-transition-failover");
  const auto ports = loopback_ports<3>();
  const auto port_for = [&](int index) { return ports.at(static_cast<std::size_t>(index)); };
  const char* ids[3] = {"node-1", "node-2", "node-3"};
  auto opened = [&](int index) {
    std::vector<choreoos::runtime::PeerEndpoint> peers;
    for (int i = 0; i < 3; ++i) {
      if (i != index) {
        peers.push_back({ids[i], "127.0.0.1", port_for(i)});
      }
    }
    auto config = node_config(ids[index], "node-1", root / ids[index], port_for(index), peers, true,
                              static_cast<std::uint64_t>(11 + index));
    config.consensus_engine = engine;
    return NodeServer::open(config);
  };
  auto node_a = opened(0);
  auto node_b = opened(1);
  auto node_c = opened(2);
  ASSERT_TRUE(node_a);
  ASSERT_TRUE(node_b);
  ASSERT_TRUE(node_c);
  std::thread thread_a([&] { node_a.value()->run(); });
  std::thread thread_b([&] { node_b.value()->run(); });
  std::thread thread_c([&] { node_c.value()->run(); });

  auto find_leader = [&](int attempts) -> int {
    for (int attempt = 0; attempt < attempts; ++attempt) {
      for (int i = 0; i < 3; ++i) {
        auto status = status_of(port_for(i));
        if (status && status.value().role == "leader") {
          return i;
        }
      }
      std::this_thread::sleep_for(std::chrono::milliseconds(50));
    }
    return -1;
  };

  const auto started = std::chrono::steady_clock::now();
  const int first = find_leader(160);
  const auto elected = std::chrono::steady_clock::now();
  ASSERT_GE(first, 0);

  Command create{CommandId::parse("c-create").value(),
                 ChoreographyId::parse("opening").value(),
                 CommandType::CreateChoreography,
                 kCurrentSchemaVersion,
                 MusicalTick::from_count(0).value(),
                 CreateChoreographyPayload{ChoreographyId::parse("opening").value(),
                                           StageBounds::from_mm(20000, 12000).value(),
                                           OverlapPolicy::Forbidden, 5000}};
  bool committed = false;
  for (int attempt = 0; attempt < 40 && !committed; ++attempt) {
    auto reply = choreoos::protocol::transact("127.0.0.1", port_for(first), command_frame(create),
                                              std::chrono::milliseconds(1500));
    if (reply) {
      auto decoded = choreoos::protocol::decode_client_response(reply.value().payload);
      committed = decoded && decoded.value().ok;
    }
    if (!committed) {
      std::this_thread::sleep_for(std::chrono::milliseconds(50));
    }
  }
  EXPECT_TRUE(committed);

  NodeServer* servers[3] = {node_a.value().get(), node_b.value().get(), node_c.value().get()};
  std::thread* threads[3] = {&thread_a, &thread_b, &thread_c};
  const auto killed = std::chrono::steady_clock::now();
  servers[first]->stop();
  threads[first]->join();
  // Release the port and the log before a new process reopens the same directory.
  if (first == 0) {
    node_a.value().reset();
  } else if (first == 1) {
    node_b.value().reset();
  } else {
    node_c.value().reset();
  }
  std::this_thread::sleep_for(std::chrono::milliseconds(200));

  int second = -1;
  for (int attempt = 0; attempt < 160 && second < 0; ++attempt) {
    for (int i = 0; i < 3; ++i) {
      if (i == first) {
        continue;
      }
      auto status = status_of(port_for(i));
      if (status && status.value().role == "leader") {
        second = i;
      }
    }
    if (second < 0) {
      std::this_thread::sleep_for(std::chrono::milliseconds(50));
    }
  }
  const auto reelected = std::chrono::steady_clock::now();
  ASSERT_GE(second, 0);
  ASSERT_NE(second, first);

  Command add{
      CommandId::parse("c-alice").value(),
      ChoreographyId::parse("opening").value(),
      CommandType::AddDancer,
      kCurrentSchemaVersion,
      MusicalTick::from_count(1).value(),
      DancerPayload{DancerId::parse("alice").value(), Position::from_mm(1000, 1000).value()}};
  bool added = false;
  for (int attempt = 0; attempt < 40 && !added; ++attempt) {
    auto reply = choreoos::protocol::transact("127.0.0.1", port_for(second), command_frame(add),
                                              std::chrono::milliseconds(1500));
    if (reply) {
      auto decoded = choreoos::protocol::decode_client_response(reply.value().payload);
      added = decoded && decoded.value().ok;
    }
    if (!added) {
      std::this_thread::sleep_for(std::chrono::milliseconds(50));
    }
  }
  const auto resumed = std::chrono::steady_clock::now();
  EXPECT_TRUE(added);

  auto revived = opened(first);
  ASSERT_TRUE(revived);
  std::thread revived_thread([&] { revived.value()->run(); });
  bool converged = false;
  std::string hash;
  for (int attempt = 0; attempt < 80 && !converged; ++attempt) {
    auto left = status_of(port_for(second));
    auto right = status_of(port_for(first));
    auto other = status_of(port_for(3 - first - second));
    converged = left && right && other && left.value().commit_index >= 2 &&
                left.value().commit_index == right.value().commit_index &&
                left.value().commit_index == other.value().commit_index &&
                left.value().state_hash == right.value().state_hash &&
                left.value().state_hash == other.value().state_hash;
    if (converged) {
      hash = left.value().state_hash;
    }
    std::this_thread::sleep_for(std::chrono::milliseconds(50));
  }
  EXPECT_TRUE(converged);
  const auto elapsed = [](auto from, auto to) {
    return std::chrono::duration_cast<std::chrono::milliseconds>(to - from).count();
  };
  std::cout << "election_ms=" << elapsed(started, elected)
            << " failover_ms=" << elapsed(killed, reelected)
            << " resumed_commit_ms=" << elapsed(reelected, resumed) << " hash=" << hash << '\n';

  if (first != 0) {
    node_a.value()->stop();
  }
  if (first != 1) {
    node_b.value()->stop();
  }
  if (first != 2) {
    node_c.value()->stop();
  }
  revived.value()->stop();
  if (first != 0) {
    thread_a.join();
  }
  if (first != 1) {
    thread_b.join();
  }
  if (first != 2) {
    thread_c.join();
  }
  revived_thread.join();
}

TEST(ClusterTest, LeaderFailoverElectsAndConverges) { exercise_failover(ConsensusEngine::Legacy); }

TEST(TransitionElectionTest, LeaderFailoverElectsAndConverges) {
  exercise_failover(ConsensusEngine::Transition);
}

TEST(ClusterTest, ManagementReadsCommittedEventsAndRejectsProductionFaults) {
  auto node = NodeServer::open(
      node_config("node-1", "node-1", fresh("choreoos-management-wire"), 19301, {}));
  ASSERT_TRUE(node);
  std::thread runner([&] { node.value()->run(); });

  Command create{CommandId::parse("management-create").value(),
                 ChoreographyId::parse("opening").value(),
                 CommandType::CreateChoreography,
                 kCurrentSchemaVersion,
                 MusicalTick::from_count(0).value(),
                 CreateChoreographyPayload{ChoreographyId::parse("opening").value(),
                                           StageBounds::from_mm(20000, 12000).value(),
                                           OverlapPolicy::Forbidden, 5000}};
  auto submitted = choreoos::protocol::transact("127.0.0.1", 19301, command_frame(create),
                                                std::chrono::milliseconds(1000));
  EXPECT_TRUE(submitted);
  if (submitted) {
    auto decoded = choreoos::protocol::decode_client_response(submitted.value().payload);
    EXPECT_TRUE(decoded && decoded.value().ok);
  }
  auto query = [&](const std::string& operation) {
    choreoos::protocol::ManagementQuery request;
    request.operation = operation;
    choreoos::protocol::Frame frame;
    frame.type = choreoos::protocol::MessageType::ManagementQuery;
    frame.payload = choreoos::protocol::encode(request).value();
    auto reply =
        choreoos::protocol::transact("127.0.0.1", 19301, frame, std::chrono::milliseconds(1000));
    if (!reply) {
      return choreoos::state::Result<choreoos::protocol::ManagementReply>(reply.error());
    }
    return choreoos::protocol::decode_management_reply(reply.value().payload);
  };
  const auto events = query("events");
  ASSERT_TRUE(events);
  EXPECT_TRUE(events.value().error_code.empty());
  EXPECT_EQ(events.value().events.size(), 1u);
  EXPECT_EQ(events.value().next_after_index, 1u);
  EXPECT_FALSE(events.value().has_more);

  const auto metrics = query("metrics");
  ASSERT_TRUE(metrics);
  EXPECT_TRUE(metrics.value().error_code.empty());
  EXPECT_GT(metrics.value().transport_frames_received, 0u);

  const auto recovery = query("recovery");
  ASSERT_TRUE(recovery);
  EXPECT_TRUE(recovery.value().error_code.empty());
  EXPECT_FALSE(recovery.value().recovery_report.empty());

  const auto forbidden = query("pause");
  ASSERT_TRUE(forbidden);
  EXPECT_EQ(forbidden.value().error_code, "PermissionDenied");

  create.tick = MusicalTick::from_count(1).value();
  auto conflicted = choreoos::protocol::transact("127.0.0.1", 19301, command_frame(create),
                                                 std::chrono::milliseconds(1000));
  EXPECT_TRUE(conflicted);
  if (conflicted) {
    auto decoded = choreoos::protocol::decode_client_response(conflicted.value().payload);
    EXPECT_TRUE(decoded && !decoded.value().ok && decoded.value().error_code == "CommandConflict");
  }
  node.value()->stop();
  runner.join();
}

// Fixture readiness only. Status samples do not fence a subsequent election.
// Before the cut use all replicas, afterwards just the connected pair. A
// transient leader can lose an uncommitted proposal to the next term's no-op.
bool ready_for_partition_write(const protocol::StatusResponse& leader,
                               const protocol::StatusResponse& peer) {
  return leader.role == "leader" && leader.leader_id == leader.node_id && leader.commit_index > 0 &&
         leader.last_log_index == leader.commit_index && peer.role == "follower" &&
         peer.leader_id == leader.node_id && peer.term == leader.term &&
         peer.commit_index == leader.commit_index && peer.last_log_index == peer.commit_index &&
         peer.state_hash == leader.state_hash;
}

TEST(ClusterTest, PartitionSetupRejectsTransientLeadershipAndUncommittedTails) {
  protocol::StatusResponse leader{"node-2", "node-2", "leader", 2, 1, 1, "hash", {}};
  protocol::StatusResponse peer{"node-1", "node-2", "follower", 2, 1, 1, "hash", {}};
  EXPECT_TRUE(ready_for_partition_write(leader, peer));
  auto next = peer;
  next.role = "leader";
  next.leader_id = next.node_id;
  next.term = 3;
  EXPECT_FALSE(ready_for_partition_write(leader, next));
  auto stale = peer;
  stale.term = 1;
  EXPECT_FALSE(ready_for_partition_write(leader, stale));
  stale = peer;
  stale.leader_id.clear();
  EXPECT_FALSE(ready_for_partition_write(leader, stale));
  stale = peer;
  stale.state_hash = "different";
  EXPECT_FALSE(ready_for_partition_write(leader, stale));
  leader.last_log_index = 2;
  EXPECT_FALSE(ready_for_partition_write(leader, peer));
  leader.commit_index = 2;
  EXPECT_FALSE(ready_for_partition_write(leader, peer));
  peer.last_log_index = 2;
  EXPECT_FALSE(ready_for_partition_write(leader, peer));
  peer.commit_index = 2;
  EXPECT_TRUE(ready_for_partition_write(leader, peer));
}

void exercise_partitions(ConsensusEngine engine) {
  const bool legacy = engine == ConsensusEngine::Legacy;
  for (int isolated = 0; isolated < 3; ++isolated) {
    SCOPED_TRACE(isolated);
    const auto prefix = legacy ? "choreoos-tcp-partition-" : "choreoos-transition-partition-";
    const auto root = fresh((prefix + std::to_string(isolated)).c_str());
    const auto ports = loopback_ports<3>();
    const auto port_for = [&](int index) { return ports.at(static_cast<std::size_t>(index)); };
    const char* ids[3] = {"node-1", "node-2", "node-3"};
    std::vector<std::unique_ptr<NodeServer>> nodes;
    nodes.reserve(3);
    for (int i = 0; i < 3; ++i) {
      std::vector<choreoos::runtime::PeerEndpoint> peers;
      for (int j = 0; j < 3; ++j) {
        if (i != j) {
          peers.push_back({ids[j], "127.0.0.1", port_for(j)});
        }
      }
      auto config = node_config(ids[i], "node-1", root / ids[i], port_for(i), peers, true,
                                static_cast<std::uint64_t>(13 + i));
      config.consensus_engine = engine;
      config.test_mode = true;
      auto node = NodeServer::open(config);
      ASSERT_TRUE(node) << node.error().to_string();
      nodes.push_back(std::move(node.value()));
    }
    std::vector<std::thread> threads;
    threads.reserve(3);
    for (auto& node : nodes) {
      threads.emplace_back([&node] { node->run(); });
    }

    auto control = [&](int target, const std::string& action, const std::string& peer) {
      choreoos::protocol::ManagementQuery query;
      query.operation = action;
      query.peer_id = peer;
      choreoos::protocol::Frame request;
      request.type = choreoos::protocol::MessageType::ManagementQuery;
      request.payload = choreoos::protocol::encode(query).value();
      auto reply = choreoos::protocol::transact("127.0.0.1", port_for(target), request,
                                                std::chrono::milliseconds(1000));
      if (!reply || reply.value().type != choreoos::protocol::MessageType::ManagementReply) {
        return false;
      }
      auto decoded = choreoos::protocol::decode_management_reply(reply.value().payload);
      return decoded && decoded.value().error_code.empty();
    };
    auto find_leader = [&](bool majority_only) {
      for (int attempt = 0; attempt < 120; ++attempt) {
        for (int i = 0; i < 3; ++i) {
          if (majority_only && i == isolated) {
            continue;
          }
          auto status = status_of(port_for(i));
          if (!status || status.value().node_id != ids[i] || status.value().role != "leader") {
            continue;
          }
          bool agreed = true;
          for (int j = 0; j < 3; ++j) {
            if (i == j || (majority_only && j == isolated)) continue;
            auto peer = status_of(port_for(j));
            if (!peer || peer.value().node_id != ids[j] ||
                !ready_for_partition_write(status.value(), peer.value())) {
              agreed = false;
              break;
            }
          }
          if (agreed) return i;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(50));
      }
      return -1;
    };
    // Capture observations only on failure. Never resend a failed operation.
    auto report_cluster = [&] {
      std::string report;
      for (const auto port : ports) {
        auto status = status_of(port);
        report += "\nport=" + std::to_string(port);
        if (!status) {
          report += " " + status.error().to_string();
          continue;
        }
        const auto& node = status.value();
        report += " role=" + node.role + " term=" + std::to_string(node.term) +
                  " leader=" + node.leader_id + " last=" + std::to_string(node.last_log_index) +
                  " commit=" + std::to_string(node.commit_index) + " hash=" + node.state_hash;
      }
      return report;
    };
    const int initial_leader = find_leader(false);
    EXPECT_GE(initial_leader, 0) << report_cluster();
    Command create{CommandId::parse("partition-create").value(),
                   ChoreographyId::parse("opening").value(),
                   CommandType::CreateChoreography,
                   kCurrentSchemaVersion,
                   MusicalTick::from_count(0).value(),
                   CreateChoreographyPayload{ChoreographyId::parse("opening").value(),
                                             StageBounds::from_mm(20000, 12000).value(),
                                             OverlapPolicy::Forbidden, 5000}};
    std::uint64_t create_index = 0;
    if (initial_leader >= 0) {
      auto created =
          choreoos::protocol::transact("127.0.0.1", port_for(initial_leader), command_frame(create),
                                       std::chrono::milliseconds(2500));
      EXPECT_TRUE(created) << "create target=" << initial_leader << " "
                           << created.error().to_string() << report_cluster();
      if (created) {
        auto response = choreoos::protocol::decode_client_response(created.value().payload);
        EXPECT_TRUE(response && response.value().ok)
            << "create target=" << initial_leader << " "
            << (response ? response.value().error_message : response.error().to_string())
            << report_cluster();
        if (response && response.value().ok) create_index = response.value().index;
      }
    }
    EXPECT_GT(create_index, 0u);
    bool initial_agreement = false;
    for (int attempt = 0; attempt < 100; ++attempt) {
      auto first = status_of(ports[0]);
      auto second = status_of(ports[1]);
      auto third = status_of(ports[2]);
      if (first && second && third && first.value().commit_index >= create_index &&
          first.value().commit_index == second.value().commit_index &&
          first.value().commit_index == third.value().commit_index &&
          second.value().state_hash == first.value().state_hash &&
          third.value().state_hash == first.value().state_hash) {
        initial_agreement = true;
        break;
      }
      std::this_thread::sleep_for(std::chrono::milliseconds(50));
    }
    EXPECT_TRUE(initial_agreement);
    const auto before = status_of(port_for(isolated));
    EXPECT_TRUE(before);

    for (int i = 0; i < 3; ++i) {
      if (i != isolated) {
        EXPECT_TRUE(control(isolated, "drop_peer", ids[i]));
        EXPECT_TRUE(control(i, "drop_peer", ids[isolated]));
      }
    }
    const int next_leader = find_leader(true);
    EXPECT_GE(next_leader, 0) << report_cluster();
    std::uint64_t add_index = 0;
    if (next_leader >= 0) {
      Command add{
          CommandId::parse("partition-add").value(),
          ChoreographyId::parse("opening").value(),
          CommandType::AddDancer,
          kCurrentSchemaVersion,
          MusicalTick::from_count(1).value(),
          DancerPayload{DancerId::parse("alice").value(), Position::from_mm(1000, 1000).value()}};
      auto added = choreoos::protocol::transact(
          "127.0.0.1", port_for(next_leader), command_frame(add), std::chrono::milliseconds(2500));
      EXPECT_TRUE(added) << "add target=" << next_leader << " " << added.error().to_string()
                         << report_cluster();
      if (added) {
        auto decoded = choreoos::protocol::decode_client_response(added.value().payload);
        EXPECT_TRUE(decoded && decoded.value().ok)
            << "add target=" << next_leader << " "
            << (decoded ? decoded.value().error_message : decoded.error().to_string())
            << report_cluster();
        if (decoded && decoded.value().ok) add_index = decoded.value().index;
      }
    }
    EXPECT_GT(add_index, create_index);
    const auto minority = status_of(port_for(isolated));
    EXPECT_TRUE(minority);
    if (before && minority) {
      EXPECT_EQ(minority.value().commit_index, before.value().commit_index);
      EXPECT_EQ(minority.value().state_hash, before.value().state_hash);
    }
    for (int i = 0; i < 3; ++i) {
      EXPECT_TRUE(control(i, "heal", ""));
    }
    bool converged = false;
    for (int attempt = 0; attempt < 160 && !converged; ++attempt) {
      auto first = status_of(ports[0]);
      auto second = status_of(ports[1]);
      auto third = status_of(ports[2]);
      converged = first && second && third && first.value().commit_index >= 2 &&
                  first.value().commit_index >= add_index &&
                  first.value().commit_index == second.value().commit_index &&
                  first.value().commit_index == third.value().commit_index &&
                  first.value().state_hash == second.value().state_hash &&
                  first.value().state_hash == third.value().state_hash;
      if (!converged) {
        std::this_thread::sleep_for(std::chrono::milliseconds(50));
      }
    }
    EXPECT_TRUE(converged);
    for (auto& node : nodes) {
      node->stop();
    }
    for (auto& thread : threads) {
      thread.join();
    }
  }
}

TEST(ClusterTest, AllTwoVersusOneTcpPartitionsRecover) {
  exercise_partitions(ConsensusEngine::Legacy);
}

TEST(TransitionElectionTest, AllTwoVersusOneTcpPartitionsRecover) {
  exercise_partitions(ConsensusEngine::Transition);
}

}  // namespace
}  // namespace choreoos::network
