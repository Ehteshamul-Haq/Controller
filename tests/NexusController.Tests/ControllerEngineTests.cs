using System.Net;
using NexusController.Core.Diagnostics;
using NexusController.Core.Engine;
using NexusController.Core.Protocol;
using NexusController.Core.Security;
using NexusController.Core.VirtualGamepad;
using Xunit;

namespace NexusController.Tests;

internal sealed class FakeXbox360Device(int slotIndex) : IVirtualXbox360Device
{
    public int SlotIndex { get; } = slotIndex;
    public bool IsConnected { get; private set; }
    public Xbox360ReportState LastReport { get; private set; } = Xbox360ReportState.Neutral;
    public int ResetCount { get; private set; }
    public int DisconnectCount { get; private set; }

#pragma warning disable CS0067
    public event EventHandler<RumbleFeedbackEventArgs>? RumbleReceived;
#pragma warning restore CS0067

    public void Connect() => IsConnected = true;

    public void Disconnect()
    {
        IsConnected = false;
        DisconnectCount++;
    }

    public void SubmitReport(in Xbox360ReportState state) => LastReport = state;

    public void ResetToNeutral()
    {
        LastReport = Xbox360ReportState.Neutral;
        ResetCount++;
    }

    public void Dispose() => IsConnected = false;
}

internal sealed class FakeGamepadProvider(bool available) : IVirtualGamepadProvider
{
    public List<FakeXbox360Device> CreatedDevices { get; } = new();
    public string ProviderId => "fake";
    public string DisplayName => "Fake Test Provider";
    public string LicenseSummary => "Test";

    public VirtualGamepadAvailability CheckAvailability() => available
        ? new VirtualGamepadAvailability(VirtualGamepadDriverStatus.Available, ProviderId, DisplayName, "1.0", LicenseSummary, "Ready", "None")
        : new VirtualGamepadAvailability(VirtualGamepadDriverStatus.DriverNotInstalled, ProviderId, DisplayName, "None", LicenseSummary, "Missing driver", "Install driver");

    public IVirtualXbox360Device CreateXbox360Device(int slotIndex)
    {
        var dev = new FakeXbox360Device(slotIndex);
        CreatedDevices.Add(dev);
        return dev;
    }

    public void Dispose() { }
}

internal sealed class InMemoryTrustStore : ITrustedDeviceStore
{
    private readonly Dictionary<string, TrustedDeviceRecord> _items = new();
    public IReadOnlyList<TrustedDeviceRecord> GetAll() => _items.Values.ToList();
    public bool IsTrusted(string deviceId) => _items.ContainsKey(deviceId);
    public string? GetAlias(string deviceId) => _items.TryGetValue(deviceId, out var r) ? r.CustomAlias : null;
    public void TrustOrUpdate(string deviceId, string deviceName) =>
        _items[deviceId] = new TrustedDeviceRecord { DeviceId = deviceId, DeviceName = deviceName, FirstPairedUtc = DateTime.UtcNow, LastSeenUtc = DateTime.UtcNow };
    public bool Rename(string deviceId, string newAlias)
    {
        if (!_items.TryGetValue(deviceId, out var r)) return false;
        _items[deviceId] = r with { CustomAlias = newAlias };
        return true;
    }
    public bool Revoke(string deviceId) => _items.Remove(deviceId);
}

public class ControllerEngineTests
{
    [Fact]
    public void WatchdogTimeout_AutomaticallyReleasesHeldButtonsAndDisconnects()
    {
        DateTime now = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var provider = new FakeGamepadProvider(available: true);
        using var engine = new ControllerEngine(provider, new InMemoryTrustStore(), new DiagnosticLog(), enableBackgroundWatchdog: false, () => now);
        engine.TimeoutMs = 500;

        var reg = engine.RegisterSession("phone-1", "Pixel 8", "192.168.1.50", rememberDevice: true);
        Assert.True(reg.Accepted);
        Assert.True(reg.IsVirtualGamepadActive);
        var fakeDev = provider.CreatedDevices.Single();

        // Send held A button + full stick + trigger
        byte[] pkt = new byte[NexusProtocolV1.InputStatePacketSize];
        var input = new InputStatePacket(
            new PacketHeader(1, NexusPacketType.InputState, 0, reg.SessionToken, 1, 1000),
            ControllerButtons.A | ControllerButtons.RightShoulder,
            0, 65535, 32767, -32768, 0, 0);
        NexusProtocolV1.WriteInputState(pkt, in input);

        Span<byte> pong = stackalloc byte[NexusProtocolV1.HeartbeatPongPacketSize];
        Assert.True(engine.ProcessUdpPacket(pkt, new IPEndPoint(IPAddress.Loopback, 50000), pong, out _));
        Assert.True(fakeDev.LastReport.Buttons.HasFlag(ControllerButtons.A));
        Assert.Equal(255, fakeDev.LastReport.RightTrigger);

        // Verify rename and reconnect actions work cleanly
        Assert.True(engine.RenameSlotDevice(0, "My Gaming Phone"));
        Assert.Equal("My Gaming Phone", engine.GetSlotSnapshots()[0].DisplayName);

        // Advance time past 500ms timeout
        now = now.AddMilliseconds(600);
        int timedOut = engine.RunWatchdogTick(now);

        Assert.Equal(1, timedOut);
        Assert.Equal(Xbox360ReportState.Neutral, fakeDev.LastReport);
        Assert.False(fakeDev.IsConnected);
        Assert.Equal(SlotConnectionStatus.TimedOut, engine.GetSlotSnapshots()[0].Status);
        Assert.True(engine.RequestReconnect(0));
        Assert.Equal(SlotConnectionStatus.Reconnecting, engine.GetSlotSnapshots()[0].Status);
    }

