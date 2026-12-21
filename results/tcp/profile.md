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
