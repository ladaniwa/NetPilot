# <img src="App/Mark.png" width="36" alt=""> NetPilot 0.1.0

[Русский](README.ru.md) · [User guide](docs/USER.md) · [Build](docs/BUILD.md) · [Roadmap](ROADMAP.md) · [Changes](CHANGELOG.md)

Compare an ADSL modem and a 4G connection side by side on Windows 10/11 x64. NetPilot is a WPF desktop monitor. It shows observed traffic, a 60-second graph, latency, jitter, packet loss, addresses, next hop and connection events. Select an interface to inspect its session and stability for games, streaming and downloads.

Extract the entire self-contained folder and run **NetPilot.exe** as a regular user. No installation, account or separate runtime is required. In Settings choose English or Russian, a theme, interface names and sampling preferences.

IPv4 ICMP to 1.1.1.1 is optional and enabled by default. A timeout alone cannot establish an outage. Throughput depends on actual activity. The app does not test maximum bandwidth, collect payloads, send telemetry or change routes. History stays in `%LOCALAPPDATA%\NetPilot`.

## Credits

Project owner — author and development lead. OpenAI Codex — AI co-author of code, tests and documentation. [MIT](LICENSE).
