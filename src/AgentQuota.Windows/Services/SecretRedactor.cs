using System.Text.RegularExpressions;

namespace AgentQuota.Windows.Services;

public static partial class SecretRedactor
{
    [GeneratedRegex(@"(?i)(bearer\s+)[a-z0-9._~+/=-]+", RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    [GeneratedRegex("(?i)(\\\"(?:access_token|refresh_token|api[_-]?key|token)\\\"\\s*:\\s*\\\")[^\\\"]+(\\\")",
        RegexOptions.CultureInvariant)]
    private static partial Regex JsonSecretPattern();

    [GeneratedRegex(@"(?i)\b(sk-[a-z0-9_-]{12,}|eyJ[a-z0-9_-]{12,}\.[a-z0-9_-]+\.[a-z0-9_-]+)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    public static string Redact(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var redacted = BearerPattern().Replace(value, "$1[REDACTED]");
        redacted = JsonSecretPattern().Replace(redacted, "$1[REDACTED]$2");
        return TokenPattern().Replace(redacted, "[REDACTED]");
    }
}
