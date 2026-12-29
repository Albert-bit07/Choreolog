using System.Diagnostics;
using System.Text.RegularExpressions;
using Choreoos.Management.V1;
using ChoreoOS.Client;
using Grpc.Core;

namespace ChoreoOS.Dashboard;

public record Dancer(string Id, int X, int Y);
public record Stage(string Show, int Width, int Depth, Dancer[] Dancers, string[] Formations)
{
    public static Stage Parse(string raw)
    {
        string[] lines = raw.Split('\n');
        if (!lines.Contains("schema=1")) throw new FormatException("Unsupported stage schema");
        string Field(string prefix) => lines.Single(l => l.StartsWith(prefix, StringComparison.Ordinal))[prefix.Length..];
        if (Field("created=") == "false") return new("", 0, 0, [], []);
        var bounds = Field("stage=").Split('x');
        var dancers = lines.Where(l => l.StartsWith("dancer=") && l.EndsWith(":active"))
            .Select(l => l[7..].Split(':', ',')).Select(d => new Dancer(d[0], int.Parse(d[1]), int.Parse(d[2])));
        return new(Field("choreography="), int.Parse(bounds[0]), int.Parse(bounds[1]),
                   dancers.ToArray(), lines.Where(l => l.StartsWith("formation=")).Select(l => l[10..]).ToArray());
    }
}

public record Peer(int Port, NodeStatus? Status, string? Error);
public record Frame(Peer[] Peers, NodeStatus? Leader, Stage? Stage, EventRecord[] Events,
                    MetricsResponse? Metrics, RecoveryStatus? Recovery, string? Warning);

public interface ICluster
{
    Task<Frame> Observe(CancellationToken token);
    Task<SubmitCommandResponse> Submit(SubmitCommandRequest command, CancellationToken token);
}

public sealed class LiveCluster : ICluster, IDisposable
{
    readonly int[] ports;
    readonly ChoreoClusterClient cluster;
    readonly ChoreoManagementConnection[] connections;

    public LiveCluster(int[] ports)
    {
        this.ports = ports.Distinct().ToArray();
        cluster = new(this.ports);
        connections = this.ports.Select(p => new ChoreoManagementConnection(p)).ToArray();
    }

    public Task<SubmitCommandResponse> Submit(SubmitCommandRequest request, CancellationToken token) =>
        cluster.SubmitCommittedAsync(request, TimeSpan.FromSeconds(10), token);

    public async Task<Frame> Observe(CancellationToken token)
    {
        var peers = await Task.WhenAll(connections.Select(async (c, i) =>
        {
            try
            {
                var status = await c.Client.GetNodeStatusAsync(new(), deadline: DateTime.UtcNow.AddSeconds(1),
                                                                cancellationToken: token);
                return new Peer(ports[i], status, null);
            }
            catch (RpcException e) when (!token.IsCancellationRequested)
            {
                return new Peer(ports[i], null, e.StatusCode.ToString());
            }
        }));
        var leaders = peers.Where(p => p.Status?.Role == "leader").ToArray();
        if (leaders.Length != 1)
            return new(peers, null, null, [], null, null,
                leaders.Length == 0 ? "Waiting for a reachable leader" : "Multiple local leaders reported");
        var leader = leaders[0].Status!;
        var api = connections[Array.IndexOf(ports, leaders[0].Port)].Client;
        var deadline = DateTime.UtcNow.AddSeconds(4);
        Stage? stage = null;
        MetricsResponse? metrics = null;
        RecoveryStatus? recovery = null;
        try
        {
            metrics = await api.GetMetricsAsync(new(), deadline: deadline, cancellationToken: token);
            recovery = await api.GetRecoveryStatusAsync(new(), deadline: deadline, cancellationToken: token);
            var state = await api.GetStateAsync(new() { Consistency = ReadConsistency.Linearizable },
                deadline: deadline, cancellationToken: token);
            if (state.ServedConsistency != ReadConsistency.Linearizable)
                throw new InvalidOperationException("Gateway did not confirm quorum");
            stage = Stage.Parse(state.CanonicalState);
            var page = await api.ListEventsAsync(new() {
                AfterIndex = Math.Max(state.AppliedIndex > 32 ? state.AppliedIndex - 32 : 0, recovery.SnapshotIndex),
                PageSize = 32, Consistency = ReadConsistency.Linearizable
            }, deadline: DateTime.UtcNow.AddSeconds(4), cancellationToken: token);
            if (page.ServedConsistency != ReadConsistency.Linearizable)
                throw new InvalidOperationException("Missing event consistency confirmation");
            return new(peers, leader, stage, page.Events.ToArray(), metrics, recovery, null);
        }
        catch (RpcException error) when (!token.IsCancellationRequested)
        {
            return new(peers, leader, stage, [], metrics, recovery, $"{error.StatusCode} · {error.Status.Detail}");
        }
    }

