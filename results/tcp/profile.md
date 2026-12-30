# Catch-up and encoding profile

Same host, dependencies and flags as [the baseline](README.md). With the original codec, run the following for each gap. Raw timings are in gap.jsonl.

```sh
for n in 16 64 256; do
  python3 scripts/cluster_tcp.py build/cpp-runtime --gap --count "$n" --runs 3
done
```

|Missing adds|Restart to observed convergence, ms|Final index|
|---:|---|---:|
|16|75.00, 26.48, 25.99|27|
|64|27.27, 51.32, 50.92|75|
|256|30.88, 32.26, 86.45|267|

Each follower starts from index 11. Restart includes process startup, disk replay, reconnect, heartbeat phase, replication and three sequential CLI polls. Polling bounds the precision. The nine observations do not establish a scaling law. Snapshot transfer is disabled here.

## Why reuse a string?

The encoder built a fresh nested string per event even though write_bytes copies it into the output immediately. A standalone scalar operator new counter wrapped one encode of each bench_codec workload, excluding setup. Keeping that scratch string local to the call and clearing it between events preserves ownership, avoids cross-thread state and releases peak capacity on return. The concatenated wire bytes compared equal with cmp.

|Adds plus one create|Scalar allocations before → after|Wire bytes|Median CPU ns per encode + decode before → after|
|---:|---:|---:|---:|
|10|60 → 50|1556|31793 → 30862|
|100|513 → 413|14337|287107 → 277279|
|1000|5016 → 4016|146629|2757195 → 2695500|

Compare the parent and this change using choreoos-bench-codec with --benchmark_filter=AppendEntries --benchmark_repetitions=5 --benchmark_min_time=0.08s. Two blocks per build in old/new/new/old order. See codec.csv. Google Benchmark 1.10.0 could not pin affinity. CPU variation overlaps, especially for small batches. The reliable benefit here is fewer allocations with this standard library. A thousand adds is a synthetic codec workload beyond typical replication batches.

## Cost controls

The existing BM_WalAppendFlush harness on the changed build took 0.383 ms median wall and 0.354 ms CPU per synchronous FileEngine submit (five repetitions, 0.05s minimum). This includes state work. A separate 100-pair run issued a fresh CLI status request immediately before every add after ten warmup pairs. Median wall times were 3.415 ms for status and 3.844 ms for the write. The common process launch and loopback path is substantial. Do not subtract independent runs to infer server latency. NodeServer serializes handlers on its Asio strand. The synchronous client cannot establish strand contention or isolate kernel networking and fsync waits. These results do not justify changing the acknowledgment boundary or claiming a cluster speedup.

## Repeating the component measurements

Run the component profile after building Release with benchmarks enabled. The directory argument contains the benchmark executables.

```sh
bash scripts/tests/component_profile.sh build/perf/cpp-runtime/benchmarks reports/components
```

Each case produces five JSON repetitions with CPU and elapsed time. Command submission includes proposed-state validation, history maintenance and event application. Apply starts from an empty state and uses prebuilt events. WAL uses elapsed time for synchronous FileEngine submission including domain work. Codec counts the actual encoded payload once per encode/decode round trip, excluding the frame header. Older codec byte rates based on the in-memory size of Event cannot be compared to these.

Linux profiling also runs each election backend under strace -f -c -w for a separate seed-18 election, partition, heal and duplicate-retry exercise. The reports include startup, Python, CLI processes, node threads and shutdown. Summed syscall wall time includes overlapping waits on different threads. Examine sync and file calls, socket activity, futex waits and event polling separately. The traced samples are excluded from performance claims. Syscall counts cannot measure heap allocations or isolate strand contention. The earlier allocation experiment remains specific to one encoder and standard library.

[Local component samples](components.csv) used Apple M5, macOS 26.7.3 arm64, Apple Clang 21 Release on APFS. Other local tests overlapped part of this diagnostic run. Median wall time for 10,000 adds plus creation was 5.413 s for submit and 1.711 s for apply alone. Application runs on prebuilt events. Proposal validation also copies the domain before applying to another candidate, making large-state copying worth isolating. For 100 adds plus creation, median codec round trip CPU time was 140 µs. Median sync submit wall time was 275 µs. These cases have different work per iteration.
