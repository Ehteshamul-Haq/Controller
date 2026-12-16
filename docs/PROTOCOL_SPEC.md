# NEXUS Controller — Communication Protocol Specification (v1)

**Protocol Version:** `1` (`0x01`)  
**Byte Order (Binary Packets):** Little-Endian  
**Text Encoding (Control Channel):** UTF-8 JSON (length-prefixed)

---

## 1. Transport Ports

| Channel | Transport | Default Port | Purpose |
| :--- | :--- | :--- | :--- |
| **Discovery** | UDP (Broadcast / Unicast) | `42810` | Automatic LAN discovery of Windows hosts |
| **Pairing & Control** | TCP | `42811` | Secure PIN/Trusted pairing, session token issuance, slot assignment, config |
| **Real-Time Input & Heartbeat** | UDP | `42812` | High-frequency 44-byte controller state snapshots, RTT ping/pong, rumble, disconnect |

---

## 2. UDP Discovery Protocol (Port 42810)

All discovery packets are UTF-8 JSON objects (kept small, < 512 bytes) validated by the `"magic": "NEXUS_DISCOVER_V1"` field.

### 2.1 `DISCOVER_REQUEST` (Android -> LAN Broadcast `255.255.255.255:42810`)
```json
{
  "magic": "NEXUS_DISCOVER_V1",
  "protocolVersion": 1,
  "type": "DISCOVER_REQUEST",
  "deviceId": "android-uuid",
  "deviceName": "Pixel 8 Pro"
}
```

### 2.2 `DISCOVER_RESPONSE` (Windows -> Android Unicast Source IP:Port)
```json
{
  "magic": "NEXUS_DISCOVER_V1",
  "protocolVersion": 1,
  "type": "DISCOVER_RESPONSE",
  "hostId": "pc-guid",
  "machineName": "GAMING-RIG",
  "tcpPort": 42811,
  "udpPort": 42812,
  "requiresPin": true,
  "activeSlots": 0,
  "maxSlots": 4
}
```

---

## 3. TCP Pairing & Control Protocol (Port 42811)

Each TCP frame is prefixed with a **4-byte Little-Endian `uint32` payload length** (max 64 KB), followed by UTF-8 JSON.

### 3.1 `PAIR_REQUEST` (Android -> Windows)
```json
{
  "protocolVersion": 1,
  "type": "PAIR_REQUEST",
  "deviceId": "android-uuid",
  "deviceName": "Pixel 8 Pro",
  "appVersion": "1.0.0",
  "pinCode": "482910",
  "rememberDevice": true
}
```
*Note:* If `deviceId` is already in Windows' `TrustedDevices` store, pairing succeeds even if `pinCode` is empty. Otherwise `pinCode` must match the active 6-digit PIN displayed in NEXUS Desktop.

### 3.2 `PAIR_RESPONSE` (Windows -> Android)
```json
{
  "protocolVersion": 1,
  "type": "PAIR_RESPONSE",
  "accepted": true,
  "reason": "Paired successfully",
  "serverProtocolVersion": 1,
  "sessionToken": 1294872910482716492,
  "assignedSlot": 0,
  "udpPort": 42812,
  "heartbeatIntervalMs": 200,
  "timeoutMs": 500
}
```
If rejected (`accepted: false`), `sessionToken` is `0`, `assignedSlot` is `-1`, and `reason` contains the human-readable error (`"Invalid PIN"`, `"No free controller slots (max 4)"`, `"Unsupported protocol version"`).

---

## 4. Real-Time Binary UDP Protocol (Port 42812)

Every binary UDP packet begins with a **28-byte common header** and ends with a **2-byte CRC-16/CCITT-FALSE** checksum computed over all preceding bytes (`0 .. Length - 3`).

### 4.1 Common Header (Bytes `0..27`)

| Offset | Size | Type | Field | Description |
| :--- | :--- | :--- | :--- | :--- |
| `0` | 4 | `byte[4]` | `Magic` | ASCII `"NXS1"` (`0x4E, 0x58, 0x53, 0x31`) |
| `4` | 1 | `uint8` | `ProtocolVersion` | `1` |
| `5` | 1 | `uint8` | `PacketType` | `0x10` InputState, `0x11` HeartbeatPing, `0x12` HeartbeatPong, `0x13` RumbleFeedback, `0x14` Disconnect |
| `6` | 2 | `uint16` | `Flags` | Bitflags (reserved, `0` in v1) |
| `8` | 8 | `uint64` | `SessionToken` | Session token issued via TCP `PAIR_RESPONSE` |
| `16` | 4 | `uint32` | `SequenceNumber` | Monotonically increasing per session (`1, 2, 3...`) |
| `20` | 8 | `int64` | `TimestampUs` | Client monotonic microseconds (for Input/Ping) or echoed timestamp |

