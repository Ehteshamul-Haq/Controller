# Third-Party Notices

**Controller** (A CodeSpecter Project, developed by Ehteshamul Haque) incorporates or targets the following third-party open-source components. Their respective licenses and notices are preserved below.

---

## Windows Dependencies

### Nefarius.ViGEm.Client (`1.21.256`)
- **License:** MIT License
- **Purpose:** Managed .NET client library used by `NexusController.VirtualGamepad` to feed virtual Xbox 360 reports and receive rumble callbacks from `ViGEmBus`.
- **Source:** https://github.com/nefarius/Nefarius.ViGEm.Client

### ViGEmBus (External System Driver — Not Bundled in Source)
- **License:** BSD-3-Clause License
- **Purpose:** Microsoft WHQL-signed virtual gamepad kernel bus driver installed separately by the user on Windows 10/11. Note that upstream `ViGEmBus` reached end-of-life in November 2023; see [`docs/DRIVER_RESEARCH.md`](docs/DRIVER_RESEARCH.md) for driver architecture and future provider plans.
- **Source:** https://github.com/nefarius/ViGEmBus

### .NET 8 (`Microsoft.NET.Sdk`, `System.ServiceProcess.ServiceController`)
- **License:** MIT License
- **Source:** https://github.com/dotnet/runtime

### Test Dependencies (`xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `coverlet.collector`)
- **License:** Apache-2.0 / MIT
- **Source:** https://github.com/xunit/xunit

---

## Android Dependencies

### Jetpack Compose, AndroidX (`core-ktx`, `core-splashscreen`, `lifecycle`, `activity-compose`, `room-runtime`, `room-ktx`)
- **License:** Apache License 2.0
- **Source:** https://developer.android.com/jetpack/androidx

### Kotlin & `kotlinx-coroutines-android`
- **License:** Apache License 2.0
- **Source:** https://github.com/Kotlin/kotlinx.coroutines

### JUnit 4 (`junit:junit`)
- **License:** Eclipse Public License 1.0
- **Source:** https://junit.org/junit4/
