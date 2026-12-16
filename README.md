# Controller — Powered by CodeSpecter

[![License: MIT](https://img.shields.io/badge/License-MIT-black.svg)](LICENSE)
[![CI Build & Test](https://github.com/Ehteshamul-Haq/Controller/actions/workflows/ci.yml/badge.svg)](https://github.com/Ehteshamul-Haq/Controller/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/Ehteshamul-Haq/Controller?color=black&label=Release)](https://github.com/Ehteshamul-Haq/Controller/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Ehteshamul-Haq/Controller/total?color=black&label=Downloads)](https://github.com/Ehteshamul-Haq/Controller/releases)
[![Platforms](https://img.shields.io/badge/Platforms-Android%208%2B%20%7C%20Windows%2010%2F11-black.svg)](https://controller.codespecters.com)

**Free, low-latency, modular Android-to-Windows universal Xbox 360 game controller ecosystem.**  
A **CodeSpecter** Project · Developed by **Ehteshamul Haque**

- **Official Website & Download Portal:** [controller.codespecters.com](https://controller.codespecters.com)
- **CodeSpecter:** [codespecters.com](https://codespecters.com)
- **Developer Portfolio:** [eh.codespecters.com](https://eh.codespecters.com)
- **Releases & Downloads:** [GitHub Releases](https://github.com/Ehteshamul-Haq/Controller/releases/latest)
- Zero ads. Zero subscriptions. Zero mandatory accounts.

---

## Downloads

| Platform | Package | Link |
| :--- | :--- | :--- |
| **Windows 10/11** | Installer (`ControllerSetup.exe`) | [Download Latest Installer](https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/ControllerSetup.exe) |
| **Windows 10/11** | Portable (`Controller.exe`) | [Download Portable EXE](https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/Controller.exe) |
| **Android 8.0+** | Release APK (`Controller-release.apk`) | [Download Release APK](https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/Controller-release.apk) |
| **Android 8.0+** | App Bundle (`Controller-release.aab`) | [View Release Assets](https://github.com/Ehteshamul-Haq/Controller/releases/latest) |

---

## Previews

| Windows Dashboard & Device Slots | Live Xbox 360 Controller Monitor |
| :---: | :---: |
| ![Windows Dashboard](website/assets/screen-windows-dashboard.png) | ![Windows Monitor](website/assets/screen-windows-monitor.png) |

| Android Landscape Gamepad | Android Home & Sensitivity Curves |
| :---: | :---: |
| ![Android Gamepad](website/assets/screen-android-gamepad.png) | ![Android Overview](website/assets/screen-android-overview.png) |

---

## How to Connect

1. **Install & Launch on Windows:** Run `ControllerSetup.exe` (or `Controller.exe`) on Windows 10/11 and verify `ViGEmBus` status shows Ready on the Dashboard.
2. **Same Wi-Fi Network:** Connect both your Android phone and Windows PC to the same local network (disable VPNs or guest Wi-Fi isolation).
3. **Pair from Android:** Open **Controller** on Android → **Connect to PC** → **Scan LAN** (or enter your PC IP manually), enter the **6-digit PIN**, and tap **Pair**.
4. **Firewall Tip:** Allow inbound **UDP `42810`, `42812`** and **TCP `42811`** in Windows Defender Firewall (or use the **Network** page inside `Controller.exe`).

---

## Video Tutorial

> Video walkthrough link will be embedded here. You can also set or launch a custom video tutorial URL directly inside the **How to Connect** page of both the Android and Windows apps.

---

## Repository Structure

```text
├── .github/                        # CI/CD workflows, Dependabot, Issue & PR templates
├── android/                        # Kotlin + Jetpack Compose + Material 3 Android App ("Controller")
├── windows/                        # C# .NET 8 + WPF MVVM Desktop Host ("Controller.exe") + Installer
├── shared/protocol/                # Canonical Protocol v1 JSON schema & vectors
├── docs/                           # Architecture, Protocol Spec, Driver Research
├── tests/NexusController.Tests/    # xUnit automated test suite
├── website/                        # Standalone monochrome web portal
├── LICENSE                         # MIT License
├── THIRD_PARTY_NOTICES.md          # Open-source dependency attributions
├── CONTRIBUTING.md                 # Contribution & build guide
├── SECURITY.md                     # Responsible disclosure policy
├── CHANGELOG.md                    # Release changelog
├── README.md
└── DEVELOPMENT_STATUS.md
```

---

## Build From Source

### Windows Desktop Host & Installer
Requirements: `.NET 8+ SDK`, Windows 10/11, and optional `ViGEmBus` ([Driver Research](docs/DRIVER_RESEARCH.md)).

```powershell
cd windows
dotnet build NexusController.slnx --configuration Release
dotnet test NexusController.slnx --configuration Release --no-build
dotnet run --project src\NexusController.Desktop\NexusController.Desktop.csproj
```

### Android Application
Requirements: JDK 17+, Android SDK (`compileSdk 35`, `minSdk 26`).

```powershell
cd android
.\gradlew.bat testDebugUnitTest
.\gradlew.bat assembleDebug
.\gradlew.bat assembleRelease bundleRelease
```

---

## Documentation & Governance

- [Technical Architecture](docs/ARCHITECTURE.md)
- [Communication Protocol v1](docs/PROTOCOL_SPEC.md)
- [Virtual Gamepad Driver Research & Licensing](docs/DRIVER_RESEARCH.md)
- [Development Status](DEVELOPMENT_STATUS.md)
- [Changelog](CHANGELOG.md)
- [Contributing Guide](CONTRIBUTING.md)
- [Security Policy](SECURITY.md)
- [Code of Conduct](CODE_OF_CONDUCT.md)
- [MIT License](LICENSE) · [Third-Party Notices](THIRD_PARTY_NOTICES.md)
