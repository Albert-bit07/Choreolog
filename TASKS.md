

> See [product status](docs/product-status.md) for current acceptance and remaining gates. This is a planning record. For implemented behavior see [runtime paths](docs/protocol.md#two-paths-through-a-node), [recovery checks](docs/recovery-evidence.md) and [process measurements](results/tcp/README.md). Historical checklist entries retain their original scope.
This checklist implements `PLAN.md` in correctness-first order. Finish each exit criterion before beginning the next milestone. Record randomized seeds and retain raw benchmark data.

## Milestone 0 — Replace the obsolete scaffold

### Step 1: Remove superseded implementation files

- [x] Remove the Go module, Go source, and Go-specific CI.
- [x] Remove obsolete Go-specific configuration and developer commands.
- [x] Preserve the Temporal Server setup for later refactoring into an independent orchestration stack.
- [x] Remove any implication that Temporal or PostgreSQL stores authoritative ChoreoOS state.
- [x] Rename remaining Choreo Log references to ChoreoOS.
- [x] Preserve Git history and the new planning documents.

Done when no build or documentation path implies that Go, Temporal, or PostgreSQL implements the ChoreoOS core, while Temporal remains documented as a separate future orchestration layer.

Completed: Go sources are gone. Temporal Compose and scripts now live under `temporal/` and persist workflow history only.

### Step 2: Verify development prerequisites

- [x] Install a C++20-capable compiler.
- [x] Install CMake and Ninja.
- [x] Install or bootstrap vcpkg.
- [ ] Install a supported modern .NET SDK.
- [x] Verify Python 3 and virtual-environment support.
- [ ] Install Docker Desktop or another supported container runtime before the Temporal milestone.
- [x] Record exact tool versions in `docs/development.md`.

Required checks:

```powershell
cmake --version
ninja --version
cl
dotnet --info
python --version
```

Docker Desktop is not required for the initial C++ runtime, but a container runtime is required for the planned local Temporal Server.

### Step 3: Create repository skeleton

- [x] Add root `CMakeLists.txt`.
- [x] Add `CMakePresets.json`.
- [x] Add `vcpkg.json`.
- [x] Add `cpp-runtime/include/choreoos`.
- [x] Add `cpp-runtime/src`.
- [x] Add `cpp-runtime/apps/node`, `cli`, and `replay`.
- [x] Add C++ test, benchmark, and simulator directories.
- [x] Add `proto/internal` and `proto/management`.
- [x] Add .NET dashboard, client, workflow, worker, and test project directories.
- [x] Add `temporal`, `python-tools`, `configs`, and `results`.
- [x] Update `.gitignore` for CMake, vcpkg, .NET, Python, node data, and benchmark artifacts.

### Step 4: Establish automated quality checks

- [x] Enable strict compiler warnings.
- [x] Treat warnings as errors in project code.
- [x] Add `clang-format`.
- [x] Add `clang-tidy` with an initially focused rule set.
- [x] Add GoogleTest through vcpkg.
- [x] Add sanitizer presets where supported.
- [x] Add CI for Windows and Linux builds.
- [x] Run unit tests through CTest.

Done when a trivial C++ library and test build cleanly from a fresh checkout.

## Milestone 1 — Deterministic single-node state machine

### Step 5: Define deterministic value types

- [x] Define strongly typed node, choreography, dancer, command, and event IDs.
- [x] Define `LogIndex`, `Term`, and `MusicalTick`.
- [x] Define fixed-point `StageCoordinate`.
- [x] Define `Position` and `StageBounds`.
- [x] Avoid authoritative floating-point fields.
- [x] Add checked construction and explicit validation errors.

Tests:

- [x] Integer overflow and range limits.
- [x] Stage-boundary inclusivity.
- [x] ID equality, ordering, and serialization.
- [x] Musical tick conversion.

### Step 6: Define command and event models

- [x] Add versioned command envelopes.
- [x] Add versioned event envelopes.
- [x] Add create choreography.
- [x] Add/remove dancer.
- [x] Move dancer.
- [x] Define/change formation.
- [x] Trigger music cue.
- [x] Trigger lighting cue.
- [x] Separate authoritative logical ordering from observation timestamps.

### Step 7: Implement authoritative state and invariants

- [x] Define immutable-input/mutable-state application boundaries.
- [x] Enforce valid stage dimensions.
- [x] Enforce dancer lifecycle.
- [x] Enforce stage bounds.
- [x] Enforce configured overlap policy.
- [x] Enforce formation membership.
- [x] Enforce cue dependencies and ordering.
- [x] Reject unsupported event versions and types.
- [x] Return structured errors without partial mutation.

### Step 8: Implement command handling

- [x] Validate commands against committed state.
- [x] Produce events without applying them.
- [x] Deduplicate command IDs.
- [x] Guarantee invalid commands emit no events.
- [x] Keep I/O, time, and randomness outside command logic.

### Step 9: Implement deterministic event application

- [x] Apply committed events in contiguous index order.
- [x] Track the last-applied index.
- [x] Make duplicate event delivery a no-op or explicit prior result.
- [x] Reject gaps and conflicting event IDs.
- [x] Serialize authoritative state canonically.
- [x] Compute a deterministic state hash.

Core properties:

- [x] Two state machines replaying the same events produce identical bytes and hash.
- [x] Replaying the same committed event twice does not mutate state twice.
- [x] Invalid sequences fail at the same index on every instance.

### Step 10: Build the single-node CLI

- [x] Create choreography.
- [x] Add/remove/move dancers.
- [x] Define/change formations.
- [x] Trigger cues.
- [x] Show current state.
- [x] Show ordered events.
- [x] Replay through a target index or musical tick.
- [x] Validate state and print its hash.
- [x] Support human-readable and JSON output.

Exit criterion: two independent CLI replay runs over the same event fixture produce identical state and hash.

Verified: two `choreoos-replay` runs over the same store both produced hash `b4475e4686e8e6ce`.

## Milestone 2 — Durable log and snapshots

### Step 11: Specify disk formats

- [x] Document log-record framing.
- [x] Document snapshot framing.
- [x] Select and document checksums.
- [x] Define format and schema version behavior.
- [x] Define maximum record sizes.
- [x] Define flush/durability modes.
- [x] Create golden compatibility fixtures.

### Step 12: Implement append-only event log

- [x] Append framed versioned records.
- [x] Validate checksums while reading.
- [x] Detect incomplete tail records.
- [x] Reject corrupt middle records.
- [x] Read by index.
- [x] Scan contiguous ranges.
- [x] Flush at the documented durability boundary.
- [x] Support safe uncommitted suffix truncation.
- [x] Expose instrumentation for append and flush duration.

Tests:

- [x] Clean reopen.
- [x] Restart after every possible partial-record length.
- [x] Checksum failure.
- [x] Oversized and malformed record rejection.
- [x] Concurrent caller behavior at the public boundary.

### Step 13: Implement persistent metadata

- [x] Persist current term.
- [x] Persist voted-for node.
- [x] Persist known commit index safely.
- [x] Use checksummed versioned data.
- [x] Write through temporary file and atomic replacement.
- [x] Flush before acknowledging dependent protocol actions.

### Step 14: Implement snapshots

- [x] Serialize state canonically.
- [x] Store last-included index and term.
- [x] Store state hash and payload checksum.
- [x] Write, flush, and atomically replace.
- [x] Ignore incomplete temporary snapshots.
- [x] Select the newest valid compatible snapshot.
- [x] Trigger snapshots at a configurable threshold.

### Step 15: Implement recovery and replay tool

- [x] Load persistent metadata.
- [x] Restore latest valid snapshot.
- [x] Validate state hash.
- [x] Scan and validate the log.
- [x] Replay committed post-snapshot entries.
- [x] Re-run invariants.
- [x] Print a recovery report.
- [x] Add standalone log inspection and replay commands.

Exit criterion: recovery from snapshot plus log produces the same state hash as full replay across crash/truncation tests.

Verified: `DurabilityTest.SnapshotRecoveryMatchesFullReplay` and `DurabilityTest.GoldenV1FixtureRecoversKnownHash`. The golden store recovers hash `dd22fb677cc125bf`. All 26 unit tests passed.

## Milestone 3 — Protocol and fixed-leader replication

### Step 16: Define Protocol Buffer schemas

- [x] Add handshake and protocol-version messages.
- [x] Add `AppendEntries` and response.
- [x] Add vote messages for the next milestone.
- [x] Add snapshot installation messages.
- [x] Add structured protocol errors.
- [ ] Generate C++ types through CMake. The schema is `proto/internal/choreoos.proto`. The runtime writes that protobuf wire format directly. `protoc` was not generated here because building Abseil ran out of disk space.
- [x] Add serialization compatibility tests.

### Step 17: Implement framed TCP transport

- [x] Use Boost.Asio asynchronous TCP.
- [x] Implement bounded length-prefixed framing.
- [x] Handle partial reads and writes.
- [x] Add connection lifecycle and reconnection.
- [x] Add correlation IDs.
- [x] Apply backpressure and bounded queues.
- [x] Reject malformed, oversized, and incompatible frames.
- [x] Add transport metrics.

### Step 18: Implement deterministic network simulator

- [x] Deliver typed messages without real sockets.
- [x] Control logical time explicitly.
- [x] Seed all randomized scheduling.
- [x] Delay, drop, duplicate, and reorder messages.
- [x] Partition node sets.
- [x] Save failing schedules and seeds.

Consensus logic must run against both simulated and real transports through one narrow interface.

### Step 19: Implement fixed-leader replication

- [x] Configure one leader and two followers.
- [x] Validate previous log index and term.
- [x] Track `next_index` and `match_index`.
- [x] Retry rejected append requests safely.
- [x] Repair conflicting uncommitted suffixes.
- [x] Advance commit index only after majority replication.
- [x] Apply entries only through commit index.
- [x] Propagate leader commit index to followers.
- [x] Deduplicate repeated append messages.

### Step 20: Add client command semantics

- [x] Followers redirect or reject commands with leader information.
- [x] Leader deduplicates command IDs.
- [x] Serialize initial proposals for simple correctness.
- [x] Return success only after commit and local apply.
- [x] Return prior result for a retried committed command.
- [x] Return unavailable when quorum cannot be reached.

### Step 21: Run a three-process cluster

- [x] Add node configuration files.
- [x] Assign unique IDs, ports, and data directories.
- [x] Add cluster start/stop scripts.
- [x] Submit commands through the CLI.
- [x] Query every node's term/index/hash.
- [x] Demonstrate equal state hashes.
- [x] Stop one follower and preserve quorum progress.
- [x] Restart and catch up that follower.

Exit criterion: fixed-leader replication survives one follower loss without losing committed entries. Do not call this consensus yet.

Verified: `ReplicationTest.OneFollowerLossStillCommitsThenCatchesUp` and `ClusterTest.ThreeTcpNodesCommitAndCatchUp`. All 37 unit tests passed. This is fixed-leader replication, not consensus. Vote messages are rejected. Snapshot installation is defined and not used for catch-up yet.

## Milestone 4 — Leader election and recovery

### Step 22: Implement consensus roles and terms

- [x] Add follower, candidate, and leader roles.
- [x] Persist term transitions before responses.
- [x] Step down on any higher term.
- [x] Ignore stale-term messages safely.
- [x] Publish role and term metrics.

### Step 23: Implement voting

- [x] Add randomized election timeouts.
- [x] Use injectable deterministic randomness in tests.
- [x] Persist one vote per term.
- [x] Enforce up-to-date-log voting rule.
- [x] Require majority to become leader.
- [x] Reset election timers only under valid conditions.

### Step 24: Implement heartbeats and leader initialization
- [x]  Send empty AppendEntries as heartbeat.
- [x] Initialize follower replication indexes.
- [x] Establish leadership with a current-term no-op entry if required.
- [x] Prevent stale leaders from committing.
- [x] Commit prior-term entries only under documented safe rules.

### Step 25: Test election safety

- [x] One leader maximum per term in simulated scenarios.
- [x] Minority partitions cannot elect or commit.
- [x] Split votes retry with new randomized timeouts.
- [x] Old leaders step down after healing.
- [x] Conflicting uncommitted entries are repaired.
- [x] Committed entries are never overwritten.

### Step 26: Implement restart and catch-up

- [x] Restart as follower from persisted term/vote/log/snapshot.
- [x] Catch up incrementally through AppendEntries.
- [x] Install snapshots for compacted history.
- [x] Snapshots hold serialized state (format 2), not the event history; the log is compacted back to the older retained snapshot.
- [x] Bound catch-up `AppendEntries` by entries and bytes so a far-behind follower always fits a frame.
- [x] Verify snapshot chunks and final checksum. Chunks carry offset and a `more` flag, the follower acknowledges `next_offset`, and nothing applies until the whole payload matches the state hash.
- [x] Resume log replication after snapshot index.
- [x] Rejoin an old leader safely as follower.

### Step 27: Run process-level failover tests

- [x] Kill the current leader.
- [x] Observe a real majority election.
- [x] Commit through the new leader.
- [x] Restart the old leader.
- [x] Verify all state hashes converge.
- [x] Test each two-versus-one partition arrangement (simulator and TCP integration).
- [x] Measure detection, election, and resumed-commit time.

Exit criterion: documented election and log-safety properties pass simulator and process tests. Describe the system as “Raft-like” until a compliance review justifies stronger wording.

## Milestone 5 — Fault injection and randomized correctness

### Step 28: Build explicit failure controls

- [x] Delay messages by type, source, and destination.
- [x] Drop and duplicate selected messages.
- [x] Disconnect peers.
- [x] Pause, terminate, and restart nodes.
- [x] Create and heal partitions.
- [x] Inject log and snapshot test corruption.
- [x] Inject storage failures around flush boundaries.
- [x] Require explicit test mode.

### Step 29: Build seeded workload generation

- [x] Generate valid command streams.
- [x] Generate invalid commands.
- [x] Generate concurrent client retries.
- [x] Generate network and node failures.
- [x] Record seed, configuration, and message schedule.
- [x] Save minimized or reduced failing scenarios.

### Step 30: Assert system properties

- [x] Deterministic replay.
- [x] Replica convergence.
- [x] Idempotent command and message retries.
- [x] Invariant preservation.
- [x] Snapshot/full-replay equivalence.
- [x] No lost committed events under documented durability.
- [x] No conflicting committed entry at one index.
- [x] No minority commits.
- [x] Eventual catch-up after faults heal.

Exit criterion: seeded fault injection and property tests pass. A passing seed is evidence, not a proof over every schedule. Storage faults stay off unless test mode is set. Describe elections as Raft-like.

Verified: `StorageFaultTest`, `FaultTest`, and `PropertyTest` (seeds 1–8 for replay, seeds 2, 5, and 11 for a dropped follower that heals). A corrupt log is rejected. A corrupt snapshot is skipped and the write-ahead log is replayed.

## Milestone 6 — Benchmarking and performance engineering

### Step 31: Create benchmark harnesses

- [x] Single-node apply throughput.
- [x] Serialization and hashing.
- [x] Log append and flush.
- [x] Full replay.
- [x] Snapshot creation and restore.
- [x] One-node and three-node command throughput.
- [x] Command-to-commit latency.
- [x] Catch-up and failover recovery.

### Step 32: Produce trustworthy measurements

- [x] Capture p50, p95, and p99.
- [x] Record warmup and sample counts.
- [x] Record CPU, memory, OS, compiler, build mode, and commit.
- [x] Save raw JSON/CSV results.
- [x] Use fixed workloads and seeds for comparisons.
- [x] Add Python aggregation and plotting.
- [x] Never commit fabricated result data.

### Step 33: Profile before optimizing

- [x] Capture CPU profiles.
- [x] Measure allocations.
- [x] Inspect lock contention.
- [x] Inspect network and storage timing.
- [x] Identify a measured bottleneck.
- [x] Make one controlled optimization.
- [x] Re-run correctness tests.
- [x] Report before/after data and trade-offs.

Candidates only after profiling:

- [ ] Batching or group commit
- [ ] Reduced serialization copies
- [ ] Buffer reuse
- [ ] Reduced lock scope
- [ ] More efficient state indexes

## Milestone 7 — Management API and C# dashboard

### Step 34: Define the management API

Implemented as a separate loopback-only C++ gRPC gateway with a generated C# client. Local leader reads are not quorum-linearizable; full remote authentication and production hardening remain out of scope.


- [x] Submit command.
- [x] Accept stable operation/command IDs and return prior committed results for retries.
- [x] Query authoritative choreography state.
- [x] Query node role, term, indexes, and health.
- [x] Stream or page recent events.
- [x] Query runtime metrics.
- [x] Query snapshot and recovery status.
- [x] Apply explicit test-mode failure controls.
- [x] Generate C++ server and C# client types.

### Step 35: Scaffold Avalonia application

- [ ] Create solution and application.
- [ ] Separate models, generated transport, services, view models, and views.
- [ ] Use dependency injection where it clarifies boundaries.
- [ ] Use `async`/`await` and cancellation tokens.
- [ ] Keep consensus and state-machine logic out of C#.

### Step 36: Build dashboard views

- [ ] Cluster topology.
- [ ] Node roles, health, terms, and indexes.
- [ ] Leader transition timeline.
- [ ] Recent committed events.
- [ ] Two-dimensional stage.
- [ ] Snapshot/recovery status.
- [ ] Throughput and latency charts.
- [ ] Controlled failure actions.

### Step 37: Test the control plane

- [ ] Test API client error handling.
- [ ] Test reconnect and cancellation.
- [ ] Test view-model state transitions.
- [ ] Verify UI state comes from real C++ responses.
- [ ] Demonstrate leader kill and recovery visibly.

## Milestone 8 — Temporal durable orchestration

Temporal starts only after the C++ management API and typed C# client are stable enough for retry-safe Activities.

### Step 38: Provision an independent Temporal stack

- [ ] Move/refactor Temporal Compose files under `temporal/`.
- [ ] Run Temporal Server with its own persistence.
- [ ] Pin and document image versions.
- [ ] Add health checks and namespace initialization.
- [ ] Add start, stop, reset, and health commands.
- [ ] Confirm resetting Temporal does not delete ChoreoOS node data.
- [ ] Confirm resetting ChoreoOS node data does not delete Temporal history.

### Step 39: Scaffold the C# Temporal layer

- [ ] Add the Temporal .NET SDK.
- [ ] Create `ChoreoOS.Workflows`.
- [ ] Create a separately executable `ChoreoOS.TemporalWorker`.
- [ ] Register workflows and activities explicitly.
- [ ] Add graceful worker shutdown.
- [ ] Configure task queues, retry policies, and timeouts.
- [ ] Keep workflow code deterministic and free of direct I/O.

### Step 40: Implement retry-safe ChoreoOS Activities

- [ ] Query choreography version and state.
- [ ] Query cluster leader, health, term, and commit index.
- [ ] Validate cluster readiness.
- [ ] Submit commands with stable operation IDs.
- [ ] Request a snapshot.
- [ ] Collect runtime and benchmark metrics.
- [ ] Classify retryable and permanent errors.
- [ ] Return explicit committed outcomes rather than assuming submission succeeded.

Idempotency requirements:

- [ ] Derive each mutating operation ID from workflow and logical step identity.
- [ ] Reuse the same ID for every Activity retry.
- [ ] Verify ChoreoOS returns the prior result for a duplicate committed command.
- [ ] Reject an operation ID reused with conflicting request data.

### Step 41: Implement initial workflows

- [ ] `RehearsalWorkflow`
- [ ] `PerformanceWorkflow`
- [ ] `ChoreographyDeploymentWorkflow`
- [ ] Add `RecoveryWorkflow` only for high-level coordination.
- [ ] Use durable timers for long waits and scheduled phases.
- [ ] Use Signals for readiness, completion, cancellation, and operator input.
- [ ] Use Queries for non-mutating workflow status.
- [ ] Produce correlated workflow and ChoreoOS operation IDs.

`RehearsalWorkflow` exit scenario:

1. Load a specific choreography version.
2. Validate stage and cluster readiness.
3. Wait for participant readiness Signals.
4. Execute timed rehearsal phases.
5. Submit idempotent ChoreoOS commands.
6. Wait for committed outcomes.
7. Collect metrics.
8. Generate a final report.

### Step 42: Integrate workflow state into the dashboard

- [ ] List workflow ID, type, run ID, and status.
- [ ] Show current logical step and pending Activity.
- [ ] Show retry attempts, timers, and cancellation state.
- [ ] Correlate workflow with ChoreoOS cluster and command IDs.
- [ ] Show current leader and commit index beside workflow state.
- [ ] Visually distinguish Temporal state from authoritative ChoreoOS state.
- [ ] Start, signal, query, cancel, and terminate workflows through explicit controls.

### Step 43: Test independent and combined failures

- [ ] Retry an Activity after an ambiguous response without duplicating an event.
- [ ] Deliver a duplicate Activity attempt and return the prior result.
- [ ] Kill the ChoreoOS leader during a workflow.
- [ ] Recover a ChoreoOS node during a workflow.
- [ ] Kill and restart the Temporal Worker while ChoreoOS remains healthy.
- [ ] Start a replacement worker and resume workflow progress.
- [ ] Stop Temporal Server and verify ChoreoOS remains available.
- [ ] Remove ChoreoOS quorum and verify the workflow waits/retries safely.
- [ ] Heal infrastructure and verify successful continuation.
- [ ] Test workflow cancellation and timeout.
- [ ] Measure node recovery separately from worker recovery.

Exit criterion: demonstrations clearly identify whether recovery came from C++ replication/consensus or Temporal workflow history.

## Milestone 9 — Documentation and final demonstrations

### Step 44: Document implemented guarantees

- [ ] Architecture and ownership boundaries.
- [ ] ChoreoOS versus Temporal guarantee boundary.
- [ ] State-machine determinism.
- [ ] Event and protocol formats.
- [ ] Persistence and flush semantics.
- [ ] Consensus algorithm and deviations from Raft.
- [ ] Failure model.
- [ ] Recovery procedure.
- [ ] Testing strategy and property limits.
- [ ] Benchmark methodology.
- [ ] Known limitations.

### Step 45: Create reproducible demonstrations

- [ ] Deterministic replay.
- [ ] Invalid invariant rejection.
- [ ] Crash and snapshot recovery.
- [ ] Three-node replication.
- [ ] Follower catch-up.
- [ ] Leader failure and election.
- [ ] Partition and quorum behavior.
- [ ] Seeded randomized failure run.
- [ ] Benchmark and profile comparison.
- [ ] Avalonia dashboard walkthrough.
- [ ] Temporal Worker kill and workflow resumption.
- [ ] ChoreoOS leader kill during an active Temporal workflow.
- [ ] Combined dashboard view of workflow and cluster recovery.

### Step 46: Final validation

- [ ] Build from a clean Windows checkout.
- [ ] Build from a clean Linux checkout.
- [ ] Run unit, property, integration, and process tests.
- [ ] Run Temporal workflow and cross-layer integration tests.
- [ ] Run supported sanitizers.
- [ ] Reproduce final benchmark report.
- [ ] Verify every public claim against a test or measurement.

## Deferred work

- Dynamic membership and joint consensus
- Pre-vote and leadership transfer
- Linearizable read optimization
- WAN/multi-region behavior
- Transport alternatives
- Audio synchronization
- Rich choreography editing
- Production authentication and authorization

## Historical implementation status (October 2026)

- Milestones 0–5 provide a tested C++ state machine, WAL/snapshots, three-node replication, Raft-like elections, deterministic simulation and fault/property tests. PR #3 added coverage for all three two-versus-one partitions, superseding the older Step 27 note below. Green seeds and CI jobs are bounded evidence, not formal proofs.
- Milestone 7 has a loopback C++ gRPC management gateway and generated C# client. The Avalonia dashboard is not yet complete. Temporal orchestration and cross-layer tests are planned, not implemented end-to-end.
- Formal Raft verification is tracked separately in [docs/raft-verification.md](docs/raft-verification.md). Merged PR #9 provides three completed **scoped** TLC configurations, but not exhaustive combined multi-term replication under network and disk faults, nor C++ model refinement.
- PR #22 hosts the pure core through real FileEngine/TCP/mTLS behind `consensus_engine: transition`; legacy remains default. PR #23 supplies the bounded quorum-read primitive, not public linearizable reads.
- The [field inventory](docs/consensus-field-inventory.md) maps current persistence ordering and protocol boundaries to regression tests. [The ledger](docs/AGENT_STATE.md) records current-run evidence and PR integration separately.

**Next correctness work:** T1-A baseline and source audit, then snapshot-aware trace/model conformance, combined bounded multi-term replication, dual-backend migration gates and public quorum reads. Receipt retention, exhaustive lost-write testing, management auth, reproducible benchmarks and the terminal failover demo remain required. Dashboard and Temporal work follow Tier 1; no pending item is silently dropped.


### Master Prompt v3 execution checkpoint (2026-10-20)

- [x] T1-A reproduced baseline and field/persistence audit (PR #25 merged).
- [x] T1-B snapshot diagnostic trace prerequisite (PR #26 merged); v1 remains compatible.
- [ ] T1-B full model-to-C++ replay/refinement: typed actual TLC behavior export
      is under validation; [observed mapping gaps](docs/raft-model-mapping-gaps.md)
      remain explicit. Export/diagnostic checks are not refinement.
- [ ] Remaining combined-model, migration, public-read, benchmark, durability,
      security and terminal-demo gates remain required as recorded in
      [AGENT_STATE](docs/AGENT_STATE.md) and the complete execution charter.

2026-10-20: #27 typed TLC export merged f24073b after all exact-head checks and
artifact verification. Schedule-driven core harness passes 287 normal/285 local
ASan+UBSan tests; preparing PR. Actual TLC normalization/correspondence unfinished.


### Repository audit checkpoint — 2026-10-23 (documentation reconciliation)

- [x] PR #28 schedule-driven compiled-core harness merged to `main` at `dcd96bf63b1dd480e95d92d8502e58ca23ae7371` on 2026-10-20; eight driver regression cases, 287 normal and 285 selected sanitizer tests were reported by the implementing run.
- [x] Exact-main-head push CI [39509654255](https://github.com/Albert-bit07/Choreolog/actions/runs/39509654255) completed successfully across all five jobs (format, Ubuntu, Windows, management-api, api-audit). This checkpoint only inspects GitHub evidence; it does not rerun local tests.
- [ ] T1-B actual TLC witness normalization and C++ projection/refinement is **not** complete; the staged/durable vote granularity and initial leader-heartbeat differences remain open, as documented in `docs/raft-model-mapping-gaps.md`.
- [ ] T1-B combined bounded models and default migration, plus T1-C through T1-F, remain outstanding. Legacy consensus stays default and the transition engine opt-in.

The earlier 2026-10-20 "preparing PR" and "CI pending" notes are preserved as dated history, not current status. As of this audit, there were zero open PRs before this documentation-only reconciliation branch was created.
