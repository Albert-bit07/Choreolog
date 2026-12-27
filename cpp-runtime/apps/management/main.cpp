#include <grpcpp/grpcpp.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <charconv>
#include <chrono>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <iterator>
#include <memory>
#include <mutex>
#include <optional>
#include <stdexcept>
#include <string>
#include <string_view>

#include "choreoos/protocol/client.hpp"
#include "choreoos/protocol/codec.hpp"
#include "choreoos/protocol/command_codec.hpp"
#include "choreoos/protocol/frame.hpp"
#include "choreoos/state/store.hpp"
#include "choreoos_management.grpc.pb.h"

namespace {

using grpc::Status;
using grpc::StatusCode;
using namespace choreoos::management::v1;
using choreoos::protocol::Frame;
using choreoos::protocol::MessageType;

enum class Access { Inspect, Submit, Fault };

std::string read_pem(const std::filesystem::path& path) {
  std::ifstream input(path);
  if (!input) throw std::runtime_error("cannot open credential: " + path.filename().string());
  std::string pem{std::istreambuf_iterator<char>(input), std::istreambuf_iterator<char>()};
  if (pem.empty() || input.bad()) throw std::runtime_error("invalid credential file");
  return pem;
}

std::shared_ptr<grpc::ServerCredentials> credentials(const char* directory) {
  if (!directory) return grpc::InsecureServerCredentials();
  if (!*directory) throw std::runtime_error("empty CHOREO_MANAGEMENT_TLS_DIR");
  const std::filesystem::path root(directory);
  grpc::SslServerCredentialsOptions options;
  options.pem_root_certs = read_pem(root / "clients-ca.pem");
  options.pem_key_cert_pairs.push_back(
      {read_pem(root / "server.key"), read_pem(root / "server.pem")});
  options.client_certificate_request = GRPC_SSL_REQUEST_AND_REQUIRE_CLIENT_CERTIFICATE_AND_VERIFY;
  return grpc::SslServerCredentials(options);
}

// Process-local counters. The mutex only protects short updates and snapshots,
// never command execution, socket I/O or logging.
struct SubmitMetrics {
  static constexpr std::array<std::uint64_t, 10> limits{100,  250,   500,   1000,   2500,
                                                        5000, 10000, 50000, 250000, 1000000};
  std::mutex lock;
  std::array<std::uint64_t, limits.size() + 1> buckets{};
  std::uint64_t sum = 0, errors = 0;

  void observe(std::uint64_t us, bool failed) {
    std::lock_guard guard(lock);
    for (std::size_t i = 0; i < limits.size(); ++i)
      if (us <= limits[i]) ++buckets[i];
    ++buckets.back();
    sum += us;
    if (failed) ++errors;
  }
  void collect(MetricsResponse& out) {
    std::lock_guard guard(lock);
    for (auto limit : limits) out.add_submit_upper_us(limit);
    for (auto count : buckets) out.add_submit_cumulative(count);
    out.set_submit_duration_us(sum);
    out.set_submit_errors(errors);
  }
};

// Accept only version 00, lowercase hex and nonzero trace and parent IDs.
// Never log raw headers or command bodies.
std::string trace_id(const grpc::ServerContext& ctx) {
  const auto& metadata = ctx.client_metadata();
  auto it = metadata.find("traceparent");
  if (it == metadata.end() || metadata.count("traceparent") != 1) return {};
  const std::string_view h(it->second.data(), it->second.size());
  if (h.size() != 55 || !h.starts_with("00-") || h[35] != '-' || h[52] != '-') return {};
  for (std::size_t i = 3; i < h.size(); ++i) {
    if (i == 35 || i == 52) continue;
    if (!((h[i] >= '0' && h[i] <= '9') || (h[i] >= 'a' && h[i] <= 'f'))) return {};
  }
  if (h.substr(3, 32).find_first_not_of('0') == std::string_view::npos ||
      h.substr(36, 16).find_first_not_of('0') == std::string_view::npos)
    return {};
  return std::string(h.substr(3, 32));
}

class ManagementService final : public ChoreoManagement::Service {
 public:
  ManagementService(std::uint16_t port, bool authenticated)
      : port_(port), authenticated_(authenticated) {}

