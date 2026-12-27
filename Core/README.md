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
Settings persist across restarts. Set `SecondaryTarget` to a distinct IPv4 literal accepted by `ProbeTargets.IsValidSecondary` to alternate targets by cycle. `Adapter` keeps the primary results in its existing properties, with `PrimaryTime` for their timestamp and `Secondary` for the second target's independent status, route, metrics and timestamp. `ProbedTarget` identifies the cycle's selected target when the second target is configured. `HiddenIds`, `PinnedIds` and `MinimizeToTray` are desktop preferences. Core continues monitoring all eligible adapters.

Query retained events with `EventsAsync(filter, token)`. `HistoryFilter` uses an inclusive `From`, exclusive `Until` and optional `AdapterId`. The query returns up to the latest 500 matching events. `LinkEvent.Kind` describes the transition. `LinkEvent.Outage` is populated on restoration only when a link outage began during the same continuous observation run. A sampling gap invalidates that baseline.

Use `ExportAsync(path, filter, eventsOnly, token)` to write a CSV for the full filtered interval in UTC. Set `eventsOnly` to `true` for events or `false` for samples. Filtered sample exports include a `target` column. `ExportAsync(path)` retains the original all-samples API and includes `target` when retained data contains target-aware rows. Existing local data is read in place. When a sample export includes `target`, older rows use `1.1.1.1`. Older event records have `EventKind.Legacy` and no inferred duration.

## Кратко об API

Запускайте `RunAsync(token)` в фоновом потоке. Событие `Updated` доставляет снимки, а `Current` и `SaveAsync` позволяют читать и сохранять настройки. Для пассивного мониторинга задайте `ProbesEnabled = false`. Свойство `SecondaryTarget` задаёт дополнительную IPv4-цель, допустимость которой проверяет `ProbeTargets.IsValidSecondary`. Цели чередуются по циклам. Свойства `Adapter` хранят метрики основной цели, `PrimaryTime` указывает время наблюдения, `Secondary` содержит результаты второй цели, а `ProbedTarget` указывает выбранную для цикла цель при наличии второй. Скрытие, закрепление и сворачивание в область уведомлений относятся к настройкам настольного приложения.

`EventsAsync(filter, token)` возвращает до 500 последних подходящих событий. `HistoryFilter` принимает включённое начало, исключённый конец и необязательный ID адаптера. `LinkEvent.Kind` описывает переход, а `LinkEvent.Outage` содержит длительность только при восстановлении после обрыва, начало которого наблюдалось в том же непрерывном сеансе. Перерыв сбрасывает точку отсчёта.

`ExportAsync(path, filter, eventsOnly, token)` выгружает за весь выбранный период события (`true`) или замеры (`false`) со временем UTC. Экспорт замеров с фильтром включает столбец `target`. `ExportAsync(path)` сохраняет прежний API выгрузки всех замеров и добавляет столбец `target`, если в истории есть строки с явным указанием цели. Прежние файлы читаются из того же каталога. При наличии столбца `target` для старых замеров указывается `1.1.1.1`. Старые события имеют тип `EventKind.Legacy` без вычисленной длительности.

[Measurement and privacy guide](https://github.com/ladaniwa/NetPilot/blob/main/docs/USER.md) · [Русский](https://github.com/ladaniwa/NetPilot/blob/main/docs/USER.ru.md)
