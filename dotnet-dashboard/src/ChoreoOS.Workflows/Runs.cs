using Temporalio.Workflows;
using Temporalio.Exceptions;

namespace ChoreoOS.Workflows;

public record Cue(string OperationId, string CanonicalCommand, int DelayMs = 0);
public record RunPlan(Cue[] Commands);
public record Receipt(string OperationId, ulong Index, string Hash, bool Duplicate, int Attempt);
public record Progress(string Phase, int Total, Receipt[] Completed, string? Pending, DateTime? Due);

public abstract class Run
{
    public const string Queue = "choreolog-v1";
    private readonly List<Receipt> completed = new();
    private bool released;
    private string phase = "Starting";
    private string? pending;
    private int total;
    private DateTime? due;

    [WorkflowSignal("release")]
    public Task ReleaseAsync()
    {
        released = true;
        return Task.CompletedTask;
    }

    [WorkflowQuery("progress")]
    public Progress Snapshot() => new(phase, total, completed.ToArray(), pending, due);

    private static ActivityOptions Options() => new()
    {
        StartToCloseTimeout = TimeSpan.FromSeconds(15),
        ScheduleToCloseTimeout = TimeSpan.FromMinutes(10),
        RetryPolicy = new() { InitialInterval = TimeSpan.FromSeconds(1), MaximumInterval = TimeSpan.FromSeconds(15) }
    };

    protected async Task<Progress> Execute(RunPlan plan, bool waitForGo, bool verify)
    {
        var cues = plan.Commands;
        if (cues is null || cues.Length is < 1 or > 128 ||
            cues.Any(c => c is null || string.IsNullOrWhiteSpace(c.OperationId) ||
                string.IsNullOrWhiteSpace(c.CanonicalCommand) || c.DelayMs is < 0 or > 86400000) ||
            cues.Select(c => c.OperationId).Distinct(StringComparer.Ordinal).Count() != cues.Length)
            throw new ApplicationFailureException("Expected 1–128 unique operations with valid delays",
                errorType: "InvalidPlan", nonRetryable: true);

        total = cues.Length;
        if (waitForGo)
        {
            phase = "Waiting for release";
            await Workflow.WaitConditionAsync(() => released);
        }
        foreach (var cue in cues)
        {
            pending = cue.OperationId;
            if (cue.DelayMs > 0)
            {
                phase = "Scheduled";
                due = Workflow.UtcNow.AddMilliseconds(cue.DelayMs);
                await Workflow.DelayAsync(TimeSpan.FromMilliseconds(cue.DelayMs));
                due = null;
            }
            phase = "Submitting";
            completed.Add(await Workflow.ExecuteActivityAsync<Receipt>(
                "CommitCue", new object[] { cue }, Options()));
        }
        pending = null;
        if (verify) await Confirm(completed[^1].Index);
        phase = "Completed";
        return Snapshot();
    }

    protected async Task<Progress> Confirm(ulong floor)
    {
        phase = "Checking quorum";
        var checkpoint = await Workflow.ExecuteActivityAsync<Receipt>(
            "CheckRecovery", new object[] { floor }, Options());
        if (total == 0)
        {
            total = 1;
            completed.Add(checkpoint);
        }
        phase = "Completed";
        return Snapshot();
    }
}

[Workflow]
public sealed class RehearsalWorkflow : Run
{
    [WorkflowRun] public Task<Progress> RunAsync(RunPlan plan) => Execute(plan, false, false);
}

[Workflow]
public sealed class PerformanceWorkflow : Run
{
    [WorkflowRun] public Task<Progress> RunAsync(RunPlan plan) => Execute(plan, true, false);
}

[Workflow]
public sealed class ChoreographyDeploymentWorkflow : Run
{
    [WorkflowRun] public Task<Progress> RunAsync(RunPlan plan) => Execute(plan, false, true);
}

[Workflow]
public sealed class RecoveryWorkflow : Run
{
    [WorkflowRun] public Task<Progress> RunAsync(ulong floor) => Confirm(floor);
}
