using System.Security.Cryptography;
using System.Text;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>Opaque random tokens (refresh / invite) and their SHA-256 hash. Raw tokens are never stored.</summary>
public static class SecureToken
{
    public static string Generate(int byteLength = 64) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(byteLength))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string Hash(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}

public sealed record ParsedUserAgent(string? DeviceType, string? Platform, string? Browser);

/// <summary>Best-effort User-Agent parsing for session display only. Never used for security decisions.</summary>
public static class UserAgentParser
{
    public static ParsedUserAgent Parse(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return new(null, null, null);

        string? platform =
            Has(ua, "Windows") ? "Windows" :
            Has(ua, "Android") ? "Android" :
            Has(ua, "iPhone") || Has(ua, "iPad") ? "iOS" :
            Has(ua, "Mac OS") ? "macOS" :
            Has(ua, "Linux") ? "Linux" : null;

        string? browser =
            Has(ua, "Edg/") ? "Edge" :
            Has(ua, "Chrome") ? "Chrome" :
            Has(ua, "Firefox") ? "Firefox" :
            Has(ua, "Safari") ? "Safari" : null;

        return new(Has(ua, "Mobile") ? "Mobile" : "Desktop", platform, browser);
    }

    private static bool Has(string ua, string value) => ua.Contains(value, StringComparison.OrdinalIgnoreCase);
}
