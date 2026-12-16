using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using NexusController.Core.Diagnostics;
using NexusController.Core.Engine;
using NexusController.Core.Networking;
using NexusController.Core.Protocol;
using NexusController.Core.Security;
using Xunit;

namespace NexusController.Tests;

public class QrPairingTests
{
    [Fact]
    public void QrTokenManager_IssuesRankedIpsAndValidatesExpiryAndReplacement()
    {
        DateTime now = new(2026, 12, 16, 18, 0, 0, DateTimeKind.Utc);
        var manager = new QrPairingTokenManager(TimeSpan.FromSeconds(120), () => now);

        var first = manager.IssueNew(
            "host-1",
            "TEST-PC",
            ["192.168.56.1", "192.168.1.104", "127.0.0.1"],
            42811,
            42812,
            "Controller");

        Assert.Equal("192.168.1.104", first.Payload.PreferredIp);
        Assert.Equal("Controller", first.Payload.Product);
        Assert.Equal(QrTokenValidationStatus.Valid, manager.Validate(first.Token));
        Assert.Equal(QrTokenValidationStatus.Invalid, manager.Validate("tampered-token"));
        Assert.Equal(QrTokenValidationStatus.Missing, manager.Validate(""));

        // Regenerating QR immediately invalidates old token
        var second = manager.IssueNew("host-1", "TEST-PC", ["192.168.1.104"], 42811, 42812);
        Assert.Equal(QrTokenValidationStatus.Invalid, manager.Validate(first.Token));
        Assert.Equal(QrTokenValidationStatus.Valid, manager.Validate(second.Token));

        // Advancing time past 120s marks token Expired
        now = now.AddSeconds(125);
        Assert.Equal(QrTokenValidationStatus.Expired, manager.Validate(second.Token));
    }

    [Fact]
    public async Task TcpPairingWithQrToken_AcceptsValidAndRejectsExpiredOrInvalidWhilePreservingManualPin()
    {
        DateTime now = new(2026, 12, 16, 18, 0, 0, DateTimeKind.Utc);
        string trustPath = Path.Combine(Path.GetTempPath(), $"nxs_qr_trust_{Guid.NewGuid():N}.json");
        try
        {
            var log = new DiagnosticLog();
            var pinManager = new PairingPinManager();
            var qrManager = new QrPairingTokenManager(TimeSpan.FromSeconds(120), () => now);
            var trustStore = new JsonTrustedDeviceStore(trustPath);
            var provider = new FakeGamepadProvider(true);

            using var engine = new ControllerEngine(provider, trustStore, log, enableBackgroundWatchdog: false);
            await using var host = new NexusNetworkHost(engine, pinManager, trustStore, log, qrManager);
            host.Start(discoveryPort: 0, pairingTcpPort: 0, inputUdpPort: 0);

            var issued = qrManager.IssueNew(host.HostId, "TEST-PC", ["127.0.0.1"], host.PairingTcpPort, host.InputUdpPort);
            var parsed = JsonSerializer.Deserialize<QrPairingPayload>(issued.JsonPayload);
            Assert.NotNull(parsed);
            Assert.Equal(issued.Token, parsed!.QrToken);

            // 1. Invalid QR token is rejected
            using (var tcp = new TcpClient())
            {
                await tcp.ConnectAsync(IPAddress.Loopback, host.PairingTcpPort);
                using var stream = tcp.GetStream();
                await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairRequestMessage
                {
                    DeviceId = "qr-dev-invalid",
                    DeviceName = "Phone",
                    PinCode = "",
                    QrToken = "wrong-token"
                }, CancellationToken.None);
                var resp = await TcpFrameCodec.ReadJsonFrameAsync<PairResponseMessage>(stream, CancellationToken.None);
                Assert.NotNull(resp);
                Assert.False(resp!.Accepted);
                Assert.Contains("Invalid QR", resp.Reason);
            }

            // 2. Valid QR token pairs successfully with no PIN needed
            using (var tcp = new TcpClient())
            {
                await tcp.ConnectAsync(IPAddress.Loopback, host.PairingTcpPort);
                using var stream = tcp.GetStream();
                await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairRequestMessage
                {
                    DeviceId = "qr-dev-valid",
                    DeviceName = "Galaxy S24",
                    PinCode = "",
                    QrToken = parsed.QrToken,
                    RememberDevice = false
                }, CancellationToken.None);
                var resp = await TcpFrameCodec.ReadJsonFrameAsync<PairResponseMessage>(stream, CancellationToken.None);
                Assert.NotNull(resp);
                Assert.True(resp!.Accepted);
                Assert.NotEqual(0UL, resp.SessionToken);
            }

            // 3. Expired QR token is rejected cleanly
            now = now.AddSeconds(130);
            using (var tcp = new TcpClient())
            {
                await tcp.ConnectAsync(IPAddress.Loopback, host.PairingTcpPort);
                using var stream = tcp.GetStream();
                await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairRequestMessage
                {
                    DeviceId = "qr-dev-expired",
                    DeviceName = "Phone",
                    PinCode = "",
                    QrToken = parsed.QrToken
                }, CancellationToken.None);
                var resp = await TcpFrameCodec.ReadJsonFrameAsync<PairResponseMessage>(stream, CancellationToken.None);
                Assert.NotNull(resp);
                Assert.False(resp!.Accepted);
                Assert.Contains("expired", resp.Reason, StringComparison.OrdinalIgnoreCase);
            }

            // 4. Manual PIN pairing continues working even after QR token expired
            using (var tcp = new TcpClient())
            {
                await tcp.ConnectAsync(IPAddress.Loopback, host.PairingTcpPort);
                using var stream = tcp.GetStream();
                await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairRequestMessage
                {
                    DeviceId = "manual-pin-dev",
                    DeviceName = "Pixel Manual",
                    PinCode = pinManager.CurrentPin,
                    RememberDevice = true
                }, CancellationToken.None);
                var resp = await TcpFrameCodec.ReadJsonFrameAsync<PairResponseMessage>(stream, CancellationToken.None);
                Assert.NotNull(resp);
                Assert.True(resp!.Accepted);
                Assert.NotEqual(0UL, resp.SessionToken);
            }
        }
        finally
        {
            if (File.Exists(trustPath)) File.Delete(trustPath);
        }
    }
}
