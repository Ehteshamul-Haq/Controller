using System.Buffers.Binary;

namespace NexusController.Core.Protocol;

public enum NexusPacketType : byte
{
    InputState = 0x10,
    HeartbeatPing = 0x11,
    HeartbeatPong = 0x12,
    RumbleFeedback = 0x13,
    Disconnect = 0x14,
    WakeReconnect = 0x15
}

public readonly record struct PacketHeader(
    byte ProtocolVersion,
    NexusPacketType PacketType,
    ushort Flags,
    ulong SessionToken,
    uint SequenceNumber,
    long TimestampUs);

public readonly record struct InputStatePacket(
    PacketHeader Header,
    ControllerButtons Buttons,
    ushort LeftTrigger,
    ushort RightTrigger,
    short LeftStickX,
    short LeftStickY,
    short RightStickX,
    short RightStickY);

public readonly record struct HeartbeatPongPacket(
    PacketHeader Header,
    long ServerTimestampUs);

public readonly record struct RumbleFeedbackPacket(
    PacketHeader Header,
    byte LargeMotor,
    byte SmallMotor);

/// <summary>
/// Zero-allocation binary codec for NEXUS Protocol v1 real-time UDP packets.
/// </summary>
public static class NexusProtocolV1
{
    public const byte ProtocolVersion = 1;
    public const int DefaultDiscoveryPort = 42810;
    public const int DefaultPairingTcpPort = 42811;
    public const int DefaultInputUdpPort = 42812;

    // ASCII "NXS1" in Little-Endian uint32: 0x31_53_58_4E
    public const uint MagicValue = 0x3153584E;

    public const int HeaderSize = 28;
    public const int InputStatePacketSize = 44;
    public const int HeartbeatPingPacketSize = 30;
    public const int HeartbeatPongPacketSize = 38;
    public const int RumbleFeedbackPacketSize = 32;
    public const int DisconnectPacketSize = 30;
    public const int WakeReconnectPacketSize = 30;

    public static bool TryValidateAndReadHeader(ReadOnlySpan<byte> buffer, out PacketHeader header)
    {
        header = default;
        if (buffer.Length < HeaderSize + 2)
        {
            return false;
        }

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(buffer[0..4]);
        if (magic != MagicValue)
        {
            return false;
        }

        byte version = buffer[4];
        if (version != ProtocolVersion)
        {
            return false;
        }

        int crcOffset = buffer.Length - 2;
        ushort expectedCrc = Crc16Ccitt.Compute(buffer[..crcOffset]);
        ushort actualCrc = BinaryPrimitives.ReadUInt16LittleEndian(buffer[crcOffset..]);
        if (expectedCrc != actualCrc)
        {
            return false;
        }

        var packetType = (NexusPacketType)buffer[5];
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(buffer[6..8]);
        ulong sessionToken = BinaryPrimitives.ReadUInt64LittleEndian(buffer[8..16]);
        uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(buffer[16..20]);
        long timestampUs = BinaryPrimitives.ReadInt64LittleEndian(buffer[20..28]);

        header = new PacketHeader(version, packetType, flags, sessionToken, sequence, timestampUs);
        return true;
    }

    public static bool TryReadInputState(ReadOnlySpan<byte> buffer, out InputStatePacket packet)
    {
        packet = default;
        if (buffer.Length != InputStatePacketSize)
        {
            return false;
        }

        if (!TryValidateAndReadHeader(buffer, out var header) || header.PacketType != NexusPacketType.InputState)
        {
            return false;
        }

        var buttons = (ControllerButtons)BinaryPrimitives.ReadUInt16LittleEndian(buffer[28..30]);
        ushort leftTrigger = BinaryPrimitives.ReadUInt16LittleEndian(buffer[30..32]);
        ushort rightTrigger = BinaryPrimitives.ReadUInt16LittleEndian(buffer[32..34]);
        short leftStickX = BinaryPrimitives.ReadInt16LittleEndian(buffer[34..36]);
        short leftStickY = BinaryPrimitives.ReadInt16LittleEndian(buffer[36..38]);
        short rightStickX = BinaryPrimitives.ReadInt16LittleEndian(buffer[38..40]);
        short rightStickY = BinaryPrimitives.ReadInt16LittleEndian(buffer[40..42]);

        packet = new InputStatePacket(
            header,
            buttons,
            leftTrigger,
            rightTrigger,
            leftStickX,
            leftStickY,
            rightStickX,
            rightStickY);
        return true;
    }

    public static bool TryReadHeartbeatPong(ReadOnlySpan<byte> buffer, out HeartbeatPongPacket packet)
    {
        packet = default;
        if (buffer.Length != HeartbeatPongPacketSize)
        {
            return false;
        }

        if (!TryValidateAndReadHeader(buffer, out var header) || header.PacketType != NexusPacketType.HeartbeatPong)
        {
            return false;
        }

        long serverTimestampUs = BinaryPrimitives.ReadInt64LittleEndian(buffer[28..36]);
        packet = new HeartbeatPongPacket(header, serverTimestampUs);
        return true;
    }

