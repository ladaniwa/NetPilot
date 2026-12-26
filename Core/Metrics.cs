namespace NetPilot;

internal record Counters(long Rx, long Tx);
internal record Link(string Id, string Name, string Kind, bool Up, string Addresses,
    string Gateways, int Index, uint[] Sources, Counters? Bytes);
internal record Probe(Reach Status, double? Rtt = null, string Route = "");

internal sealed class Metrics
{
    readonly Queue<PointSample> graph = new();
    readonly Queue<double?> echoes = new();
    Link? previous;
    TimeSpan last, started;
    Probe? lastProbe;
    long rx, tx;

    public Adapter Observe(Link link, Probe probe, DateTimeOffset now, TimeSpan clock)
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
        if (changed || probe.Route != lastProbe?.Route || probe.Status is not (Reach.Online or Reach.Timeout))
            echoes.Clear();
        if (probe.Status is Reach.Online or Reach.Timeout)
        {
            echoes.Enqueue(probe.Rtt);
            if (echoes.Count > 20) echoes.Dequeue();
        }
        double? loss = echoes.Count == 0 ? null : 100d * echoes.Count(x => x == null) / echoes.Count;
        var good = echoes.OfType<double>().ToArray();
        double? jitter = good.Length < 2 ? null :
            good.Zip(good.Skip(1), (a,b) => Math.Abs(b-a)).Average();

        previous = link;
        last = clock;
        lastProbe = probe;
        return new(link.Id, link.Name, link.Kind, link.Addresses, link.Gateways, probe.Route,
            link.Up, probe.Status, link.Up ? clock - started : TimeSpan.Zero,
            link.Bytes == null ? -1 : rx, link.Bytes == null ? -1 : tx, down, up,
            probe.Rtt, jitter, loss, graph.ToArray());
    }
}
