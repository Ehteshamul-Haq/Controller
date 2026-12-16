namespace NexusController.Core.Models;

public enum ResponseCurveType
{
    Linear,
    Exponential,
    Custom
}

public enum JoystickMode
{
    Fixed,
    Floating
}

public enum SensitivityPresetKind
{
    Balanced,
    Precise,
    Fast,
    Custom
}

public sealed record StickSensitivityConfig
{
    public float SensitivityX { get; init; } = 1.0f;
    public float SensitivityY { get; init; } = 1.0f;
    public float DeadZone { get; init; } = 0.08f;
    public float OuterDeadZone { get; init; } = 0.05f;
    public ResponseCurveType CurveType { get; init; } = ResponseCurveType.Linear;
    public float CustomExponent { get; init; } = 1.5f;
    public bool InvertX { get; init; }
    public bool InvertY { get; init; }
    public float Smoothing { get; init; }
    public JoystickMode Mode { get; init; } = JoystickMode.Fixed;
    public float CenterOffsetX { get; init; }
    public float CenterOffsetY { get; init; }

    public static StickSensitivityConfig FromPreset(SensitivityPresetKind preset) => preset switch
    {
        SensitivityPresetKind.Precise => new StickSensitivityConfig
        {
            SensitivityX = 0.85f,
            SensitivityY = 0.85f,
            DeadZone = 0.06f,
            OuterDeadZone = 0.04f,
            CurveType = ResponseCurveType.Exponential,
            CustomExponent = 1.85f,
            Smoothing = 0.18f
        },
        SensitivityPresetKind.Fast => new StickSensitivityConfig
        {
            SensitivityX = 1.35f,
            SensitivityY = 1.35f,
            DeadZone = 0.05f,
            OuterDeadZone = 0.12f,
            CurveType = ResponseCurveType.Custom,
            CustomExponent = 0.72f,
            Smoothing = 0.0f
        },
        _ => new StickSensitivityConfig()
    };
}

public sealed record HapticsConfig
{
    public bool Enabled { get; init; } = true;
    public float Intensity { get; init; } = 0.85f;
    public bool ButtonFeedback { get; init; } = true;
    public bool DPadFeedback { get; init; } = true;
    public bool UiFeedback { get; init; } = false;
    public bool AnalogClickFeedback { get; init; } = true;
    public int CustomDurationMs { get; init; } = 18;
    public bool PcRumbleEnabled { get; init; } = true;
}

public sealed record AppearanceConfig
{
    public string ThemeName { get; init; } = "Midnight";
    public string AccentHex { get; init; } = "#10B981";
    public string ButtonColorHex { get; init; } = "#18202A";
    public float ButtonOpacity { get; init; } = 0.92f;
    public float ButtonScale { get; init; } = 1.0f;
    public string ButtonShape { get; init; } = "Circle";
    public float StickScale { get; init; } = 1.0f;
    public string StickColorHex { get; init; } = "#4ADE80";
    public float LayoutOpacity { get; init; } = 1.0f;
}

public sealed record ControllerProfile
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "Default";
    public string Description { get; init; } = "Balanced Xbox 360 layout";
    public StickSensitivityConfig LeftStick { get; init; } = new();
    public StickSensitivityConfig RightStick { get; init; } = new();
    public HapticsConfig Haptics { get; init; } = new();
    public AppearanceConfig Appearance { get; init; } = new();
    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; init; } = DateTime.UtcNow;
}

public static class SensitivityProcessor
{
    /// <summary>
    /// Evaluates the 1D magnitude curve (0..1 -> 0..1) for dead zone, outer dead zone, and response curve.
    /// </summary>
    public static float EvaluateMagnitudeCurve(float rawMagnitude, StickSensitivityConfig config)
    {
        float dz = Math.Clamp(config.DeadZone, 0.0f, 0.48f);
        float outerDz = Math.Clamp(config.OuterDeadZone, 0.0f, 0.40f);
        float maxActive = Math.Max(0.10f, 1.0f - outerDz);

        float clamped = Math.Clamp(rawMagnitude, 0f, 1f);
        if (clamped <= dz)
        {
            return 0f;
        }

        float normalized = Math.Clamp((clamped - dz) / Math.Max(0.01f, maxActive - dz), 0f, 1f);

        return config.CurveType switch
        {
            ResponseCurveType.Linear => normalized,
            ResponseCurveType.Exponential => MathF.Pow(normalized, 2.0f),
            ResponseCurveType.Custom => MathF.Pow(normalized, Math.Clamp(config.CustomExponent, 0.35f, 4.0f)),
            _ => normalized
        };
    }

    /// <summary>
    /// Transforms raw stick coordinates (-1..1) through calibration, radial dead zone, outer dead zone,
    /// response curve, X/Y sensitivity (0..2.0), inversion, and exponential smoothing.
    /// </summary>
    public static (float X, float Y) ProcessStick(
        float rawX,
        float rawY,
        StickSensitivityConfig config,
        float prevX = 0f,
        float prevY = 0f)
    {
        float calX = Math.Clamp(rawX - config.CenterOffsetX, -1f, 1f);
        float calY = Math.Clamp(rawY - config.CenterOffsetY, -1f, 1f);

        float magnitude = MathF.Sqrt(calX * calX + calY * calY);
        float shapedMag = EvaluateMagnitudeCurve(Math.Min(1f, magnitude), config);

        float outX = 0f;
        float outY = 0f;
        if (magnitude > 1e-5f && shapedMag > 0f)
        {
            float dirX = calX / magnitude;
            float dirY = calY / magnitude;
            outX = dirX * shapedMag * Math.Clamp(config.SensitivityX, 0f, 2.0f);
            outY = dirY * shapedMag * Math.Clamp(config.SensitivityY, 0f, 2.0f);
        }

        if (config.InvertX) outX = -outX;
        if (config.InvertY) outY = -outY;

        outX = Math.Clamp(outX, -1f, 1f);
        outY = Math.Clamp(outY, -1f, 1f);

        float smooth = Math.Clamp(config.Smoothing, 0f, 0.92f);
        if (smooth > 0f)
        {
            outX = prevX * smooth + outX * (1f - smooth);
            outY = prevY * smooth + outY * (1f - smooth);
        }

        return (Math.Clamp(outX, -1f, 1f), Math.Clamp(outY, -1f, 1f));
    }
}
