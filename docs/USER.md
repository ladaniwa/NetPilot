# NetPilot user guide

[Русский](USER.ru.md) · [Home](../README.md)

## Compare connections

Choose a connection on the left. On Overview, blue represents downloads and orange represents uploads. Network details shows session totals, addresses, gateway and route. Link events covers all connections. Settings is at the bottom left.

1. Connect both adapters and open NetPilot. Select a card for details. IP-enabled virtual adapters can also appear. VPNs and virtual switches may count the same bytes at different layers. Do not add up cards.
2. Open Settings. Choose an interface, enter ADSL or 4G and apply the name before editing the next one. Clear a name to restore the Windows label. Save. Names follow the Windows interface ID. A reinstalled device may get a new ID.
3. Choose a language, System/Light/Dark, interval (1–30 s, default 2) and retention (1–90 UTC calendar days including today, default 7). The next sample uses the new settings. Reducing retention deletes older days. Disable probes for passive monitoring.
4. Read download and upload as observed decimal Mbps including local traffic. A dash means no reliable data. The session counts elapsed observation time and measured byte increments since launch, reconnection or address change. Gaps and reset intervals are skipped. Totals may undercount. The route shows source, next hop if applicable and destination.

### Compare two adapters

Open **Compare**, select an adapter on the left and click **Pin selected**. Repeat for the second adapter. Unpin a card to free a slot. Pins are saved by Windows interface ID. The cards show current traffic and quality, with a shared 60-second timeline and a shared Mbps scale. Missing samples leave gaps in the chart. Mbps measures observed traffic, including local traffic.

To hide an adapter, clear its visibility in Settings and save. Hiding removes it from the sidebar and unpins it. Sampling, event logging and CSV export continue for hidden adapters. Showing an adapter again lets you pin it again.

## Interpret the quality indicators

NetPilot sends at most one IPv4 echo per eligible interface per cycle, with up to four in parallel and an 800 ms timeout. Slow cycles can extend the interval. The primary target is `1.1.1.1`. Set **Second IPv4 target** in Settings to alternate destinations on successive cycles within the same probe budget. Each target has separate metrics and a last observation time. Quality ratings use the primary target. Clear the field to disable the second target. Enter a canonical dotted-decimal IPv4 literal distinct from `1.1.1.1`. Private unicast addresses are accepted. Hostnames, IPv6, `0.0.0.0/8`, loopback, link-local, multicast and reserved addresses from `224.0.0.0` onward are rejected.

Online means the displayed target replied. Timeout can mean filtering. No route means a lookup reported no path. Unverified includes IPv6-only, ambiguous sources, weak-host sending or errors. Link down comes from Windows interface observations. Probe results describe reachability of the specified endpoint over the attributed route. DNS, game servers and the network beyond a tunnel require their own checks.

Loss is the percentage of timeouts among up to 20 recent valid attempts. Jitter is the mean absolute difference between consecutive successful round trips in that window. A route change or unverified measurement clears the window. Stability requires a current reply and at least two replies in the window. All three upper limits must hold.

| Use | RTT ms | Jitter ms | Loss % |
|---|---:|---:|---:|
| Gaming | 55 | 12 | 1 |
| Streaming | 180 | 35 | 3 |
| Downloads | 250 | 65 | 5 |

If several limits are exceeded, the first reported issue is loss, then jitter, then latency. These are heuristics. Check actual throughput under load before choosing a stream bitrate.

## Local data

Link events include observed disconnection and restoration, IP address changes, per-target status changes and observation gaps. A restoration has a duration only when NetPilot observed the start of that link outage during the same continuous sampling run. The duration starts at the first down or missing observation. Probe timeouts do not start this timer. A sampling gap resets the baseline, so an outage spanning sleep, a sampling failure or a restart can have an unknown duration.

Filter events by connection and by the last hour, 24 hours, seven days, all retained history or an inclusive range of local calendar dates. The table shows up to the latest 500 matching events in local time. **Export samples** and **Export events** include the full filtered period and use UTC timestamps. Sample CSV includes interface ID, state, Mbps, session bytes, RTT, jitter, loss and target. Event CSV includes interface ID, Windows name, state, event kind, target and outage duration in seconds when known. The main toolbar export still downloads all retained samples. Empty metric cells mean unknown.

Daily sample and event files and `settings.json` are plain text under `%LOCALAPPDATA%\NetPilot`. Existing settings and history are read in place. Older samples use the primary target in a target-aware export. Older events stay readable as legacy entries with no inferred outage duration. Save CSV outside the data folder to keep it independently of retention. If storage fails, check free space and access. For invalid preferences, save settings again. Run one copy at a time.

With **Minimize to the notification area** enabled, minimizing keeps sampling and recording in the background. Restore the window with the tray icon or use its menu to exit. Closing the window or choosing Exit stops monitoring.

## Manual ADSL + 4G acceptance

- With two independent IPv4 uplinks, record interface IDs, addresses and gateways using Get-NetIPConfiguration. Run for 60 s at 2 s. Compare each route and Get-NetAdapterStatistics deltas against the cards.
- Pin both adapters and verify the shared time and rate scales. Set a reachable second IPv4 target permitted on the test network. With an authorized capture tool, compare ICMP headers against the displayed destinations, sources and outgoing interfaces. Verify alternating destinations within the same probe budget. Without capture, record egress as unverified.
- Transfer a known file over one connection at a time using a client with source binding. Only the loaded card should show the corresponding increase above baseline.
- Disconnect 4G while ADSL stays active, then reconnect 4G. Check events and the observed outage duration, stable alias, fresh counter baseline and continuous ADSL samples. Repeat in reverse. Suspend sampling across an outage and check that an observation gap leaves its duration unknown.
- Hide one adapter and verify that it still appears in exports. Disable probes and verify missing RTT/loss and continued traffic. Export both CSVs with an adapter filter and a local date range. Compare IDs and UTC times against the local event table. Verify that minimizing to the tray continues logging and Exit stops it. Repeat on Windows 10 and 11, in both languages, all themes and at 100/150/200% scaling.
