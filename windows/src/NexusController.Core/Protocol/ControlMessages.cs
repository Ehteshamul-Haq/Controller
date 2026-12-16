using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NexusController.Core.Protocol;

public sealed record DiscoveryRequestMessage
{
    [JsonPropertyName("magic")]
    public string Magic { get; init; } = "NEXUS_DISCOVER_V1";

    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; init; } = NexusProtocolV1.ProtocolVersion;

    [JsonPropertyName("type")]
    public string Type { get; init; } = "DISCOVER_REQUEST";

    [JsonPropertyName("deviceId")]
    public string DeviceId { get; init; } = string.Empty;

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; init; } = string.Empty;
}

public sealed record DiscoveryResponseMessage
{
    [JsonPropertyName("magic")]
    public string Magic { get; init; } = "NEXUS_DISCOVER_V1";

    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; init; } = NexusProtocolV1.ProtocolVersion;

    [JsonPropertyName("type")]
    public string Type { get; init; } = "DISCOVER_RESPONSE";

    [JsonPropertyName("hostId")]
    public string HostId { get; init; } = string.Empty;

    [JsonPropertyName("machineName")]
    public string MachineName { get; init; } = string.Empty;

    [JsonPropertyName("tcpPort")]
    public int TcpPort { get; init; } = NexusProtocolV1.DefaultPairingTcpPort;

    [JsonPropertyName("udpPort")]
    public int UdpPort { get; init; } = NexusProtocolV1.DefaultInputUdpPort;

    [JsonPropertyName("requiresPin")]
    public bool RequiresPin { get; init; } = true;

    [JsonPropertyName("activeSlots")]
    public int ActiveSlots { get; init; }

    [JsonPropertyName("maxSlots")]
    public int MaxSlots { get; init; } = 4;
}

public sealed record PairRequestMessage
{
    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; init; } = NexusProtocolV1.ProtocolVersion;

    [JsonPropertyName("type")]
    public string Type { get; init; } = "PAIR_REQUEST";

    [JsonPropertyName("deviceId")]
    public string DeviceId { get; init; } = string.Empty;

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; init; } = string.Empty;

    [JsonPropertyName("appVersion")]
    public string AppVersion { get; init; } = "1.0.0";

    [JsonPropertyName("pinCode")]
    public string PinCode { get; init; } = string.Empty;

    [JsonPropertyName("qrToken")]
    public string? QrToken { get; init; }

    [JsonPropertyName("rememberDevice")]
    public bool RememberDevice { get; init; } = true;
}

public sealed record PairResponseMessage
{
    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; init; } = NexusProtocolV1.ProtocolVersion;

    [JsonPropertyName("type")]
    public string Type { get; init; } = "PAIR_RESPONSE";

    [JsonPropertyName("accepted")]
    public bool Accepted { get; init; }

    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;

    [JsonPropertyName("serverProtocolVersion")]
    public int ServerProtocolVersion { get; init; } = NexusProtocolV1.ProtocolVersion;

    [JsonPropertyName("sessionToken")]
    public ulong SessionToken { get; init; }

    [JsonPropertyName("assignedSlot")]
    public int AssignedSlot { get; init; } = -1;

    [JsonPropertyName("udpPort")]
    public int UdpPort { get; init; } = NexusProtocolV1.DefaultInputUdpPort;

    [JsonPropertyName("heartbeatIntervalMs")]
    public int HeartbeatIntervalMs { get; init; } = 200;

    [JsonPropertyName("timeoutMs")]
    public int TimeoutMs { get; init; } = 500;
}

public static class TcpFrameCodec
{
    public const int MaxFrameBytes = 65536;

    public static async Task WriteJsonFrameAsync<T>(NetworkStream stream, T payload, CancellationToken cancellationToken)
    {
        byte[] jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        if (jsonBytes.Length > MaxFrameBytes)
        {
            throw new InvalidOperationException($"Payload exceeds max TCP frame size ({MaxFrameBytes} bytes).");
        }

        byte[] lengthPrefix = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(lengthPrefix, (uint)jsonBytes.Length);
        await stream.WriteAsync(lengthPrefix, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(jsonBytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task<T?> ReadJsonFrameAsync<T>(NetworkStream stream, CancellationToken cancellationToken)
    {
        byte[] lengthPrefix = new byte[4];
        int read = await ReadExactAsync(stream, lengthPrefix, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return default;
        }

        uint length = BinaryPrimitives.ReadUInt32LittleEndian(lengthPrefix);
        if (length == 0 || length > MaxFrameBytes)
        {
            throw new InvalidDataException($"Invalid TCP frame length: {length}");
        }

        byte[] payload = new byte[length];
        await ReadExactAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(payload);
    }

    private static async Task<int> ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(totalRead), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                if (totalRead == 0)
                {
                    return 0;
                }
                throw new EndOfStreamException("Unexpected end of stream while reading framed message.");
            }
            totalRead += n;
        }
        return totalRead;
    }
}