    public static int WriteInputState(Span<byte> destination, in InputStatePacket packet)
    {
        if (destination.Length < InputStatePacketSize)
        {
            throw new ArgumentException($"Destination buffer must be at least {InputStatePacketSize} bytes.", nameof(destination));
        }

        WriteHeader(destination, NexusPacketType.InputState, packet.Header.Flags, packet.Header.SessionToken, packet.Header.SequenceNumber, packet.Header.TimestampUs);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[28..30], (ushort)packet.Buttons);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[30..32], packet.LeftTrigger);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[32..34], packet.RightTrigger);
        BinaryPrimitives.WriteInt16LittleEndian(destination[34..36], packet.LeftStickX);
        BinaryPrimitives.WriteInt16LittleEndian(destination[36..38], packet.LeftStickY);
        BinaryPrimitives.WriteInt16LittleEndian(destination[38..40], packet.RightStickX);
        BinaryPrimitives.WriteInt16LittleEndian(destination[40..42], packet.RightStickY);

        ushort crc = Crc16Ccitt.Compute(destination[..42]);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[42..44], crc);
        return InputStatePacketSize;
    }

    public static int WriteHeartbeatPing(Span<byte> destination, ulong sessionToken, uint sequenceNumber, long clientTimestampUs)
    {
        if (destination.Length < HeartbeatPingPacketSize)
        {
            throw new ArgumentException($"Destination buffer must be at least {HeartbeatPingPacketSize} bytes.", nameof(destination));
        }

        WriteHeader(destination, NexusPacketType.HeartbeatPing, 0, sessionToken, sequenceNumber, clientTimestampUs);
        ushort crc = Crc16Ccitt.Compute(destination[..28]);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[28..30], crc);
        return HeartbeatPingPacketSize;
    }

    public static int WriteHeartbeatPong(Span<byte> destination, ulong sessionToken, uint sequenceNumber, long echoedClientTimestampUs, long serverTimestampUs)
    {
        if (destination.Length < HeartbeatPongPacketSize)
        {
            throw new ArgumentException($"Destination buffer must be at least {HeartbeatPongPacketSize} bytes.", nameof(destination));
        }

        WriteHeader(destination, NexusPacketType.HeartbeatPong, 0, sessionToken, sequenceNumber, echoedClientTimestampUs);
        BinaryPrimitives.WriteInt64LittleEndian(destination[28..36], serverTimestampUs);
        ushort crc = Crc16Ccitt.Compute(destination[..36]);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[36..38], crc);
        return HeartbeatPongPacketSize;
    }

    public static int WriteDisconnect(Span<byte> destination, ulong sessionToken, uint sequenceNumber, long timestampUs)
    {
        if (destination.Length < DisconnectPacketSize)
        {
            throw new ArgumentException($"Destination buffer must be at least {DisconnectPacketSize} bytes.", nameof(destination));
        }

        WriteHeader(destination, NexusPacketType.Disconnect, 0, sessionToken, sequenceNumber, timestampUs);
        ushort crc = Crc16Ccitt.Compute(destination[..28]);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[28..30], crc);
        return DisconnectPacketSize;
    }

    public static int WriteRumbleFeedback(Span<byte> destination, ulong sessionToken, uint sequenceNumber, long timestampUs, byte largeMotor, byte smallMotor)
    {
        if (destination.Length < RumbleFeedbackPacketSize)
        {
            throw new ArgumentException($"Destination buffer must be at least {RumbleFeedbackPacketSize} bytes.", nameof(destination));
        }

        WriteHeader(destination, NexusPacketType.RumbleFeedback, 0, sessionToken, sequenceNumber, timestampUs);
        destination[28] = largeMotor;
        destination[29] = smallMotor;
        ushort crc = Crc16Ccitt.Compute(destination[..30]);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[30..32], crc);
        return RumbleFeedbackPacketSize;
    }

    public static bool TryReadRumbleFeedback(ReadOnlySpan<byte> buffer, out RumbleFeedbackPacket packet)
    {
        packet = default;
        if (buffer.Length != RumbleFeedbackPacketSize)
        {
            return false;
        }

        if (!TryValidateAndReadHeader(buffer, out var header) || header.PacketType != NexusPacketType.RumbleFeedback)
        {
            return false;
        }

        packet = new RumbleFeedbackPacket(header, buffer[28], buffer[29]);
        return true;
    }

    public static int WriteWakeReconnect(Span<byte> destination, ulong sessionToken, uint sequenceNumber, long timestampUs)
    {
        if (destination.Length < WakeReconnectPacketSize)
        {
            throw new ArgumentException($"Destination buffer must be at least {WakeReconnectPacketSize} bytes.", nameof(destination));
        }

        WriteHeader(destination, NexusPacketType.WakeReconnect, 0, sessionToken, sequenceNumber, timestampUs);
        ushort crc = Crc16Ccitt.Compute(destination[..28]);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[28..30], crc);
        return WakeReconnectPacketSize;
    }

    /// <summary>
    /// Sequence comparison supporting uint32 wrap-around using RFC 1982 serial arithmetic.
    /// </summary>
    public static bool IsSequenceNewer(uint incoming, uint lastSeen)
    {
        if (lastSeen == 0 && incoming > 0)
        {
            return true;
        }

        return incoming != lastSeen && unchecked((int)(incoming - lastSeen)) > 0;
    }

    private static void WriteHeader(
        Span<byte> destination,
        NexusPacketType packetType,
        ushort flags,
        ulong sessionToken,
        uint sequenceNumber,
        long timestampUs)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination[0..4], MagicValue);
        destination[4] = ProtocolVersion;
        destination[5] = (byte)packetType;
        BinaryPrimitives.WriteUInt16LittleEndian(destination[6..8], flags);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[8..16], sessionToken);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[16..20], sequenceNumber);
        BinaryPrimitives.WriteInt64LittleEndian(destination[20..28], timestampUs);
    }
}
