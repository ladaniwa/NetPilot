# NetPilot user guide

[Русский](USER.ru.md) · [Home](../README.md)

## Compare connections

Choose a connection on the left. On Overview, blue represents downloads and orange represents uploads. Network details shows session totals, addresses, gateway and route. Link events covers all connections. Settings is at the bottom left.

1. Connect both adapters and open NetPilot. Select a card for details. IP-enabled virtual adapters can also appear. VPNs and virtual switches may count the same bytes at different layers. Do not add up cards.
2. Open Settings. Choose an interface, enter ADSL or 4G and apply the name before editing the next one. Clear a name to restore the Windows label. Save. Names follow the Windows interface ID. A reinstalled device may get a new ID.
3. Choose a language, System/Light/Dark, interval (1–30 s, default 2) and retention (1–90 UTC calendar days including today, default 7). The next sample uses the new settings. Reducing retention deletes older days. Disable probes for passive monitoring.
4. Read download and upload as observed decimal Mbps including local traffic. A dash means no reliable data. The session counts elapsed observation time and measured byte increments since launch, reconnection or address change. Gaps and reset intervals are skipped. Totals may undercount. The route shows source, next hop if applicable and destination.

## Interpret the quality indicators

At most one IPv4 echo per eligible interface per cycle, four in parallel, timeout 800 ms. Slow cycles can extend the interval. Online means 1.1.1.1 replied. Timeout can mean filtering. No route means a lookup reported no path. Unverified includes IPv6-only, ambiguous sources, weak-host sending or errors. Link down is a separate Windows status. No fallback to a default ping. This check cannot verify DNS, a particular game server or the ISP beyond a tunnel.

Loss is the percentage of timeouts among up to 20 recent valid attempts. Jitter is the mean absolute difference between consecutive successful round trips in that window. A route change or unverified measurement clears the window. Stability requires a current reply and at least two replies in the window. All three upper limits must hold.

| Use | RTT ms | Jitter ms | Loss % |
|---|---:|---:|---:|
| Gaming | 55 | 12 | 1 |
| Streaming | 180 | 35 | 3 |
| Downloads | 250 | 65 | 5 |

If several limits are exceeded, the first reported issue is loss, then jitter, then latency. These are heuristics. Check actual throughput under load before choosing a stream bitrate.

## Local data

The event panel shows the latest 40 transitions, including changes in probe status. CSV export combines retained samples (UTC, interface ID, state, Mbps, session bytes, RTT, jitter and loss). Empty cells are unknown. Choose a location outside the data folder. Exports are not automatically removed. Daily CSV, event files with Windows interface names and settings.json are plain text under `%LOCALAPPDATA%\NetPilot`. If storage fails, check free space and access. For invalid preferences, save settings again. Run one copy at a time.

## Manual ADSL + 4G acceptance

- With two independent IPv4 uplinks, record interface IDs, addresses and gateways using Get-NetIPConfiguration. Run for 60 s at 2 s. Compare each route and Get-NetAdapterStatistics deltas against the cards.
- On a test machine with an authorized capture tool, observe only ICMP headers to 1.1.1.1 on each interface. Verify each displayed source and outgoing interface. Without capture, mark egress unverified. No system routing changes are needed.
- Transfer a known file over one connection at a time using a client with source binding. Only the loaded card should show the corresponding increase above baseline.
- Disconnect 4G, keep ADSL active, then reconnect 4G with a new address. Check the event times, stable alias, fresh baseline, no spike and continuous ADSL samples. Repeat in reverse.
- Disable probes, verify missing RTT/loss and continued traffic. Export CSV and compare IDs and timestamps. Repeat on Windows 10 and 11, both languages, all themes and 100/150/200% scaling.
