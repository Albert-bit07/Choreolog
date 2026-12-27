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

The archived Linux samples below used GCC 14.3.0. GCC 15 had diagnosed a potentially uninitialized string during an inlined WAL event variant copy at -O3 in run 51991418222, which produced no benchmark samples. [The focused comparison](https://github.com/Albert-bit07/Choreolog/actions/runs/52004774721/job/160793080724) reproduced the diagnostic on the parent and compiled the replacement with GCC 15.2 under identical fatal diagnostics. The Release job now requests GCC 15 for the complete default C++ build, tests and component profile. Compare samples only within the same compiler and workload.

### x86 Linux observation

[Job 160763288978](https://github.com/Albert-bit07/Choreolog/actions/runs/51995494564/job/160763288978) built the PR test merge c48abf0f2c88447f5920441e9c901a976113f40f for head af2c454. Ubuntu 26.04, x86_64, Intel Xeon 6975P-C, four logical CPUs, 15 GiB RAM, ext4, kernel 7.0.0-1021-aws, GCC 14.3.0 and CMake 4.5.1. Same loopback CLI and sync policy described above. Three 200-write baseline trials converged at index 211 and hash 5a456234957cd813.

|Run|p50 ms|p95 ms|p99 ms|writes/s|sample variance ms²|
|---|---:|---:|---:|---:|---:|
|1|1.990|3.055|3.228|474.87|0.140|
|2|1.935|2.955|3.041|496.14|0.093|
|3|1.929|2.993|3.062|475.57|0.171|

|Missed entries|Restart to observed convergence, ms in trial order|Median ms|
|---:|---|---:|
|50|56.905, 8.668, 9.048|9.048|
|200|28.476, 42.325, 43.621|42.325|
|500|67.621, 100.336, 74.851|74.851|

These intervals include process launch and convergence polling. The slow first 50-entry trial remains in the data. Three observations per gap cannot distinguish scheduler jitter from storage or protocol costs. Hardware and client startup differ from macOS. No cross-host speedup claim. [Per-run summaries](linux-summary.jsonl) preserve the printed job results. [Raw CI samples](https://github.com/Albert-bit07/Choreolog/actions/runs/51995494564/artifacts/17930627115) are subject to artifact retention.
