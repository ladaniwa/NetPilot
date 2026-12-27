# Build on Windows x64

[Русский](BUILD.ru.md) · [Home](../README.md)

Install the [.NET 10 LTS SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or extract its Windows x64 ZIP locally. Open PowerShell in the repository root. With a local SDK replace dotnet with `.\.sdk\dotnet.exe` and set `$env:DOTNET_ROOT="$PWD\.sdk"` for this session. Initial restore requires NuGet access for tests and runtime packs.

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
dotnet publish App -c Release -r win-x64 --self-contained true -o artifacts/release
```

Run `artifacts\release\NetPilot.exe`. Distribute the entire directory together with LICENSE and both guides. No third-party application packages. Tests use xUnit and the .NET test SDK. The Windows workflow runs the same checks.

## Refresh the icon and screenshots

Edit the vector paths in `tools/Icon/Program.cs`. From the repository root run `dotnet run --project tools/Icon -c Release` to regenerate the PNG and multi-size Windows icon. To refresh the six screenshots, set `$env:NETPILOT_SCREENSHOTS="$PWD\docs"` in a temporary PowerShell session and run `dotnet test -c Release --filter FullyQualifiedName~WindowTests`. The window tests use synthetic measurements.

## Architecture

`MonitorService` samples `INetwork` off the WPF dispatcher and publishes snapshots to App/UI. `Metrics` derives traffic rates from counter differences and keeps independent rolling windows for the two IPv4 targets. `LinkJournal` records observed transitions and measures outages with a monotonic clock within a continuous run. Sampling failures and excessive intervals reset the baseline. Hidden and pinned adapters are presentation preferences. The comparison charts share a 60-second timeline and Mbps scale. Tests inject simulated links.

`History` serializes writes to UTC-dated sample CSV and event files. Queries and exports read snapshots of the files while sampling continues. The storage layer reads both pre-0.2 and current rows in place. New settings fields have defaults when absent. Event queries and filtered exports accept a `HistoryFilter` with an inclusive start, exclusive end and optional adapter ID. The UI converts local calendar date selections to UTC bounds. See the [Core API](../Core/README.md) and the [manual ADSL + 4G procedure](USER.md#manual-adsl--4g-acceptance).

WindowsNetwork uses managed per-adapter octet counters. GetIfTable2 is a batch alternative with 64-bit counters, native row alignment and FreeMibTable ownership. For a few adapters the managed API keeps native code smaller. Only IPv4 probes use x64 native layouts. GetBestRoute2 is constrained by index. The selected address must belong uniquely to that active interface. IcmpSendEcho2Ex uses that source. Weak-host sending, changes in interface identity, source or next hop invalidate attribution. Pre/post checks cannot exclude momentary changes or prove the return path.

- [GetIfTable2](https://learn.microsoft.com/windows/win32/api/netioapi/nf-netioapi-getiftable2)
- [GetIPStatistics](https://learn.microsoft.com/dotnet/api/system.net.networkinformation.networkinterface.getipstatistics)
- [GetBestRoute2](https://learn.microsoft.com/windows/win32/api/netioapi/nf-netioapi-getbestroute2)
- [MIB_IPINTERFACE_ROW](https://learn.microsoft.com/windows/win32/api/netioapi/ns-netioapi-mib_ipinterface_row)
- [IcmpSendEcho2Ex](https://learn.microsoft.com/windows/win32/api/icmpapi/nf-icmpapi-icmpsendecho2ex)
