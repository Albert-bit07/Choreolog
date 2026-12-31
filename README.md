# Choreo Log (ChoreoOS)

**A C++20 learning-oriented distributed runtime that keeps a replicated event history recoverable across node crashes, restarts, and lagging replicas.**

When several machines maintain the same state, a write cannot be trusted merely because one machine saved it. Choreo Log explores the practical boundary between **persisted**, **committed by a majority**, and **applied to the state machine**—using choreography events (dancers, formations, cues) as an easy-to-follow workload.

Independently built by **Albert Mejooli**, a Computer Science and Business student at the University of Rochester. This is an engineering project, **not a database, message broker, production-ready consensus library, or fully verified Raft implementation**.

### In 30 seconds

- **Replicate:** three-node TCP clusters with majority-based write commitment; fixed-leader mode and an optional Raft-like election mode.
- **Recover:** CRC-protected write-ahead logging (WAL), snapshots, replay, and lagging-follower catch-up. A WAL is a durable record written before the corresponding update is regarded as safely stored.
- **Protect consistency:** committed-prefix protection, retry receipts and deterministic state hashes; failure behavior is covered by focused tests, not by an unrestricted fault-tolerance claim.
- **Explore internals:** selectable legacy and transition-core runtimes, bounded transport queues, optional certificate-bound peer mTLS, and a separate management gateway.

**Start here:** [60–120 second guided demo and recording script](docs/demo.md) · [Six-view demonstration](docs/v2-demo.md) · [Acceptance checklist](docs/product-status.md) · [Engineering overview](docs/project-overview.md) · [Protocol](docs/protocol.md) · [Build and test](docs/development.md)

The core uses C++20, CMake, Boost.Asio, OpenSSL, GoogleTest and TCP. The optional gRPC service has a generated C# client. The [Avalonia desktop](dotnet-dashboard/) and [Temporal worker](dotnet-dashboard/src/ChoreoOS.TemporalWorker/) run separately. See [startup and recovery](deploy/) and the [recording guide](dotnet-dashboard/tests/).

## Architecture

```mermaid
flowchart LR
  UI[Avalonia] --> G[Local gRPC gateways]
  UI --> T[Temporal]
  W[.NET worker] <-->|poll and complete| T
  T --> DB[(Workflow history)]
  W --> G
  G -->|framed TCP| L[Leader node]
  G --> F1
  G --> F2
  C[CLI / client] --> L
  L <-->|AppendEntries / acknowledgments| F1[Follower A]
  L <-->|AppendEntries / acknowledgments| F2[Follower B]
  L --> LW[(WAL + metadata)]
  F1 --> W1[(WAL + metadata)]
  F2 --> W2[(WAL + metadata)]
  LW --> S1[Committed state / snapshots]
  W1 --> S2[Committed state / snapshots]
  W2 --> S3[Committed state / snapshots]
```

The desktop and worker use a gateway per replica. A local status query can reach any replica. Writes target the leader. The desktop launcher selects transition explicitly. Legacy remains the configuration default. Use plaintext only on a trusted loopback host. Peer mTLS and gateway authentication are separate options.

### One write, step by step

1. A client sends a typed choreography command to the leader (a follower can redirect).
2. The leader records the proposed log entry and replicates it to followers.
3. **Persisted** means a node has recorded data durably; it does **not** mean the cluster committed it.
4. **Committed** means the applicable majority/term rules establish the entry as authoritative. The leader's client success path also verifies committed application/receipt state before reporting success.
5. **Applied** means committed events have been incorporated into the deterministic choreography state. State hashes provide a testable correspondence check.

See [protocol details](docs/protocol.md), [transition runtime storage ordering](docs/transition-runtime.md), and [persistence format and recovery](docs/persistence.md). These stages are related but not interchangeable.

### What happens during failure?

