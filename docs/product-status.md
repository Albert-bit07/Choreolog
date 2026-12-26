# Product acceptance and remaining boundaries

Use the [recording guide](../dotnet-dashboard/tests/) for the full headless exercise, [desktop guide](../dotnet-dashboard/src/ChoreoOS.Dashboard/) for manual operation and [deployment guide](../deploy/) for the isolated stack.

|Area|Evidence|Remaining gate|
|---|---|---|
|Consensus and recovery|Real leader termination, partition, heal, rejoin and duplicate receipt checks on both backends. [Recovery matrix](recovery-evidence.md) separates simulation, injected storage interruption and real processes.|Legacy stays default until parity, 1,000 seeded fault schedules, migration guidance and comparative performance review.|
|Reads|Transition GetState and ListEvents use explicit [quorum barriers](raft-read-barriers.md). ClusterSmoke checks a projected history and rejects a stale mutation.|Status and the default read mode are local. Neither the checker nor a passing split run covers every interleaving.|
|Snapshots and catch-up|Snapshot installation, compaction, transaction restart and interrupted recovery have dedicated tests. TCP gap measurements use log replay with snapshots disabled.|Measure snapshot transfer separately. Do not report gap time as snapshot throughput.|
|Retry identity|Duplicate commands recover the original index through tested restarts, retries and worker interruption.|Unbounded receipts. Expiry needs durable per-client sequence fences, explicit expired responses, versioned snapshots and upgrade tests. Dropping old IDs alone risks duplicate effects.|
|Storage ordering|Crash injection and torn tails exercise recovery at defined boundaries.|Simulated loss of unsynced file and directory writes across all paths remains open. Split term/vote fsync witnesses still have two unmatched boundaries against combined metadata persistence.|
|Management|Optional mTLS with role enforcement. Fault calls require both an operator certificate and test mode.|Local plaintext commands and raw TCP require a trusted host. Keep Temporal private. No certificate lifecycle management.|
|Observability|Node metrics, recovery reports, local commit rates and sampled client latency percentiles. Process fixtures log JSON lines.|Server-side histograms, distributed trace propagation and systematic profiling remain incomplete.|
|Desktop|Six Avalonia views, headless rendering, command handling and worker receipt correlation.|One choreography per cluster. Playback samples the current session. Native interaction and accessibility on each desktop platform require separate acceptance.|
|Orchestration|Four .NET workflows, timers, release and cancellation. SQLite dev server interruption and retry tests. Linux Compose recovery probe using PostgreSQL.|The probe verifies a quorum read. A multi-host Temporal outage, database restore and rolling upgrades remain untested.|

## Evidence hierarchy

A bounded model explores the states and fairness assumptions of its configuration. A compiled-core trace test compares a chosen projection with the implementation. A real-process test checks a concrete schedule including sockets, disk and timers. Keep each result attached to its own assumptions. None establishes unrestricted Raft compliance. The [progress ledger](AGENT_STATE.md) identifies the exact reviewed commits and CI runs.
