using System.IO;
using System.Text.Json;
using Xunit;

namespace NetPilot;

public sealed class HistoryTests : IDisposable
{
    readonly DirectoryInfo folder = Directory.CreateTempSubdirectory();
    readonly History history;
    readonly string output;
    static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch.AddDays(1).AddSeconds(-1);
    static readonly HistoryFilter Filter = new(Start.ToOffset(TimeSpan.FromHours(5)), Start.AddSeconds(2), "A");

    public HistoryTests()
    {
        history = new(folder.FullName);
        output = Path.Combine(folder.CreateSubdirectory("exports").FullName, "report.csv");
    }

    public void Dispose() => folder.Delete(true);

    [Fact]
    public void SettingsValidateAndLoadLegacyJson()
    {
        File.WriteAllText(Path.Combine(folder.FullName, "settings.json"), """{"Language":"en"}""");
        var old = history.Load();
        Assert.Null(old.SecondaryTarget);
        var settings = old with { SecondaryTarget = "8.8.8.8", HiddenIds = ["C"], PinnedIds = ["A", "B"], MinimizeToTray = true };
        history.Save(settings);
        var loaded = history.Load();
        Assert.Equal("en", loaded.Language);
        Assert.Equal(settings.PinnedIds, loaded.PinnedIds);
        Assert.Equal(settings.HiddenIds, loaded.HiddenIds);
        Assert.True(loaded.MinimizeToTray);
        Assert.Equal(settings.SecondaryTarget, loaded.SecondaryTarget);
        Assert.Throws<JsonException>(() => History.Validate(old with { SecondaryTarget = "bad" }));
        Assert.Throws<JsonException>(() => History.Validate(old with { HiddenIds = [null!] }));
        Assert.Throws<JsonException>(() => History.Validate(old with { PinnedIds = ["A", "A"] }));
        Assert.Throws<JsonException>(() => History.Validate(old with { PinnedIds = ["A", "B", "C"] }));
    }

    [Fact]
    public void EventFilterSpansUtcDaysAndEscapesNames()
    {
        var path = Path.Combine(folder.FullName, "19700101.events");
        File.WriteAllLines(path, ["broken", """{"Time":"1970-01-01T23:59:59Z","Id":"A","Name":"DSL","Status":0}"""]);
        var recovered = new LinkEvent(Start.AddSeconds(1), "A", " =test,\"x\"", Reach.Online)
        {
            Kind = EventKind.LinkUp, Outage = TimeSpan.FromSeconds(1.5), Target = "8.8.8.8"
        };
        history.Append(recovered.Time, [], [recovered, recovered with { Id = "B" }]);
        history.Append(Filter.Until, [], [recovered with { Time = Filter.Until }]);
        var events = history.Query(Filter, default);
        Assert.Equal(2, events.Count);
        Assert.Equal(recovered, events[0]);
        Assert.Equal(EventKind.Legacy, events[1].Kind);
        Assert.Null(events[1].Outage);
        history.Export(output, Filter, true, default);
        var lines = File.ReadAllLines(output);
        Assert.Equal(3, lines.Length);
        Assert.EndsWith(",Legacy,,", lines[1]);
        Assert.EndsWith(",41,\"' =test,\"\"x\"\"\",Online,LinkUp,\"8.8.8.8\",1.5", lines[2]);
    }

    [Fact]
    public void OnlyQueryLimitsMatchingEvents()
    {
        var entries = Enumerable.Range(0, 510)
            .Select(i => new LinkEvent(Start.AddTicks(i), "A", "DSL", Reach.Online)).Reverse().ToList();
        history.Append(Start, [], entries);
        var latest = history.Query(Filter, default);
        Assert.Equal(500, latest.Count);
        Assert.Equal(entries.Take(500), latest);
        history.Export(output, Filter, true, default);
        Assert.Equal(511, File.ReadLines(output).Count());
    }

    [Fact]
    public void MixedSamplesKeepOnlyObservedTargetWithNoPrimaryFallback()
    {
        var a = new Adapter("A", "DSL", "", "", "", "", true, Reach.Online, default, -1, -1, null, null,
            5, 2, 0, []);
        var b = a with
        {
            Secondary = new("8.8.8.8", Reach.Timeout, "", null, null, 100, Start.AddSeconds(1)),
            ProbedTarget = "8.8.8.8"
        };
        history.Append(Start.AddSeconds(-1), [a], []);
        history.Append(Start, [a, a with { Id = "B" }], []);
        history.Append(Start.AddSeconds(1), [b], []);
        history.Append(Filter.Until, [a], []);
        history.Export(output, Filter, false, default);
        var lines = File.ReadAllLines(output);
        Assert.Equal(3, lines.Length);
        Assert.EndsWith(",target", lines[0]);
        Assert.EndsWith(",41,Online,,,,,5,2.00,0.00,1.1.1.1", lines[1]);
        Assert.EndsWith(",41,Timeout,,,,,,,100.00,8.8.8.8", lines[2]);
        history.Export(output);
        Assert.All(File.ReadLines(output), line => Assert.Equal(11, line.Split(',').Length));
    }

    [Fact]
    public void GuidFiltersMatchLegacyFormattingAndRejectFormulaRows()
    {
        var id = Guid.NewGuid();
        var filter = Filter with { AdapterId = id.ToString("D") };
        history.Append(Start, [], [new(Start, id.ToString("B").ToUpperInvariant(), "DSL", Reach.Down)]);
        Assert.Single(history.Query(filter, default));
        var row = $"{Start:O},{id:B},Online,,,,,5,2.00,0.00";
        File.WriteAllLines(Path.Combine(folder.FullName, "19700101.csv"),
            [row, row.Replace("Online", "=1+1"), "broken"]);
        history.Export(output, filter, false, default);
        Assert.Equal(row + ",1.1.1.1", Assert.Single(File.ReadLines(output).Skip(1)));
    }

    [Fact]
    public void CancelledExportPreservesDestination()
    {
        File.WriteAllText(output, "original");
        var token = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => history.Export(output, Filter, true, token));
        Assert.Throws<OperationCanceledException>(() => history.Query(Filter, token));
        Assert.Equal("original", File.ReadAllText(output));
        Assert.Empty(folder.GetFiles("*.tmp", SearchOption.AllDirectories));
    }
}
