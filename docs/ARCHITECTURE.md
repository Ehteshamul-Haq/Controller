# NEXUS Controller — Technical Architecture

## 1. System Overview

NEXUS Controller is a low-latency, modular Android-to-Windows universal game controller ecosystem. It turns one or more Android phones into real Xbox 360-compatible gamepads on Windows over the local network (with future USB/ADB reverse-tethering transport support).

```
┌───────────────────────────────────────────┐          ┌──────────────────────────────────────────────┐
│           ANDROID APPLICATION             │          │           WINDOWS DESKTOP APPLICATION        │
│       (Kotlin · Jetpack Compose · M3)     │          │        (C# · .NET 8 · WPF · MVVM)            │
│                                           │          │                                              │
│  ┌─────────────┐   ┌───────────────────┐  │   UDP    │  ┌──────────────────┐   ┌─────────────────┐  │
│  │ Touch/Gyro  │──▶│ Sensitivity &     │  │  42810   │  │ LanDiscovery     │   │ Pairing &       │  │
│  │ Input Layer │   │ Mapping Engine    │◀─┼──────────┼─▶│ Service          │   │ Trust Store     │  │
│  └─────────────┘   └─────────┬─────────┘  │   TCP    │  └──────────────────┘   └────────┬────────┘  │
│                              │            │  42811   │                                  │           │
│                              ▼            │          │  ┌──────────────────┐            ▼           │
│                    ┌───────────────────┐  │   UDP    │  │ UdpInputReceiver │──▶┌─────────────────┐  │
│                    │ Protocol Codec    │──┼──42812──▶│  │ (Seq/CRC/Auth)   │   │ Controller      │  │
│                    │ (44B Zero-Alloc)  │◀─┼──────────┼──┤ Heartbeat/Pong   │   │ Slot Engine     │  │
│                    └───────────────────┘  │          │  └──────────────────┘   │ + Watchdog      │  │
│                                           │          │                         └────────┬────────┘  │
│  ┌─────────────────────────────────────┐  │          │                                  │           │
│  │ Room DB (Profiles, Layouts, Themes) │  │          │  ┌──────────────────┐            ▼           │
│  └─────────────────────────────────────┘  │          │  │ Live Monitor UI  │◀──┌─────────────────┐  │
│                                           │          │  │ & WPF Dashboard  │   │ IVirtualGamepad │  │
└───────────────────────────────────────────┘          │  └──────────────────┘   │ Provider        │  │
                                                       │                         │ (ViGEmBus/etc.) │  │
                                                       │                         └─────────────────┘  │
                                                       └──────────────────────────────────────────────┘
```

---

## 2. Repository Layout

```
NexusController/
├── android/                        # Kotlin + Jetpack Compose Android App (Gradle KTS)
│   └── app/src/main/java/com/nexuscontroller/app/
│       ├── protocol/               # Binary v1 packet encoder/decoder + CRC-16 + models
│       ├── network/                # UDP discovery, TCP pairing, UDP real-time input loop
│       ├── input/                  # Controller state aggregator (sticks, triggers, buttons)
│       ├── data/                   # Settings & profile persistence abstractions
│       └── ui/
│           ├── theme/              # Dark gaming palette (#0E1113, #10B981 neon green)
│           ├── components/         # Canvas-based dual-stick & Xbox layout touch controls
│           └── screens/            # Home, Connect, Controller, Diagnostics, About, etc.
├── windows/
│   ├── NexusController.sln
│   └── src/
│       ├── NexusController.Core/   # Driver-agnostic engine, protocol, networking, security
│       ├── NexusController.VirtualGamepad/ # ViGEmBusGamepadProvider (Nefarius.ViGEm.Client)
│       └── NexusController.Desktop/ # WPF (.NET 8) MVVM UI + Live Xbox Controller Tester
├── shared/
│   └── protocol/                   # Canonical JSON schema & binary test vectors
├── docs/
│   ├── ARCHITECTURE.md
│   ├── PROTOCOL_SPEC.md
│   └── DRIVER_RESEARCH.md
├── tests/
│   └── NexusController.Tests/      # xUnit automated tests (protocol, watchdog, engine, e2e)
├── README.md
└── DEVELOPMENT_STATUS.md
```

---

## 3. Module Responsibilities & Separation of Concerns

### 3.1 `NexusController.Core` (Pure .NET 8, Zero UI/Driver Dependencies)
- **`Protocol/`**: `NexusProtocolV1` binary reader/writer using `Span<byte>` and `BinaryPrimitives` (zero heap allocation on the hot path), `Crc16Ccitt`, `ControllerButtons` bitmask, and TCP JSON control messages.
- **`Security/`**: `TrustedDeviceStore` (persisted JSON in `%AppData%\NexusController\trusted_devices.json`), ephemeral 6-digit PIN manager, and cryptographically random 64-bit `SessionToken` generator (`RandomNumberGenerator`).
- **`Networking/`**:
  - `DiscoveryHostService`: Listens on UDP `42810` for `DISCOVER_REQUEST` and replies with PC metadata + ports.
  - `PairingTcpHostService`: Listens on TCP `42811` for `PAIR_REQUEST`, validates PIN or trusted device token, issues `SessionToken` and `SlotIndex`.
  - `UdpInputHostService`: High-priority async UDP receiver on port `42812`. Validates magic, version, CRC-16, session token, and monotonically increasing `SequenceNumber` (rejecting stale/reordered packets). Echoes `HeartbeatPing` immediately as `HeartbeatPong` for accurate RTT measurement.
