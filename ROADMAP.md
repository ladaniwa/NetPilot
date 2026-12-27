# Roadmap

[Русский](ROADMAP.ru.md)

## 0.2.0 · Comparison and diagnostics

Comparison, secondary probes, history filters, export and tray mode are implemented on `main`. See the [changelog](CHANGELOG.md).

Before shipping, run the [physical dual-uplink scenario](docs/USER.md) on Windows 10 and 11. Check resume from sleep, DPI scaling and long-running resource use. Verify egress for each adapter, no spikes after reconnection and accurate CSV records.

## Later

IPv6 probes depend on reliable egress verification. VPN integration, a driver, load balancing, bonding and per-application routing require independent projects, security reviews and rollback plans.
