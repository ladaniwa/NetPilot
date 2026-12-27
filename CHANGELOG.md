# Changes

[Русский](CHANGELOG.ru.md)

## 0.2.0 · Unreleased

- Pin two connections on a shared 60-second traffic scale.
- Optionally alternate probes between two IPv4 destinations with separate statistics and the same probe budget.
- Distinguish link loss, address changes, target status changes and observation gaps. Measure downtime only during continuous observation.
- Filter by adapter and time and export events and samples separately. Existing 0.1.0 history and preferences remain readable.
- Minimize to the notification area and hide adapters while continuing to collect samples.

## 0.1.0

- Fluent controls and a dedicated Settings page keep the connection list visible and prevent a white background in dark mode.

- App icon, connection sidebar and separate overview, network details and event tabs. Quality estimates identify the limiting metric.

- First Windows x64 release. Per-interface counters, session tracking and guarded IPv4 probes.
- RU/EN dashboard, three themes, quality estimates and a link event log.
- Local daily history, configurable retention and CSV export.
