using NexusController.Core.Models;
using NexusController.Core.Profiles;
using NexusController.Core.Protocol;
using Xunit;

namespace NexusController.Tests;

public class SensitivityAndProfileTests
{
    [Fact]
    public void SensitivityProcessor_RespectsDeadZoneCurveAndInversion()
    {
        var cfg = new StickSensitivityConfig
        {
            SensitivityX = 1.0f,
            SensitivityY = 1.0f,
            DeadZone = 0.20f,
            OuterDeadZone = 0.0f,
            CurveType = ResponseCurveType.Exponential,
            InvertX = true
        };

        var (dzX, dzY) = SensitivityProcessor.ProcessStick(0.15f, 0f, cfg);
        Assert.Equal(0f, dzX, 3);
        Assert.Equal(0f, dzY, 3);

        var (outX, outY) = SensitivityProcessor.ProcessStick(0.60f, 0f, cfg);
        Assert.Equal(-0.25f, outX, 3);
        Assert.Equal(0f, outY, 3);
    }

    [Fact]
    public void ProfileStore_CreateDuplicateExportImportDelete_PersistsToDisk()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ctrl_prof_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string storePath = Path.Combine(tempDir, "profiles.json");
        string exportPath = Path.Combine(tempDir, "exported.json");

        try
        {
            var store = new JsonProfileStore(storePath);
            Assert.NotEmpty(store.GetAll());

            var custom = new ControllerProfile
            {
                Name = "Test Shooter",
                RightStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Precise)
            };
            store.Upsert(custom);
            var copy = store.Duplicate(custom.Id);
            Assert.Contains("Copy", copy.Name);

            store.ExportProfile(custom.Id, exportPath);
            Assert.True(File.Exists(exportPath));

            var reimported = store.ImportProfile(exportPath);
            Assert.Equal("Test Shooter", reimported.Name);
            Assert.NotEqual(custom.Id, reimported.Id);

            // Reload from disk to verify persistence
            var reloaded = new JsonProfileStore(storePath);
            Assert.NotNull(reloaded.GetById(custom.Id));

            Assert.True(reloaded.Delete(copy.Id));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void RumbleFeedbackPacket_RoundTripsMotorsAndCrc()
    {
        byte[] buf = new byte[NexusProtocolV1.RumbleFeedbackPacketSize];
        int n = NexusProtocolV1.WriteRumbleFeedback(buf, 777UL, 9u, 12345L, 210, 85);
        Assert.Equal(32, n);
        Assert.True(NexusProtocolV1.TryReadRumbleFeedback(buf, out var pkt));
        Assert.Equal((byte)210, pkt.LargeMotor);
        Assert.Equal((byte)85, pkt.SmallMotor);
        Assert.Equal(777UL, pkt.Header.SessionToken);
    }
}
