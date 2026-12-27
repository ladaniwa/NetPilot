using System.Globalization;
using System.Text;
using System.Text.Json;

namespace NetPilot;

internal sealed class History(string folder)
{
    const string Header = "utc,adapter_id,state,down_mbps,up_mbps,session_rx_bytes,session_tx_bytes,rtt_ms,jitter_ms,loss_pct";
    readonly Lock gate = new();
    string Config => Path.Combine(folder, "settings.json");
    DateOnly? cleaned;
    int days;

    public static bool Recoverable(Exception e) => e is IOException or UnauthorizedAccessException or JsonException;
    public static Settings Validate(Settings s)
    {
        if (s.Language is not ("ru" or "en") || s.Theme is not ("System" or "Light" or "Dark")
            || s.RetentionDays is < 1 or > 90 || s.IntervalSeconds is < 1 or > 30 ||
            s.Aliases?.Values.Any(x => x == null) == true ||
            s.SecondaryTarget is { } target && !ProbeTargets.IsValidSecondary(target) ||
            s.PinnedIds is { Length: > 2 } || InvalidIds(s.PinnedIds) || InvalidIds(s.HiddenIds)) throw new JsonException();
        return s;

        static bool InvalidIds(string[]? ids) => ids != null &&
            (ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length);
    }

    public Settings Load() => File.Exists(Config)
        ? Validate(JsonSerializer.Deserialize<Settings>(File.ReadAllText(Config)) ?? throw new JsonException())
        : new();