### 4.2 `INPUT_STATE` (`PacketType = 0x10`, Total **44 bytes**)

| Offset | Size | Type | Field | Range / Encoding |
| :--- | :--- | :--- | :--- | :--- |
| `0..27` | 28 | Header | Common Header | `PacketType = 0x10` |
| `28` | 2 | `uint16` | `Buttons` | Bitmask (see Section 4.6) |
| `30` | 2 | `uint16` | `LeftTrigger` | `0 .. 65535` (maps to XInput `0..255` via `>> 8`) |
| `32` | 2 | `uint16` | `RightTrigger` | `0 .. 65535` (maps to XInput `0..255` via `>> 8`) |
| `34` | 2 | `int16` | `LeftStickX` | `-32768 .. +32767` (left negative, right positive) |
| `36` | 2 | `int16` | `LeftStickY` | `-32768 .. +32767` (down negative, up positive — XInput convention) |
| `38` | 2 | `int16` | `RightStickX` | `-32768 .. +32767` |
| `40` | 2 | `int16` | `RightStickY` | `-32768 .. +32767` |
| `42` | 2 | `uint16` | `Crc16` | CRC-16/CCITT-FALSE (`poly=0x1021`, `init=0xFFFF`) over bytes `0..41` |

### 4.3 `HEARTBEAT_PING` (`PacketType = 0x11`, Total **30 bytes**)
- Bytes `0..27`: Common Header (`TimestampUs` = Android `System.nanoTime() / 1000`)
- Bytes `28..29`: `Crc16` over bytes `0..27`

### 4.4 `HEARTBEAT_PONG` (`PacketType = 0x12`, Total **38 bytes**)
- Bytes `0..27`: Common Header (`TimestampUs` = echoed `ClientTimestampUs`)
- Bytes `28..35`: `int64 ServerTimestampUs` (Windows `Stopwatch` timestamp in microseconds)
- Bytes `36..37`: `Crc16` over bytes `0..35`

### 4.5 `DISCONNECT` (`PacketType = 0x14`, Total **30 bytes**)
- Bytes `0..27`: Common Header
- Bytes `28..29`: `Crc16` over bytes `0..27`
- Server immediately neutralizes all buttons/axes on the slot and releases the slot.

### 4.6 `Buttons` Bitmask (`uint16`, Little-Endian)

| Bit | Value | Xbox Button |
| :--- | :--- | :--- |
| `0` | `0x0001` | `DPadUp` |
| `1` | `0x0002` | `DPadDown` |
| `2` | `0x0004` | `DPadLeft` |
| `3` | `0x0008` | `DPadRight` |
| `4` | `0x0010` | `Start` (Menu) |
| `5` | `0x0020` | `Back` (View) |
| `6` | `0x0040` | `LeftThumb` (L3) |
| `7` | `0x0080` | `RightThumb` (R3) |
| `8` | `0x0100` | `LeftShoulder` (LB) |
| `9` | `0x0200` | `RightShoulder` (RB) |
| `10` | `0x0400` | `Guide` (Xbox Button) |
| `11` | `0x0800` | Reserved |
| `12` | `0x1000` | `A` |
| `13` | `0x2000` | `B` |
| `14` | `0x4000` | `X` |
| `15` | `0x8000` | `Y` |

*(Note: This matches standard XInput `wButtons` layout, with `Guide` mapped to bit 10!)*

---

## 5. Validation & Anti-Stale Rules

1. **Magic & Version:** Drop immediately if bytes `0..3 != "NXS1"` or `ProtocolVersion != 1`.
2. **CRC-16 Check:** Compute CRC-16/CCITT-FALSE over `0 .. length-3`; drop corrupted packets.
3. **Session Auth:** `SessionToken` must match an active paired slot (`!= 0`). Unauthenticated packets are dropped and logged at throttled diagnostic rate.
4. **Sequence Rejection:** For `INPUT_STATE`, if `SequenceNumber <= slot.LastInputSequenceNumber` (with uint32 wrap-around handling), reject as stale/duplicate/reordered.
5. **Timeout Safety:** If `now - slot.LastPacketReceivedUtc > TimeoutMs` (default `500 ms`), the watchdog forces `ResetToNeutral()` on the virtual controller and marks the slot timed out/disconnected.
