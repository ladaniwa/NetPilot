using System.Diagnostics;
using System.Net.NetworkInformation;

namespace NetPilot;

public sealed class MonitorService
{
    readonly INetwork network;
    readonly History storage;
    readonly Dictionary<string, Metrics> metrics = new();
    readonly Dictionary<string, (bool IsUp, Reach Status, string Name)> previous = new();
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

    public Task ExportAsync(string path) => Task.Run(() =>
    {
        lock (preferences) storage.Prune(DateTimeOffset.UtcNow, current.RetentionDays);
        storage.Export(path);
    });

    public async Task RunAsync(CancellationToken token)
    {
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
                    metrics.Clear();
                    Updated?.Invoke(new([], events.ToArray(), configError, true));
                }
                var remaining = TimeSpan.FromSeconds(current.IntervalSeconds) - (timer.Elapsed - start);
                await Task.Delay(remaining.TotalMilliseconds < 100 ? TimeSpan.FromMilliseconds(100) : remaining, token)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    internal async Task Sample(DateTimeOffset now, TimeSpan elapsed, CancellationToken token)
    {
        var settings = current;
        var links = network.Read();
        var probes = await network.Measure(links, settings.ProbesEnabled, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var changes = new List<LinkEvent>();
        var adapters = new List<Adapter>();
        foreach (var (link, probe) in links.Zip(probes))
        {
            if (!metrics.TryGetValue(link.Id, out var state)) metrics[link.Id] = state = new();
            var a = state.Observe(link, probe, now, elapsed);
            if (previous.TryGetValue(a.Id, out var old) && (old.Status != a.Status || old.IsUp != a.IsUp))
                changes.Add(new(now, a.Id, a.Name, a.Status));
            previous[a.Id] = (a.IsUp, a.Status, a.Name);
            adapters.Add(a);
        }
        foreach (var id in previous.Keys.Where(id => !links.Any(l => l.Id == id)).ToArray())
        {
            var old = previous[id];
            if (old.IsUp) changes.Add(new(now, id, old.Name, Reach.Down));
            previous[id] = (false, Reach.Down, old.Name);
            metrics.Remove(id);
        }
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
