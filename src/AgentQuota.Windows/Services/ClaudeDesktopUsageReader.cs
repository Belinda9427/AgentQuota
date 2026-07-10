using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;

namespace AgentQuota.Windows.Services;

internal sealed record ClaudeDesktopUsage(
    double? FiveHourUsed,
    double? WeeklyUsed,
    double? FableWeeklyUsed,
    DateTimeOffset UpdatedAt,
    bool IsCached);

internal static class ClaudeDesktopUsageReader
{
    private static readonly TimeSpan MaximumHistoryAge = TimeSpan.FromMinutes(15);

    public static ClaudeDesktopUsage? TryReadLive()
    {
        try
        {
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition);
            foreach (AutomationElement window in windows)
            {
                if (!IsClaudeWindow(window))
                {
                    continue;
                }

                var fiveHour = ReadProgressValue(window, "Current session");
                var weekly = ReadProgressValue(window, "All models");
                var fable = ReadProgressValue(window, "Fable");
                if (fiveHour is not null || weekly is not null || fable is not null)
                {
                    return new ClaudeDesktopUsage(fiveHour, weekly, fable, DateTimeOffset.Now, false);
                }
            }
        }
        catch (ElementNotAvailableException)
        {
        }
        catch (InvalidOperationException)
        {
        }

        return null;
    }

    public static ClaudeDesktopUsage? TryReadFreshHistory(DateTimeOffset now)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Claude", "plan-usage-history.json");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return ParseHistory(File.ReadAllText(path), now);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static ClaudeDesktopUsage? ParseHistory(string json, DateTimeOffset now)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("samples", out var samples) ||
            samples.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        JsonElement latest = default;
        var latestTimestamp = long.MinValue;
        foreach (var sample in samples.EnumerateArray())
        {
            if (sample.ValueKind == JsonValueKind.Object &&
                sample.TryGetProperty("t", out var timestamp) &&
                timestamp.TryGetInt64(out var milliseconds) &&
                milliseconds > latestTimestamp)
            {
                latest = sample;
                latestTimestamp = milliseconds;
            }
        }

        if (latestTimestamp == long.MinValue ||
            !latest.TryGetProperty("u", out var usage) ||
            usage.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        DateTimeOffset updatedAt;
        try
        {
            updatedAt = DateTimeOffset.FromUnixTimeMilliseconds(latestTimestamp);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }

        if (now - updatedAt > MaximumHistoryAge || updatedAt - now > TimeSpan.FromMinutes(2))
        {
            return null;
        }

        return new ClaudeDesktopUsage(
            JsonValue.Number(usage, "fh"),
            JsonValue.Number(usage, "sd"),
            null,
            updatedAt,
            true);
    }

    private static bool IsClaudeWindow(AutomationElement window)
    {
        if (!string.Equals(window.Current.Name, "Claude", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            return Process.GetProcessById(window.Current.ProcessId).ProcessName
                .Equals("claude", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static double? ReadProgressValue(AutomationElement window, string name)
    {
        var condition = new AndCondition(
            new PropertyCondition(AutomationElement.NameProperty, name),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ProgressBar));
        var progress = window.FindFirst(TreeScope.Descendants, condition);
        if (progress is null ||
            !progress.TryGetCurrentPattern(RangeValuePattern.Pattern, out var pattern) ||
            pattern is not RangeValuePattern range)
        {
            return null;
        }

        return Math.Clamp(range.Current.Value, 0d, 100d);
    }
}
