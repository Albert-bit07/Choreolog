// Seeded delivery schedules over both file-backed replica implementations.
// Logical clocks are advanced explicitly. This does not exercise TCP.
#include <array>
#include <chrono>
#include <deque>
#include <filesystem>
#include <iostream>
#include <map>
#include <memory>
#include <random>
#include <stdexcept>
#include <string>
#include <vector>

#include "choreoos/replication/core_replica.hpp"

namespace {
using namespace choreoos;
using namespace choreoos::replication;
using Clock = std::chrono::steady_clock;
using Index = std::size_t;
const std::array<std::string, 3> ids{"a", "b", "c"};
struct Delivery {
  Index from, to;
  protocol::Frame frame;
};
void check(bool ok, const char* message) {
  if (!ok) throw std::runtime_error(message);
}
state::Command command(unsigned n) {
  const auto show = state::ChoreographyId::parse("opening").value();
  const auto id = state::CommandId::parse("c" + std::to_string(n)).value();
  const auto tick = state::MusicalTick::from_count(n).value();
  if (n == 0)
    return {
        id,
        show,
        state::CommandType::CreateChoreography,
        1,
        tick,
        state::CreateChoreographyPayload{show, state::StageBounds::from_mm(20000, 12000).value(),
                                         state::OverlapPolicy::Forbidden, 5000}};
  return {id,
          show,
          state::CommandType::AddDancer,
          1,
          tick,
          state::DancerPayload{state::DancerId::parse(id.value()).value(),
                               state::Position::from_mm(static_cast<int>(n) * 1000, 1000).value()}};
}

template <class T>
std::string exercise(const std::filesystem::path& dir, unsigned seed) {
  std::mt19937 rng(seed);
  const auto mode = seed % 6;
  const Index first = rng() % 3;
  const Index other = (first + 1 + rng() % 2) % 3;
  std::mt19937 timing(seed ^ 0x32fcc451u);
  const auto count = 2 + rng() % 5;
  std::array<std::unique_ptr<T>, 3> nodes;
  std::deque<Delivery> pending, held;
  std::map<std::uint64_t, std::string> prefix;
  std::array<std::uint64_t, 3> floors{};
  auto start = [&](Index i) {
    ReplicaConfig c;
    c.id = ids[i];
    c.leader_id = ids[first];
    c.directory = dir / c.id;
    c.elections = true;
    c.rng_seed = seed + i;
    c.snapshot_every = 0;
    c.election_timeout_min = 3;
    c.election_timeout_max = 6;
    for (auto& id : ids)
      if (id != c.id) c.peers.push_back(id);
    auto opened = T::open(c);
    if (!opened) throw std::runtime_error(opened.error().to_string());
    nodes[i] = std::make_unique<T>(std::move(opened.value()));
    nodes[i]->set_sender([&, i](const std::string& peer, const protocol::Frame& f) {
      for (Index j = 0; j < 3; ++j)
        if (peer == ids[j]) {
          pending.push_back({i, j, f});
          return;
        }
      throw std::runtime_error("unknown target");
    });
  };
  auto audit = [&]() {
    for (Index i = 0; i < 3; ++i)
      if (nodes[i]) {
        const auto& store = nodes[i]->store();
        const auto index = store.commit_index().value();
        check(index >= floors[i], "committed prefix regressed");
        floors[i] = index;
        for (const auto& e : store.log_events()) {
          if (e.index.value() > index) break;
          auto [it, inserted] = prefix.emplace(e.index.value(), state::canonical_event(e));
          check(inserted || it->second == state::canonical_event(e), "two committed histories");
        }
      }
  };
  bool fault = false;
  unsigned disrupted = 0;
  auto pump = [&]() {
    unsigned budget = 10000;
    while (!pending.empty()) {
      check(budget-- > 0, "unbounded message chain");
      auto msg = std::move(pending.front());
      pending.pop_front();
      if (!nodes[msg.to]) continue;
      if (fault) {
        if (mode == 0 && (msg.from == other || msg.to == other)) continue;
        if (mode == 1 && msg.to == first) {
          held.push_front(std::move(msg));
          continue;
        }
        if (mode == 2 && msg.from == first) continue;
        if (mode == 3 && (msg.to == first || msg.from == first)) continue;
        if (mode == 4 && (disrupted == 0 || rng() % 3 == 0)) {
          ++disrupted;
          held.push_back(msg);
          if (rng() % 2 == 0) continue;
        }
      }
      nodes[msg.to]->handle(msg.frame, ids[msg.from]);
      audit();
    }
  };
  auto advance = [&](Index i, unsigned ticks) {
    for (unsigned t = 0; t < ticks; ++t) {
      nodes[i]->heartbeat();
      pump();
    }
  };
  auto submit = [&](Index i, unsigned n) {
    auto r = nodes[i]->enqueue(command(n));
    if (!r) throw std::runtime_error(r.error().to_string());
    check(!r.value().duplicate, "unexpected duplicate");
    pump();
    return r.value().event.index.value();
  };
  for (Index i = 0; i < 3; ++i) start(i);
  advance(first, 10);
  check(nodes[first]->status().role == "leader", "no initial leader");
  const auto initial = submit(first, 0);
  advance(first, 4);
  for (auto floor : floors) check(floor == initial, "initial write failed");
  fault = true;
  Index leader = first;
  if (mode == 3) {
    advance(other, 12);
    leader = other;
    check(nodes[leader]->status().role == "leader", "no majority leader");
  }
  if (mode == 5) nodes[other].reset();
  std::vector<std::uint64_t> indexes{initial};
  for (unsigned i = 1; i <= count; ++i) {
    indexes.push_back(submit(leader, i));
    advance(leader, static_cast<unsigned>(2 + timing() % 8));
    if (mode == 1 || mode == 2)
      check(nodes[first]->store().commit_index().value() == initial, "minority commit");
  }
  if (mode == 0 || mode == 3 || mode == 5)
    check(nodes[leader]->store().commit_index().value() == indexes.back(), "majority unavailable");
  if (mode == 5) start(other);
  if (mode == 4) check(disrupted > 0, "no frames disturbed");
  fault = false;
  pending.swap(held);
  pump();
  advance(leader, 30);
  audit();
  const auto hash = nodes[leader]->status().state_hash;
  for (Index i = 0; i < 3; ++i) {
    check(floors[i] == indexes.back() && nodes[i]->status().state_hash == hash, "no convergence");
    for (Index n = 0; n < indexes.size(); ++n) {
      auto r = state::resolve_receipt(nodes[i]->store().engine().state(),
                                      command(static_cast<unsigned>(n)));
      check(r && r.value().index.value() == indexes[n], "receipt mismatch");
    }
  }
  check(prefix.size() == indexes.back(), "missing committed position");
  return hash;
}
}  // namespace

