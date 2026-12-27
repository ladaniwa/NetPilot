using System.Diagnostics;
using System.Net.NetworkInformation;

namespace NetPilot;

public sealed class MonitorService
{
    readonly INetwork network;
    readonly History storage;
    readonly Dictionary<string, Metrics> metrics = new();
    readonly LinkJournal journal = new();
    TimeSpan? lastSample;
    DateTimeOffset lastUtc;
    int lastInterval;
    bool interrupted;
    string? nextTarget;
    int running;
    readonly Lock preferences = new();
    readonly List<LinkEvent> events = new();
    volatile Settings current = new();
    volatile bool configError;
    bool loaded;
    public Settings Current => current;
    public event Action<Dashboard>? Updated;

    public MonitorService() : this(new WindowsNetwork(), new History(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetPilot"))) { }

    internal MonitorService(INetwork network, History storage)
    {
        this.network = network;
        this.storage = storage;
        try { current = storage.Load(); }
        catch (Exception ex) when (History.Recoverable(ex)) { configError = true; }
    }

    public Task SaveAsync(Settings settings) => Task.Run(() =>
    {
        lock (preferences)
        {
            storage.Save(settings);
            current = settings;
            configError = false;
        }
    });

    public Task ExportAsync(string path) => ExportAsync(path, CancellationToken.None);

    public Task ExportAsync(string path, CancellationToken token) => Task.Run(() =>
    {
        lock (preferences) storage.Prune(DateTimeOffset.UtcNow, current.RetentionDays);
        storage.Export(path, token);
    }, token);

    public Task<IReadOnlyList<LinkEvent>> EventsAsync(HistoryFilter filter, CancellationToken token = default)
        => Task.Run(() =>
        {
            lock (preferences) storage.Prune(DateTimeOffset.UtcNow, current.RetentionDays);
            return storage.Query(filter, token);
        }, token);

    public Task ExportAsync(string path, HistoryFilter filter, bool eventsOnly, CancellationToken token = default)
        => Task.Run(() =>
        {
            lock (preferences) storage.Prune(DateTimeOffset.UtcNow, current.RetentionDays);
            storage.Export(path, filter, eventsOnly, token);
        }, token);

    public async Task RunAsync(CancellationToken token)
    {
        if (Interlocked.Exchange(ref running, 1) != 0)
            throw new InvalidOperationException("Monitor is already running.");
        var timer = Stopwatch.StartNew();
        try
        {
            while (!token.IsCancellationRequested)
            {
                var start = timer.Elapsed;
                try { await Sample(DateTimeOffset.UtcNow, start, token).ConfigureAwait(false); }
                catch (Exception ex) when (ex is NetworkInformationException or InvalidOperationException
                    or NotSupportedException or System.Net.Sockets.SocketException)
                {
                    interrupted = true;
                    Updated?.Invoke(new([], events.ToArray(), configError, true));
                }
                var remaining = TimeSpan.FromSeconds(current.IntervalSeconds) - (timer.Elapsed - start);
                await Task.Delay(remaining.TotalMilliseconds < 100 ? TimeSpan.FromMilliseconds(100) : remaining, token)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            interrupted = true;
            Volatile.Write(ref running, 0);
        }
    }

    internal async Task Sample(DateTimeOffset now, TimeSpan elapsed, CancellationToken token)
    {
        var settings = current;
        var limit = TimeSpan.FromSeconds(Math.Max(lastInterval, settings.IntervalSeconds) * 2 + 3);
        bool gap = interrupted || lastSample is { } last &&
            (elapsed <= last || elapsed - last > limit || now < lastUtc || now - lastUtc > limit);
        var target = !gap && settings.ProbesEnabled && nextTarget == settings.SecondaryTarget && nextTarget != null
            ? nextTarget : ProbeTargets.Primary;
        var links = network.Read();
        var probes = await network.Measure(links, settings.ProbesEnabled, target, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (probes.Length != links.Count) throw new InvalidOperationException("Incomplete network snapshot.");
        if (gap) metrics.Clear();
        interrupted = false;
        lastSample = elapsed;
        lastUtc = now;
        lastInterval = settings.IntervalSeconds;
        nextTarget = settings.ProbesEnabled && target == ProbeTargets.Primary ? settings.SecondaryTarget : null;
        var adapters = new List<Adapter>();
        foreach (var (link, probe) in links.Zip(probes))
        {
            if (!metrics.TryGetValue(link.Id, out var state)) metrics[link.Id] = state = new();
            adapters.Add(state.Observe(link, probe, now, elapsed, target, settings.SecondaryTarget));
        }
        foreach (var id in metrics.Keys.Where(id => !links.Any(l => l.Id == id)).ToArray()) metrics.Remove(id);
        var changes = journal.Record(now, elapsed, adapters, gap);
        bool error = configError;
        try
        {
            lock (preferences) storage.Prune(now, current.RetentionDays);
            if (!loaded)
            {
                events.AddRange(storage.Recent().Take(100));
                loaded = true;
            }
            storage.Append(now, adapters, changes);
        }
        catch (Exception ex) when (History.Recoverable(ex)) { error = true; }
        events.InsertRange(0, changes);
        events.RemoveAll(e => e.Time.UtcDateTime.Date < now.UtcDateTime.Date.AddDays(1-current.RetentionDays));
        if (events.Count > 100) events.RemoveRange(100, events.Count - 100);
        Updated?.Invoke(new(adapters.OrderByDescending(a => a.IsUp).ToArray(), events.ToArray(), error, false));
    }
}