- **`VirtualGamepad/`**: `IVirtualGamepadProvider`, `IVirtualXbox360Device`, `VirtualGamepadAvailability`, `Xbox360ReportState`.
- **`Engine/`**:
  - `ControllerEngine`: Manages up to 4 independent controller slots (`Slot 0..3`). Routes validated `InputStatePacket`s to the active `IVirtualXbox360Device` and updates observable live snapshots for the UI Monitor.
  - `Watchdog`: Background timer checking last-packet timestamps every ~50 ms. If a slot exceeds `TimeoutMs` (default **500 ms**) without a valid input or heartbeat packet—or receives an explicit `Disconnect` packet—it **immediately resets all buttons, sticks, and triggers to neutral (`0`)** so no virtual input ever stays stuck.
- **`Diagnostics/`**: Tracks packets/sec, dropped/out-of-order sequences, packet loss %, active slot latency, and structured diagnostic logs.

### 3.2 `NexusController.VirtualGamepad` (.NET 8)
- Implements `ViGEmBusGamepadProvider` using `Nefarius.ViGEm.Client`.
- Performs real Windows Service Control Manager (`ServiceController("ViGEmBus")`) and bus-open checks before reporting `Available`.
- Forwards Xbox 360 rumble (`FeedbackReceived`) events back to `ControllerEngine` for future PC-to-Android haptics.

### 3.3 `NexusController.Desktop` (WPF .NET 8 MVVM)
- Dark gaming aesthetic (`#0B0E11` / `#12161B` surfaces, `#1F2730` borders, `#10B981` / `#4ADE80` neon green accents).
- Navigation shell:
  - **Dashboard**: Connection status, Driver status card, Active devices summary, Host IP & Pairing PIN card, Live throughput.
  - **Connected Devices**: Active slots, trusted devices list with **Revoke** button, disconnect slot button.
  - **Controller Monitor**: Real-time interactive Xbox 360 visualizer driven by actual incoming UDP packets (showing stick X/Y vectors, trigger pressure bars, every button indicator, packet sequence, rate, and latency).
  - **Virtual Gamepad**: Driver availability diagnostics, licensing info, slot test trigger (neutral/verify).
  - **Profiles / Settings / Diagnostics**: Foundation views and real-time event log viewer.

### 3.4 Android Application (`com.nexuscontroller.app`)
- **UI Thread Isolation**: All UDP/TCP socket I/O runs on `Dispatchers.IO` coroutines. Touch events update an atomic lock-free `AtomicReference` / `MutableStateFlow` snapshot read by a dedicated 120 Hz/60 Hz transmitter loop using a preallocated 44-byte `ByteBuffer` (avoiding GC pauses during gameplay).
- **Canvas Multi-Touch Controller**: Tracks independent pointer IDs (`awaitEachGesture` / `awaitPointerEventScope`) so left stick, right stick, triggers, and face buttons can all be pressed simultaneously without stealing pointers.

---

## 4. Threading & Latency Budget

| Stage | Target | Design Choice |
| :--- | :--- | :--- |
| Android touch capture | < 2 ms | Direct Compose `pointerInput` pointer-ID tracking, no allocations |
| Android transmission loop | 60–125 Hz (configurable) | Preallocated 44-byte `ByteBuffer` over UDP `42812` |
| Windows UDP receive + decode | < 1 ms | `UdpClient.ReceiveAsync` + `Span<byte>` zero-alloc `BinaryPrimitives` |
| Virtual gamepad submit | < 1 ms | Direct `IXbox360Controller.SubmitReport()` |
| Disconnect / timeout safety | <= 500 ms | Watchdog sweeps every 50 ms and zeroes all inputs immediately |

---

## 5. Planned Phase Progression

- **Phase 1 (Current):** Core architecture, protocol v1, driver research & `IVirtualGamepadProvider` + `ViGEmBusGamepadProvider`, Windows skeleton + discovery/pairing + live Connection Monitor, Android skeleton + discovery/pairing + playable Xbox touch controller + Diagnostics, automated unit & loopback tests.
- **Phase 2:** Full Android Sensitivity Engine (dead zones, outer dead zones, linear/exponential/custom curves, circular/square clamping, calibration) + Room DB Profiles & Presets + Windows System Tray & Startup integration.
- **Phase 3:** Full Android Drag-and-Drop Layout Editor (resize, opacity, colors, shapes, hide, export/import, landscape/portrait) + Themes (Green/Cyan/Purple).
- **Phase 4:** Gyroscope aiming + PC-to-Android Rumble Feedback + Turbo/Macros + VIIPER secondary driver provider + ADB/USB transport option.
