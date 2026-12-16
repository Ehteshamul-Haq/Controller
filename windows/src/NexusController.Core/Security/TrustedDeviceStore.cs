using System.Security.Cryptography;
using System.Text.Json;

namespace NexusController.Core.Security;

public sealed record TrustedDeviceRecord
{
    public string DeviceId { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
    public string? CustomAlias { get; init; }
    public DateTime FirstPairedUtc { get; init; }
    public DateTime LastSeenUtc { get; init; }

    public string EffectiveName => string.IsNullOrWhiteSpace(CustomAlias) ? DeviceName : CustomAlias!;
}

public sealed class PairingPinManager
{
    private readonly object _gate = new();
    private string _currentPin;

    public PairingPinManager()
    {
        _currentPin = GeneratePin();
    }

    public string CurrentPin
    {
        get { lock (_gate) return _currentPin; }
    }

    public string Regenerate()
    {
        lock (_gate)
        {
            _currentPin = GeneratePin();
            return _currentPin;
        }
    }

    public bool Validate(string? candidatePin)
    {
        if (string.IsNullOrWhiteSpace(candidatePin))
        {
            return false;
        }

        lock (_gate)
        {
            return CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(_currentPin),
                System.Text.Encoding.UTF8.GetBytes(candidatePin.Trim()));
        }
    }

    private static string GeneratePin()
    {
        int value = RandomNumberGenerator.GetInt32(0, 1_000_000);
        return value.ToString("D6");
    }
}

public interface ITrustedDeviceStore
{
    IReadOnlyList<TrustedDeviceRecord> GetAll();
    bool IsTrusted(string deviceId);
    string? GetAlias(string deviceId);
    void TrustOrUpdate(string deviceId, string deviceName);
    bool Rename(string deviceId, string newAlias);
    bool Revoke(string deviceId);
}

public sealed class JsonTrustedDeviceStore : ITrustedDeviceStore
{
    private readonly string _filePath;
    private readonly object _gate = new();
    private readonly Dictionary<string, TrustedDeviceRecord> _devices = new(StringComparer.Ordinal);

    public JsonTrustedDeviceStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CodeSpecter",
            "Controller",
            "trusted_devices.json");
        Load();
        MigrateLegacyTrustFileIfPresent();
    }

    public IReadOnlyList<TrustedDeviceRecord> GetAll()
    {
        lock (_gate)
        {
            return _devices.Values.OrderByDescending(d => d.LastSeenUtc).ToList();
        }
    }

    public bool IsTrusted(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        lock (_gate) return _devices.ContainsKey(deviceId);
    }

    public string? GetAlias(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;
        lock (_gate)
        {
            return _devices.TryGetValue(deviceId, out var rec) ? rec.CustomAlias : null;
        }
    }

    public void TrustOrUpdate(string deviceId, string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;

        lock (_gate)
        {
            DateTime now = DateTime.UtcNow;
            if (_devices.TryGetValue(deviceId, out var existing))
            {
                _devices[deviceId] = existing with
                {
                    DeviceName = string.IsNullOrWhiteSpace(deviceName) ? existing.DeviceName : deviceName,
                    LastSeenUtc = now
                };
            }
            else
            {
                _devices[deviceId] = new TrustedDeviceRecord
                {
                    DeviceId = deviceId,
                    DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Android Device" : deviceName,
                    FirstPairedUtc = now,
                    LastSeenUtc = now
                };
            }
            SaveLocked();
        }
    }

    public bool Rename(string deviceId, string newAlias)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        lock (_gate)
        {
            if (!_devices.TryGetValue(deviceId, out var existing)) return false;
            _devices[deviceId] = existing with { CustomAlias = newAlias.Trim() };
            SaveLocked();
            return true;
        }
    }

    public bool Revoke(string deviceId)
    {
        lock (_gate)
        {
            if (_devices.Remove(deviceId))
            {
                SaveLocked();
                return true;
            }
            return false;
        }
    }

    private void MigrateLegacyTrustFileIfPresent()
    {
        try
        {
            string legacy = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "NexusController",
                "trusted_devices.json");
            if (_devices.Count == 0 && File.Exists(legacy) && !string.Equals(legacy, _filePath, StringComparison.OrdinalIgnoreCase))
            {
                var list = JsonSerializer.Deserialize<List<TrustedDeviceRecord>>(File.ReadAllText(legacy));
                if (list is { Count: > 0 })
                {
                    foreach (var item in list)
                    {
                        if (!string.IsNullOrWhiteSpace(item.DeviceId))
                        {
                            _devices[item.DeviceId] = item;
                        }
                    }
                    SaveLocked();
                }
            }
        }
        catch
        {
        }
    }

    private void Load()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(_filePath)) return;
                var list = JsonSerializer.Deserialize<List<TrustedDeviceRecord>>(File.ReadAllText(_filePath));
                if (list is null) return;

                _devices.Clear();
                foreach (var item in list)
                {
                    if (!string.IsNullOrWhiteSpace(item.DeviceId))
                    {
                        _devices[item.DeviceId] = item;
                    }
                }
            }
            catch
            {
                _devices.Clear();
            }
        }
    }

    private void SaveLocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_filePath, JsonSerializer.Serialize(_devices.Values.ToList(), new JsonSerializerOptions { WriteIndented = true }));
    }
}