  Status authorize(grpc::ServerContext* ctx, Access access) const {
    if (!authenticated_) {
      if (access == Access::Fault)
        return {StatusCode::PERMISSION_DENIED, "faults require operator mTLS"};
      return Status::OK;  // Compatibility mode for a trusted local workstation.
    }
    const auto auth = ctx->auth_context();
    if (!auth || !auth->IsPeerAuthenticated())
      return {StatusCode::UNAUTHENTICATED, "client certificate required"};
    const auto names = auth->FindPropertyValues("x509_subject_alternative_name");
    if (names.size() != 1) return {StatusCode::PERMISSION_DENIED, "expected one role identity"};
    const std::string_view name(names[0].data(), names[0].size());
    if (name == "operator.choreolog.test" ||
        (name == "writer.choreolog.test" && access != Access::Fault) ||
        (name == "reader.choreolog.test" && access == Access::Inspect))
      return Status::OK;
    return {StatusCode::PERMISSION_DENIED, "role does not allow requested operation"};
  }

  Status SubmitCommand(grpc::ServerContext* context, const SubmitCommandRequest* request,
                       SubmitCommandResponse* response) override {
    if (auto check = authorize(context, Access::Submit); !check.ok()) return check;
    const auto begin = std::chrono::steady_clock::now();
    const auto id = trace_id(*context);
    const auto correlation = next_.fetch_add(1, std::memory_order_relaxed);
    const auto result = submit(context, request, response, correlation);
    const auto elapsed =
        static_cast<std::uint64_t>(std::chrono::duration_cast<std::chrono::microseconds>(
                                       std::chrono::steady_clock::now() - begin)
                                       .count());
    timings_.observe(elapsed, !result.ok());
    if (!id.empty()) {
      context->AddTrailingMetadata("choreo-trace-id", id);
      context->AddTrailingMetadata("choreo-correlation", std::to_string(correlation));
      if (log_traces_) {
        std::lock_guard guard(log_mutex_);
        std::clog << "{\"event\":\"submit\",\"trace_id\":\"" << id
                  << "\",\"correlation\":" << correlation << ",\"node_port\":" << port_
                  << ",\"duration_us\":" << elapsed
                  << ",\"grpc_status\":" << static_cast<int>(result.error_code()) << "}\n";
      }
    }
    return result;
  }

 private:
  SubmitMetrics timings_;
  std::atomic<std::uint64_t> next_{1};
  std::mutex log_mutex_;
  const bool log_traces_ = []() {
    const auto* setting = std::getenv("CHOREO_TRACE");
    return setting && std::string_view(setting) == "1";
  }();

  Status submit(grpc::ServerContext* context, const SubmitCommandRequest* request,
                SubmitCommandResponse* response, std::uint64_t correlation) {
    auto command = choreoos::protocol::parse_command(request->canonical_command());
    if (!command || request->operation_id().empty() ||
        command.value().id.value() != request->operation_id()) {
      return {StatusCode::INVALID_ARGUMENT, "operation_id must match a valid canonical command ID"};
    }
    choreoos::protocol::ClientCommand wire;
    wire.canonical = choreoos::protocol::canonical_command(command.value());
    Frame frame;
    frame.type = MessageType::ClientCommand;
    frame.correlation = correlation;
    auto encoded = choreoos::protocol::encode(wire);
    if (!encoded) {
      return {StatusCode::INVALID_ARGUMENT, encoded.error().message()};
    }
    frame.payload = encoded.value();
    auto reply = transact(frame);
    if (!reply) {
      // Lost transports and timeouts do not prove that the command failed.
      context->AddTrailingMetadata("choreoos-outcome", "unknown");
      return {StatusCode::UNAVAILABLE, reply.error().message()};
    }
    if (reply.value().correlation != correlation ||
        reply.value().type != MessageType::ClientResponse) {
      return {StatusCode::INTERNAL, "node returned unexpected command frame"};
    }
    auto body = choreoos::protocol::decode_client_response(reply.value().payload);
    if (!body) {
      return {StatusCode::INTERNAL, body.error().message()};
    }
    if (!body.value().ok) {
      // Typed error identity is stable across changes to human-readable
      // messages; clients must not parse response text to find a new leader.
      context->AddTrailingMetadata("choreoos-error-code", body.value().error_code);
      if (body.value().error_code == "NotLeader") {
        return {StatusCode::FAILED_PRECONDITION, body.value().error_message};
      }
      if (body.value().error_code == "Unavailable") {
        context->AddTrailingMetadata("choreoos-outcome", "unknown");
        return {StatusCode::UNAVAILABLE, body.value().error_message};
      }
      if (body.value().error_code == "CommandConflict") {
        return {StatusCode::ALREADY_EXISTS, body.value().error_message};
      }
      if (body.value().error_code == "OutcomeUnavailable" ||
          body.value().error_code == "ReceiptExpired") {
        return {StatusCode::FAILED_PRECONDITION, body.value().error_message};
      }
      return {StatusCode::INVALID_ARGUMENT,
              body.value().error_code + ": " + body.value().error_message};
    }
    response->set_committed(true);
    response->set_duplicate(body.value().duplicate);
    response->set_committed_index(body.value().index);
    response->set_canonical_event(body.value().event_canonical);
    response->set_state_hash(body.value().state_hash);
    response->set_leader_id(body.value().leader_id);
    return Status::OK;
  }

