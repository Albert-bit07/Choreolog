using ChoreoOS.Client;
using ChoreoOS.Workflows;
using Choreoos.Management.V1;
using Grpc.Core;
using Temporalio.Activities;
using Temporalio.Client;
using Temporalio.Exceptions;
using Temporalio.Worker;

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
var ports = (Environment.GetEnvironmentVariable("CHOREO_PORTS") ?? "7401,7402,7403")
    .Split(',').Select(int.Parse);
using var cluster = new ChoreoClusterClient(ports);
var temporal = await TemporalClient.ConnectAsync(new(
    Environment.GetEnvironmentVariable("TEMPORAL_ADDRESS") ?? "127.0.0.1:7233")
    { Namespace = Environment.GetEnvironmentVariable("TEMPORAL_NAMESPACE") ?? "default" });
using var worker = new TemporalWorker(temporal, new TemporalWorkerOptions(Run.Queue)
    .AddWorkflow<RehearsalWorkflow>().AddWorkflow<PerformanceWorkflow>()
    .AddWorkflow<ChoreographyDeploymentWorkflow>().AddWorkflow<RecoveryWorkflow>()
    .AddAllActivities(new Operations(cluster)));
Console.WriteLine($"Polling {Run.Queue}");
try { await worker.ExecuteAsync(stop.Token); }
catch (OperationCanceledException) when (stop.IsCancellationRequested) { }

internal sealed class Operations(ChoreoClusterClient cluster)
{
    [Activity("CommitCue")]
    public async Task<Receipt> CommitAsync(Cue cue)
    {
        var context = ActivityExecutionContext.Current;
        try
        {
            var reply = await cluster.SubmitCommittedAsync(new SubmitCommandRequest
            {
                OperationId = cue.OperationId, CanonicalCommand = cue.CanonicalCommand
            }, TimeSpan.FromSeconds(8), context.CancellationToken);
            return new Receipt(cue.OperationId, reply.CommittedIndex, reply.StateHash,
                reply.Duplicate, context.Info.Attempt);
        }
        catch (Grpc.Core.RpcException e) when (e.Trailers.Any(t =>
            t.Key == "choreoos-error-code" && t.Value == "ReceiptExpired"))
        {
            throw new ApplicationFailureException(e.Status.Detail, "ReceiptExpired", true);
        }
        catch (Grpc.Core.RpcException e) when (e.StatusCode is StatusCode.AlreadyExists or
            StatusCode.InvalidArgument or StatusCode.PermissionDenied or StatusCode.Unauthenticated)
        {
            throw new ApplicationFailureException(e.Status.Detail, e.StatusCode.ToString(), true);
        }
    }

    [Activity("CheckRecovery")]
    public async Task<Receipt> CheckAsync(ulong floor)
    {
        var context = ActivityExecutionContext.Current;
        var state = await cluster.ReadQuorumAsync(TimeSpan.FromSeconds(8), context.CancellationToken);
        if (state.AppliedIndex < floor) throw new InvalidOperationException("Below recovery target");
        return new Receipt("quorum", state.AppliedIndex, state.StateHash, false, context.Info.Attempt);
    }
}
