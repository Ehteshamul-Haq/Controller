using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using NexusController.Core.Diagnostics;
using NexusController.Core.Protocol;
using NexusController.Core.Security;
using NexusController.Core.VirtualGamepad;

namespace NexusController.Core.Engine;

public enum SlotConnectionStatus
{
    Disconnected,
    Connecting,
    PairingRequired,
    Connected,
    TimedOut,
    Reconnecting,
    DriverUnavailable,
    ConnectionError
}

public sealed record ControllerSlotSnapshot(
    int SlotIndex,
    SlotConnectionStatus Status,
    string DeviceId,
    string DeviceModel,
    string DisplayName,
    string RemoteIp,
    bool IsPairedDevice,
    bool IsVirtualGamepadActive,
    string VirtualGamepadNote,
    Xbox360ReportState CurrentState,
    uint LastSequenceNumber,
    long PacketsReceived,
    long StalePacketsRejected,
    long EstimatedPacketsLost,
    double PacketsPerSecond,
    byte LastLargeMotor,
    byte LastSmallMotor,
    DateTime ConnectedUtc,
    DateTime LastPacketUtc,
    DateTime? LastSuccessfulCommunicationUtc,
    string LastErrorMessage)
{
    public double PacketLossPercent
    {
        get
        {
            long totalExpected = PacketsReceived + EstimatedPacketsLost;
            return totalExpected <= 0 ? 0.0 : (EstimatedPacketsLost * 100.0) / totalExpected;
        }
    }
}

public sealed record SessionRegistrationResult(
    bool Accepted,
    string Reason,
    ulong SessionToken,
    int AssignedSlot,
    bool IsVirtualGamepadActive);

public sealed class ControllerEngine : IDisposable
{
    public const int MaxSlots = 4;

    private sealed class SlotContext
    {
        public int SlotIndex { get; init; }
        public SlotConnectionStatus Status { get; set; } = SlotConnectionStatus.Disconnected;
        public string DeviceId { get; set; } = string.Empty;
        public string DeviceModel { get; set; } = string.Empty;
        public string CustomAlias { get; set; } = string.Empty;
        public string RemoteIp { get; set; } = string.Empty;
        public IPEndPoint? LastUdpEndPoint { get; set; }
        public bool IsPairedDevice { get; set; }
        public ulong SessionToken { get; set; }
        public IVirtualXbox360Device? VirtualDevice { get; set; }
        public string VirtualGamepadNote { get; set; } = "Available Slot — Connect another device";
        public Xbox360ReportState CurrentState { get; set; } = Xbox360ReportState.Neutral;
        public uint LastInputSequence { get; set; }
        public uint OutboundSequence { get; set; }
        public long PacketsReceived { get; set; }
        public long StalePacketsRejected { get; set; }
        public long EstimatedPacketsLost { get; set; }
        public long WindowPacketCount { get; set; }
        public DateTime WindowStartUtc { get; set; }
        public double PacketsPerSecond { get; set; }
        public byte LastLargeMotor { get; set; }
        public byte LastSmallMotor { get; set; }
        public DateTime ConnectedUtc { get; set; }
        public DateTime LastPacketUtc { get; set; }
        public DateTime? LastSuccessfulCommunicationUtc { get; set; }
        public string LastErrorMessage { get; set; } = string.Empty;
    }

    private readonly object _gate = new();
    private readonly SlotContext[] _slots;
    private readonly IVirtualGamepadProvider? _gamepadProvider;
    private readonly ITrustedDeviceStore _trustedDevices;
    private readonly DiagnosticLog _log;
    private readonly Func<DateTime> _utcNow;
    private readonly Timer? _watchdogTimer;
    private DateTime _lastInvalidPacketLogUtc = DateTime.MinValue;
    private bool _disposed;

    public int TimeoutMs { get; set; } = 1500;
    public bool PcRumbleForwardingEnabled { get; set; } = true;
    public VirtualGamepadAvailability ProviderAvailability { get; private set; }

