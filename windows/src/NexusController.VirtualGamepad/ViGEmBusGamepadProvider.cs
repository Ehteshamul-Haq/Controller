using System.ServiceProcess;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using NexusController.Core.Protocol;
using NexusController.Core.VirtualGamepad;

namespace NexusController.VirtualGamepad;

/// <summary>
/// Real Xbox 360 virtual gamepad provider backed by ViGEmBus (BSD-3-Clause driver, MIT .NET client).
/// Note: ViGEmBus is End-of-Life (archived Nov 2023); this provider sits behind IVirtualGamepadProvider
/// so future providers (e.g. VIIPER/usbip-win2) can be added without modifying the controller engine.
/// </summary>
public sealed class ViGEmBusGamepadProvider : IVirtualGamepadProvider
{
    private readonly object _gate = new();
    private ViGEmClient? _client;

    public string ProviderId => "vigembus";
    public string DisplayName => "ViGEmBus (Xbox 360 Emulation)";
    public string LicenseSummary => "Nefarius.ViGEm.Client: MIT | ViGEmBus Driver: BSD-3-Clause (EOL / Archived Nov 2023)";

    public VirtualGamepadAvailability CheckAvailability()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.UnsupportedOs,
                ProviderId,
                DisplayName,
                "N/A",
                LicenseSummary,
                "ViGEmBus is only supported on Windows 10/11.",
                "Run NEXUS Desktop on Windows 10 or Windows 11.");
        }

        try
        {
            using var sc = new ServiceController("ViGEmBus");
            ServiceControllerStatus status = sc.Status;
            if (status != ServiceControllerStatus.Running)
            {
                return new VirtualGamepadAvailability(
                    VirtualGamepadDriverStatus.DriverServiceStopped,
                    ProviderId,
                    DisplayName,
                    "Installed (Stopped)",
                    LicenseSummary,
                    $"ViGEmBus kernel service exists but its state is '{status}'.",
                    "Start the 'ViGEmBus' service or reboot Windows. Virtual gamepad emulation is disabled until running.");
            }
        }
        catch (InvalidOperationException)
        {
            return new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.DriverNotInstalled,
                ProviderId,
                DisplayName,
                "Not Installed",
                LicenseSummary,
                "ViGEmBus kernel driver is not installed on this PC.",
                "Install the final WHQL-signed ViGEmBus v1.22.0 driver (BSD-3-Clause) or wait for Phase 2 VIIPER support. NEXUS Input Monitor still works without the driver.");
        }
        catch (Exception ex)
        {
            return new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.Error,
                ProviderId,
                DisplayName,
                "Unknown",
                LicenseSummary,
                $"Unable to query ViGEmBus service: {ex.Message}",
                "Run diagnostics or check Device Manager under System devices -> Nefarius Virtual Gamepad Emulation Bus.");
        }

        try
        {
            EnsureClientLocked();
            return new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.Available,
                ProviderId,
                DisplayName,
                "Active (WHQL Signed Kernel Bus)",
                LicenseSummary,
                "ViGEmBus is running and ready to emulate up to 4 Xbox 360 controllers.",
                "No action required.");
        }
        catch (VigemBusNotFoundException)
        {
            return new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.DriverNotInstalled,
                ProviderId,
                DisplayName,
                "Not Found",
                LicenseSummary,
                "ViGEmBus bus interface was not found by Nefarius.ViGEm.Client.",
                "Install ViGEmBus v1.22.0 and restart NEXUS Desktop.");
        }
        catch (VigemBusAccessFailedException ex)
        {
            return new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.Error,
                ProviderId,
                DisplayName,
                "Access Failed",
                LicenseSummary,
                $"Failed to open ViGEmBus handle: {ex.Message}",
                "Check Windows Device Manager for driver conflicts or run as standard user with driver permissions.");
        }
        catch (Exception ex)
        {
            return new VirtualGamepadAvailability(
                VirtualGamepadDriverStatus.Error,
                ProviderId,
                DisplayName,
                "Error",
                LicenseSummary,
                $"ViGEmBus initialization error: {ex.Message}",
                "Inspect Diagnostics for detailed error context.");
        }
    }

    public IVirtualXbox360Device CreateXbox360Device(int slotIndex)
    {
        lock (_gate)
        {
            EnsureClientLocked();
            var controller = _client!.CreateXbox360Controller();
            controller.AutoSubmitReport = false;
            return new ViGEmXbox360Device(slotIndex, controller);
        }
    }

    private void EnsureClientLocked()
    {
        _client ??= new ViGEmClient();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _client?.Dispose();
            _client = null;
        }
    }

    private sealed class ViGEmXbox360Device : IVirtualXbox360Device
    {
        private readonly IXbox360Controller _controller;
        private bool _disposed;

        public int SlotIndex { get; }
        public bool IsConnected { get; private set; }

        public event EventHandler<RumbleFeedbackEventArgs>? RumbleReceived;

        public ViGEmXbox360Device(int slotIndex, IXbox360Controller controller)
        {
            SlotIndex = slotIndex;
            _controller = controller;
            _controller.FeedbackReceived += OnFeedbackReceived;
        }

        public void Connect()
        {
            if (IsConnected)
            {
                return;
            }
            _controller.Connect();
            IsConnected = true;
        }

        public void Disconnect()
        {
            if (!IsConnected)
            {
                return;
            }
            ResetToNeutral();
            _controller.Disconnect();
            IsConnected = false;
        }

        public void SubmitReport(in Xbox360ReportState state)
        {
            if (!IsConnected || _disposed)
            {
                return;
            }

            ControllerButtons b = state.Buttons;
            _controller.SetButtonState(Xbox360Button.Up, b.HasFlag(ControllerButtons.DPadUp));
            _controller.SetButtonState(Xbox360Button.Down, b.HasFlag(ControllerButtons.DPadDown));
            _controller.SetButtonState(Xbox360Button.Left, b.HasFlag(ControllerButtons.DPadLeft));
            _controller.SetButtonState(Xbox360Button.Right, b.HasFlag(ControllerButtons.DPadRight));
            _controller.SetButtonState(Xbox360Button.Start, b.HasFlag(ControllerButtons.Start));
            _controller.SetButtonState(Xbox360Button.Back, b.HasFlag(ControllerButtons.Back));
            _controller.SetButtonState(Xbox360Button.LeftThumb, b.HasFlag(ControllerButtons.LeftThumb));
            _controller.SetButtonState(Xbox360Button.RightThumb, b.HasFlag(ControllerButtons.RightThumb));
            _controller.SetButtonState(Xbox360Button.LeftShoulder, b.HasFlag(ControllerButtons.LeftShoulder));
            _controller.SetButtonState(Xbox360Button.RightShoulder, b.HasFlag(ControllerButtons.RightShoulder));
            _controller.SetButtonState(Xbox360Button.Guide, b.HasFlag(ControllerButtons.Guide));
            _controller.SetButtonState(Xbox360Button.A, b.HasFlag(ControllerButtons.A));
            _controller.SetButtonState(Xbox360Button.B, b.HasFlag(ControllerButtons.B));
            _controller.SetButtonState(Xbox360Button.X, b.HasFlag(ControllerButtons.X));
            _controller.SetButtonState(Xbox360Button.Y, b.HasFlag(ControllerButtons.Y));

            _controller.SetSliderValue(Xbox360Slider.LeftTrigger, state.LeftTrigger);
            _controller.SetSliderValue(Xbox360Slider.RightTrigger, state.RightTrigger);

            _controller.SetAxisValue(Xbox360Axis.LeftThumbX, state.LeftStickX);
            _controller.SetAxisValue(Xbox360Axis.LeftThumbY, state.LeftStickY);
            _controller.SetAxisValue(Xbox360Axis.RightThumbX, state.RightStickX);
            _controller.SetAxisValue(Xbox360Axis.RightThumbY, state.RightStickY);

            _controller.SubmitReport();
        }

        public void ResetToNeutral()
        {
            if (!IsConnected || _disposed)
            {
                return;
            }
            var neutral = Xbox360ReportState.Neutral;
            SubmitReport(neutral);
        }

        private void OnFeedbackReceived(object? sender, Xbox360FeedbackReceivedEventArgs e)
        {
            RumbleReceived?.Invoke(this, new RumbleFeedbackEventArgs(SlotIndex, e.LargeMotor, e.SmallMotor));
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _controller.FeedbackReceived -= OnFeedbackReceived;
            if (IsConnected)
            {
                try
                {
                    _controller.Disconnect();
                }
                catch
                {
                    // Ignore disconnect cleanup exceptions during disposal.
                }
                IsConnected = false;
            }
        }
    }
}
