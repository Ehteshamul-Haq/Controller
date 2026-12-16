using NexusController.Core.Protocol;
using NexusController.Core.VirtualGamepad;
using Xunit;

namespace NexusController.Tests;

public class ProtocolV1Tests
{
    [Fact]
    public void InputState_RoundTrip_MatchesSharedVector()
    {
        var original = new InputStatePacket(
            new PacketHeader(
                NexusProtocolV1.ProtocolVersion,
                NexusPacketType.InputState,
                0,
                1234567890123456789UL,
                42u,
                9876543210L),
            ControllerButtons.A | ControllerButtons.LeftShoulder | ControllerButtons.DPadUp,
            32768,
            65535,
            -16384,
            24576,
            1000,
            -2000);

        Span<byte> buffer = stackalloc byte[NexusProtocolV1.InputStatePacketSize];
        int written = NexusProtocolV1.WriteInputState(buffer, in original);

        Assert.Equal(44, written);
        Assert.Equal((ushort)4353, (ushort)original.Buttons);
        Assert.True(NexusProtocolV1.TryReadInputState(buffer, out var parsed));
        Assert.Equal(original, parsed);

        var xboxReport = Xbox360ReportState.FromInputPacket(in parsed);
        Assert.Equal(128, xboxReport.LeftTrigger);
        Assert.Equal(255, xboxReport.RightTrigger);
        Assert.Equal((short)-16384, xboxReport.LeftStickX);
        Assert.Equal((short)24576, xboxReport.LeftStickY);
    }

    [Fact]
    public void InputState_CorruptedByte_RejectedByCrc()
    {
        var packet = new InputStatePacket(
            new PacketHeader(1, NexusPacketType.InputState, 0, 999UL, 1u, 100L),
            ControllerButtons.B,
            0, 0, 0, 0, 0, 0);

        byte[] bytes = new byte[NexusProtocolV1.InputStatePacketSize];
        NexusProtocolV1.WriteInputState(bytes, in packet);

        bytes[28] ^= 0x01; // Flip a button bit without updating CRC
        Assert.False(NexusProtocolV1.TryReadInputState(bytes, out _));
    }

    [Fact]
    public void InputState_WrongVersion_Rejected()
    {
        var packet = new InputStatePacket(
            new PacketHeader(1, NexusPacketType.InputState, 0, 999UL, 1u, 100L),
            ControllerButtons.A,
            0, 0, 0, 0, 0, 0);

        byte[] bytes = new byte[NexusProtocolV1.InputStatePacketSize];
        NexusProtocolV1.WriteInputState(bytes, in packet);
        bytes[4] = 99; // Unsupported version

        Assert.False(NexusProtocolV1.TryReadInputState(bytes, out _));
    }

    [Theory]
    [InlineData(1u, 0u, true)]
    [InlineData(5u, 4u, true)]
    [InlineData(4u, 5u, false)]
    [InlineData(5u, 5u, false)]
    [InlineData(1u, uint.MaxValue, true)]
    [InlineData(uint.MaxValue, 1u, false)]
    public void IsSequenceNewer_HandlesMonotonicAndWrapAround(uint incoming, uint lastSeen, bool expected)
    {
        Assert.Equal(expected, NexusProtocolV1.IsSequenceNewer(incoming, lastSeen));
    }
}
