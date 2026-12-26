# NetPilot.Core

The Windows x64 monitoring library used by [NetPilot](https://github.com/ladaniwa/NetPilot).
For the desktop app, download the [portable ZIP](https://github.com/ladaniwa/NetPilot/releases/latest).

## Usage

Target `net10.0-windows` and x64. Run one monitor per Windows user. This example samples for 30 seconds.

```csharp
using NetPilot;

var monitor = new MonitorService();
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
monitor.Updated += dashboard =>
{
    foreach (var adapter in dashboard.Adapters)
        Console.WriteLine($"{adapter.Name}  {adapter.Status}  {adapter.DownMbps?.ToString("F2") ?? "—"} Mbps");
};
await Task.Run(() => monitor.RunAsync(stop.Token));
```

Updates arrive on a worker thread. Dispatch UI work to your UI thread.
Missing rates or RTT values mean no reliable observation. The default monitor shares settings
and history with the desktop app in `%LOCALAPPDATA%\NetPilot`. Do not run both at once.
The default configuration sends IPv4 ICMP probes to 1.1.1.1. For passive monitoring,
call `await monitor.SaveAsync(monitor.Current with { ProbesEnabled = false });` before starting.
This preference persists across restarts.

[Measurement and privacy guide](https://github.com/ladaniwa/NetPilot/blob/main/docs/USER.md) · [Русский](https://github.com/ladaniwa/NetPilot/blob/main/docs/USER.ru.md)
