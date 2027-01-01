# Split-fsync versus combined-write: candidate observation boundaries

**Status:** T1-B.1b research obligation; **not** an accepted refinement map.

This document states exactly what the selected SHA-pinned 32-state dual-fault
TLC witness and compiled C++ transition schedule can and cannot establish.
The executable check is in
`scripts/tests/test_tlc_dual_fault_split_fsync_relation.py`. It does not
modify the original TLA+ specification or production persistence ordering.

## Three distinct observation domains

1. **Wire-grant projection (deliberately lossy).** Observe only the first
   positive RequestVote reply from third peer `s3/c`, including its destination,
   term and grant bit. For this *selected prefix*, TLC's separate term stage,
   term fsync and vote stage have no positive grant; vote fsync releases one
   grant to `s2` in term 2. The C++ combined-write stage emits none and its
   successful persistence completion releases one to `b` in term 2.
   The TLC network *bag* contains the reply while the C++ trace records a
   *send effect*: these are not globally interchangeable observations.
   This prefix comparison is only a bounded event-correspondence check.

2. **Memory-plus-durable projection (not equivalent).** Include the in-memory
   and acknowledged durable term/vote pair. The compiled combined-write
   staging observation `(memory=2/b, durable=0/Nil)` does not appear in
   the selected model's separate-write intermediate states. The fully
   persisted `(2/b, 2/b)` endpoint does match. A literal full-state
   stuttering claim is therefore falsified on this witness.

3. **Crash/restart-sensitive durable projection (not equivalent).** A
   model-side failed vote write can leave `(term=2, vote=Nil)` durable,
   while the compiled combined-write failure retains its prior acknowledged
   `(term=1, vote=a)` record. A projection that hides this difference is
   insufficient for crash/restart refinement. Different durable terms can
   affect subsequent stale-term decisions and reply terms.

The wire-only test **intentionally demonstrates its own blind spots**:
altering the model's term-only durable state, corrupting the compiled
RequestVote correlation ID, or altering the failed C++ durable term can leave
the normalized grant event unchanged. The existing strict relation checker
must reject each altered trace. Passing the wire-only test is **never** a
substitute for passing the strict persistence and request-identity checks.

## Candidate compound-action relation — obligations, not a proof

A possible future relation would group a TLC sequence of `UpdateTerm`,
term-fsync, vote staging and vote-fsync into one abstract successful
term/vote persistence operation. Before accepting that proposal:

- **Initial/terminal states:** Specify the exact correspondence for
  term, vote, log, commit/applied indices, pending write and visible messages
  at both ends of every grouped sequence. Include the log-freshness check.
- **Intermediate steps:** Prove which intermediate TLC actions are hidden,
  why they cannot release positive grants, and whether crashes, timeouts,
  network messages or other inputs can interleave while they are hidden.
- **Failure paths:** A compound success action alone cannot simulate the
  model's term-only durable state after vote-fsync failure. Either extend
  the implementation/model with justified failure semantics or exhibit a
  different relation that preserves every relevant post-crash observation.
  Do not silently identify `2/Nil` with `1/a`.
- **Messages:** Preserve source, destination, term, candidate, log freshness,
  grant bit and request correlation; justify any model-to-C++ request-ID
  normalization. Account for TLC network-bag delivery separately from C++
  emitted effects and immediate leader heartbeats.
- **Fairness and liveness:** State scheduling assumptions separately from
  safety. A finite successful trace does not establish liveness.
- **Recovery:** Include actual reopened WAL/metadata and process restart
  observations, not just the transition core's acknowledged-durable record.
- **Validation:** Require negative counterexamples for wrong durable vote,
  early grant, wrong term/destination, stale request ID, missing callback,
  lost log, and mismatched crash/restart state. Check bounded interleavings,
  not only one hand-selected successful schedule.

A legitimate refinement claim would require a formal relation `R` and a
transition-by-transition (or justified weak/compound-step) simulation
argument across the stated state/input/failure space. These tests establish
only the finite observations described above. They do **not** establish
unrestricted Raft safety, complete TLA+-to-C++ refinement, liveness, or
physical power-loss correctness.

## Third-peer RequestVote causality (proposed bounded check)

