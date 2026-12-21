# Local Temporal worker

Run a separate Temporal server and start the worker with
`dotnet run --project dotnet-dashboard/src/ChoreoOS.TemporalWorker`.
It uses TEMPORAL_ADDRESS (default 127.0.0.1:7233), TEMPORAL_NAMESPACE
(default default), CHOREO_PORTS (default 7401,7402,7403) and the client
certificate directory documented in proto/management. Use a trusted private
Temporal endpoint. The worker does not manage Temporal credentials or TLS.

## Reproduce the interruption test

Build the node, CLI and management gateway in one directory. Install Temporal
CLI on PATH (tested with 1.11.0) and run the following from the repository root.

```sh
dotnet build dotnet-dashboard/src/ChoreoOS.TemporalWorker -c Release
python3 scripts/tests/workflow_recovery.py build/management/cpp-runtime \
  dotnet-dashboard/src/ChoreoOS.TemporalWorker/bin/Release/net8.0/ChoreoOS.TemporalWorker.dll
```

The fixture creates a temporary SQLite-backed Temporal development server and
a fresh transition cluster. It kills the worker and leader after creation,
observes a new leader, kills and reopens Temporal from the same database and
removes quorum until the second activity attempt. It then restores quorum,
checks both original command indexes through two new workflows, verifies a
quorum read and cancels a performance waiting for release. It checks the final
index and hash remain unchanged across retries. The CLI and process fixture
are for a private development host. This does not cover a replicated Temporal
service, PostgreSQL failover or physical power loss.
