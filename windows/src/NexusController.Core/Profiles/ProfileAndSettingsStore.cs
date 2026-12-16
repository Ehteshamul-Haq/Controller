using System.Text.Json;
using NexusController.Core.Models;

namespace NexusController.Core.Profiles;

public sealed record AppSettings
{
    public string ActiveProfileId { get; init; } = "default-balanced";
    public string ThemeName { get; init; } = "Midnight";
    public string CustomAccentHex { get; init; } = "#10B981";
    public int WatchdogTimeoutMs { get; init; } = 1500;
    public bool AutoReconnectEnabled { get; init; } = true;
    public bool MinimizeToTrayOnClose { get; init; } = false;
    public bool StartWithWindows { get; init; } = false;
    public bool PcRumbleForwarding { get; init; } = true;
    public bool HasCompletedOnboarding { get; init; } = false;
    public string VideoTutorialUrl { get; init; } = "https://github.com/Ehteshamul-Haq/Controller#video-tutorial";
}

public sealed class JsonAppSettingsStore
{
    private readonly string _filePath;
    private readonly object _gate = new();
    private AppSettings _current;

    public JsonAppSettingsStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CodeSpecter",
            "Controller",
            "settings.json");
        _current = Load();
    }

    public AppSettings Current
    {
        get { lock (_gate) return _current; }
    }

    public void Save(AppSettings updated)
    {
        lock (_gate)
        {
            _current = updated;
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(_current, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_filePath, json);
        }
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                string json = File.ReadAllText(_filePath);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json);
                if (parsed is not null) return parsed;
            }
        }
        catch
        {
        }
        return new AppSettings();
    }
}

public sealed class JsonProfileStore
{
    private readonly string _filePath;
    private readonly object _gate = new();
    private readonly List<ControllerProfile> _profiles = new();

    public JsonProfileStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CodeSpecter",
            "Controller",
            "profiles.json");
        LoadOrSeed();
    }

    public IReadOnlyList<ControllerProfile> GetAll()
    {
        lock (_gate) return _profiles.ToList();
    }

    public ControllerProfile? GetById(string id)
    {
        lock (_gate) return _profiles.FirstOrDefault(p => p.Id == id);
    }

    public void Upsert(ControllerProfile profile)
    {
        lock (_gate)
        {
            int idx = _profiles.FindIndex(p => p.Id == profile.Id);
            var stamped = profile with { UpdatedUtc = DateTime.UtcNow };
            if (idx >= 0) _profiles[idx] = stamped;
            else _profiles.Add(stamped);
            SaveLocked();
        }
    }

    public ControllerProfile Duplicate(string sourceId)
    {
        lock (_gate)
        {
            var src = _profiles.FirstOrDefault(p => p.Id == sourceId) ?? _profiles.First();
            var copy = src with
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = $"{src.Name} (Copy)",
                CreatedUtc = DateTime.UtcNow,
                UpdatedUtc = DateTime.UtcNow
            };
            _profiles.Add(copy);
            SaveLocked();
            return copy;
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            if (_profiles.Count <= 1) return false;
            int removed = _profiles.RemoveAll(p => p.Id == id);
            if (removed > 0)
            {
                SaveLocked();
                return true;
            }
            return false;
        }
    }

    public void ExportProfile(string id, string destinationPath)
    {
        ControllerProfile? profile = GetById(id);
        if (profile is null) throw new InvalidOperationException("Profile not found.");
        string json = JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(destinationPath, json);
    }

    public ControllerProfile ImportProfile(string sourcePath)
    {
        string json = File.ReadAllText(sourcePath);
        var imported = JsonSerializer.Deserialize<ControllerProfile>(json)
            ?? throw new InvalidDataException("Invalid Controller profile JSON.");
        var normalized = imported with
        {
            Id = Guid.NewGuid().ToString("N"),
            CreatedUtc = DateTime.UtcNow,
            UpdatedUtc = DateTime.UtcNow
        };
        Upsert(normalized);
        return normalized;
    }

    private void LoadOrSeed()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    var list = JsonSerializer.Deserialize<List<ControllerProfile>>(File.ReadAllText(_filePath));
                    if (list is { Count: > 0 })
                    {
                        _profiles.Clear();
                        _profiles.AddRange(list);
                        return;
                    }
                }
            }
            catch
            {
            }

            _profiles.Clear();
            _profiles.AddRange(CreateDefaultPresets());
            SaveLocked();
        }
    }

    private void SaveLocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_filePath, JsonSerializer.Serialize(_profiles, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static IEnumerable<ControllerProfile> CreateDefaultPresets() =>
    [
        new ControllerProfile
        {
            Id = "default-balanced",
            Name = "Balanced (Default)",
            Description = "1:1 linear sticks with 8% center dead zone",
            LeftStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Balanced),
            RightStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Balanced)
        },
        new ControllerProfile
        {
            Id = "preset-precise-shooter",
            Name = "Precise / Shooter",
            Description = "Exponential micro-aim right stick with subtle smoothing",
            LeftStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Balanced),
            RightStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Precise)
        },
        new ControllerProfile
        {
            Id = "preset-racing",
            Name = "Racing / Forza Horizon",
            Description = "Responsive steering curve with zero dead-zone lag",
            LeftStick = new StickSensitivityConfig { DeadZone = 0.04f, CurveType = ResponseCurveType.Custom, CustomExponent = 1.25f, SensitivityX = 1.15f },
            RightStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Balanced)
        },
        new ControllerProfile
        {
            Id = "preset-gta",
            Name = "GTA V",
            Description = "Balanced driving and responsive camera aim",
            LeftStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Balanced),
            RightStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Fast)
        },
        new ControllerProfile
        {
            Id = "preset-eafc",
            Name = "EA SPORTS FC",
            Description = "Crisp 360° dribbling and fast skill-stick response",
            LeftStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Fast),
            RightStick = StickSensitivityConfig.FromPreset(SensitivityPresetKind.Fast)
        }
    ];
}
