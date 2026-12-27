using Xunit;
using System.IO;

namespace NetPilot;

public class MeasurementTests
{
    static readonly Link Nic = new("A", "DSL", "Ethernet", true, "10.0.0.1", "", 3, [], new(0,0));
    readonly Metrics state = new();
    Adapter Tick(int seconds, long rx = 0, long tx = 0, Probe? probe = null, Link? link = null) =>
        state.Observe(link ?? Nic with { Bytes = new(rx,tx) }, probe ?? new(Reach.Online,10),
            DateTimeOffset.UnixEpoch.AddSeconds(seconds), TimeSpan.FromSeconds(seconds));

    [Fact]
    public void RejectForeignRoutesAndDuplicateSources()
    {
        var first = Nic with { Sources = [10] };
        var second = Nic with { Id = "B", Index = 4, Sources = [11] };
        Assert.True(Native.OwnsSource(first, [first, second], 3, 10));
        Assert.False(Native.OwnsSource(first, [first, second], 4, 10));
        Assert.False(Native.OwnsSource(first, [first, second], 3, 11));
        Assert.False(Native.OwnsSource(first, [first, second with { Sources = [10] }], 3, 10));
    }

    [Fact]
    public void RatesUseActualSecondsAndSeparateDirections()
    {
        Assert.Null(Tick(1,100,200).DownMbps);
        var a = Tick(5,1_000_100,250_200);
        Assert.Equal(2d, a.DownMbps);
        Assert.Equal(.5d, a.UpMbps);
        Assert.Equal(1_000_000, a.ReceivedBytes);
        Assert.Equal(250_000, a.SentBytes);
        Assert.Equal(TimeSpan.FromSeconds(4), a.Duration);
    }

    [Fact]
    public void CounterResetPreservesPreviouslyObservedBytes()
    {
        Tick(0,100);
        Tick(1,200);
        Assert.Null(Tick(2,5).DownMbps);
        Assert.Equal(120, Tick(3,25).ReceivedBytes);
    }

    [Fact]
    public void GapsRequireFreshBaseline()
    {
        Tick(1);
        Assert.Equal(-1, Tick(2, link: Nic with { Bytes = null }).ReceivedBytes);
        Assert.Null(Tick(3).DownMbps);
        Assert.Equal(0d, Tick(4).DownMbps);
    }

    [Fact]
    public void JitterUsesSuccessiveRepliesAndLossUsesAttempts()
    {
        Assert.Null(Tick(0).JitterMs);
        Tick(1, probe: new(Reach.Timeout));
        Tick(2, probe: new(Reach.Online,16));
        var a = Tick(3, probe: new(Reach.Online,12));
        Assert.Equal(5d, a.JitterMs);
        Assert.Equal(25d, a.LossPercent);
        for (int i=4; i<25; i++) a = Tick(i);
        Assert.Equal(0d, a.LossPercent);
    }

    [Theory]
    [InlineData(Reach.Disabled)]
    [InlineData(Reach.Unverified)]
    [InlineData(Reach.NoRoute)]
    public void UnknownIsNotPacketLoss(Reach status)
    {
        Tick(1);
        var a = Tick(2, probe: new(status));
        Assert.Null(a.PingMs);
        Assert.Null(a.JitterMs);
        Assert.Null(a.LossPercent);
    }

    [Fact]
    public void AddressOrLinkChangeResetsSession()
    {
        Tick(1);
        Assert.Null(Tick(2,link: Nic with { Addresses = "192.0.2.1" }).DownMbps);
        Assert.False(Tick(3,link: Nic with { Up = false },probe: new(Reach.Down)).IsUp);
        Assert.Null(Tick(4).DownMbps);
    }

    [Fact]
    public void GraphWindowIsTimeBased()
    {
        Tick(0);
        Tick(30);
        Assert.Equal(2, Tick(61).Graph.Count);
    }

    sealed class Fake : INetwork
    {
        public List<Link> Links = [Nic];
        public List<Link> Read() => Links;
        public Task<Probe[]> Measure(List<Link> links, bool enabled, string target, CancellationToken token) =>
            Task.FromResult(links.Select(_ => new Probe(Reach.Online, 8)).ToArray());
    }

    [Fact]
    public async Task RemovalAndRecoveryPersistOnceAndExpire()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var history = new History(folder.FullName);
            var fake = new Fake();
            var monitor = new MonitorService(fake, history);
            Dashboard? last = null;
            monitor.Updated += d => last = d;
            var now = DateTimeOffset.UtcNow;
            Task Step(int s) => monitor.Sample(now.AddSeconds(s), TimeSpan.FromSeconds(s), default);
            await Step(0);
            fake.Links.Clear();
            await Step(1);
            await Step(2);
            fake.Links.Add(Nic);
            await Step(3);
            Assert.Equal(new[] { Reach.Online, Reach.Down }, last!.Events.Select(e => e.Status));
            Assert.Null(last.Adapters.Single().DownMbps);
            Assert.Equal(2, history.Recent().Count());
            var output = Path.Combine(folder.CreateSubdirectory("exports").FullName, "report.csv");
            await monitor.ExportAsync(output);
            var rows = File.ReadAllLines(output);
            Assert.Equal(3, rows.Length);
            Assert.All(rows, row => Assert.Equal(10, row.Split(',').Length));
            Assert.Contains(",Online,", rows[1]);
            await Assert.ThrowsAsync<IOException>(() => monitor.ExportAsync(Path.Combine(folder.FullName,"export.csv")));
            history.Prune(now.AddDays(2),1);
            Assert.Empty(history.Recent());
            Assert.Empty(folder.GetFiles());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task RunningMonitorCanStopBetweenSamples()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var stop = new CancellationTokenSource();
            var monitor = new MonitorService(new Fake(), new History(folder.FullName));
            int samples = 0;
            monitor.Updated += _ => { samples++; stop.Cancel(); };
            await monitor.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, samples);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task StorageFailureDoesNotStopMeasurements()
    {
        var file = Path.GetTempFileName();
        try
        {
            var monitor = new MonitorService(new Fake(), new History(file));
            Dashboard? last = null;
            monitor.Updated += d => last = d;
            await monitor.Sample(DateTimeOffset.UtcNow, TimeSpan.Zero, default);
            Assert.True(last!.StorageError);
            Assert.Single(last.Adapters);
            using var stop = new CancellationTokenSource();
            stop.Cancel();
            await monitor.RunAsync(stop.Token);
        }
        finally { File.Delete(file); }
    }
}
