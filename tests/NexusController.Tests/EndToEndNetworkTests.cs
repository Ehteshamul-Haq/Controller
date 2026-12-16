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

public class EndToEndNetworkTests
{
    [Fact]
    public async Task DiscoveryPairingAndUdpInput_RoundTripOverLocalhost()
    {
        string tempTrustPath = Path.Combine(Path.GetTempPath(), $"nexus_trust_{Guid.NewGuid():N}.json");
        try
        {
            var log = new DiagnosticLog();
            var pinManager = new PairingPinManager();
            var trustStore = new JsonTrustedDeviceStore(tempTrustPath);
            var provider = new FakeGamepadProvider(available: true);

            using var engine = new ControllerEngine(provider, trustStore, log, enableBackgroundWatchdog: false);
            await using var host = new NexusNetworkHost(engine, pinManager, trustStore, log);
            host.Start(discoveryPort: 0, pairingTcpPort: 0, inputUdpPort: 0);

            // 1. UDP Discovery
            using (var discClient = new UdpClient())
            {
                byte[] reqBytes = JsonSerializer.SerializeToUtf8Bytes(new DiscoveryRequestMessage
                {
                    DeviceId = "android-test-1",
                    DeviceName = "Test Pixel"
                });
                await discClient.SendAsync(reqBytes, reqBytes.Length, new IPEndPoint(IPAddress.Loopback, host.DiscoveryPort));
                var resp = await discClient.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(2));
                var discResp = JsonSerializer.Deserialize<DiscoveryResponseMessage>(resp.Buffer);
                Assert.NotNull(discResp);
                Assert.Equal(host.PairingTcpPort, discResp!.TcpPort);
                Assert.Equal(host.InputUdpPort, discResp.UdpPort);
                Assert.True(discResp.RequiresPin);
            }

            // 2. TCP Pairing: Invalid PIN fails, Valid PIN succeeds
            PairResponseMessage pairOk;
            using (var tcpFail = new TcpClient())
            {
                await tcpFail.ConnectAsync(IPAddress.Loopback, host.PairingTcpPort);
                using var stream = tcpFail.GetStream();
                await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairRequestMessage
                {
                    DeviceId = "android-test-1",
                    DeviceName = "Test Pixel",
                    PinCode = "000000",
                    RememberDevice = true
                }, CancellationToken.None);
                var rejected = await TcpFrameCodec.ReadJsonFrameAsync<PairResponseMessage>(stream, CancellationToken.None);
                Assert.NotNull(rejected);
                Assert.False(rejected!.Accepted);
            }

            using (var tcpOk = new TcpClient())
            {
                await tcpOk.ConnectAsync(IPAddress.Loopback, host.PairingTcpPort);
                using var stream = tcpOk.GetStream();
                await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairRequestMessage
                {
                    DeviceId = "android-test-1",
                    DeviceName = "Test Pixel",
                    PinCode = pinManager.CurrentPin,
                    RememberDevice = true
                }, CancellationToken.None);
                pairOk = (await TcpFrameCodec.ReadJsonFrameAsync<PairResponseMessage>(stream, CancellationToken.None))!;
                Assert.True(pairOk.Accepted);
                Assert.NotEqual(0UL, pairOk.SessionToken);
                Assert.Equal(0, pairOk.AssignedSlot);
            }

            Assert.True(trustStore.IsTrusted("android-test-1"));

            // 3. Real UDP InputState + HeartbeatPing -> HeartbeatPong
            using (var udpClient = new UdpClient())
            {
                var input = new InputStatePacket(
                    new PacketHeader(1, NexusPacketType.InputState, 0, pairOk.SessionToken, 1, 123456),
                    ControllerButtons.Y | ControllerButtons.LeftThumb,
                    16384, 32768, 12000, -12000, 5000, 6000);
                byte[] inputBytes = new byte[NexusProtocolV1.InputStatePacketSize];
                NexusProtocolV1.WriteInputState(inputBytes, in input);
                await udpClient.SendAsync(inputBytes, inputBytes.Length, new IPEndPoint(IPAddress.Loopback, host.InputUdpPort));

                byte[] pingBytes = new byte[NexusProtocolV1.HeartbeatPingPacketSize];
                NexusProtocolV1.WriteHeartbeatPing(pingBytes, pairOk.SessionToken, 2, 777777L);
                await udpClient.SendAsync(pingBytes, pingBytes.Length, new IPEndPoint(IPAddress.Loopback, host.InputUdpPort));

                var pongDatagram = await udpClient.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(2));
                Assert.True(NexusProtocolV1.TryReadHeartbeatPong(pongDatagram.Buffer, out var pong));
                Assert.Equal(777777L, pong.Header.TimestampUs);
            }

            var slot0 = engine.GetSlotSnapshots()[0];
            Assert.Equal(SlotConnectionStatus.Connected, slot0.Status);
            Assert.Equal(ControllerButtons.Y | ControllerButtons.LeftThumb, slot0.CurrentState.Buttons);
            Assert.Equal((short)12000, slot0.CurrentState.LeftStickX);
            Assert.Equal((short)-12000, slot0.CurrentState.LeftStickY);
        }
        finally
        {
            if (File.Exists(tempTrustPath))
            {
                File.Delete(tempTrustPath);
            }
        }
    }
}
