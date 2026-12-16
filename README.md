# Controller — Powered by CodeSpecter

**Free, low-latency, modular Android-to-Windows universal Xbox 360 game controller ecosystem.**  
A **CodeSpecter** Project · Developed by **Ehteshamul Haque**

- Website: [codespecters.com](https://codespecters.com)
- Developer Portfolio: [eh.codespecters.com](https://eh.codespecters.com)
- Releases & Downloads: [GitHub Releases](https://github.com/Ehteshamul-Haq/Controller/releases/latest)
- Zero ads. Zero subscriptions. Zero mandatory accounts.

---

## Downloads

- **Windows Desktop Installer:** Download [`ControllerSetup.exe`](https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/ControllerSetup.exe) (or standalone [`Controller.exe`](https://github.com/Ehteshamul-Haq/Controller/releases/latest))
- **Android APK:** Download [`Controller-release.apk`](https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/Controller-release.apk)

---

## How to Connect

1. **Install & Launch on Windows:** Run `ControllerSetup.exe` (or `Controller.exe`) on Windows 10/11 and ensure the `ViGEmBus` virtual Xbox 360 driver status shows Ready.
2. **Same Wi-Fi Network:** Connect both your Android phone and Windows PC to the same Wi-Fi router (disable VPNs or guest isolation).
3. **Pair from Android:** Open **Controller** on Android → **Connect to PC** → **Scan LAN** (or enter the PC IP shown on Windows), enter the **6-digit PIN**, and tap **Pair**.
4. **Firewall Tip:** If pairing succeeds but times out, allow inbound **UDP `42810`, `42812`** and **TCP `42811`** in Windows Defender Firewall (or use the Network page in `Controller.exe`).

---

## Video Tutorial

> Video walkthrough link will be embedded here. You can also set or launch a custom video tutorial URL directly inside the **How to Connect** page of both the Android and Windows apps.

---

## Repository Structure

```text
├── android/                        # Kotlin + Jetpack Compose + Material 3 Android App ("Controller")
├── windows/                        # C# .NET 8 + WPF MVVM Desktop Host ("Controller.exe") + Installer
├── shared/protocol/                # Canonical Protocol v1 JSON schema & vectors
├── docs/                           # Architecture, Protocol Spec, Driver Research
├── tests/NexusController.Tests/    # xUnit automated tests
├── README.md
└── DEVELOPMENT_STATUS.md
```

---

## Build From Source

### Windows Desktop Host & Installer
Requirements: `.NET 8+ SDK` (or `.NET 8 Windows Desktop Runtime`), Windows 10/11, and `ViGEmBus` (`docs/DRIVER_RESEARCH.md`).

```powershell
cd windows
dotnet build NexusController.slnx
dotnet test NexusController.slnx
dotnet run --project src\NexusController.Desktop\NexusController.Desktop.csproj
```

### Android Application
Requirements: JDK 17+, Android SDK (API 35, minSdk 26).

```powershell
cd android
.\gradlew.bat testDebugUnitTest
.\gradlew.bat assembleDebug
.\gradlew.bat assembleRelease bundleRelease
```

---

## Documentation
- [Technical Architecture](docs/ARCHITECTURE.md)
- [Communication Protocol v1](docs/PROTOCOL_SPEC.md)
- [Virtual Gamepad Driver Research & Licensing](docs/DRIVER_RESEARCH.md)
- [Development Status](DEVELOPMENT_STATUS.md)
