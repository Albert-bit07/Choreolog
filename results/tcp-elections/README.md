# A proposal blocked by an empty heartbeat

A leader can persist a command while both follower slots hold heartbeats sent before the command. A valid reply to an empty probe can leave both match and next unchanged. The old host then waited for the next tick to send the new entry. The same issue delayed notification of a commit made while the other follower was busy.

The transition host now uses the existing replication path when a validated empty acknowledgement frees a slot with queued work or when the acknowledged request advertised an older commit. A response still needs a matching peer, term, correlation and covered index. An empty reply cannot acknowledge a subsequent command. This changes scheduling and can resend another peer's current probe. There is no change to the pure transition function, batch size or durability barriers.

CoreReplicaTest.ProposalBehindEmptyProbesCommitsWithoutAnotherTimerTick failed on the old implementation. The revised host delivers the original receipt to all three nodes without another timer tick. All 1,200 paired seeds matched their prior final hashes.

## Reproduction

Build the node and CLI from ca275a113638fda1457178eb2aff8174ce43cee4 and this patch into separate Release directories using identical dependencies and flags. On POSIX run from the patched tree, supplying directories containing both executables.

```sh
python3 scripts/compare_tcp.py before/cpp-runtime after/cpp-runtime > trials.jsonl
```

Each of six trials runs all three variants, using all permutations once. Each run elects a leader across three new loopback TCP processes, creates a choreography, warms with ten adds and measures 200 more. One CLI process per write, one outstanding operation. Includes CLI startup. Heartbeats every 50 ms, timeout 7–14 ticks, seeds 25/32/39, snapshots disabled, normal file-backed WAL and metadata synchronization, no TLS or injected failures. The harness checks every receipt index, agreement of all replicas and a common leader, initial index, final index and hash across runs.

## Local observations

Apple M5, macOS 26.7.3 arm64, APFS temporary storage, Apple Clang 21, -O3 -DNDEBUG, same local dependency shim. [Raw samples](local.jsonl) include all 3,600 measured writes. All runs ended at index 212 with hash 1ed89a74aa87853d. Columns show medians of six per-run nearest-rank percentiles, sample variances and throughputs. The final column counts all qualifying writes across six runs.

|Engine|p50 ms|p95 ms|p99 ms|Variance ms²|Writes/s|≥40 ms|
|---|---:|---:|---:|---:|---:|---:|
|Legacy baseline|3.837|4.507|5.483|0.175|254.04|0|
|Transition before|4.037|6.069|8.553|13.681|216.61|7|
|Transition after|3.872|5.323|9.423|1.347|237.86|0|

Transition throughput rose in five of six pairs. The largest observed latency fell from 56.58 to 22.15 ms, while median run p99 **worsened**. At 200 writes p99 excludes the two largest observations. The 40 ms count is a diagnostic selected after initial exploration of heartbeat-sized spikes. No universal tail improvement follows.

Median child user/system seconds were 0.497/0.409, 0.559/0.469 and 0.505/0.432 respectively. These include discovery, CLI work, startup and shutdown. Context switches are recorded too. This aggregate profile cannot separate disk waits, allocation or serialization. Host load was uncontrolled. Keep legacy as default pending broader workload and parity review.
