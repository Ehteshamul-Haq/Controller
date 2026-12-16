# Contributing to Controller

Thank you for your interest in **Controller** (A CodeSpecter Project)!

## Development Setup

### Prerequisites
- **Windows Desktop & Tests:** Windows 10/11 with [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and optional [ViGEmBus](docs/DRIVER_RESEARCH.md) for live virtual controller output.
- **Android App:** JDK 17+, Android SDK (`compileSdk 35`, `minSdk 26`).

### Running Checks Locally

Windows:
```powershell
cd windows
dotnet build NexusController.slnx
dotnet test NexusController.slnx
```

Android:
```powershell
cd android
.\gradlew.bat testDebugUnitTest
.\gradlew.bat assembleDebug
```

## Guidelines

1. **Preserve Protocol Compatibility:** Any changes touching `shared/protocol/` or packet codecs must keep Android and Windows protocol implementations strictly compatible and pass both test suites (`ProtocolV1Tests` and `NexusProtocolV1Test`).
2. **Never Commit Secrets:** Do not commit `.jks` keystores, `keystore.properties`, passwords, or signing certificates.
3. **No Fake Diagnostics or Placeholders:** Keep virtual gamepad driver diagnostics, latency metrics, packet rate/loss counters, and hardware capability checks honest and accurate.
4. **Pull Requests:** Keep PRs focused, update documentation or `CHANGELOG.md` when behavior changes, and verify all CI checks pass before requesting review.
