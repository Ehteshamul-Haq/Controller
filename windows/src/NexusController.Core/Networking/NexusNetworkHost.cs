using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NexusController.Core.Diagnostics;
using NexusController.Core.Engine;
using NexusController.Core.Protocol;
using NexusController.Core.Security;

namespace NexusController.Core.Networking;

public sealed class NexusNetworkHost : IAsyncDisposable
{
    private readonly ControllerEngine _engine;
    private readonly PairingPinManager _pinManager;
    private readonly QrPairingTokenManager _qrManager;
    private readonly ITrustedDeviceStore _trustedDevices;
    private readonly DiagnosticLog _log;
    private readonly string _hostId = Guid.NewGuid().ToString("N");

    public string HostId => _hostId;
    public QrPairingTokenManager QrTokenManager => _qrManager;

    private UdpClient? _discoveryUdp;
    private TcpListener? _pairingTcp;
    private UdpClient? _inputUdp;

    private CancellationTokenSource? _cts;
    private Task? _discoveryTask;
    private Task? _pairingTask;
    private Task? _inputTask;

    public int DiscoveryPort { get; private set; }
    public int PairingTcpPort { get; private set; }
    public int InputUdpPort { get; private set; }
    public bool IsRunning { get; private set; }

    public event Action? TrustedDevicesChanged;

    public NexusNetworkHost(
        ControllerEngine engine,
        PairingPinManager pinManager,
        ITrustedDeviceStore trustedDevices,
        DiagnosticLog log,
        QrPairingTokenManager? qrManager = null)
    {
        _engine = engine;
        _pinManager = pinManager;
        _qrManager = qrManager ?? new QrPairingTokenManager();
        _trustedDevices = trustedDevices;
        _log = log;
        _engine.OutboundUdpPacketReady += OnOutboundUdpPacketReady;
    }