    public void Dispose()
    {
        foreach (var c in connections) c.Dispose();
        cluster.Dispose();
    }
}

public sealed class Station(ICluster cluster)
{
    public Frame? Current { get; private set; }
    public List<string> Transitions { get; } = [];
    public List<Stage> Observed { get; } = [];
    public Queue<double> Latencies { get; } = new();
    public Queue<double> Rates { get; } = new();
    public string? ExpiredOperation { get; private set; }
    public void AcknowledgeExpiry() => ExpiredOperation = null;
    public SubmitCommandRequest? Uncertain { get; private set; }
    long previous;
    string? leaderKey;

    public async Task Poll(CancellationToken token)
    {
        Frame next;
        try { next = await cluster.Observe(token); }
        catch { Current = null; Rates.Clear(); throw; }
        var now = Stopwatch.GetTimestamp();
        var key = next.Leader is { } n ? $"{n.NodeId}   /   term {n.Term}" : "No unique leader";
        if (key != leaderKey)
        {
            Transitions.Insert(0, $"{DateTime.Now:HH:mm:ss}     {key}");
            if (Transitions.Count > 60) Transitions.RemoveAt(60);
        }
        if (key == leaderKey && next.Leader != null && Current?.Leader is { } prev &&
            next.Leader.CommitIndex >= prev.CommitIndex)
        {
            Rates.Enqueue((next.Leader.CommitIndex-prev.CommitIndex) / Stopwatch.GetElapsedTime(previous, now).TotalSeconds);
            if (Rates.Count > 90) Rates.Dequeue();
        }
        else Rates.Clear();
        if (next.Stage != null && (Current?.Stage == null || next.Leader?.StateHash != Current.Leader?.StateHash))
        {
            Observed.Add(next.Stage);
            if (Observed.Count > 60) Observed.RemoveAt(0);
        }
        previous = now;
        leaderKey = key;
        Current = next;
    }

    public static SubmitCommandRequest Command(string action, string show, string name, int x, int y,
                                                ulong tick, string members)
    {
        static bool Valid(string id) => Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,48}\z");
        if (!Valid(show) || (action != "CREATE_CHOREOGRAPHY" && !Valid(name)))
            throw new ArgumentException("Use 1–48 letters, digits, hyphens or underscores for each ID.");
        var fields = action switch
        {
            "CREATE_CHOREOGRAPHY" => ";width=20000;depth=12000;overlap=forbidden;travel=5000",
            "ADD_DANCER" or "MOVE_DANCER" => $";dancer={name};x={x};y={y}",
            "REMOVE_DANCER" => $";dancer={name}",
            "DEFINE_FORMATION" when members.Split(',').All(Valid) => $";formation={name};members={members}",
            _ => throw new ArgumentException("Check the action and comma-separated dancer IDs.")
        };
        var id = "ui-" + Guid.NewGuid().ToString("N");
        return new() { OperationId = id,
            CanonicalCommand = $"schema=1;type={action};cmd={id};choreo={show};tick={tick}{fields}" };
    }

    public async Task<SubmitCommandResponse> Send(SubmitCommandRequest request, CancellationToken token)
    {
        if (ExpiredOperation != null)
            throw new InvalidOperationException($"Review expired operation {ExpiredOperation} first.");
        if (Uncertain != null && !Uncertain.Equals(request))
            throw new InvalidOperationException("Resolve the pending operation before starting another.");
        var start = Stopwatch.GetTimestamp();
        Uncertain = request.Clone();
        try
        {
            var receipt = await cluster.Submit(request, token);
            if (!receipt.Committed) throw new InvalidOperationException("Missing commit receipt");
            Latencies.Enqueue(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (Latencies.Count > 512) Latencies.Dequeue();
            Uncertain = null;
            return receipt;
        }
        catch (RpcException e) when (e.StatusCode == StatusCode.FailedPrecondition &&
            e.Trailers.Any(t => t.Key == "choreoos-error-code" && t.Value == "ReceiptExpired"))
        {
            ExpiredOperation = request.OperationId;
            Uncertain = null;
            throw new InvalidOperationException(
                $"Receipt expired for {ExpiredOperation}. Check the committed state before issuing a new command.", e);
        }
        catch (RpcException e) when (e.StatusCode is StatusCode.InvalidArgument or
            StatusCode.AlreadyExists or StatusCode.PermissionDenied or StatusCode.FailedPrecondition)
        {
            Uncertain = null;
            throw;
        }
    }

    public double Percentile(int p) => Latencies.Order().ElementAt((int)Math.Ceiling(p*Latencies.Count/100d)-1);
}
