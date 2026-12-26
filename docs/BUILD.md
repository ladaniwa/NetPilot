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

Edit the vector paths in `tools/Icon/Program.cs`. From the repository root run `dotnet run --project tools/Icon -c Release` to regenerate the PNG and multi-size Windows icon. To refresh the four screenshots, set `$env:NETPILOT_SCREENSHOTS="$PWD\docs"` in a temporary PowerShell session and run `dotnet test -c Release --filter FullyQualifiedName~WindowTests`. The window tests use synthetic measurements.

## Architecture

Core/Metrics.cs tracks sessions and rolling windows. MonitorService samples INetwork off the dispatcher, then sends snapshots to App/UI via MVVM. History serializes local writes. Tests inject simulated links.

WindowsNetwork uses managed per-adapter octet counters. GetIfTable2 is a batch alternative with 64-bit counters, native row alignment and FreeMibTable ownership. For a few adapters the managed API keeps native code smaller. Only IPv4 probes use x64 native layouts. GetBestRoute2 is constrained by index. The selected address must belong uniquely to that active interface. IcmpSendEcho2Ex uses that source. Weak-host sending, changes in interface identity, source or next hop invalidate attribution. Pre/post checks cannot exclude momentary changes or prove the return path.

- [GetIfTable2](https://learn.microsoft.com/windows/win32/api/netioapi/nf-netioapi-getiftable2)
- [GetIPStatistics](https://learn.microsoft.com/dotnet/api/system.net.networkinformation.networkinterface.getipstatistics)
- [GetBestRoute2](https://learn.microsoft.com/windows/win32/api/netioapi/nf-netioapi-getbestroute2)
- [MIB_IPINTERFACE_ROW](https://learn.microsoft.com/windows/win32/api/netioapi/ns-netioapi-mib_ipinterface_row)
- [IcmpSendEcho2Ex](https://learn.microsoft.com/windows/win32/api/icmpapi/nf-icmpapi-icmpsendecho2ex)
