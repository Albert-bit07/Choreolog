# Record the desktop integration test

Build the solution in Release and the C++ management targets as in CI. Put the Temporal CLI 1.11.0 on PATH. Start from the repository root with CHOREO_CLIENT_TLS_DIR and CHOREO_MANAGEMENT_TLS_DIR unset.

```sh
dotnet run -c Release --no-build --project dotnet-dashboard/tests/ChoreoOS.DashboardSmoke -- \
  build/management/cpp-runtime build/screens \
  dotnet-dashboard/src/ChoreoOS.TemporalWorker/bin/Release/net8.0/ChoreoOS.TemporalWorker.dll
```

Use the directory containing the binaries for argument one. Argument two selects the PNG directory. Omitting argument three skips Temporal. This fixture creates disposable data, three C++ processes, three gateways and, with argument three, an independent SQLite Temporal server and worker. No existing cluster is targeted.

For a recording, capture the terminal during the run. Show the observed election and rejoin times and compare the final workflow receipt to views 0, 1, 2 and 5. The PNGs are headless Skia renders of the final session. The test invokes the actual Studio submit handler, uses the view model for further commands, kills the leader, commits on the majority, restarts the follower and checks all hashes. It interrupts a scheduled rehearsal, checks no commit occurred during the outage, restarts the worker and retries the committed cue. The separate scripts/tests/workflow_recovery.py fixture tests activity retries and a server restart. These are independent trials.

For interactive footage, start the desktop on a local transition cluster, submit an opening and dancers, then run the isolated Recovery lab. Label that exercise separately from the connected cluster. Never use a production Temporal namespace.
