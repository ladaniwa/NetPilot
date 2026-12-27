# <img src="App/Mark.png" width="48" height="48" align="center" alt=""> NetPilot

[![Windows CI](https://github.com/ladaniwa/NetPilot/actions/workflows/windows.yml/badge.svg)](https://github.com/ladaniwa/NetPilot/actions/workflows/windows.yml) · [Windows x64 · v0.1.0](https://github.com/ladaniwa/NetPilot/releases/tag/v0.1.0) · [MIT](LICENSE)

[Русский](README.ru.md) · [User guide](docs/USER.md) · [Build guide](docs/BUILD.md) · [Changelog](CHANGELOG.md) · [Roadmap](ROADMAP.md)

NetPilot is an open-source network monitor for Windows 10 and 11 (x64). It measures traffic and connection quality per adapter, so you can compare an Ethernet connection and a mobile uplink or see what changed when a connection became unstable.

![NetPilot Overview in English with a connection sidebar, traffic graph and quality indicators](docs/overview.en.png)

*Overview from `main` with demonstration data. The blue and orange traces in the icon match the download and upload lines on the chart.*

## Try 0.2.0 on `main`

Open **Compare**, select a connection in the sidebar and click **Pin selected**. Repeat for the second connection. The shared scale makes it easier to see which link carried a download and how its latency changed.

![Two connections side by side with demonstration data](docs/comparison.en.png)

An optional second IPv4 target helps check whether another host replies when the first times out. Targets alternate, so a two-second interval checks each about every four seconds. Gaming, streaming and download estimates use the primary target.

To try 0.2.0, [build from source](docs/BUILD.md) or download **NetPilot-win-x64** from a successful [main workflow run](https://github.com/ladaniwa/NetPilot/actions/workflows/windows.yml?query=branch%3Amain). GitHub requires sign-in for artifact downloads.

## Stable release 0.1.0

The portable release includes the .NET runtime and runs from an ordinary Windows account without administrator privileges.

1. Download [NetPilot 0.1.0 for Windows x64](https://github.com/ladaniwa/NetPilot/releases/download/v0.1.0/NetPilot-0.1.0-win-x64.zip).
2. Optionally verify the archive in PowerShell. Compare the output with the [published SHA-256 checksum](https://github.com/ladaniwa/NetPilot/releases/download/v0.1.0/NetPilot-0.1.0-win-x64.zip.sha256).

   ```powershell
   Get-FileHash .\NetPilot-0.1.0-win-x64.zip -Algorithm SHA256
   ```

3. Extract the entire archive and run **NetPilot.exe** from the extracted folder.

See the [v0.1.0 release](https://github.com/ladaniwa/NetPilot/releases/tag/v0.1.0) for release notes and all assets.

## Monitor a connection

The **Connections** sidebar lists network adapters. Select one to inspect its traffic and network details. You can give adapters recognizable names such as ADSL and 4G.

| View | What you can see or change |
| --- | --- |
| **Overview** | Download and upload rates, a 60-second traffic graph, latency, jitter, packet loss, and quality estimates for gaming, streaming and downloads. |
| **Network details** | Observation time, session traffic totals, IP addresses, gateways, and the route used for the probe when available. |
| **Link events** | Filter by connection and time, inspect outage durations and export events or samples. |
| **Settings** | Language, theme, adapter names and visibility, sampling interval, history retention, probe targets and tray mode. |

<details>
<summary>Settings in light mode</summary>

![Settings page with demonstration connections](docs/settings.en.png)

</details>

## Example workflow with ADSL and 4G

1. Name the connections and keep the two-second interval. A minute fills the graph and allows the loss window to collect up to 20 attempts.
2. Start a typical download. Check which interface carries the traffic and how latency and jitter change under load.
3. If a game disconnects, compare the time with the event log. A missed reply and a disconnected adapter have distinct entries.
4. Export CSV to compare sessions by adapter ID and UTC timestamp. Selecting an adapter in NetPilot only changes the data on display.

## Interpret the measurements

- **Traffic.** NetPilot calculates download and upload rates from Windows interface counters. The graph shows actual activity, including local traffic. Measuring maximum bandwidth requires a separate test. A VPN and its underlying adapter can count the same traffic, so summing their rates can double-count it.
- **Connection quality.** By default, NetPilot sends optional IPv4 ICMP probes to `1.1.1.1` and checks the source and route for each eligible interface. A reply measures the round trip to that target. A timeout can also indicate filtering. Quality estimates use latency, jitter and loss thresholds, so check the service you use when investigating its performance.
- **Missing data.** A dash marks an unavailable measurement. Probe data may be unavailable when probes are off, the adapter has only IPv6, or Windows cannot provide enough information to attribute the probe to that interface.

The [user guide](docs/USER.md) explains the status indicators, session totals and quality thresholds.

## Local data

Settings, daily samples and events are stored in `%LOCALAPPDATA%\NetPilot`. The default retention is seven UTC calendar days, including today. Use **Export CSV** to save retained measurements for analysis. NetPilot leaves Windows routes and network settings untouched. The application sends no telemetry and captures no packet payloads. Turn off active probes in **Settings** for passive monitoring.

## NuGet package

[NetPilot.Core](Core/README.md) exposes the monitoring service for .NET 10 Windows x64 applications. The [GitHub Packages feed](https://github.com/ladaniwa/NetPilot/packages) is for developers. For the desktop app use the ZIP in Releases.

## Build and test

Use the .NET 10 SDK on Windows x64. Run these commands from the repository root.

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
dotnet publish App -c Release -r win-x64 --self-contained true -o artifacts/release
```

[Core](Core) contains Windows network integration, measurement and history. [App](App) contains the WPF interface and MVVM presentation logic. [Tests](Tests) covers measurement, storage and view-model behavior. See the [build guide](docs/BUILD.md) for local SDK setup, architecture and packaging.

## Report an issue

Open a [GitHub issue](https://github.com/ladaniwa/NetPilot/issues) with the NetPilot version, Windows version, adapter type and steps to reproduce. Redact IP addresses and adapter identifiers from screenshots or CSV attachments.

## License and credits

NetPilot is distributed under the [MIT License](LICENSE). [ladaniwa](https://github.com/ladaniwa) is the author and development lead. [OpenAI Codex](https://github.com/codex) is the AI co-author of code, tests and documentation. See [Contributors](CONTRIBUTORS.md).