    [Fact]
    public void StaleAndUnauthenticatedPackets_AreRejected()
    {
        var provider = new FakeGamepadProvider(available: true);
        using var engine = new ControllerEngine(provider, new InMemoryTrustStore(), new DiagnosticLog(), enableBackgroundWatchdog: false);
        var reg = engine.RegisterSession("phone-1", "Pixel", "127.0.0.1", false);
        var dev = provider.CreatedDevices.Single();

        Span<byte> pong = stackalloc byte[NexusProtocolV1.HeartbeatPongPacketSize];
        byte[] pkt = new byte[NexusProtocolV1.InputStatePacketSize];
        var ep = new IPEndPoint(IPAddress.Loopback, 50001);

        // Wrong session token rejected
        var wrongToken = new InputStatePacket(new PacketHeader(1, NexusPacketType.InputState, 0, 999999UL, 1, 100), ControllerButtons.X, 0, 0, 0, 0, 0, 0);
        NexusProtocolV1.WriteInputState(pkt, in wrongToken);
        Assert.False(engine.ProcessUdpPacket(pkt, ep, pong, out _));

        // Seq 10 accepted
        var seq10 = new InputStatePacket(new PacketHeader(1, NexusPacketType.InputState, 0, reg.SessionToken, 10, 200), ControllerButtons.A, 0, 0, 0, 0, 0, 0);
        NexusProtocolV1.WriteInputState(pkt, in seq10);
        Assert.True(engine.ProcessUdpPacket(pkt, ep, pong, out _));
        Assert.Equal(ControllerButtons.A, dev.LastReport.Buttons);

        // Stale seq 9 rejected; state stays A, not B
        var seq9 = new InputStatePacket(new PacketHeader(1, NexusPacketType.InputState, 0, reg.SessionToken, 9, 250), ControllerButtons.B, 0, 0, 0, 0, 0, 0);
        NexusProtocolV1.WriteInputState(pkt, in seq9);
        Assert.False(engine.ProcessUdpPacket(pkt, ep, pong, out _));
        Assert.Equal(ControllerButtons.A, dev.LastReport.Buttons);
        Assert.Equal(1, engine.GetSlotSnapshots()[0].StalePacketsRejected);
    }

    [Fact]
    public void MultipleDevices_AssignsUpToFourSlotsAndRejectsFifth()
    {
        var provider = new FakeGamepadProvider(available: true);
        using var engine = new ControllerEngine(provider, new InMemoryTrustStore(), new DiagnosticLog(), enableBackgroundWatchdog: false);

        for (int i = 0; i < 4; i++)
        {
            var r = engine.RegisterSession($"dev-{i}", $"Phone {i}", "192.168.1.10", false);
            Assert.True(r.Accepted);
            Assert.Equal(i, r.AssignedSlot);
        }

        var fifth = engine.RegisterSession("dev-4", "Phone 4", "192.168.1.14", false);
        Assert.False(fifth.Accepted);
        Assert.Equal(-1, fifth.AssignedSlot);
    }

    [Fact]
    public void MissingDriver_DoesNotFakeEmulation()
    {
        var provider = new FakeGamepadProvider(available: false);
        using var engine = new ControllerEngine(provider, new InMemoryTrustStore(), new DiagnosticLog(), enableBackgroundWatchdog: false);

        var reg = engine.RegisterSession("dev-1", "Phone", "127.0.0.1", false);
        Assert.True(reg.Accepted);
        Assert.False(reg.IsVirtualGamepadActive);
        Assert.Empty(provider.CreatedDevices);
        Assert.False(engine.GetSlotSnapshots()[0].IsVirtualGamepadActive);
    }

    [Fact]
    public void GeneratedSessionToken_AlwaysFitsSigned64BitRangeForJsonInteroperability()
    {
        var provider = new FakeGamepadProvider(available: true);
        using var engine = new ControllerEngine(provider, new InMemoryTrustStore(), new DiagnosticLog(), enableBackgroundWatchdog: false);

        for (int i = 0; i < 40; i++)
        {
            var reg = engine.RegisterSession($"dev-{i % 4}", "Phone", "127.0.0.1", false);
            Assert.True(reg.Accepted);
            Assert.InRange(reg.SessionToken, 1UL, (ulong)long.MaxValue);
        }
    }
}
