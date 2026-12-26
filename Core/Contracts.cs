namespace NetPilot;

public sealed record Settings(string Language = "ru", string Theme = "System",
    int IntervalSeconds = 2, int RetentionDays = 7,
    Dictionary<string,string>? Aliases = null, bool ProbesEnabled = true);
// Language ru/en, Theme System/Light/Dark, interval 1..30, retention 1..90
public enum Reach { Down, Disabled, Unverified, NoRoute, Timeout, Online }
public sealed record PointSample(DateTimeOffset Time, double? DownMbps, double? UpMbps);
public sealed record Adapter(string Id, string Name, string Kind, string Addresses,
    string Gateways, string Route, bool IsUp, Reach Status, TimeSpan Duration,
    long ReceivedBytes, long SentBytes, double? DownMbps, double? UpMbps,
    double? PingMs, double? JitterMs, double? LossPercent, IReadOnlyList<PointSample> Graph);
// Duration and bytes since observation of current session. Route is source → next hop → target or empty.
public sealed record LinkEvent(DateTimeOffset Time, string Id, string Name, Reach Status);
public sealed record Dashboard(IReadOnlyList<Adapter> Adapters, IReadOnlyList<LinkEvent> Events,
    bool StorageError, bool NetworkError);