The selected dual-failure witness also permits a more precise check than the
wire-only grant projection: the term-two RequestVote from `s2` to `s3`
must retain its candidate, term and last-log index/term while the model
performs `UpdateTerm` and term fsync. `HandleRVReq` must consume exactly
one copy before staging a single deferred positive response; vote fsync
releases that response. In the compiled schedule, the request from `b` to
`c` must carry matching candidate and log-freshness fields, and the reply
must retain its originating request ID. Negative mutations exercise request
content, multiplicity, early removal, deferred reply term, and compiled
correlation.

The comparison deliberately does **not** equate a TLC network-bag entry to
an actual C++ transport receive. It does not supply a crash/restart witness
for the model's term-only durable state, establish a global message mapping,
or justify compound-action stuttering. The existing strict durable-state
checker remains mandatory.

## A new campaign after the failed grant

The difference in the retained term affects the next election. In both experiments the successor wins with the third peer after two selected old-disk write failures. No intervening leader traffic is delivered to the former leader before its timeout.

|Observation|Split-write model|Combined-write compiled core|
|---|---|---|
|Former leader on disk after failed grant|Term 2, no vote|Term 1, vote for self|
|After restart and timeout|Stages term 3|Stages term 2|
|After successful self-vote persistence|Two term-3 requests|Two term-2 requests|
|Subsequent response|Outside the extension|Both voters deny the matching requests, retaining their durable votes for the successor|

[Restart campaign](../formal/raft/ChoreoRaftRestartCampaign.tla) extends the existing model without modifying it. It restarts the former leader **after** the alternative quorum. It restricts the original phase to two terms, permits a third term for the new campaign and checks persistence and fanout. With TLC 1.7.4 the safety pass explored 297 distinct states. A separate expected violation of NoRestartCampaign reaches both requests. See the [model workflow](../.github/workflows/raft-model.yml) for both commands.

The [compiled extension](../scripts/tests/test_tlc_dual_fault_split_fsync_relation.py) replays the unchanged compiled prefix, explicitly drops a delayed term-one request to the third peer and verifies request IDs on both denials. It rejects mutations to the term, response identity and grant. The original compiled schedule restarts the former leader earlier and delivers no inputs to it until after election. These are two bounded continuations, with different restart timing and different wire terms. Neither a common complete-state relation nor a common wire trace follows. This does not reproduce a physical disk failure.

## Delayed vote after restart

[DelayedVote](../formal/raft/ChoreoRaftDelayedVote.tla) isolates an empty-log
case. A campaigns in term 1. B votes for A, then campaigns in term 2.
C receives B's request before A's delayed request. Both are real messages
from the timeout actions. B's response to A stays queued. The split model
syncs term 2, stages the vote for B, then crashes retaining the pre-vote
disk. After restart C processes A's original request.

|Experiment at C|Recovered term and vote|Reply to A|Final term and vote|
|---|---|---|---|
|Split model, crash before vote sync|2, none|Deny in term 2|2, none|
|Compiled core, failed combined callback|0, none|Grant in term 1 after sync|1, A|
|DurableNode, injected before replacement|0, none|Grant in term 1 after sync|1, A|
|DurableNode, injected after replacement|2, B|Deny in term 2|2, B|

The [model workflow](../.github/workflows/raft-model.yml) checks the
15-state path and separately requires a counterexample to NoDelayedDenial
so an unreachable final step cannot pass silently. The [compiled replay](../scripts/tests/test_tlc_dual_fault_split_fsync_relation.py)
checks both request identities, the failed callback, restart and outgoing
grant. The [file test](../cpp-runtime/tests/unit/raft_durable_test.cpp)
supplies the same two requests directly, closes and reopens the checkpoint
before the delayed request and reopens again to verify the final vote.

A failed callback alone cannot tell a caller whether replacement occurred.
Even the two matching denials hide different durable votes. This example
rules out equating all three recovery records. It does not show two votes
in one term, a physical power cut, or how the production FileEngine would
recover every write ordering. The pinned base model and runtime are unchanged.

## Next experiments

1. Model a reviewed combined metadata-write action with explicit success
   and failure branches, keeping the original split-write model intact for
   differential analysis.
2. Extend bounded two-term replication/handoff witnesses with network
   delivery, duplicate/lost messages, and real storage reopen outcomes.
3. Revisit the original snapshot and commit/apply mapping gaps before
   claiming any general refinement.
