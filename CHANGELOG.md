# Changelog

All notable changes to **Controller** will be documented in this file.

## [1.0.0] - 2026-12-16

### Added
- **Controller for Android (`com.codespecter.controller`):**
  - Low-latency UDP gamepad state transmission (`60 Hz` / `90 Hz` / `120 Hz`) with TCP pairing and LAN discovery.
  - Complete Xbox-style multi-touch gamepad with customizable Layout Editor (drag/resize/hide buttons, lock/move isolation mode, per-button and whole-pad opacity, colors, shapes, portraits & landscape presets).
  - Independent Left & Right analog `SensitivityEngine` (0–200% X/Y sensitivity, inner/outer dead zones, Linear/Exponential/Custom response curves, Fixed/Floating stick modes, inversion, smoothing, calibration).
  - Configurable Haptics & real PC-to-Android rumble motor feedback (`0x13`) with stop-on-disconnect safety.
  - 7 themes (`Midnight`, `Graphite`, `Emerald`, `Ocean`, `Violet`, `Crimson`, `Light`) + custom accent colors, interactive Quick Start Guide, How to Connect visual guide, double-back exit confirmation, and clean fullscreen HUD options.
  - Release-signed APK (`Controller-release.apk`) and Android App Bundle (`Controller-release.aab`).
- **Controller for Windows (`Controller.exe` & `ControllerSetup.exe`):**
  - 11-section WPF MVVM peripheral suite (`Overview`, `Devices`, `Controller Monitor`, `Profiles`, `Sensitivity`, `Haptics`, `Appearance`, `Network`, `Diagnostics`, `Settings`, `About`).
  - Virtual Xbox 360 gamepad output via `IVirtualGamepadProvider` + `ViGEmBusGamepadProvider` with live rumble listener, 4 independent device slots, watchdog input release on timeout, firewall helper, and system tray integration.
  - Self-contained single-file `Controller.exe` and `ControllerSetup.exe` installer/uninstaller with native WPF libraries bundled for standalone execution.
- **Website & Documentation:**
  - Dedicated standalone monochrome web portal (`website/`) for `/`, `/android`, and `/windows` with dynamic GitHub Releases integration.
