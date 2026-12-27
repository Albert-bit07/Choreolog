#pragma once

// Deterministic choreography state machine.
//
// Flow:
//   command -> propose() -> Event  (validate only; state unchanged)
//   Event   -> apply()   -> state  (copy, mutate candidate, swap on success)
//   events  -> replay()  -> state  (same apply function)
//
// Given the same events, every Engine must produce the same canonical_state()
// and state_hash(). This file must stay free of clocks, I/O, and randomness.

#include <map>
#include <optional>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

#include "choreoos/state/model.hpp"

namespace choreoos::state {

struct DancerState {
  Position position;   // current mark
  bool active = true;  // false after remove; they cannot move again
};

struct FormationState {
  std::vector<DancerId> members;  // sorted dancer ids
};

struct CueState {
  MusicalTick tick;                 // when the cue fired
  std::optional<CueId> depends_on;  // earlier cue, if any
};

// Compact, replay-stable idempotency receipt. Fingerprints are deterministic
// 64-bit FNV-1a values, not authentication or collision-proof identity.
inline constexpr std::uint64_t kReceiptWindow = 256;
struct EventReceipt {
  std::uint64_t index = 0;
  std::uint64_t term = 1;
  std::uint64_t fingerprint = 0;
};

// Derived from the committed event log. Maps stay ordered so hashing is stable.
struct ChoreographyState {
  bool created = false;                                 // false until first create event
  std::optional<ChoreographyId> id;                     // empty before create
  std::optional<StageBounds> stage;                     // empty before create
  OverlapPolicy overlap = OverlapPolicy::Forbidden;     // default: one dancer per mark
  std::int32_t max_travel_mm = 0;                       // set by create
  LogIndex last_applied = LogIndex::none();             // 0 until event 1
  Term term = Term::initial();                          // 1 in Milestone 1
  std::map<std::string, DancerState> dancers;           // key = dancer id
  std::map<std::string, FormationState> formations;     // key = formation id
  std::map<std::string, CueState> music_cues;           // key = cue id
  std::map<std::string, CueState> lighting_cues;        // key = cue id
  std::map<std::string, std::string> applied_events;    // event id -> canonical text
  std::map<std::string, std::string> applied_commands;  // command id -> event id
  // Empty applied_commands value is an expired ID. Old opaque IDs cannot
  // safely be forgotten. Keep these fences independent of retained WAL bodies.
  std::map<std::uint64_t, std::string> receipt_order;
  std::map<std::string, EventReceipt> receipts;  // compact durable retry outcomes
};

struct SubmitResult {
  Event event;             // the accepted (or prior) event
  bool duplicate = false;  // true if this command id was already committed
};

// Contiguous: normal commit, indexes must be last+1.
// Monotonic: filtered replay by count, later-tick events may be skipped.
enum class IndexRule { Contiguous, Monotonic };

// Validate a command against committed state and build one event. No I/O.
[[nodiscard]] Result<Event> propose(const ChoreographyState& state, const Command& command);
// Verify a committed retry and reconstruct its original event without replaying
// it. For legacy snapshots without receipt metadata, return OutcomeUnavailable.
[[nodiscard]] Result<Event> resolve_receipt(const ChoreographyState& state, const Command& command);
// Apply one committed event. On failure the input state is unchanged.
[[nodiscard]] Result<void> apply(ChoreographyState& state, const Event& event,
                                 IndexRule index_rule = IndexRule::Contiguous);
[[nodiscard]] Result<ChoreographyState> replay(
    const std::vector<Event>& events, std::optional<MusicalTick> through_tick = std::nullopt,
    std::optional<LogIndex> through_index = std::nullopt);
// Remove full event bodies covered by compact receipts; preserve legacy tombstones.
[[nodiscard]] Result<void> retain_state_history_from(ChoreographyState& state,
                                                     std::uint64_t anchor);
[[nodiscard]] std::string canonical_state(const ChoreographyState& state);
[[nodiscard]] std::string state_hash(const ChoreographyState& state);

// Snapshot-state v4 serializes domain state and compact command receipts.
// Older v1/v2 payloads remain readable; compact receipts are not cryptographic
// authentication and require canonical schema stability for reconstruction.
[[nodiscard]] std::string snapshot_payload(const ChoreographyState& state);
// Inverse of snapshot_payload(). The caller checks state_hash() against the
// snapshot. V3 restores compact receipts; event bodies remain in the WAL.
[[nodiscard]] Result<ChoreographyState> restore_state(std::string_view payload);

// In-memory single-node engine: submit assigns the next index and applies.
class Engine {
 public:
  Result<SubmitResult> submit(const Command& command);
  Result<void> apply_committed(const Event& event);
  // Stage domain changes and new retry records against read-only history.
  [[nodiscard]] Result<Engine> prepare_committed(const std::vector<Event>& batch) const;
  void reserve_commit(std::size_t additional);
  void publish_committed(Engine staged);
  Result<void> retain_history_from(std::uint64_t anchor);
  // Start from a snapshot instead of replaying from index 1. `history` is the
  // committed events at or below the snapshot when the caller still has them
  // (a store that has not compacted); it may be empty.
  void restore(ChoreographyState state, std::vector<Event> history = {});

  [[nodiscard]] const ChoreographyState& state() const noexcept { return state_; }
  [[nodiscard]] const std::vector<Event>& events() const noexcept { return events_; }
  [[nodiscard]] Result<ChoreographyState> replay_through(
      std::optional<MusicalTick> through_tick, std::optional<LogIndex> through_index) const;

 private:
  ChoreographyState state_{};
  std::vector<Event> events_{};
};

}  // namespace choreoos::state