  Status check_read(grpc::ServerContext* ctx, ReadConsistency consistency,
                    std::uint64_t& floor) const {
    if (consistency == LOCAL) return Status::OK;
    if (consistency == LEADER_LOCAL) {
      auto status = fetch_status();
      if (!status) return {StatusCode::UNAVAILABLE, status.error().message()};
      if (status.value().role == "leader") return Status::OK;
      ctx->AddTrailingMetadata("choreoos-error-code", "NotLeader");
      return {StatusCode::FAILED_PRECONDITION,
              "not leader; leader hint: " + status.value().leader_id};
    }
    if (consistency != LINEARIZABLE) return {StatusCode::INVALID_ARGUMENT, "unknown consistency"};
    choreoos::protocol::ManagementQuery barrier;
    barrier.operation = "quorum_read";
    auto round = fetch_management(barrier);
    if (!round) return {StatusCode::UNAVAILABLE, round.error().message()};
    const auto& error = round.value().error_code;
    if (!error.empty()) {
      ctx->AddTrailingMetadata("choreoos-error-code", error);
      auto code = StatusCode::UNAVAILABLE;
      if (error == "Busy") code = StatusCode::RESOURCE_EXHAUSTED;
      if (error == "NotLeader") code = StatusCode::FAILED_PRECONDITION;
      if (error == "UnsupportedOperation") code = StatusCode::UNIMPLEMENTED;
      return {code, round.value().error_message};
    }
    floor = round.value().snapshot_index;
    if (floor == 0 || round.value().snapshot_state_hash.empty())
      return {StatusCode::UNAVAILABLE, "missing quorum receipt"};
    return Status::OK;
  }

  Status GetState(grpc::ServerContext* ctx, const GetStateRequest* request,
                  GetStateResponse* response) override {
    if (auto check = authorize(ctx, Access::Inspect); !check.ok()) return check;
    std::uint64_t floor = 0;
    auto gate = check_read(ctx, request->consistency(), floor);
    if (!gate.ok()) return gate;
    auto status = fetch_status();
    if (!status) return {StatusCode::UNAVAILABLE, status.error().message()};
    if (status.value().commit_index < floor)
      return {StatusCode::UNAVAILABLE, "read prefix unavailable"};
    const bool leader = status.value().role == "leader";
    if ((request->require_leader() || request->consistency() != LOCAL) && !leader) {
      return {StatusCode::FAILED_PRECONDITION,
              "not leader; last known leader: " + status.value().leader_id};
    }
    auto state = choreoos::protocol::fetch_state("127.0.0.1", port_, status.value().state_hash,
                                                 std::chrono::milliseconds(2500));
    if (!state)
      return {state.error().code() == choreoos::state::ErrorCode::ProtocolError
                  ? StatusCode::RESOURCE_EXHAUSTED
                  : StatusCode::UNAVAILABLE,
              state.error().message()};
    response->set_canonical_state(std::move(state.value()));
    response->set_state_hash(status.value().state_hash);
    response->set_applied_index(status.value().commit_index);
    response->set_term(status.value().term);
    // A leader read is authoritative for the local applied state, but not
    // guaranteed linearizable without a quorum/read barrier.
    response->set_authoritative(leader);
    response->set_served_consistency(request->consistency());
    return Status::OK;
  }

