namespace NetPilot;

internal record Counters(long Rx, long Tx);
internal record Link(string Id, string Name, string Kind, bool Up, string Addresses,
    string Gateways, int Index, uint[] Sources, Counters? Bytes);
internal record Probe(Reach Status, double? Rtt = null, string Route = "");

internal sealed class Metrics
{
    readonly Queue<PointSample> graph = new();
    readonly EchoWindow primary = new(ProbeTargets.Primary);
    EchoWindow? secondary;
    Link? previous;
    TimeSpan last, started;
    long rx, tx;

    public Adapter Observe(Link link, Probe probe, DateTimeOffset now, TimeSpan clock,
        string target = ProbeTargets.Primary, string? secondaryTarget = null)
    {
        double? down = null, up = null;
        var elapsed = (clock - last).TotalSeconds;
        bool changed = previous == null || previous.Up != link.Up || previous.Index != link.Index
            || previous.Addresses != link.Addresses;
        if (changed)
        {
            started = clock;
            rx = tx = 0;
            graph.Clear();
            primary.Clear();
            secondary = null;
        }
        else if (link.Up && previous?.Bytes is { } a && link.Bytes is { } b && elapsed > 0
            && b.Rx >= a.Rx && b.Tx >= a.Tx)
        {
            rx += b.Rx - a.Rx;
            tx += b.Tx - a.Tx;
            down = (b.Rx - a.Rx) * 8e-6 / elapsed;
            up = (b.Tx - a.Tx) * 8e-6 / elapsed;
        }

        graph.Enqueue(new(now, down, up));
        while (graph.Count > 61 || now - graph.Peek().Time > TimeSpan.FromSeconds(60)) graph.Dequeue();
        if (secondary?.Target != secondaryTarget)
            secondary = secondaryTarget == null ? null : new EchoWindow(secondaryTarget);
        bool shared = probe.Status is Reach.Down or Reach.Disabled;
        if (shared || target == ProbeTargets.Primary) primary.Add(probe, now);
        if (shared || target == secondaryTarget) secondary?.Add(probe, now);
        var first = primary.Snapshot;

        previous = link;
        last = clock;
        return new(link.Id, link.Name, link.Kind, link.Addresses, link.Gateways, first.Route,
            link.Up, first.Status, link.Up ? clock - started : TimeSpan.Zero,
            link.Bytes == null ? -1 : rx, link.Bytes == null ? -1 : tx, down, up,
            first.PingMs, first.JitterMs, first.LossPercent, graph.ToArray())
        {
            PrimaryTime = first.Time == DateTimeOffset.MinValue ? null : first.Time,
            ProbedTarget = secondary == null ? null : target,
            Secondary = secondary?.Snapshot
        };
    }
}

internal sealed class EchoWindow(string target)
{
    readonly Queue<double?> replies = new();
    public string Target => target;
    public TargetMetrics Snapshot { get; private set; } = Empty(target);
    static TargetMetrics Empty(string address) => new(address, Reach.Unverified, "", null, null, null, DateTimeOffset.MinValue);

    public void Clear()
    {
        replies.Clear();
        Snapshot = Empty(target);
    }

    public void Add(Probe probe, DateTimeOffset time)
    {
        if (probe.Route != Snapshot.Route || probe.Status is not (Reach.Online or Reach.Timeout))
            replies.Clear();
        if (probe.Status is Reach.Online or Reach.Timeout)
        {
            replies.Enqueue(probe.Rtt);
            if (replies.Count > 20) replies.Dequeue();
        }

        int successes = 0;
        double sum = 0, last = 0;
        foreach (var reply in replies)
        {
            if (reply is not double rtt) continue;
            if (successes++ > 0) sum += Math.Abs(rtt - last);
            last = rtt;
        }
        Snapshot = new(target, probe.Status, probe.Route, probe.Rtt,
            successes < 2 ? null : sum / (successes - 1),
            replies.Count == 0 ? null : 100d * (replies.Count - successes) / replies.Count, time);
    }
}
