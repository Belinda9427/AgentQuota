using AgentQuota.Windows.Models;
using AgentQuota.Windows.Providers;
using AgentQuota.Windows.Services;
using AgentQuota.Windows.ViewModels;
using System.Text.Json;

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

var metric = new QuotaMetric("codex.session", "5 小时", 84d);
Assert(metric.RemainingPercent == 16d, "Used percent must be converted to remaining percent.");

var exhausted = new QuotaMetric("claude.weekly", "周额度", 140d);
Assert(exhausted.RemainingPercent == 0d, "Remaining percent must clamp to zero.");

var redacted = SecretRedactor.Redact(
    "Authorization: Bearer abc.secret.token {\"access_token\":\"secret-value\"} sk-test-123456789012345");
Assert(!redacted.Contains("abc.secret.token", StringComparison.Ordinal), "Bearer token leaked.");
Assert(!redacted.Contains("secret-value", StringComparison.Ordinal), "JSON token leaked.");
Assert(!redacted.Contains("sk-test-123456789012345", StringComparison.Ordinal), "API key leaked.");
Assert(redacted.Count(character => character == '[') >= 3, "Expected redaction markers.");

using var claudeUsage = JsonDocument.Parse("""
{
  "five_hour": { "utilization": 0, "resets_at": "2026-07-10T12:00:00Z" },
  "seven_day": { "utilization": 26 },
  "limits": [
    { "kind": "weekly_scoped", "percent": 8, "scope": { "model": { "display_name": "Fable 5" } } }
  ]
}
""");
var claudeMetrics = ClaudeUsageProvider.ParseUsage(claudeUsage.RootElement);
Assert(claudeMetrics.Count == 3, "Claude must expose session, weekly, and Fable quota.");
Assert(claudeMetrics[0].RemainingPercent == 100d, "Claude session remaining quota is incorrect.");
Assert(claudeMetrics[1].RemainingPercent == 74d, "Claude weekly remaining quota is incorrect.");
Assert(claudeMetrics[2].RemainingPercent == 92d, "Claude Fable remaining quota is incorrect.");

var now = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000);
var historyJson = "{\"version\":2,\"samples\":[{\"t\":" +
    now.AddMinutes(-5).ToUnixTimeMilliseconds() +
    ",\"u\":{\"fh\":3,\"sd\":12}}]}";
var history = ClaudeDesktopUsageReader.ParseHistory(historyJson, now);
Assert(history?.FiveHourUsed == 3d && history.WeeklyUsed == 12d,
    "Fresh Claude Desktop history was not parsed.");
Assert(ClaudeDesktopUsageReader.ParseHistory(historyJson, now.AddHours(1)) is null,
    "Stale Claude Desktop history must not replace live quota.");

var desktopLabels = new[]
{
    "Your usage limits · Team",
    "5-hour limit", "Resets in 3 hr 29 min", "10%",
    "Weekly · all models", "Resets Tue 4:59 AM", "2%",
    "Weekly · Fable", "Resets Tue 4:59 AM", "3%",
    "Usage credits", "$116.11 spent"
};
var desktopUsage = ClaudeDesktopUsageReader.ParseUsageLabels(desktopLabels, now);
Assert(desktopUsage?.FiveHourUsed == 10d && desktopUsage.WeeklyUsed == 2d &&
       desktopUsage.FableWeeklyUsed == 3d,
    "Claude Desktop usage popover labels were not parsed.");

var combinedDesktopLabels = new[]
{
    "Your usage limits · Team",
    "5-hour limit", "Resets in 3 hr 39 min 10%",
    "Weekly - all models", "Resets Tue 4:59 AM 2%",
    "Weekly · Fable", "Resets Tue 4:59 AM 3%"
};
var combinedDesktopUsage = ClaudeDesktopUsageReader.ParseUsageLabels(combinedDesktopLabels, now);
Assert(combinedDesktopUsage?.FiveHourUsed == 10d && combinedDesktopUsage.WeeklyUsed == 2d &&
       combinedDesktopUsage.FableWeeklyUsed == 3d && combinedDesktopUsage.IsComplete,
    "Claude Desktop combined usage labels were not parsed.");

Assert(new QuotaMetricViewModel(new QuotaMetric("claude.session", "5 小时", 0)).CompactLabel == "5H",
    "Session compact label must remain short.");
Assert(new QuotaMetricViewModel(new QuotaMetric("claude.weekly", "周额度", 0)).CompactLabel == "7D",
    "Weekly compact label must remain short.");

Console.WriteLine("PASS: quota normalization and secret redaction");
