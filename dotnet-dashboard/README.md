# Systems in Motion

Build the client, Avalonia desktop, workflows, worker and integration tests with the .NET 8 SDK (8.0.400 or later in the 8.0 line). From the repository root run

```sh
dotnet build dotnet-dashboard/ChoreoOS.sln -c Release
dotnet run --project dotnet-dashboard/src/ChoreoOS.Dashboard -c Release --no-build
```

The desktop polls local gRPC ports 7401,7402,7403 by default. Set CHOREO_PORTS to a comma-separated port list. Use a transition cluster for quorum reads. Configure CHOREO_CLIENT_TLS_DIR for authenticated gateways. Use TEMPORAL_ADDRESS and TEMPORAL_NAMESPACE for a private development service (defaults 127.0.0.1 port 7233 and default namespace). Run the [worker](src/ChoreoOS.TemporalWorker/) separately with matching settings. Use a dedicated namespace per cluster. Workers sharing a queue must address the same cluster.

See the [desktop guide](src/ChoreoOS.Dashboard/) and [recording and test instructions](tests/).