int main(int argc, char** argv) {
  if (argc != 3) return 2;
  const auto first = std::stoul(argv[1]), count = std::stoul(argv[2]);
  if (first > 10000000 || count == 0 || count > 1000000) return 2;
  for (auto n = first; n < first + count; ++n) {
    auto dir = std::filesystem::temp_directory_path() /
               ("choreolog-pair-" + std::to_string(Clock::now().time_since_epoch().count()));
    if (!std::filesystem::create_directory(dir)) return 2;
    try {
      std::string legacy, transition;
      double legacy_ms = 0, transition_ms = 0;
      auto run = [&](bool use_core) {
        auto begin = Clock::now();
        if (use_core)
          transition = exercise<CoreReplica>(dir / "transition", static_cast<unsigned>(n));
        else
          legacy = exercise<Replica>(dir / "legacy", static_cast<unsigned>(n));
        const auto ms = std::chrono::duration<double, std::milli>(Clock::now() - begin).count();
        (use_core ? transition_ms : legacy_ms) = ms;
      };
      run((n / 6) % 2 == 0);
      run((n / 6) % 2 != 0);
      check(legacy == transition, "different final hashes");
      std::cout << n << ',' << n % 6 << ',' << legacy << ',' << legacy_ms << ',' << transition_ms
                << std::endl;
      std::filesystem::remove_all(dir);
    } catch (const std::exception& e) {
      std::cerr << "seed " << n << " at " << dir << ": " << e.what() << std::endl;
      return 1;
    }
  }
}