    public void Save(Settings settings)
    {
        lock (gate)
        {
            Directory.CreateDirectory(folder);
            var temp = Config + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Validate(settings)));
            File.Move(temp, Config, true);
        }
    }

    IEnumerable<string> Files(string suffix) =>
        Directory.EnumerateFiles(folder, "????????." + suffix).Where(file =>
            DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _)).Order(StringComparer.Ordinal);

    public void Prune(DateTimeOffset now, int retention)
    {
        lock (gate)
        {
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            if (today == cleaned && retention == days) return;
            Directory.CreateDirectory(folder);
            var cutoff = today.AddDays(1-retention).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            foreach (var file in Files("csv").Concat(Files("events")))
                if (string.CompareOrdinal(Path.GetFileNameWithoutExtension(file), cutoff) < 0) File.Delete(file);
            cleaned = today;
            days = retention;
        }
    }

    public IEnumerable<LinkEvent> Recent()
    {
        foreach (var file in Files("events").Reverse())
        {
            foreach (var line in File.ReadLines(file).TakeLast(100).Reverse())
            {
                if (ParseEvent(line) is { } entry) yield return entry;
            }
        }
    }

    static LinkEvent? ParseEvent(string line)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<LinkEvent>(line);
            return entry is { Id: not null, Name: not null } ? entry : null;
        }
        catch (JsonException) { return null; }
    }

    static string CsvId(string id) => Guid.TryParse(id, out var guid)
        ? guid.ToString("B") : Convert.ToHexString(Encoding.UTF8.GetBytes(id));

    public void Append(DateTimeOffset time, IEnumerable<Adapter> adapters, List<LinkEvent> changes)
    {
        var path = Path.Combine(folder, time.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        var rows = new StringBuilder();
        foreach (var a in adapters)
        {
            var other = a.Secondary?.Target == a.ProbedTarget ? a.Secondary : null;
            var status = other?.Status ?? a.Status;
            var ping = other == null ? a.PingMs : other.PingMs;
            var jitter = other == null ? a.JitterMs : other.JitterMs;
            var loss = other == null ? a.LossPercent : other.LossPercent;
            var target = a.ProbedTarget == null ? "" : "," + a.ProbedTarget;
            long? rx = a.ReceivedBytes < 0 ? null : a.ReceivedBytes;
            long? tx = a.SentBytes < 0 ? null : a.SentBytes;
            rows.AppendLine(FormattableString.Invariant(
                $"{time.ToUniversalTime():O},{CsvId(a.Id)},{status},{a.DownMbps:F5},{a.UpMbps:F5},{rx},{tx},{ping},{jitter:F2},{loss:F2}{target}"));
        }
        lock (gate)
        {
            if (changes.Count > 0) File.AppendAllLines(path + ".events", changes.Select(e => JsonSerializer.Serialize(e)));
            File.AppendAllText(path + ".csv", rows.ToString());
        }
    }

    // Freeze lengths under the writer lock. Appends and expiry can proceed while readers stream rows.
    sealed class SnapshotFile(string path) : FileStream(path, FileMode.Open, FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete)
    {
        public long End { get; set; }
        public override int Read(byte[] buffer, int offset, int count) =>
            base.Read(buffer, offset, (int)Math.Min(count, End - Position));
        public override int Read(Span<byte> buffer) =>
            base.Read(buffer[..(int)Math.Min(buffer.Length, End - Position)]);

        public IEnumerable<string> Lines(CancellationToken token)
        {
            Position = 0;
            using var reader = new StreamReader(this, Encoding.UTF8, true, 65536, leaveOpen: true);
            while (reader.ReadLine() is { } line)
            {
                token.ThrowIfCancellationRequested();
                yield return line;
            }
        }
    }

    sealed class Snapshot : List<SnapshotFile>, IDisposable
    {
        public void Dispose()
        {
            foreach (var file in this) file.Dispose();
        }
    }

    Snapshot Open(string suffix, HistoryFilter filter, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (filter.Until <= filter.From) throw new ArgumentException(nameof(filter));
        var first = filter.From.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var last = filter.Until.UtcDateTime.AddTicks(-1).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var snapshot = new Snapshot();
        try
        {
            lock (gate)
            {
                if (!Directory.Exists(folder)) return snapshot;
                foreach (var path in Files(suffix))
                {
                    token.ThrowIfCancellationRequested();
                    var day = Path.GetFileNameWithoutExtension(path);
                    if (string.CompareOrdinal(day, first) < 0 || string.CompareOrdinal(day, last) > 0) continue;
                    var file = new SnapshotFile(path);
                    snapshot.Add(file);
                    file.End = file.Length;
                }
            }
            return snapshot;
        }
        catch
        {
            snapshot.Dispose();
            throw;
        }
    }

    static IEnumerable<LinkEvent> Events(Snapshot files, HistoryFilter filter, CancellationToken token)
    {
        foreach (var file in files)
        foreach (var line in file.Lines(token))
        {
            if (ParseEvent(line) is not { } entry || entry.Time < filter.From || entry.Time >= filter.Until) continue;
            if (filter.AdapterId == null || entry.Id == filter.AdapterId ||
                Guid.TryParse(entry.Id, out var id) && Guid.TryParse(filter.AdapterId, out var selected) && id == selected)
                yield return entry;
        }
    }

    public IReadOnlyList<LinkEvent> Query(HistoryFilter filter, CancellationToken token)
    {
        using var files = Open("events", filter, token);
        var latest = new PriorityQueue<LinkEvent, (DateTimeOffset Time, long Sequence)>();
        long sequence = 0;
        foreach (var entry in Events(files, filter, token))
        {
            latest.Enqueue(entry, (entry.Time, sequence++));
            if (latest.Count > 500) latest.Dequeue();
        }
        return latest.UnorderedItems.OrderByDescending(item => item.Priority).Select(item => item.Element).ToArray();
    }

    static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var trimmed = value.AsSpan().TrimStart();
        if (value[0] is '\t' or '\r' or '\n' || !trimmed.IsEmpty && trimmed[0] is '=' or '+' or '-' or '@')
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static void WriteEvents(StreamWriter output, Snapshot files, HistoryFilter filter, CancellationToken token)
    {
        output.WriteLine("utc,adapter_id,name,state,kind,target,outage_seconds");
        foreach (var e in Events(files, filter, token))
            output.WriteLine(FormattableString.Invariant(
                $"{e.Time.ToUniversalTime():O},{CsvId(e.Id)},{Cell(e.Name)},{e.Status},{e.Kind},{Cell(e.Target)},{e.Outage?.TotalSeconds}"));
    }

    static bool Matches(string line, HistoryFilter filter, string? id, out bool hasTarget)
    {
        Span<Range> columns = stackalloc Range[12];
        var row = line.AsSpan();
        int count = row.Split(columns, ',');
        hasTarget = count == 11;
        if (count is not (10 or 11) || id != null && !row[columns[1]].Equals(id, StringComparison.OrdinalIgnoreCase) ||
            !DateTimeOffset.TryParseExact(row[columns[0]], "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            || time < filter.From || time >= filter.Until) return false;
        // Sample fields can only begin with a number, a status/hex letter or a GUID brace.
        for (int i = 1; i < count; i++)
        {
            var field = row[columns[i]];
            if (!field.IsEmpty && !char.IsAsciiLetterOrDigit(field[0]) && field[0] != '{') return false;
        }
        return !row.ContainsAny('"', ';', '\t');
    }

    static void WriteSamples(StreamWriter output, Snapshot files, HistoryFilter filter, bool legacy, CancellationToken token)
    {
        var id = filter.AdapterId == null ? null : CsvId(filter.AdapterId);
        bool targets = !legacy || files.Any(file => file.Lines(token).Any(line => line.AsSpan().Count(',') == 10));
        output.WriteLine(targets ? Header + ",target" : Header);
        foreach (var file in files)
        foreach (var line in file.Lines(token))
        {
            if (!Matches(line, filter, id, out var hasTarget)) continue;
            output.WriteLine(targets && !hasTarget ? line + "," + ProbeTargets.Primary : line);
        }
    }

    public void Export(string destination, CancellationToken token = default) =>
        Export(destination, new(DateTimeOffset.MinValue, DateTimeOffset.MaxValue), false, token, true);

    public void Export(string destination, HistoryFilter filter, bool eventsOnly, CancellationToken token) =>
        Export(destination, filter, eventsOnly, token, false);

    void Export(string destination, HistoryFilter filter, bool eventsOnly, CancellationToken token, bool legacy)
    {
        var absolute = Path.GetFullPath(destination);
        if (string.Equals(Path.GetDirectoryName(absolute), Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
            StringComparison.OrdinalIgnoreCase)) throw new IOException();
        var tmp = absolute + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using var files = Open(eventsOnly ? "events" : "csv", filter, token);
        try
        {
            using (var output = new StreamWriter(tmp, false, Encoding.UTF8))
            {
                if (eventsOnly) WriteEvents(output, files, filter, token);
                else WriteSamples(output, files, filter, legacy, token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(tmp, absolute, true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