With three members, one unavailable follower leaves a two-node majority able to commit writes under the tested scenarios. A returning follower receives bounded missing-entry batches or a verified snapshot if the earlier history has been compacted. Conflicting *uncommitted* suffixes can be repaired; committed history must not be overwritten. An isolated leader without a majority cannot legitimately commit new writes. See [failure walkthrough](docs/project-overview.md#failure-and-recovery-example) and [cluster integration tests](cpp-runtime/tests/integration/cluster_test.cpp).

## Run, test, and demonstrate

**Prerequisites:** CMake ≥3.28, a C++20 compiler, Ninja (Linux preset), vcpkg with the project's manifest dependencies, and Python 3 for the recovery demonstration. On Windows, use the documented Visual Studio/vcpkg setup.

Linux (after setting `VCPKG_ROOT`):
```bash
cmake --preset linux-gcc
cmake --build --preset linux-gcc
ctest --preset linux-gcc --output-on-failure
python3 scripts/check_runtime_recovery.py \
  --node build/linux-gcc/cpp-runtime/choreoos-node \
  --cli build/linux-gcc/cpp-runtime/choreoos-cli \
  --replay build/linux-gcc/cpp-runtime/choreoos-replay
```

Windows PowerShell (using the documented Windows preset and Debug executables):
```powershell
.\scripts\dev.ps1 check
python scripts/check_runtime_recovery.py --node build/windows-msvc/cpp-runtime/Debug/choreoos-node.exe --cli build/windows-msvc/cpp-runtime/Debug/choreoos-cli.exe --replay build/windows-msvc/cpp-runtime/Debug/choreoos-replay.exe
```

The commands above exercise single-node writer exclusion, retry receipts and cross-backend restart. For **three independent processes**, run the following after the Linux build.

```bash
python3 scripts/check_cluster_recovery.py build/linux-gcc/cpp-runtime
```

The demo kills a follower and commits 16 writes on the surviving pair. After catch-up it kills and restarts the fixed leader, checks every original receipt, and verifies a fresh write against all three state hashes. See the [failure matrix](docs/recovery-evidence.md), [backend walkthrough](docs/protocol.md#two-paths-through-a-node) and [catch-up measurements](results/tcp/profile.md). Automatic replacement of the leader requires election mode.

For the narrated two-minute walkthrough and safe recording instructions, see [docs/demo.md](docs/demo.md).

## Engineering deep dive

| Question | Start here |
|---|---|
| How are leaders elected and replicated indexes matched? | [Protocol](docs/protocol.md), [legacy replica](cpp-runtime/src/replication/replica.cpp), [transition core](cpp-runtime/src/raft/transition.cpp) |
| What survives restart? | [Persistence](docs/persistence.md), [WAL](cpp-runtime/src/storage/wal.cpp), [snapshots](cpp-runtime/src/storage/snapshot.cpp) |
| How are writes gated on durability and application? | [Transition runtime](docs/transition-runtime.md), [host](cpp-runtime/src/raft/runtime_host.cpp) |
| What does a repeat request mean? | [Transition runtime retry mapping](docs/transition-runtime.md), [cluster tests](cpp-runtime/tests/integration/transition_cluster_test.cpp) |
| How do management clients work? | [Management gateway implementation](cpp-runtime/apps/management/main.cpp), [status and state pagination](docs/protocol.md#status-state-pages-and-capacity) |
| What has and has not been formally checked? | [Verification scope](docs/raft-verification.md), [read-barrier limitations](docs/raft-read-barriers.md) |

## Performance: evidence and limits

[Three-node TCP measurements and raw samples](results/tcp/README.md) include client startup, sync settings, throughput and latency distributions. The older 45.5 → 17.1 ms comparison lacks paired raw data and build provenance.

The repository does include [benchmark harnesses](cpp-runtime/benchmarks/bench_cluster.cpp) and [a runner](scripts/run_benchmarks.sh). Notably, `BM_CommandToCommitLatency` advances a *simulated network* and records **logical ticks**, not TCP round-trip milliseconds. Its result cannot independently substantiate the 45.5/17.1 ms claim. To establish a comparable result, archive raw runs for both commits, specify 3-node topology, workload, disk sync settings, machine/OS, warmup and samples, and verify state hashes and commit receipts after each run. See [benchmark notes](docs/project-overview.md#performance-evidence).

See the [paired TCP trials](results/tcp-elections/README.md) for an election-enabled comparison, including the observed p99 regression, and [gateway metrics](docs/gateway-observability.md) for server timing.

## Scope and boundaries

- **Implemented:** deterministic event state machine, WAL/snapshot storage, static-membership replication and election modes, selectable integrated transition runtime, optional peer TLS, loopback management gateway (optional build), recovery and cluster integration tests.
- **Tested in scoped scenarios:** majority commitment, committed-prefix protection, restart/catch-up and snapshot transfer, durable retry behavior, and authenticated peer scenarios. Tests are not exhaustive consensus proofs.
- **Not claimed:** Byzantine security, dynamic membership, unrestricted availability, exactly-once external effects, or formal model-to-C++ refinement. The transition gateway supports [explicit quorum reads](docs/raft-read-barriers.md). Local reads remain the default.
- **Retry scope.** [Outcome retention](docs/receipt-retention.md) covers 256 applied log positions. Expired IDs cannot execute again, but retaining exact tombstones still consumes space. Backend migration and snapshot-aware model correspondence remain open.

See [engineering overview](docs/project-overview.md), [source-level documentation index](docs/README.md), and [project plan](PLAN.md) for additional context.
