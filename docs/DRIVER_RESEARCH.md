# Windows Virtual Gamepad Driver Research & Architecture Decision

**Date:** 2026-12-16  
**Product:** NEXUS Controller (100% Free, No Ads, No Subscriptions, No Mandatory Accounts)

---

## 1. Objective

Windows does not expose a built-in user-mode API to create a system-wide virtual Xbox 360 (XInput) controller visible to arbitrary games (DirectX/XInput, Steam, Game Pass, emulators, etc.). Creating a real virtual Xbox 360 device requires a signed kernel-mode or UDE/HID bus driver—or an actively maintained user-mode broker backed by a signed driver.

Because NEXUS Controller must:
1. Be **completely free** with no commercial paywalls or per-user licensing fees,
2. Never ship an **unsigned or unsafe custom kernel driver**,
3. Provide **real Xbox 360-compatible XInput output** (not fake UI state or fragile per-game DLL injection),
4. Surface **clear diagnostics** if no compatible driver is installed,

we evaluated the current Windows virtual gamepad driver ecosystem.

---

## 2. Evaluated Driver & Middleware Options

| Solution | Architecture | License | Maintenance Status | Windows 10/11 Compatibility | Verdict |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **ViGEmBus** (`v1.21` / `v1.22`) + `Nefarius.ViGEm.Client` | Signed kernel bus driver (`ViGEmBus.sys`) + .NET client | Driver: **BSD-3-Clause**<br>Client: **MIT** | **End-of-Life / Archived** (Nov 2023 due to ViGEM GmbH trademark resolution) | **Yes** — WHQL-signed by Microsoft (`x64`, `ARM64`) | **Phase 1 Primary Provider** (behind abstraction), with explicit EOL notice & non-bundled diagnostic prompt |
| **Nefarius VirtualPad** | Official commercial successor to ViGEmBus | **Proprietary / Commercial B2B** | Active (commercial) | Yes | **Not viable** for a 100% free community product without B2B license |
| **VIIPER** (`Alia5/VIIPER`) + `usbip-win2` | Userspace USB/IP device emulator + signed `usbip-win2` kernel UDE driver | Server/Client: **MIT**<br>`libVIIPER`: **GPL-3.0**<br>`usbip-win2`: **GPL-2.0 / GPL-3.0** | **Active** | Yes (Windows 10/11 via signed `usbip-win2`) | **Recommended Phase 2+ Secondary Provider** (`ViiperGamepadProvider` over MIT TCP API) |
| **LizardByte `libvirtualhid` + Virtual HID Driver/Broker** | Userspace library + Virtual HID Broker | `libvirtualhid`: **MIT**<br>Windows Broker: **Licensed/Paid tiers** | Active | Yes | Monitor only; Windows driver broker licensing restricts unrestricted free bundling |
| **x360ce v3 DLL Wrapping** | User-space `xinput1_3.dll` drop-in per game folder | MIT/Open Source | Legacy | Partial (blocked by anti-cheat, fails UWP/Game Pass) | **Rejected** — fails system-wide requirement and triggers anti-cheat |
| **Custom Kernel Driver** | Self-authored KMDF/HID minidriver | N/A | N/A | Requires EV code-signing + Microsoft HLK/WHQL attestation | **Rejected** — high BSOD risk and EV/WHQL signing barrier |

---

## 3. Architectural Decision

### A. Provider Abstraction (`IVirtualGamepadProvider`)
The Windows controller engine (`NexusController.Core`) **never depends directly on any driver SDK**. Instead, it consumes:
- `IVirtualGamepadProvider`: checks driver availability, reports exact diagnostics (`Available`, `DriverNotInstalled`, `DriverServiceStopped`, `UnsupportedOs`, `Error`), enumerates licensing metadata, and creates `IVirtualXbox360Device` instances per controller slot.
- `IVirtualXbox360Device`: exposes `Connect()`, `Disconnect()`, `SubmitReport(Xbox360ReportState)`, `ResetToNeutral()`, and an `event EventHandler<RumbleFeedbackEventArgs> RumbleReceived`.

### B. Phase 1 Concrete Provider: `ViGEmBusGamepadProvider`
1. Uses `Nefarius.ViGEm.Client` (MIT license, NuGet, targets `.NET Standard 2.0`, runs natively on `.NET 8`).
2. Connects to the locally installed `ViGEmBus` kernel driver (BSD-3-Clause, WHQL-signed).
3. **Important Distribution & Maintenance Guardrails:**
   - Because `ViGEmBus` is **End-of-Life (archived Nov 2023)** and its legacy `vigem.org` auto-updater domain was retired, NEXUS Desktop **does not** point users to defunct `vigem.org` updaters or pretend ViGEmBus is actively developed.
   - Before attempting to instantiate `ViGEmClient`, `ViGEmBusGamepadProvider.CheckAvailability()` queries the Windows Service Control Manager (`ViGEmBus` service status) and handles `VigemBusNotFoundException` / `VigemBusAccessFailedException` cleanly.
   - If `ViGEmBus` is not installed or stopped, NEXUS Desktop **does not pretend emulation works**: it transitions the Virtual Gamepad status to `Driver Unavailable`, displays exact diagnostic details, and keeps the **Connection Monitor** active so incoming Android packets can still be inspected.

### C. Phase 2+ Roadmap: `ViiperGamepadProvider`
Because `VIIPER` exposes an **MIT-licensed TCP client API** talking to a standalone VIIPER server backed by `usbip-win2` (which avoids GPL contamination of the core MIT/permissive codebase if run out-of-process), Phase 2+ can add `ViiperGamepadProvider` implementing `IVirtualGamepadProvider` without changing a single line of the controller engine or networking layer.

---

## 4. Licensing & Distribution Checklist

- **`NexusController` Core / Desktop / Android:** Designed for permissive open distribution with zero ads, telemetry, or paywalls.
- **`Nefarius.ViGEm.Client`:** MIT License — requires preserving copyright & permission notice in `THIRD_PARTY_NOTICES.md`.
- **`ViGEmBus` driver:** BSD-3-Clause — **do not** bundle outdated installers with broken `vigem.org` auto-updaters; if an installer is ever referenced, point only to verified final signed `v1.22.0` releases (`nefarius/ViGEmBus` GitHub archive) or migrate to `VIIPER` + `usbip-win2`.
- **`VIIPER` (future):** Use out-of-process MIT TCP client API rather than linking `libVIIPER` (GPL-3.0) unless the entire Windows app is licensed under GPL-3.0.
