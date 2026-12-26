# Roadmap

[Русский](ROADMAP.ru.md)

## 0.2.0 · Comparison and diagnostics

Proposed scope for the next release. No release date has been set.

1. **Connection comparison.** Pin ADSL and 4G side by side. Synchronize time axes and show latency, jitter, loss and traffic without switching tabs.
2. **Failure diagnosis.** Distinguish link loss, address changes, missing routes and a single unreachable target. Add an optional second IPv4 target with a shared probe budget and independent statistics.
3. **History.** Filter events by adapter and time, show outage duration and export a selected range. Exclude gaps in observation from downtime.
4. **Daily use.** Add a notification area mode and hide unwanted adapters. Keep an explicit exit action that stops all probes.

Before shipping, run the [physical dual-uplink scenario](docs/USER.md) on Windows 10 and 11. Check resume from sleep, DPI scaling and long-running resource use. Verify egress for each adapter, no spikes after reconnection and accurate CSV records.

## Later

IPv6 probes depend on reliable egress verification. VPN integration, a driver, load balancing, bonding and per-application routing require independent projects, security reviews and rollback plans.
