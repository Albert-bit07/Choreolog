# Three-process baseline

From the repository root after a Release build, run

```sh
python3 scripts/cluster_tcp.py build/cpp-runtime --runs 3 --count 200 > fresh.jsonl
```

Point the argument at the directory containing choreoos-node and choreoos-cli. Use a trusted loopback host. Three independent temporary clusters, each with a fixed legacy leader, plaintext TCP, 50 ms heartbeat, default Sync WAL and metadata (POSIX fsync), automatic snapshots disabled. No physical power-loss guarantee. One outstanding request. Create plus ten warmup adds, then unique add-dancer writes at increasing coordinates. Each sample includes spawning the CLI, connecting, waiting for a majority receipt and checking its index. Throughput divides measured writes by loop wall time. Convergence polling is outside that loop. All three nodes matched the last receipt at index 211, hash 5a456234957cd813.

Apple M5 (4P + 6E), 24 GB, local APFS, macOS 26.7.3 arm64, Apple Clang 21 C++20 Release, CMake 3.31.10, Boost 1.93, OpenSSL 3.6.5. Built 605a4c9, identical runtime to 6c52c23. Local conda-forge dependencies with an imported Boost::asio header target. CHOREOOS_WARNINGS_AS_ERRORS=OFF for existing signedness and unused-field warnings. No CPU isolation.

|Run|p50 ms|p95 ms|p99 ms|writes/s|sample variance ms²|
|---|---:|---:|---:|---:|---:|
|1|8.782|9.771|10.199|114.04|0.356|
|2|7.152|9.213|9.713|132.80|0.796|
|3|6.807|7.354|7.662|145.52|0.067|

Nearest ranks, ceil(p × n). See baseline.jsonl for all 600 measurements. The decreasing medians illustrate run variability. These are client wall times on one host. Neither server-only latency nor an independent reproduction of the historical comparison can be inferred.

## Linux evidence

The scheduled and manually dispatched CI workflow runs 30 paired election seeds, followed by a separate Release build for three baseline runs and follower gaps of 50, 200 and 500. Download process-evidence for the host, revision, raw samples, convergence and process logs. Shared runner performance varies with neighbours and storage. Compare within a matched host and workload. Pull requests exercise one paired seed and build Release measurements only when the workflow, soak script or benchmark changes. The fault runs use the Debug test build and exercise one fixed disruption pattern with different election timing. A passing sample is insufficient to switch default backends.

The Release measurement target selects GCC 14 explicitly. GCC 15 on ubuntu-26.04 diagnosed a potentially uninitialized string during an inlined event variant copy in wal.cpp at -O3 (run 51991418222). That build yielded no benchmark samples. The diagnostic remains unresolved. The primary Debug build still uses the runner default compiler, and warnings remain fatal in both builds.
