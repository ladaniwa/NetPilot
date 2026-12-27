using System.IO;
using NetPilot.UI;
using Xunit;

namespace NetPilot;

public sealed class DiagnosticsTests : IDisposable
{
    private const string Other = "8.8.8.8";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory();
    private readonly FakeNetwork network = new();
    private readonly MonitorService service;
    private readonly DateTimeOffset start = DateTimeOffset.UtcNow;
    private Dashboard latest = new([], [], false, false);
    private Adapter Current => Assert.Single(latest.Adapters);
    private Task Sample(int seconds) => service.Sample(start.AddSeconds(seconds), TimeSpan.FromSeconds(seconds), default);

    public DiagnosticsTests()
    {
        service = new MonitorService(network, new History(folder.FullName));
        service.Updated += snapshot => latest = snapshot;
    }

    public void Dispose() => folder.Delete(true);

    private sealed class FakeNetwork : INetwork
    {
        public readonly List<string> Calls = [];
        public Link Link = new("A", "ADSL", "Ethernet", true, "10.0.0.2", "", 4, [], new(0, 0));
        public Probe Primary = new(Reach.Online, 14, "A");
        public Probe Second = new(Reach.Online, 82, "B");
        public bool Missing;
        public List<Link> Read() => Missing ? [] : [Link];
        public Task<Probe[]> Measure(List<Link> links, bool enabled, string target, CancellationToken token)
        {
            if (links.Count == 0) return Task.FromResult(Array.Empty<Probe>());
            if (!Link.Up) return Task.FromResult<Probe[]>([new(Reach.Down)]);
            if (!enabled) return Task.FromResult<Probe[]>([new(Reach.Disabled)]);
            Calls.Add(target);
            return Task.FromResult(new[] { target == Other ? Second : Primary });
        }
    }

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("01.02.3.4")]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("224.0.0.1")]
    [InlineData("169.254.1.1")]
    [InlineData("dns.example")]
    [InlineData("1.2.3")]
    public void RejectAmbiguousTargets(string value) => Assert.False(ProbeTargets.IsValidSecondary(value));

    [Fact]
    public async Task AlternatingTargetsPreserveIndependentMetricsAndOneProbePerCycle()
    {
        await service.SaveAsync(new Settings { SecondaryTarget = Other });
        await Sample(0);
        Assert.Null(Current.Secondary!.PingMs);
        await Sample(2);
        Assert.Equal(14, Current.PingMs);
        Assert.Equal(82, Current.Secondary!.PingMs);
        network.Primary = new(Reach.Online, 20, "A");
        await Sample(4);
        network.Second = new(Reach.Timeout, null, "B");
        await Sample(6);
        Assert.Equal(new[] { ProbeTargets.Primary, Other, ProbeTargets.Primary, Other }, network.Calls);
        Assert.Equal(Reach.Online, Current.Status);
        Assert.Equal(6, Current.JitterMs);
        Assert.Equal(0, Current.LossPercent);
        Assert.Equal(50, Current.Secondary!.LossPercent);
        Assert.Null(Current.Secondary.PingMs);
        Assert.Null(Current.Secondary.JitterMs);
        Assert.Equal(start.AddSeconds(4), Current.PrimaryTime);
        var failure = Assert.Single(latest.Events);
        Assert.Equal(Other, failure.Target);
        Assert.Equal(EventKind.TargetChanged, failure.Kind);
        Assert.Null(failure.Outage);
        await service.SaveAsync(service.Current with { ProbesEnabled = false });
        await Sample(8);
        Assert.Equal(4, network.Calls.Count);
        Assert.Equal(Reach.Disabled, Current.Secondary!.Status);
        Assert.Null(Current.LossPercent);
        await service.SaveAsync(new Settings());
        await Sample(10);
        Assert.Null(Current.Secondary);
        Assert.Null(Current.JitterMs);
    }

    [Fact]
    public async Task FirstTargetFailureIsLoggedOnceWithoutClaimingAnOutage()
    {
        network.Second = new(Reach.Timeout);
        await service.SaveAsync(new Settings { SecondaryTarget = Other });
        for (int s = 0; s < 8; s += 2) await Sample(s);
        var failure = Assert.Single(latest.Events);
        Assert.Equal(Reach.Timeout, failure.Status);
        Assert.Equal(Other, failure.Target);
        Assert.Null(failure.Outage);
        Assert.True(Current.IsUp);
        Assert.Equal(Reach.Online, Current.Status);
    }

    [Fact]
    public async Task OnlyObservedLinkFailuresHaveOutageDuration()
    {
        await Sample(0);
        network.Missing = true;
        await Sample(2);
        await Sample(4);
        network.Missing = false;
        await Sample(6);
        Assert.Equal(EventKind.LinkUp, latest.Events[0].Kind);
        Assert.Equal(TimeSpan.FromSeconds(4), latest.Events[0].Outage);
        Assert.Equal(EventKind.LinkDown, latest.Events[1].Kind);
        network.Link = network.Link with { Addresses = "10.0.0.12" };
        await Sample(8);
        Assert.Equal(EventKind.AddressChanged, latest.Events[0].Kind);
        Assert.Null(Current.DownMbps);
        network.Primary = new(Reach.NoRoute);
        await Sample(10);
        Assert.Equal(Reach.NoRoute, latest.Events[0].Status);
        Assert.Null(latest.Events[0].Outage);
        var filter = new HistoryFilter(start.AddSeconds(4), start.AddSeconds(9), "A");
        var events = await service.EventsAsync(filter);
        Assert.Equal(2, events.Count);
        Assert.Equal(TimeSpan.FromSeconds(4), events[1].Outage);
        var path = Path.Combine(folder.CreateSubdirectory("export").FullName, "events.csv");
        await service.ExportAsync(path, filter, true);
        Assert.Equal(3, File.ReadAllLines(path).Length);
    }

    [Fact]
    public async Task SleepBreaksOutageAndTrafficContinuity()
    {
        await Sample(0);
        network.Link = network.Link with { Up = false };
        await Sample(2);
        network.Link = network.Link with { Up = true, Bytes = new(4_000_000, 0) };
        await Sample(400);
        Assert.Equal(EventKind.Gap, latest.Events[0].Kind);
        Assert.All(latest.Events, e => Assert.Null(e.Outage));
        Assert.Null(Current.DownMbps);
        Assert.Single(Current.Graph);
    }

    [Fact]
    public async Task AddressChangeDoesNotReuseOtherTargetsReply()
    {
        await service.SaveAsync(new Settings { SecondaryTarget = Other });
        await Sample(0);
        network.Link = network.Link with { Addresses = "10.0.0.33" };
        await Sample(2);
        Assert.Equal(Reach.Unverified, Current.Status);
        Assert.Null(Current.PrimaryTime);
        Assert.Null(Current.PingMs);
        Assert.Equal(82, Current.Secondary!.PingMs);
    }

    [Fact]
    public void EarliestCalendarDayDoesNotUnderflowInEasternTimeZones()
    {
        var filter = EventHistory.Range(4, start, DateTime.MinValue, DateTime.MinValue, null);
        Assert.True(filter.From < filter.Until);
    }

    [Fact]
    public void InclusiveLocalDatesAndExplicitDurations()
    {
        var date = new DateTime(2026, 2, 5);
        var filter = EventHistory.Range(4, start, date, date, "A");
        Assert.Equal(date, filter.From.LocalDateTime);
        Assert.Equal(date.AddDays(1), filter.Until.LocalDateTime);
        var entry = new LinkEvent(start, "A", "ADSL", Reach.Online)
            { Kind = EventKind.LinkUp, Outage = TimeSpan.FromHours(25) };
        Assert.Equal("25:00:00", EventHistory.Describe(entry, true, "ADSL").Duration);
        Assert.Equal("Соединение восстановлено", EventHistory.Describe(entry, false, "ADSL").Description);
    }
}