    private void OnOutboundUdpPacketReady(IPEndPoint target, byte[] payload)
    {
        var udp = _inputUdp;
        if (!IsRunning || udp is null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await udp.SendAsync(payload, payload.Length, target).ConfigureAwait(false);
            }
            catch
            {
            }
        });
    }

    public void Start(
        int discoveryPort = NexusProtocolV1.DefaultDiscoveryPort,
        int pairingTcpPort = NexusProtocolV1.DefaultPairingTcpPort,
        int inputUdpPort = NexusProtocolV1.DefaultInputUdpPort)
    {
        if (IsRunning)
        {
            return;
        }

        _cts = new CancellationTokenSource();

        _discoveryUdp = new UdpClient(new IPEndPoint(IPAddress.Any, discoveryPort));
        _discoveryUdp.EnableBroadcast = true;
        DisableUdpConnReset(_discoveryUdp);
        DiscoveryPort = ((IPEndPoint)_discoveryUdp.Client.LocalEndPoint!).Port;

        _pairingTcp = new TcpListener(IPAddress.Any, pairingTcpPort);
        _pairingTcp.Start();
        PairingTcpPort = ((IPEndPoint)_pairingTcp.LocalEndpoint).Port;

        _inputUdp = new UdpClient(new IPEndPoint(IPAddress.Any, inputUdpPort));
        DisableUdpConnReset(_inputUdp);
        InputUdpPort = ((IPEndPoint)_inputUdp.Client.LocalEndPoint!).Port;

        IsRunning = true;

        _discoveryTask = Task.Run(() => RunDiscoveryLoopAsync(_cts.Token));
        _pairingTask = Task.Run(() => RunPairingAcceptLoopAsync(_cts.Token));
        _inputTask = Task.Run(() => RunUdpInputLoopAsync(_cts.Token));

        _log.Info("Network", $"Host listening — Discovery UDP:{DiscoveryPort}, Pairing TCP:{PairingTcpPort}, Input UDP:{InputUdpPort}");
    }

    public static IReadOnlyList<string> GetLocalIpv4Addresses()
    {
        var addresses = new List<string>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (var unicast in ni.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    addresses.Add(unicast.Address.ToString());
                }
            }
        }
        return addresses;
    }

    private async Task RunDiscoveryLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _discoveryUdp is not null)
        {
            try
            {
                var received = await _discoveryUdp.ReceiveAsync(ct).ConfigureAwait(false);
                var req = JsonSerializer.Deserialize<DiscoveryRequestMessage>(received.Buffer);
                if (req is null || req.Magic != "NEXUS_DISCOVER_V1" || req.Type != "DISCOVER_REQUEST")
                {
                    continue;
                }

                var response = new DiscoveryResponseMessage
                {
                    HostId = _hostId,
                    MachineName = Environment.MachineName,
                    TcpPort = PairingTcpPort,
                    UdpPort = InputUdpPort,
                    RequiresPin = !_trustedDevices.IsTrusted(req.DeviceId),
                    ActiveSlots = _engine.GetActiveSlotCount(),
                    MaxSlots = ControllerEngine.MaxSlots
                };

                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(response);
                await _discoveryUdp.SendAsync(bytes, bytes.Length, received.RemoteEndPoint).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.Warn("Discovery", $"Discovery loop error: {ex.Message}");
            }
        }
    }

    private async Task RunPairingAcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _pairingTcp is not null)
        {
            try
            {
                var client = await _pairingTcp.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandlePairingClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.Warn("Pairing", $"TCP accept error: {ex.Message}");
            }
        }
    }

    private async Task HandlePairingClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;
                using var stream = client.GetStream();

                var request = await TcpFrameCodec.ReadJsonFrameAsync<PairRequestMessage>(stream, ct).ConfigureAwait(false);
                if (request is null || request.Type != "PAIR_REQUEST")
                {
                    return;
                }

                if (request.ProtocolVersion != NexusProtocolV1.ProtocolVersion)
                {
                    await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairResponseMessage
                    {
                        Accepted = false,
                        Reason = $"Unsupported protocol version {request.ProtocolVersion} (server expects {NexusProtocolV1.ProtocolVersion})."
                    }, ct).ConfigureAwait(false);
                    return;
                }

                bool alreadyTrusted = _trustedDevices.IsTrusted(request.DeviceId);
                bool pinValid = _pinManager.Validate(request.PinCode);
                bool hasQrToken = !string.IsNullOrWhiteSpace(request.QrToken);
                var qrStatus = hasQrToken ? _qrManager.Validate(request.QrToken) : QrTokenValidationStatus.Missing;
                bool qrValid = qrStatus == QrTokenValidationStatus.Valid;

                if (!alreadyTrusted && !pinValid && !qrValid)
                {
                    string remoteIp = ((IPEndPoint?)client.Client.RemoteEndPoint)?.Address.ToString() ?? "unknown";
                    string rejectReason = qrStatus == QrTokenValidationStatus.Expired
                        ? "QR pairing token expired. Regenerate QR code on PC."
                        : hasQrToken
                            ? "Invalid QR pairing token. Regenerate QR code on PC."
                            : "Invalid pairing PIN.";

                    _engine.NotifyIncomingPairingState(request.DeviceId, request.DeviceName, remoteIp, SlotConnectionStatus.PairingRequired, rejectReason);
                    _log.Warn("Pairing", $"Rejected pairing from {request.DeviceName} ({remoteIp}): {rejectReason}");
                    await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairResponseMessage
                    {
                        Accepted = false,
                        Reason = rejectReason
                    }, ct).ConfigureAwait(false);
                    return;
                }

                string ip = ((IPEndPoint?)client.Client.RemoteEndPoint)?.Address.ToString() ?? "unknown";
                var reg = _engine.RegisterSession(request.DeviceId, request.DeviceName, ip, request.RememberDevice || alreadyTrusted);

                if (!reg.Accepted)
                {
                    await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairResponseMessage
                    {
                        Accepted = false,
                        Reason = reg.Reason
                    }, ct).ConfigureAwait(false);
                    return;
                }

                TrustedDevicesChanged?.Invoke();

                await TcpFrameCodec.WriteJsonFrameAsync(stream, new PairResponseMessage
                {
                    Accepted = true,
                    Reason = reg.IsVirtualGamepadActive
                        ? "Paired with virtual Xbox 360 controller active"
                        : "Paired (Input Monitor active; virtual gamepad driver unavailable)",
                    SessionToken = reg.SessionToken,
                    AssignedSlot = reg.AssignedSlot,
                    UdpPort = InputUdpPort,
                    HeartbeatIntervalMs = 200,
                    TimeoutMs = _engine.TimeoutMs
                }, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.Warn("Pairing", $"Pairing client error: {ex.Message}");
            }
        }
    }

    private static void DisableUdpConnReset(UdpClient udp)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        try
        {
            const int SioUdpConnReset = -1744830452;
            udp.Client.IOControl((IOControlCode)SioUdpConnReset, [0], null);
        }
        catch
        {
            // Ignore on platforms/sockets that do not support SIO_UDP_CONNRESET.
        }
    }

    private async Task RunUdpInputLoopAsync(CancellationToken ct)
    {
        byte[] pongBuffer = new byte[NexusProtocolV1.HeartbeatPongPacketSize];

        while (!ct.IsCancellationRequested && _inputUdp is not null)
        {
            try
            {
                var received = await _inputUdp.ReceiveAsync(ct).ConfigureAwait(false);
                if (_engine.ProcessUdpPacket(received.Buffer, received.RemoteEndPoint, pongBuffer, out int pongBytes) &&
                    pongBytes > 0)
                {
                    await _inputUdp.SendAsync(pongBuffer, pongBytes, received.RemoteEndPoint).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.Warn("UdpInput", $"UDP receive error: {ex.Message}");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!IsRunning)
        {
            return;
        }

        _engine.OutboundUdpPacketReady -= OnOutboundUdpPacketReady;
        IsRunning = false;
        _cts?.Cancel();

        _discoveryUdp?.Close();
        _discoveryUdp?.Dispose();
        _pairingTcp?.Stop();
        _inputUdp?.Close();
        _inputUdp?.Dispose();

        var tasks = new[] { _discoveryTask, _pairingTask, _inputTask }.Where(t => t is not null).Cast<Task>().ToArray();
        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch
        {
            // Ignore shutdown cancellation noise.
        }

        _cts?.Dispose();
    }
}
