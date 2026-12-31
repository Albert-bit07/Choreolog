# Reproduce the V2 evaluation

Use a trusted, single-user development machine. The desktop launcher is disposable. It creates three transition replicas, three management gateways, a SQLite-backed Temporal development server and a worker. It chooses loopback ports, disables inherited TLS settings for its children and discards the temporary stores on exit. [Container deployment](../deploy/) is a separate PostgreSQL-backed environment.

## Prepare the desktop

From the repository root use the [C++ build prerequisites](development.md), the vcpkg toolchain, a .NET 8 SDK, Python 3.10+ and Temporal CLI 1.11.0. With VCPKG_ROOT pointing at the checkout, on Linux run

```sh
cmake -S . -B build/management -G Ninja -DCMAKE_BUILD_TYPE=Debug \
  -DCMAKE_TOOLCHAIN_FILE="$VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake" \
  -DCHOREOOS_BUILD_MANAGEMENT_API=ON -DCHOREOOS_BUILD_TESTS=OFF \
  -DCHOREOOS_BUILD_BENCHMARKS=OFF -DCHOREOOS_WARNINGS_AS_ERRORS=ON
cmake --build build/management --target choreoos-node choreoos-management choreoos-cli
dotnet build dotnet-dashboard/ChoreoOS.sln -c Release
python3 scripts/demo/desktop.py build/management/cpp-runtime --check
CHOREO_TEST_MODE=1 python3 scripts/demo/desktop.py build/management/cpp-runtime
```

The first launch checks service readiness and exits. The second opens a new session. Test mode enables the isolated exercise. It provides no authority to terminate the connected replicas.

## Record the six views

1. **Overview.** Show the three endpoints, the term and the commit index. Wait for one leader and matching replica observations. Status is sampled locally on each endpoint.
2. **Studio.** Use Ctrl+2, then Ctrl+Enter to create opening. Ctrl+D focuses the dancer ID. Enter Maya, click a stage position and submit. Repeat for Leon at a different position. Point out the receipt index and state hash. Use Command instead of Ctrl on macOS if supported by the host.
3. **Timeline.** Show the committed additions. Scrub the observed stage samples. The playback buffer is a session sample and may omit intervening edits. It cannot reconstruct the entire log.
4. **Performance.** Explain which numbers come from the UI, which are process counters and why no-ops can raise a commit rate. Do not compare a few clicks with an archived CLI benchmark.
5. **Recovery lab.** Use Ctrl+5 and start the exercise. This runs **another** three-node group. Show the killed leader, replacement election, resumed writes, partition, heal and duplicate checks. The demo checks a surviving majority and four original receipt indexes. Leave the view and return while it runs. Do not claim the main canvas failed over in this exercise.
6. **Workflows.** Verify recovery on the connected cluster. A worker obtains a quorum read at or beyond the observed commit floor. Compare the returned index and hash with the connected replicas. Select the completed run and find its full execution ID. Release and cancel should be disabled. A new execution may reuse a workflow ID, so use the run ID to identify the execution you inspected. Return to Studio to show that the isolated exercise did not replace Maya or Leon. Close the window for cleanup.

## Capture the harder failures

Run the [headless dashboard fixture](../dotnet-dashboard/tests/) to terminate the leader of the **connected** test group and interrupt a worker. For the standalone workflow exercise, keep the built worker and Temporal CLI available, then run

```sh
python3 scripts/tests/workflow_recovery.py build/management/cpp-runtime \
  dotnet-dashboard/src/ChoreoOS.TemporalWorker/bin/Release/net8.0/ChoreoOS.TemporalWorker.dll
```

Look for a new term, a stable minority commit, an activity retry, the two original operation indexes and a matching quorum read. These are separate executions. Record each one's commit, data lifetime, platform and engine. A stopped process, a simulated disk image and a literal power cut are different failure modes.

## What to do when a result is unclear

- If readiness fails, check the CLI version, binaries and local listeners. Do not use a production namespace.
- With no quorum, inspect endpoint status and restore a majority. An isolated former leader can still respond to local status queries.
- After a timeout, retry the same operation ID and payload. After ReceiptExpired, reconcile the effect against committed history or other records before issuing a fresh ID. A visible state hash alone cannot confirm a past receipt.
- For persistence across restarts, use the isolated Compose instructions and preserve the volumes. The disposable desktop is unsuitable for this check.