  Status GetNodeStatus(grpc::ServerContext* ctx, const GetNodeStatusRequest*,
                       NodeStatus* response) override {
    if (auto check = authorize(ctx, Access::Inspect); !check.ok()) return check;
    auto status = fetch_status();
    if (!status) {
      return {StatusCode::UNAVAILABLE, status.error().message()};
    }
    response->set_node_id(status.value().node_id);
    response->set_leader_id(status.value().leader_id);
    response->set_role(status.value().role);
    response->set_term(status.value().term);
    response->set_commit_index(status.value().commit_index);
    response->set_last_log_index(status.value().last_log_index);
    response->set_state_hash(status.value().state_hash);
    response->set_ready(true);
    return Status::OK;
  }

  Status ListEvents(grpc::ServerContext* ctx, const ListEventsRequest* request,
                    ListEventsResponse* response) override {
    if (auto check = authorize(ctx, Access::Inspect); !check.ok()) return check;
    if (request->page_size() > 128) {
      return {StatusCode::INVALID_ARGUMENT, "page_size must be at most 128"};
    }
    std::uint64_t floor = 0;
    auto gate = check_read(ctx, request->consistency(), floor);
    if (!gate.ok()) return gate;
    choreoos::protocol::ManagementQuery query;
    query.operation = "events";
    query.after_index = request->after_index();
    query.page_size = request->page_size();
    auto body = fetch_management(query);
    if (!body) {
      return {StatusCode::UNAVAILABLE, body.error().message()};
    }
    if (!body.value().error_code.empty()) {
      const auto code = body.value().error_code == "Compacted" ? StatusCode::OUT_OF_RANGE
                                                               : StatusCode::FAILED_PRECONDITION;
      return {code, body.value().error_message};
    }
    if (body.value().snapshot_index < floor)
      return {StatusCode::UNAVAILABLE, "event prefix unavailable"};
    response->set_served_consistency(request->consistency());
    response->set_applied_index(body.value().snapshot_index);
    for (const auto& canonical : body.value().events) {
      auto parsed = choreoos::state::parse_event(canonical);
      if (!parsed) {
        return {StatusCode::INTERNAL, "node returned malformed committed event"};
      }
      auto* item = response->add_events();
      item->set_index(parsed.value().index.value());
      item->set_canonical_event(canonical);
    }
    response->set_next_after_index(body.value().next_after_index);
    response->set_has_more(body.value().has_more);
    return Status::OK;
  }

  Status GetMetrics(grpc::ServerContext* ctx, const GetMetricsRequest*,
                    MetricsResponse* response) override {
    if (auto check = authorize(ctx, Access::Inspect); !check.ok()) return check;
    choreoos::protocol::ManagementQuery query;
    query.operation = "metrics";
    auto body = fetch_management(query);
    if (!body) {
      return {StatusCode::UNAVAILABLE, body.error().message()};
    }
    if (!body.value().error_code.empty()) {
      return {StatusCode::FAILED_PRECONDITION, body.value().error_message};
    }
    const auto& metrics = body.value();
    response->set_role_changes(metrics.role_changes);
    response->set_elections_started(metrics.elections_started);
    response->set_votes_granted(metrics.votes_granted);
    response->set_step_downs(metrics.step_downs);
    response->set_messages_dropped_oversize(metrics.messages_dropped_oversize);
    response->set_snapshot_chunks_sent(metrics.snapshot_chunks_sent);
    response->set_transport_frames_sent(metrics.transport_frames_sent);
    response->set_transport_frames_received(metrics.transport_frames_received);
    response->set_transport_dropped(metrics.transport_dropped);
    timings_.collect(*response);
    return Status::OK;
  }

  Status GetRecoveryStatus(grpc::ServerContext* ctx, const GetRecoveryStatusRequest*,
                           RecoveryStatus* response) override {
    if (auto check = authorize(ctx, Access::Inspect); !check.ok()) return check;
    choreoos::protocol::ManagementQuery query;
    query.operation = "recovery";
    auto body = fetch_management(query);
    if (!body) {
      return {StatusCode::UNAVAILABLE, body.error().message()};
    }
    auto status = fetch_status();
    if (!status) {
      return {StatusCode::UNAVAILABLE, status.error().message()};
    }
    response->set_commit_index(status.value().commit_index);
    response->set_snapshot_index(body.value().snapshot_index);
    response->set_snapshot_state_hash(body.value().snapshot_state_hash);
    response->set_recovering(false);
    response->set_recovery_report(body.value().recovery_report);
    return Status::OK;
  }

