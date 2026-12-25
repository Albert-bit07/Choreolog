using ChoreoOS.Client;
using Choreoos.Management.V1;
using Grpc.Core;

// Small exhaustive checker for the projection onto uniquely named dancer additions.
// A model step is either one successful add or a read of the exact projected set.
internal static class ReadHistory
{
    private sealed record Op(int Invoke, int Return, int Added, int Seen);

    private static bool AdmitsOrder(IReadOnlyList<Op> history)
    {
        var rejected = new HashSet<int>();
        bool Visit(int placed, int dancers)
        {
            if (placed == (1 << history.Count) - 1) return true;
            if (!rejected.Add(placed)) return false; // adds commute, so placed determines dancers
            for (int i = 0; i < history.Count; i++)
            {
                if ((placed & (1 << i)) != 0) continue;
                var op = history[i];
                if (op.Added == 0 ? op.Seen != dancers : (dancers & op.Added) != 0) continue;
                if (Enumerable.Range(0, history.Count).Any(j =>
                    (placed & (1 << j)) == 0 && history[j].Return < op.Invoke)) continue;
                if (Visit(placed | (1 << i), dancers | op.Added)) return true;
            }
            return false;
        }
        return Visit(0, 0);
    }

    internal static async Task CheckAsync(ChoreoClusterClient cluster,
        ChoreoManagement.ChoreoManagementClient gateway)
    {
        if (!AdmitsOrder(new[] {new Op(1, 4, 1, 0), new Op(2, 3, 0, 0)}) ||
            AdmitsOrder(new[] {new Op(1, 2, 1, 0), new Op(3, 4, 0, 0)}) ||
            AdmitsOrder(new[] {new Op(1, 2, 0, 1), new Op(3, 4, 1, 0)}))
            throw new Exception("read history checker self-test failed");

        int clock = 0;
        var history = new List<Op>();
        async Task<Op> Add(int i)
        {
            var start = Interlocked.Increment(ref clock);
            var id = $"history-{i}";
            var result = await cluster.SubmitCommittedAsync(new SubmitCommandRequest {
                OperationId = id,
                CanonicalCommand = $"schema=1;type=ADD_DANCER;cmd={id};choreo=opening;" +
                    $"tick={3+i};dancer=probe{i};x={5000+i*1000};y=1500"
            }, TimeSpan.FromSeconds(12));
            if (!result.Committed || result.Duplicate) throw new Exception("unexpected add receipt");
            return new Op(start, Interlocked.Increment(ref clock), 1 << i, 0);
        }
        async Task<Op> Read()
        {
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (true)
            {
                int start = Interlocked.Increment(ref clock);
                try
                {
                    var result = await gateway.GetStateAsync(
                        new GetStateRequest {Consistency = ReadConsistency.Linearizable},
                        deadline: deadline);
                    if (result.ServedConsistency != ReadConsistency.Linearizable)
                        throw new Exception("gateway did not confirm a strong read");
                    int end = Interlocked.Increment(ref clock);
                    var lines = result.CanonicalState.Split('\n');
                    int seen = 0;
                    for (int i = 0; i < 4; i++)
                        if (lines.Contains($"dancer=probe{i}:{5000+i*1000},1500:active")) seen |= 1 << i;
                    return new Op(start, end, 0, seen);
                }
                catch (RpcException error) when (error.StatusCode == StatusCode.Unavailable &&
                                                  DateTime.UtcNow < deadline)
                {
                    await Task.Delay(50);
                }
            }
        }
        history.Add(await Read());
        var schedule = new Random(721);
        for (int i = 0; i < 4; i++)
        {
            var pair = schedule.Next(2) == 0 ? new[] { Read(), Add(i) } : new[] { Add(i), Read() };
            history.AddRange(await Task.WhenAll(pair));
        }
        history.Add(await Read());
        if (!AdmitsOrder(history)) throw new Exception("nonlinearizable history " + string.Join(", ", history));
        history[^1] = history[^1] with { Seen = 0 };
        if (AdmitsOrder(history)) throw new Exception("checker accepted a stale final read");
        Console.WriteLine("Read history accepted, injected stale final read rejected (seed 721)");
    }
}
