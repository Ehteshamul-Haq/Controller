using NexusController.Core.Protocol;

namespace NexusController.Core.VirtualGamepad;

public enum VirtualGamepadDriverStatus
{
    Available,
    DriverNotInstalled,
    DriverServiceStopped,
    UnsupportedOs,
    Error
}

public sealed record VirtualGamepadAvailability(
    VirtualGamepadDriverStatus Status,
    string ProviderId,
    string DisplayName,
    string DriverVersion,
    string LicenseSummary,
    string DiagnosticMessage,
    string RemediationGuidance)
{
    public bool IsAvailable => Status == VirtualGamepadDriverStatus.Available;
}

public readonly record struct Xbox360ReportState(
    ControllerButtons Buttons,
    byte LeftTrigger,
    byte RightTrigger,
    short LeftStickX,
    short LeftStickY,
    short RightStickX,
    short RightStickY)
{
    public static Xbox360ReportState Neutral => new(ControllerButtons.None, 0, 0, 0, 0, 0, 0);

    public static Xbox360ReportState FromInputPacket(in InputStatePacket packet) =>
        new(
            packet.Buttons,
            (byte)(packet.LeftTrigger >> 8),
            (byte)(packet.RightTrigger >> 8),
            packet.LeftStickX,
            packet.LeftStickY,
            packet.RightStickX,
            packet.RightStickY);
}

public sealed class RumbleFeedbackEventArgs(int slotIndex, byte largeMotor, byte smallMotor) : EventArgs
{
    public int SlotIndex { get; } = slotIndex;
    public byte LargeMotor { get; } = largeMotor;
    public byte SmallMotor { get; } = smallMotor;
}

public interface IVirtualXbox360Device : IDisposable
{
    int SlotIndex { get; }
    bool IsConnected { get; }

    void Connect();
    void Disconnect();
    void SubmitReport(in Xbox360ReportState state);
    void ResetToNeutral();

    event EventHandler<RumbleFeedbackEventArgs>? RumbleReceived;
}

public interface IVirtualGamepadProvider : IDisposable
{
    string ProviderId { get; }
    string DisplayName { get; }
    string LicenseSummary { get; }

    VirtualGamepadAvailability CheckAvailability();
    IVirtualXbox360Device CreateXbox360Device(int slotIndex);
}
