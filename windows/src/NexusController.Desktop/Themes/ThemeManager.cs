using System.Windows;
using System.Windows.Media;

namespace NexusController.Desktop.Themes;

public sealed record AppThemePreset(
    string Name,
    string BgPrimary,
    string BgSidebar,
    string BgCard,
    string BgCardHover,
    string BorderSubtle,
    string Accent,
    string AccentBright,
    string TextPrimary,
    string TextSecondary,
    string TextMuted,
    bool IsLight = false);

public static class ThemeManager
{
    public static IReadOnlyList<AppThemePreset> Presets { get; } =
    [
        new("Midnight", "#090C10", "#0C1015", "#12171F", "#18202B", "#1F2836", "#10B981", "#4ADE80", "#F3F4F6", "#9CA3AF", "#6B7280"),
        new("Graphite", "#121316", "#16181C", "#1C1F24", "#242830", "#2C313A", "#10B981", "#34D399", "#F3F4F6", "#A1A1AA", "#71717A"),
        new("Emerald",  "#07120E", "#091812", "#0E2019", "#142B22", "#1D3B2F", "#10B981", "#6EE7B7", "#ECFDF5", "#A7F3D0", "#6EE7B7"),
        new("Ocean",    "#071019", "#0A1520", "#101E2E", "#16283D", "#1E3650", "#0EA5E9", "#38BDF8", "#F0F9FF", "#93C5FD", "#64748B"),
        new("Violet",   "#0E0A16", "#130E1E", "#1A1429", "#231B36", "#2E2347", "#8B5CF6", "#A78BFA", "#F5F3FF", "#C4B5FD", "#7C7394"),
        new("Crimson",  "#14090B", "#1A0C0F", "#231116", "#2E171D", "#3F1E27", "#EF4444", "#F87171", "#FEF2F2", "#FCA5A5", "#9A6B70"),
        new("Light",    "#F3F4F6", "#FFFFFF", "#FFFFFF", "#F9FAFB", "#E5E7EB", "#059669", "#10B981", "#111827", "#4B5563", "#6B7280", IsLight: true)
    ];

    public static void ApplyTheme(string themeName, string? customAccentHex = null)
    {
        if (Application.Current is null) return;

        var preset = Presets.FirstOrDefault(p => p.Name.Equals(themeName, StringComparison.OrdinalIgnoreCase))
                     ?? Presets[0];

        var res = Application.Current.Resources;
        SetBrush(res, "BgPrimaryBrush", preset.BgPrimary);
        SetBrush(res, "BgSidebarBrush", preset.BgSidebar);
        SetBrush(res, "BgCardBrush", preset.BgCard);
        SetBrush(res, "BgCardHoverBrush", preset.BgCardHover);
        SetBrush(res, "BorderSubtleBrush", preset.BorderSubtle);
        SetBrush(res, "TextPrimaryBrush", preset.TextPrimary);
        SetBrush(res, "TextSecondaryBrush", preset.TextSecondary);
        SetBrush(res, "TextMutedBrush", preset.TextMuted);

        string accent = TryParseColor(customAccentHex, out var customColor)
            ? customAccentHex!
            : preset.Accent;
        string accentBright = TryParseColor(customAccentHex, out customColor)
            ? ColorToHex(Lighten(customColor, 0.22))
            : preset.AccentBright;

        SetBrush(res, "AccentGreenBrush", accent);
        SetBrush(res, "AccentGreenBrightBrush", accentBright);
        if (TryParseColor(accent, out var accentColor))
        {
            double lum = (0.2126 * accentColor.R + 0.7152 * accentColor.G + 0.0722 * accentColor.B) / 255.0;
            res["AccentForegroundBrush"] = new SolidColorBrush(lum > 0.45 ? Color.FromRgb(4, 18, 12) : Colors.White);
        }
    }

    private static void SetBrush(ResourceDictionary res, string key, string hex)
    {
        if (TryParseColor(hex, out var color))
        {
            res[key] = new SolidColorBrush(color);
        }
    }

    public static bool TryParseColor(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try
        {
            object converted = ColorConverter.ConvertFromString(hex.Trim());
            if (converted is Color c)
            {
                color = c;
                return true;
            }
        }
        catch
        {
        }
        return false;
    }

    private static Color Lighten(Color c, double factor) =>
        Color.FromRgb(
            (byte)Math.Clamp(c.R + (255 - c.R) * factor, 0, 255),
            (byte)Math.Clamp(c.G + (255 - c.G) * factor, 0, 255),
            (byte)Math.Clamp(c.B + (255 - c.B) * factor, 0, 255));

    private static string ColorToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