  Status InjectTestFault(grpc::ServerContext* ctx, const InjectTestFaultRequest* request,
                         InjectTestFaultResponse* response) override {
    if (auto check = authorize(ctx, Access::Fault); !check.ok()) return check;
    choreoos::protocol::ManagementQuery query;
    query.peer_id = request->peer_id();
    query.delay_ms = request->delay_ms();
    switch (request->fault()) {
      case InjectTestFaultRequest::DROP_PEER:
        query.operation = "drop_peer";
        break;
      case InjectTestFaultRequest::DELAY_PEER:
        query.operation = "delay_peer";
        break;
      case InjectTestFaultRequest::HEAL_PEERS:
        query.operation = "heal";
        break;
      case InjectTestFaultRequest::PAUSE_NODE:
        query.operation = "pause";
        break;
      default:
        return {StatusCode::INVALID_ARGUMENT, "unknown test fault"};
    }
    auto body = fetch_management(query);
    if (!body) {
      return {StatusCode::UNAVAILABLE, body.error().message()};
    }
    if (!body.value().error_code.empty()) {
      const auto code = body.value().error_code == "PermissionDenied"
                            ? StatusCode::PERMISSION_DENIED
                            : StatusCode::INVALID_ARGUMENT;
      return {code, body.value().error_message};
    }
    response->set_applied(true);
    return Status::OK;
  }

 private:
  choreoos::state::Result<Frame> transact(const Frame& frame) const {
    return choreoos::protocol::transact("127.0.0.1", port_, frame, std::chrono::milliseconds(2500));
  }

  choreoos::state::Result<choreoos::protocol::StatusResponse> fetch_status() const {
    Frame request;
    request.type = MessageType::StatusQuery;
    auto payload = choreoos::protocol::encode_status_query();
    if (!payload) {
      return payload.error();
    }
    request.payload = payload.value();
    auto reply = transact(request);
    if (!reply) {
      return reply.error();
    }
    if (reply.value().type != MessageType::StatusResponse) {
      return choreoos::state::Error{choreoos::state::ErrorCode::ProtocolError,
                                    "unexpected node status response"};
    }
    return choreoos::protocol::decode_status_response(reply.value().payload);
  }

  choreoos::state::Result<choreoos::protocol::ManagementReply> fetch_management(
      const choreoos::protocol::ManagementQuery& query) const {
    Frame request;
    request.type = MessageType::ManagementQuery;
    auto payload = choreoos::protocol::encode(query);
    if (!payload) {
      return payload.error();
    }
    request.payload = payload.value();
    auto reply = transact(request);
    if (!reply) {
      return reply.error();
    }
    if (reply.value().type != MessageType::ManagementReply) {
      return choreoos::state::Error{choreoos::state::ErrorCode::ProtocolError,
                                    "unexpected management response"};
    }
    return choreoos::protocol::decode_management_reply(reply.value().payload);
  }

  std::uint16_t port_;
  bool authenticated_;
};

}  // namespace

int main(int argc, char** argv) {
  if (argc != 3) {
    std::cerr << "usage: choreoos-management <node-port> <management-port>\n";
    return 2;
  }
  try {
    const auto parse_port = [](std::string_view text) -> std::optional<std::uint16_t> {
      unsigned int number = 0;
      const auto [end, error] = std::from_chars(text.data(), text.data() + text.size(), number);
      if (text.empty() || error != std::errc{} || end != text.data() + text.size()) {
        return std::nullopt;
      }
      if (number == 0 || number > 65535) {
        return std::nullopt;
      }
      return static_cast<std::uint16_t>(number);
    };
    const auto node_port = parse_port(argv[1]);
    const auto management_port = parse_port(argv[2]);
    if (!node_port || !management_port || node_port == management_port) {
      std::cerr << "ports must be distinct whole numbers between 1 and 65535\n";
      return 2;
    }
    const auto* directory = std::getenv("CHOREO_MANAGEMENT_TLS_DIR");
    ManagementService service{*node_port, directory != nullptr};
    grpc::ServerBuilder builder;
    const std::string address = "127.0.0.1:" + std::to_string(*management_port);
    builder.AddListeningPort(address, credentials(directory));
    builder.RegisterService(&service);
    auto server = builder.BuildAndStart();
    if (!server) {
      std::cerr << "could not bind " << address << '\n';
      return 1;
    }
    std::cout << "management API listening on " << address << '\n';
    server->Wait();
    return 0;
  } catch (const std::exception& error) {
    std::cerr << "invalid management arguments: " << error.what() << '\n';
    return 2;
  }
}