    public event Action<ControllerSlotSnapshot>? SlotChanged;
    public event Action<IPEndPoint, byte[]>? OutboundUdpPacketReady;

    public ControllerEngine(
        IVirtualGamepadProvider? gamepadProvider,
        ITrustedDeviceStore trustedDevices,
        DiagnosticLog log,
        bool enableBackgroundWatchdog = true,
        Func<DateTime>? utcNowProvider = null)
    {
        _gamepadProvider = gamepadProvider;
        _trustedDevices = trustedDevices;
        _log = log;
        _utcNow = utcNowProvider ?? (() => DateTime.UtcNow);

        _slots = new SlotContext[MaxSlots];
        for (int i = 0; i < MaxSlots; i++)
        {
            _slots[i] = new SlotContext { SlotIndex = i };
        }

        ProviderAvailability = RefreshProviderAvailability();

        if (enableBackgroundWatchdog)
        {
            _watchdogTimer = new Timer(_ => RunWatchdogTick(_utcNow()), null, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50));
        }
    }

    public VirtualGamepadAvailability RefreshProviderAvailability()
    {
        if (_gamepadProvider is null)
        {
            ProviderAvailability = new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.DriverNotInstalled,
                "none",
                "No Provider Configured",
                "N/A",
                "N/A",
                "No virtual gamepad provider is configured.",
                "Install ViGEmBus driver to enable virtual Xbox 360 output.");
            return ProviderAvailability;
        }

        ProviderAvailability = _gamepadProvider.CheckAvailability();
        return ProviderAvailability;
    }

    public void NotifyIncomingPairingState(string deviceId, string deviceName, string remoteIp, SlotConnectionStatus transientStatus, string detail)
    {
        ControllerSlotSnapshot? snapshot = null;
        lock (_gate)
        {
            SlotContext? target = FindSlotForDeviceLocked(deviceId);
            if (target is null) return;
            if (target.Status == SlotConnectionStatus.Connected) return;

            target.Status = transientStatus;
            target.DeviceId = deviceId;
            target.DeviceModel = string.IsNullOrWhiteSpace(deviceName) ? "Android Device" : deviceName;
            target.CustomAlias = _trustedDevices.GetAlias(deviceId) ?? target.CustomAlias;
            target.RemoteIp = remoteIp;
            target.IsPairedDevice = _trustedDevices.IsTrusted(deviceId);
            target.LastErrorMessage = detail;
            target.VirtualGamepadNote = detail;
            snapshot = ToSnapshotLocked(target);
        }

        if (snapshot is not null)
        {
            SlotChanged?.Invoke(snapshot);
        }
    }

    public SessionRegistrationResult RegisterSession(
        string deviceId,
        string deviceName,
        string remoteIp,
        bool rememberDevice)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return new SessionRegistrationResult(false, "Missing deviceId.", 0, -1, false);
        }

        ControllerSlotSnapshot? snapshot = null;
        SessionRegistrationResult result;

        lock (_gate)
        {
            SlotContext? target = FindSlotForDeviceLocked(deviceId);
            if (target is null)
            {
                _log.Warn("Engine", $"Rejected {deviceName} ({remoteIp}): all {MaxSlots} controller slots are occupied.");
                return new SessionRegistrationResult(false, $"No free controller slots (max {MaxSlots}).", 0, -1, false);
            }

            ReleaseSlotDeviceLocked(target);

            ulong token = GenerateNonZeroToken();
            DateTime now = _utcNow();

            target.DeviceId = deviceId;
            target.DeviceModel = string.IsNullOrWhiteSpace(deviceName) ? "Android Controller" : deviceName;
            target.CustomAlias = _trustedDevices.GetAlias(deviceId) ?? string.Empty;
            target.RemoteIp = remoteIp;
            target.SessionToken = token;
            target.CurrentState = Xbox360ReportState.Neutral;
            target.LastInputSequence = 0;
            target.OutboundSequence = 0;
            target.PacketsReceived = 0;
            target.StalePacketsRejected = 0;
            target.EstimatedPacketsLost = 0;
            target.WindowPacketCount = 0;
            target.WindowStartUtc = now;
            target.PacketsPerSecond = 0;
            target.LastLargeMotor = 0;
            target.LastSmallMotor = 0;
            target.ConnectedUtc = now;
            target.LastPacketUtc = now;
            target.LastSuccessfulCommunicationUtc = now;
            target.LastErrorMessage = string.Empty;

            if (rememberDevice)
            {
                _trustedDevices.TrustOrUpdate(deviceId, target.DeviceModel);
            }
            target.IsPairedDevice = _trustedDevices.IsTrusted(deviceId);

            bool virtualActive = TryAttachVirtualGamepadLocked(target);
            target.Status = SlotConnectionStatus.Connected;

            _log.Info("Engine", $"Slot {target.SlotIndex + 1} paired with {EffectiveNameLocked(target)} ({remoteIp}). VirtualGamepad={(virtualActive ? "Active" : "DriverUnavailable")}");

            snapshot = ToSnapshotLocked(target);
            result = new SessionRegistrationResult(
                true,
                virtualActive ? "Paired with virtual Xbox 360 controller active" : $"Paired (Monitor active — {ProviderAvailability.DiagnosticMessage})",
                token,
                target.SlotIndex,
                virtualActive);
        }

        if (snapshot is not null)
        {
            SlotChanged?.Invoke(snapshot);
        }

        return result;
    }

    public bool ProcessUdpPacket(ReadOnlySpan<byte> datagram, IPEndPoint remoteEndPoint, Span<byte> pongBuffer, out int pongBytesWritten)
    {
        pongBytesWritten = 0;

        if (!NexusProtocolV1.TryValidateAndReadHeader(datagram, out var header))
        {
            LogInvalidPacketThrottled("Invalid magic, version, or CRC-16 on incoming UDP packet.");
            return false;
        }

        if (header.SessionToken == 0)
        {
            LogInvalidPacketThrottled("Dropped UDP packet with zero SessionToken.");
            return false;
        }

        ControllerSlotSnapshot? snapshot = null;

        lock (_gate)
        {
            SlotContext? slot = _slots.FirstOrDefault(s =>
                (s.Status == SlotConnectionStatus.Connected || s.Status == SlotConnectionStatus.Reconnecting) &&
                s.SessionToken == header.SessionToken);

            if (slot is null)
            {
                LogInvalidPacketThrottled($"Dropped UDP packet from {remoteEndPoint}: unrecognized or expired SessionToken.");
                return false;
            }

            DateTime now = _utcNow();
            slot.Status = SlotConnectionStatus.Connected;
            slot.LastPacketUtc = now;
            slot.LastSuccessfulCommunicationUtc = now;
            slot.RemoteIp = remoteEndPoint.Address.ToString();
            slot.LastUdpEndPoint = remoteEndPoint;

            switch (header.PacketType)
            {
                case NexusPacketType.InputState:
                    if (!NexusProtocolV1.TryReadInputState(datagram, out var inputPacket))
                    {
                        return false;
                    }

                    if (!NexusProtocolV1.IsSequenceNewer(inputPacket.Header.SequenceNumber, slot.LastInputSequence))
                    {
                        slot.StalePacketsRejected++;
                        return false;
                    }

                    if (slot.LastInputSequence > 0)
                    {
                        uint delta = unchecked(inputPacket.Header.SequenceNumber - slot.LastInputSequence);
                        if (delta > 1 && delta < 10_000)
                        {
                            slot.EstimatedPacketsLost += delta - 1;
                        }
                    }

                    slot.LastInputSequence = inputPacket.Header.SequenceNumber;
                    slot.PacketsReceived++;
                    UpdateThroughputLocked(slot, now);

                    var report = Xbox360ReportState.FromInputPacket(inputPacket);
                    slot.CurrentState = report;
                    slot.VirtualDevice?.SubmitReport(report);

                    snapshot = ToSnapshotLocked(slot);
                    break;

                case NexusPacketType.HeartbeatPing:
                    slot.PacketsReceived++;
                    UpdateThroughputLocked(slot, now);

                    long serverTimestampUs = Stopwatch.GetTimestamp() * 1_000_000L / Stopwatch.Frequency;
                    pongBytesWritten = NexusProtocolV1.WriteHeartbeatPong(
                        pongBuffer,
                        slot.SessionToken,
                        header.SequenceNumber,
                        header.TimestampUs,
                        serverTimestampUs);
                    snapshot = ToSnapshotLocked(slot);
                    break;

                case NexusPacketType.Disconnect:
                    _log.Info("Engine", $"Slot {slot.SlotIndex + 1} ({EffectiveNameLocked(slot)}) sent graceful disconnect.");
                    NeutralizeAndDisconnectSlotLocked(slot, SlotConnectionStatus.Disconnected, "Disconnected by client", clearDeviceIdentity: false);
                    snapshot = ToSnapshotLocked(slot);
                    break;

                default:
                    return false;
            }
        }

        if (snapshot is not null)
        {
            SlotChanged?.Invoke(snapshot);
        }

        return true;
    }

    public int RunWatchdogTick(DateTime utcNow)
    {
        List<ControllerSlotSnapshot>? changed = null;

        lock (_gate)
        {
            foreach (var slot in _slots)
            {
                if (slot.Status != SlotConnectionStatus.Connected)
                {
                    continue;
                }

                double elapsedMs = (utcNow - slot.LastPacketUtc).TotalMilliseconds;
                if (elapsedMs > TimeoutMs)
                {
                    _log.Warn("Watchdog", $"Slot {slot.SlotIndex + 1} ({EffectiveNameLocked(slot)}) timed out after {elapsedMs:F0} ms. Releasing all buttons to neutral.");
                    NeutralizeAndDisconnectSlotLocked(
                        slot,
                        SlotConnectionStatus.TimedOut,
                        "Connection timed out — inputs safely released",
                        clearDeviceIdentity: false);
                    slot.LastErrorMessage = $"No packets received for {elapsedMs:F0} ms";
                    changed ??= new List<ControllerSlotSnapshot>();
                    changed.Add(ToSnapshotLocked(slot));
                }
            }
        }

        if (changed is not null)
        {
            foreach (var snap in changed)
            {
                SlotChanged?.Invoke(snap);
            }
            return changed.Count;
        }

        return 0;
    }

    public bool RequestReconnect(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= MaxSlots) return false;

        ControllerSlotSnapshot snapshot;
        IPEndPoint? ep;
        byte[]? wakeBytes = null;

        lock (_gate)
        {
            var slot = _slots[slotIndex];
            if (string.IsNullOrWhiteSpace(slot.DeviceId))
            {
                return false;
            }

            slot.Status = SlotConnectionStatus.Reconnecting;
            slot.VirtualGamepadNote = "Attempting to reconnect to Android device...";
            slot.LastErrorMessage = string.Empty;
            ep = slot.LastUdpEndPoint;

            if (ep is not null && slot.SessionToken != 0)
            {
                wakeBytes = new byte[NexusProtocolV1.WakeReconnectPacketSize];
                NexusProtocolV1.WriteWakeReconnect(wakeBytes, slot.SessionToken, ++slot.OutboundSequence, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000L);
            }
            snapshot = ToSnapshotLocked(slot);
        }

        SlotChanged?.Invoke(snapshot);
        if (ep is not null && wakeBytes is not null)
        {
            OutboundUdpPacketReady?.Invoke(ep, wakeBytes);
        }
        _log.Info("Engine", $"Reconnect requested for Slot {slotIndex + 1} ({snapshot.DisplayName}).");
        return true;
    }

    public bool RenameSlotDevice(int slotIndex, string newAlias)
    {
        if (slotIndex < 0 || slotIndex >= MaxSlots) return false;

        ControllerSlotSnapshot snapshot;
        lock (_gate)
        {
            var slot = _slots[slotIndex];
            if (string.IsNullOrWhiteSpace(slot.DeviceId)) return false;
            slot.CustomAlias = newAlias.Trim();
            _trustedDevices.Rename(slot.DeviceId, slot.CustomAlias);
            snapshot = ToSnapshotLocked(slot);
        }

        SlotChanged?.Invoke(snapshot);
        _log.Info("Devices", $"Renamed Slot {slotIndex + 1} device to '{snapshot.DisplayName}'.");
        return true;
    }

    public bool TriggerTestRumble(int slotIndex, byte largeMotor, byte smallMotor)
    {
        if (slotIndex < 0 || slotIndex >= MaxSlots) return false;

        ControllerSlotSnapshot snapshot;
        IPEndPoint? ep;
        byte[]? packet = null;

        lock (_gate)
        {
            var slot = _slots[slotIndex];
            slot.LastLargeMotor = largeMotor;
            slot.LastSmallMotor = smallMotor;
            ep = slot.LastUdpEndPoint;
            if (slot.Status == SlotConnectionStatus.Connected && ep is not null && slot.SessionToken != 0)
            {
                packet = new byte[NexusProtocolV1.RumbleFeedbackPacketSize];
                NexusProtocolV1.WriteRumbleFeedback(
                    packet,
                    slot.SessionToken,
                    ++slot.OutboundSequence,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000L,
                    largeMotor,
                    smallMotor);
            }
            snapshot = ToSnapshotLocked(slot);
        }

        SlotChanged?.Invoke(snapshot);
        if (ep is not null && packet is not null)
        {
            OutboundUdpPacketReady?.Invoke(ep, packet);
            return true;
        }
        return false;
    }

    public void DisconnectSlot(int slotIndex, string reason = "Disconnected by host", bool clearSlot = false)
    {
        if (slotIndex < 0 || slotIndex >= MaxSlots)
        {
            return;
        }

        ControllerSlotSnapshot snapshot;
        lock (_gate)
        {
            var slot = _slots[slotIndex];
            NeutralizeAndDisconnectSlotLocked(slot, SlotConnectionStatus.Disconnected, reason, clearDeviceIdentity: clearSlot);
            _log.Info("Engine", $"Slot {slotIndex + 1} disconnected: {reason}");
            snapshot = ToSnapshotLocked(slot);
        }

        SlotChanged?.Invoke(snapshot);
    }

    public bool RevokeDevice(string deviceId)
    {
        bool removed = _trustedDevices.Revoke(deviceId);
        List<ControllerSlotSnapshot>? changed = null;

        lock (_gate)
        {
            foreach (var slot in _slots)
            {
                if (string.Equals(slot.DeviceId, deviceId, StringComparison.Ordinal))
                {
                    NeutralizeAndDisconnectSlotLocked(slot, SlotConnectionStatus.Disconnected, "Available Slot — Connect another device", clearDeviceIdentity: true);
                    changed ??= new List<ControllerSlotSnapshot>();
                    changed.Add(ToSnapshotLocked(slot));
                }
            }
        }

        if (changed is not null)
        {
            foreach (var snap in changed)
            {
                SlotChanged?.Invoke(snap);
            }
        }

        if (removed)
        {
            _log.Info("Security", $"Removed paired device {deviceId}.");
        }

        return removed;
    }

    public IReadOnlyList<ControllerSlotSnapshot> GetSlotSnapshots()
    {
        lock (_gate)
        {
            return _slots.Select(ToSnapshotLocked).ToList();
        }
    }

    public int GetActiveSlotCount()
    {
        lock (_gate)
        {
            return _slots.Count(s => s.Status == SlotConnectionStatus.Connected);
        }
    }

    private SlotContext? FindSlotForDeviceLocked(string deviceId)
    {
        return _slots.FirstOrDefault(s => string.Equals(s.DeviceId, deviceId, StringComparison.Ordinal))
            ?? _slots.FirstOrDefault(s => string.IsNullOrWhiteSpace(s.DeviceId) && s.Status == SlotConnectionStatus.Disconnected)
            ?? _slots.FirstOrDefault(s => s.Status != SlotConnectionStatus.Connected);
    }

    private bool TryAttachVirtualGamepadLocked(SlotContext slot)
    {
        ProviderAvailability = RefreshProviderAvailability();
        if (!ProviderAvailability.IsAvailable || _gamepadProvider is null)
        {
            slot.VirtualGamepadNote = $"Driver unavailable: {ProviderAvailability.DiagnosticMessage}";
            slot.LastErrorMessage = ProviderAvailability.DiagnosticMessage;
            return false;
        }

        try
        {
            var device = _gamepadProvider.CreateXbox360Device(slot.SlotIndex);
            device.RumbleReceived += OnDeviceRumbleReceived;
            device.Connect();
            device.ResetToNeutral();
            slot.VirtualDevice = device;
            slot.VirtualGamepadNote = $"Xbox 360 Virtual Controller · Slot {slot.SlotIndex + 1}";
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("VirtualGamepad", $"Failed to attach virtual Xbox 360 device for slot {slot.SlotIndex + 1}: {ex.Message}");
            slot.VirtualGamepadNote = $"Driver attach error: {ex.Message}";
            slot.LastErrorMessage = ex.Message;
            return false;
        }
    }

    private void OnDeviceRumbleReceived(object? sender, RumbleFeedbackEventArgs e)
    {
        if (!PcRumbleForwardingEnabled) return;

        IPEndPoint? ep = null;
        byte[]? packet = null;
        ControllerSlotSnapshot? snapshot = null;

        lock (_gate)
        {
            if (e.SlotIndex < 0 || e.SlotIndex >= MaxSlots) return;
            var slot = _slots[e.SlotIndex];
            slot.LastLargeMotor = e.LargeMotor;
            slot.LastSmallMotor = e.SmallMotor;
            ep = slot.LastUdpEndPoint;
            if (slot.Status == SlotConnectionStatus.Connected && ep is not null && slot.SessionToken != 0)
            {
                packet = new byte[NexusProtocolV1.RumbleFeedbackPacketSize];
                NexusProtocolV1.WriteRumbleFeedback(
                    packet,
                    slot.SessionToken,
                    ++slot.OutboundSequence,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000L,
                    e.LargeMotor,
                    e.SmallMotor);
            }
            snapshot = ToSnapshotLocked(slot);
        }

        if (ep is not null && packet is not null)
        {
            OutboundUdpPacketReady?.Invoke(ep, packet);
        }
        if (snapshot is not null)
        {
            SlotChanged?.Invoke(snapshot);
        }
    }

    private void NeutralizeAndDisconnectSlotLocked(
        SlotContext slot,
        SlotConnectionStatus newStatus,
        string note,
        bool clearDeviceIdentity)
    {
        // Send zeroed rumble stop packet if client endpoint is known
        if (slot.LastUdpEndPoint is not null && slot.SessionToken != 0)
        {
            byte[] stopRumble = new byte[NexusProtocolV1.RumbleFeedbackPacketSize];
            NexusProtocolV1.WriteRumbleFeedback(stopRumble, slot.SessionToken, ++slot.OutboundSequence, 0L, 0, 0);
            OutboundUdpPacketReady?.Invoke(slot.LastUdpEndPoint, stopRumble);
        }

        slot.CurrentState = Xbox360ReportState.Neutral;
        slot.LastLargeMotor = 0;
        slot.LastSmallMotor = 0;
        slot.SessionToken = 0;
        slot.Status = newStatus;
        slot.PacketsPerSecond = 0;
        slot.VirtualGamepadNote = note;
        ReleaseSlotDeviceLocked(slot);

        if (clearDeviceIdentity)
        {
            slot.DeviceId = string.Empty;
            slot.DeviceModel = string.Empty;
            slot.CustomAlias = string.Empty;
            slot.RemoteIp = string.Empty;
            slot.LastUdpEndPoint = null;
            slot.IsPairedDevice = false;
            slot.LastSuccessfulCommunicationUtc = null;
            slot.LastErrorMessage = string.Empty;
            slot.PacketsReceived = 0;
            slot.StalePacketsRejected = 0;
            slot.EstimatedPacketsLost = 0;
            slot.LastInputSequence = 0;
        }
    }

    private void ReleaseSlotDeviceLocked(SlotContext slot)
    {
        if (slot.VirtualDevice is null)
        {
            return;
        }

        slot.VirtualDevice.RumbleReceived -= OnDeviceRumbleReceived;
        try
        {
            slot.VirtualDevice.ResetToNeutral();
            slot.VirtualDevice.Disconnect();
        }
        catch
        {
        }
        finally
        {
            slot.VirtualDevice.Dispose();
            slot.VirtualDevice = null;
        }
    }

    private static void UpdateThroughputLocked(SlotContext slot, DateTime now)
    {
        slot.WindowPacketCount++;
        double elapsedSec = (now - slot.WindowStartUtc).TotalSeconds;
        if (elapsedSec >= 0.5)
        {
            slot.PacketsPerSecond = slot.WindowPacketCount / elapsedSec;
            slot.WindowPacketCount = 0;
            slot.WindowStartUtc = now;
        }
    }

    private static string EffectiveNameLocked(SlotContext slot)
    {
        if (!string.IsNullOrWhiteSpace(slot.CustomAlias)) return slot.CustomAlias;
        if (!string.IsNullOrWhiteSpace(slot.DeviceModel)) return slot.DeviceModel;
        return "Available Slot";
    }

    private static ControllerSlotSnapshot ToSnapshotLocked(SlotContext slot) =>
        new(
            slot.SlotIndex,
            slot.Status,
            slot.DeviceId,
            slot.DeviceModel,
            EffectiveNameLocked(slot),
            slot.RemoteIp,
            slot.IsPairedDevice,
            slot.VirtualDevice is { IsConnected: true },
            slot.VirtualGamepadNote,
            slot.CurrentState,
            slot.LastInputSequence,
            slot.PacketsReceived,
            slot.StalePacketsRejected,
            slot.EstimatedPacketsLost,
            slot.PacketsPerSecond,
            slot.LastLargeMotor,
            slot.LastSmallMotor,
            slot.ConnectedUtc,
            slot.LastPacketUtc,
            slot.LastSuccessfulCommunicationUtc,
            slot.LastErrorMessage);

    private void LogInvalidPacketThrottled(string message)
    {
        DateTime now = _utcNow();
        if ((now - _lastInvalidPacketLogUtc).TotalSeconds >= 2.0)
        {
            _lastInvalidPacketLogUtc = now;
            _log.Warn("UdpInput", message);
        }
    }

    private static ulong GenerateNonZeroToken()
    {
        Span<byte> bytes = stackalloc byte[8];
        ulong token;
        do
        {
            RandomNumberGenerator.Fill(bytes);
            token = BinaryPrimitives.ReadUInt64LittleEndian(bytes) & 0x7FFF_FFFF_FFFF_FFFFUL;
        } while (token == 0);
        return token;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watchdogTimer?.Dispose();

        lock (_gate)
        {
            foreach (var slot in _slots)
            {
                NeutralizeAndDisconnectSlotLocked(slot, SlotConnectionStatus.Disconnected, "Host shutdown", clearDeviceIdentity: false);
            }
        }
    }
}
