using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NexusController.Core.Security;

public enum QrTokenValidationStatus
{
    Valid,
    Missing,
    Invalid,
    Expired
}

public sealed record QrPairingPayload
{
    [JsonPropertyName("magic")]
    public string Magic { get; init; } = QrPairingTokenManager.QrMagic;

    [JsonPropertyName("v")]
    public int Version { get; init; } = 1;

    [JsonPropertyName("product")]
    public string Product { get; init; } = "Controller";

    [JsonPropertyName("hostId")]
    public string HostId { get; init; } = string.Empty;

    [JsonPropertyName("machineName")]
    public string MachineName { get; init; } = string.Empty;

    [JsonPropertyName("preferredIp")]
    public string PreferredIp { get; init; } = string.Empty;

    [JsonPropertyName("ips")]
    public IReadOnlyList<string> Ips { get; init; } = Array.Empty<string>();

    [JsonPropertyName("tcpPort")]
    public int TcpPort { get; init; }

    [JsonPropertyName("udpPort")]
    public int UdpPort { get; init; }

    [JsonPropertyName("qrToken")]
    public string QrToken { get; init; } = string.Empty;

    [JsonPropertyName("expiresAtUtcMs")]
    public long ExpiresAtUtcMs { get; init; }
}

public sealed record QrIssuedSession(
    string Token,
    DateTime IssuedUtc,
    DateTime ExpiresUtc,
    string JsonPayload,
    QrPairingPayload Payload);

/// <summary>
/// Manages short-lived cryptographic pairing tokens embedded inside optional QR pairing codes.
/// Preserves existing 6-digit PIN and trusted-device pairing flows.
/// </summary>
public sealed class QrPairingTokenManager
{
    public const string QrMagic = "CODESPECTER_QR_PAIR";
    public static readonly TimeSpan DefaultTokenLifetime = TimeSpan.FromSeconds(120);

    private readonly object _gate = new();
    private readonly Func<DateTime> _utcNow;
    private readonly TimeSpan _lifetime;
    private string? _activeToken;
    private DateTime _expiresUtc;

    public QrPairingTokenManager(TimeSpan? lifetime = null, Func<DateTime>? utcNowProvider = null)
    {
        _lifetime = lifetime ?? DefaultTokenLifetime;
        _utcNow = utcNowProvider ?? (() => DateTime.UtcNow);
    }

    public QrIssuedSession IssueNew(
        string hostId,
        string machineName,
        IReadOnlyList<string> candidateIpv4s,
        int tcpPort,
        int udpPort,
        string productName = "Controller")
    {
        string token = GenerateSecureToken();
        DateTime now = _utcNow();
        DateTime expires = now.Add(_lifetime);

        var rankedIps = RankLanIpv4s(candidateIpv4s);
        string preferred = rankedIps.FirstOrDefault() ?? "127.0.0.1";

        lock (_gate)
        {
            _activeToken = token;
            _expiresUtc = expires;
        }

        var payload = new QrPairingPayload
        {
            Magic = QrMagic,
            Version = 1,
            Product = productName,
            HostId = hostId,
            MachineName = machineName,
            PreferredIp = preferred,
            Ips = rankedIps,
            TcpPort = tcpPort,
            UdpPort = udpPort,
            QrToken = token,
            ExpiresAtUtcMs = new DateTimeOffset(expires).ToUnixTimeMilliseconds()
        };

        string json = JsonSerializer.Serialize(payload);
        return new QrIssuedSession(token, now, expires, json, payload);
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _activeToken = null;
            _expiresUtc = DateTime.MinValue;
        }
    }

    public int RemainingSeconds
    {
        get
        {
            lock (_gate)
            {
                if (string.IsNullOrEmpty(_activeToken)) return 0;
                double secs = (_expiresUtc - _utcNow()).TotalSeconds;
                return secs > 0 ? (int)Math.Ceiling(secs) : 0;
            }
        }
    }

    public QrTokenValidationStatus Validate(string? candidateToken)
    {
        if (string.IsNullOrWhiteSpace(candidateToken))
        {
            return QrTokenValidationStatus.Missing;
        }

        lock (_gate)
        {
            if (string.IsNullOrEmpty(_activeToken))
            {
                return QrTokenValidationStatus.Invalid;
            }

            bool match = CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(_activeToken),
                Encoding.UTF8.GetBytes(candidateToken.Trim()));

            if (!match)
            {
                return QrTokenValidationStatus.Invalid;
            }

            if (_utcNow() > _expiresUtc)
            {
                return QrTokenValidationStatus.Expired;
            }

            return QrTokenValidationStatus.Valid;
        }
    }

    private static string GenerateSecureToken()
    {
        byte[] raw = RandomNumberGenerator.GetBytes(24);
        return Convert.ToBase64String(raw)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private static IReadOnlyList<string> RankLanIpv4s(IReadOnlyList<string> addresses)
    {
        if (addresses.Count == 0) return Array.Empty<string>();
        return addresses
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(ScoreIp)
            .ToArray();
    }

    private static int ScoreIp(string ip)
    {
        if (ip.StartsWith("192.168.56.", StringComparison.Ordinal)) return 5; // VirtualBox host-only
        if (ip.StartsWith("192.168.", StringComparison.Ordinal)) return 0;
        if (ip.StartsWith("10.", StringComparison.Ordinal)) return 1;
        if (ip.StartsWith("172.", StringComparison.Ordinal)) return 2;
        if (ip == "127.0.0.1") return 8;
        return 4;
    }
}
