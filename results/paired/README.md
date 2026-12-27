# Compiled replica schedule comparison

Build choreoos-paired-schedules with tests enabled and run the following from the repository root.

```sh
build/ci/cpp-runtime/tests/choreoos-paired-schedules 1 1200 > paired.csv
```

The executable prints headerless rows in the order shown in [local.csv](local.csv). A seed selects the initial leader, another member, timeout draws, command count and delivery timing. Each of six patterns runs 200 times per backend. The scheduler advances selected logical clocks and delivers frames to the actual replica facades with synchronous temporary file storage. Snapshot generation is disabled. This exercises neither TCP nor process termination.

For each engine the harness checks observed commit monotonicity and canonical committed entries against a shared prefix within that cluster. After healing, it verifies every replica's commit, hash and original receipt indexes. A different final hash between engines fails the pair. Passing these finite schedules does not demonstrate all interleavings or parity for every legacy test.

## Local observation

Apple M5, local APFS, macOS arm64, Apple Clang 21, Release CMake build with the local dependency shim. Each duration includes store setup, election, fault injection, state checks and teardown before directory cleanup. First backend alternates across consecutive groups of six. The sanitizer suite ran concurrently on a separate temporary root. These are diagnostic whole-scenario timings. They include validation overhead and do not measure production command latency.

|Pattern|Fault|Pairs|Legacy median ms|Transition median ms|
|---|---|---:|---:|---:|
|0|Follower isolated|200|6.043|6.350|
|1|Replies held and reversed|200|5.635|6.553|
|2|Outbound replication dropped|200|5.029|6.029|
|3|Leader isolated and replaced|200|7.017|7.751|
|4|Frames deferred or duplicated|200|7.746|7.633|
|5|Follower closed and reopened|200|6.002|6.476|

Keep legacy as the default. Profile the extra work on identical idle hosts, compare process latency and throughput under equivalent elections, and finish legacy test mapping before migration. Concurrent local test trees must use distinct TMPDIR values because older fixtures reuse directory names.
