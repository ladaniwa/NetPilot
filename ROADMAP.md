# Roadmap

[Русский](ROADMAP.ru.md)

## 0.3.0 · Interface and usability

**Before testing, connect 4G to the PC and keep ADSL active.**

1. **CSV export.** Fix the grey button that looks disabled. Check label contrast, hover, keyboard focus, pressed and disabled states across light, dark and system themes. Verify file saving from Overview and Link events.
2. **Screen layout.** Review navigation, metric hierarchy and action placement. Remove redundant labels and explanations that do not help users make decisions. Preserve units, reasons for missing data and accessible control names.
3. **Visual polish.** Align spacing, typography, contrast and control states with familiar Windows applications. Test both languages, narrow windows and scaling from 100% to 200%.
4. **Motion.** Add brief transitions when selecting a connection or switching views. Respect the Windows animation setting, avoid continuous effects and suspend rendering in the tray. Compare CPU and GPU use before and after changes at idle and during navigation.

Run the [ADSL + 4G scenario](docs/USER.md) on Windows 10 and 11. Check egress, reconnection, resume from sleep, sustained resource use and CSV export.

## Later

IPv6 probes depend on reliable egress verification. VPN integration, a driver, load balancing, bonding and per-application routing require independent projects, security reviews and rollback plans.
