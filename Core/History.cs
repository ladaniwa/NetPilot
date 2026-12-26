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
            s.Aliases?.Values.Any(x => x == null) == true) throw new JsonException();
        return s;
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
                LinkEvent? entry;
                try { entry = JsonSerializer.Deserialize<LinkEvent>(line); }
                catch (JsonException) { continue; }
                if (entry?.Id != null && entry.Name != null) yield return entry;
            }
        }
    }

    public void Append(DateTimeOffset time, IEnumerable<Adapter> adapters, List<LinkEvent> changes)
    {
        var path = Path.Combine(folder, time.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        var rows = new StringBuilder();
        foreach (var a in adapters)
        {
            var id = Guid.TryParse(a.Id, out var guid) ? guid.ToString("B") : Convert.ToHexString(Encoding.UTF8.GetBytes(a.Id));
            long? rx = a.ReceivedBytes < 0 ? null : a.ReceivedBytes;
            long? tx = a.SentBytes < 0 ? null : a.SentBytes;
            rows.AppendLine(FormattableString.Invariant(
                $"{time:O},{id},{a.Status},{a.DownMbps:F5},{a.UpMbps:F5},{rx},{tx},{a.PingMs},{a.JitterMs:F2},{a.LossPercent:F2}"));
        }
        lock (gate)
        {
            if (changes.Count > 0) File.AppendAllLines(path + ".events", changes.Select(e => JsonSerializer.Serialize(e)));
            File.AppendAllText(path + ".csv", rows.ToString());
        }
    }

    public void Export(string destination)
    {
        var absolute = Path.GetFullPath(destination);
        if (string.Equals(Path.GetDirectoryName(absolute), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase))
            throw new IOException();
        var tmp = absolute + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var sources = new List<(FileStream File, long Length)>();
        try
        {
            // Snapshot lengths under the writer lock. Appends and expiry can proceed during copy.
            lock (gate)
            {
                foreach (var file in Files("csv"))
                {
                    var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    sources.Add((stream, stream.Length));
                }
            }
            using (var output = File.Create(tmp))
            {
                output.Write(Encoding.UTF8.GetPreamble());
                output.Write(Encoding.UTF8.GetBytes(Header + Environment.NewLine));
                var buffer = new byte[65536];
                foreach (var (input, length) in sources)
                {
                    long left = length;
                    while (left > 0)
                    {
                        int count = (int)Math.Min(left, buffer.Length);
                        input.ReadExactly(buffer, 0, count);
                        output.Write(buffer, 0, count);
                        left -= count;
                    }
                }
            }
            File.Move(tmp, absolute, true);
        }
        finally
        {
            foreach (var source in sources) source.File.Dispose();
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}