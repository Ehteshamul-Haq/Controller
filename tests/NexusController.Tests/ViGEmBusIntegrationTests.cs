using NexusController.Core.Protocol;
using NexusController.Core.VirtualGamepad;
using NexusController.VirtualGamepad;
using Xunit;

namespace NexusController.Tests;

public class ViGEmBusIntegrationTests
{
    [Fact]
    public void ViGEmBusProvider_ChecksAvailabilityAndEmulatesWhenInstalled()
    {
        using var provider = new ViGEmBusGamepadProvider();
        var availability = provider.CheckAvailability();

        Assert.Equal("vigembus", availability.ProviderId);
        Assert.False(string.IsNullOrWhiteSpace(availability.DiagnosticMessage));

        if (!availability.IsAvailable)
        {
            // Honest diagnostic path when driver is not present on a test runner.
            Assert.NotEqual(VirtualGamepadDriverStatus.Available, availability.Status);
            return;
        }

        // Real Xbox 360 virtual controller plug-in, report submission, neutral reset, and unplug!
        using var controller = provider.CreateXbox360Device(0);
        controller.Connect();
        Assert.True(controller.IsConnected);

        controller.SubmitReport(new Xbox360ReportState(
            ControllerButtons.A | ControllerButtons.DPadRight,
            64,
            192,
            10000,
            -10000,
            5000,
            5000));

        controller.ResetToNeutral();
        controller.Disconnect();
        Assert.False(controller.IsConnected);
    }
}
