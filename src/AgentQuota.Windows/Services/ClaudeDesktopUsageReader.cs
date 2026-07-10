using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace AgentQuota.Windows.Services;

internal sealed record ClaudeDesktopUsage(
    double? FiveHourUsed,
    double? WeeklyUsed,
    double? FableWeeklyUsed,
    DateTimeOffset UpdatedAt,
    bool IsCached)
{
    public bool IsComplete => FiveHourUsed is not null &&
                              WeeklyUsed is not null &&
                              FableWeeklyUsed is not null;
}

internal static class ClaudeDesktopUsageReader
{
    private const uint WindowKeyDown = 0x0100;
    private const uint WindowKeyUp = 0x0101;
    private const int VirtualKeyEscape = 0x1B;
    private static readonly TimeSpan MaximumHistoryAge = TimeSpan.FromMinutes(15);
    private static readonly Regex PercentPattern = new(@"(?<![\d.])(?<value>\d{1,3}(?:\.\d+)?)\s*%",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex PlanUsagePattern = new(@"\bplan\s+(?<value>\d{1,3}(?:\.\d+)?)\s*%",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private const int PopoverWaitMilliseconds = 3000;

    public static ClaudeDesktopUsage? TryReadLive()
    {
        ClaudeDesktopUsage? partialUsage = null;
        try
        {
            foreach (var window in FindClaudeWindows())
            {
                var popoverUsage = TryReadUsageLabels(window);
                if (popoverUsage?.IsComplete == true)
                {
                    return popoverUsage;
                }

                partialUsage ??= popoverUsage;

                var fiveHour = ReadProgressValue(window, "Current session");
                var weekly = ReadProgressValue(window, "All models");
                var fable = ReadProgressValue(window, "Fable");
                if (fiveHour is not null || weekly is not null || fable is not null)
                {
                    var progressUsage = new ClaudeDesktopUsage(fiveHour, weekly, fable,
                        DateTimeOffset.Now, false);
                    if (progressUsage.IsComplete)
                    {
                        return progressUsage;
                    }

                    partialUsage ??= progressUsage;
                }

                var usageButton = FindUsageButton(window);
                var buttonUsage = TryReadPlanUsage(usageButton?.Current.Name);
                if (usageButton is null ||
                    !usageButton.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern) ||
                    pattern is not InvokePattern invoke)
                {
                    if (buttonUsage is not null)
                    {
                        partialUsage ??= new ClaudeDesktopUsage(buttonUsage, null, null,
                            DateTimeOffset.Now, false);
                    }

                    continue;
                }

                var openedByReader = false;
                try
                {
                    invoke.Invoke();
                    openedByReader = true;
                    var deadline = Environment.TickCount64 + PopoverWaitMilliseconds;
                    do
                    {
                        Thread.Sleep(100);
                        popoverUsage = TryReadAnyUsageWindow();
                        if (popoverUsage?.IsComplete == true)
                        {
                            return popoverUsage;
                        }

                        partialUsage ??= popoverUsage;
                    } while (Environment.TickCount64 < deadline);
                }
                finally
                {
                    if (openedByReader)
                    {
                        TryCloseUsagePopover(window);
                    }
                }

                if (buttonUsage is not null)
                {
                    partialUsage ??= new ClaudeDesktopUsage(buttonUsage, null, null,
                        DateTimeOffset.Now, false);
                }
            }
        }
        catch (ElementNotAvailableException)
        {
        }
        catch (InvalidOperationException)
        {
        }

        return partialUsage;
    }

    internal static ClaudeDesktopUsage? ParseUsageLabels(IEnumerable<string> labels,
        DateTimeOffset now)
    {
        var values = labels
            .Select(label => label.Trim())
            .Where(label => label.Length > 0)
            .ToArray();

        var fiveHour = ReadPercentAfterLabel(values, "5-hour limit");
        var weekly = ReadPercentAfterLabel(values, "Weekly · all models", "Weekly - all models");
        var fable = ReadPercentAfterLabel(values, "Weekly · Fable", "Weekly - Fable");
        return fiveHour is null && weekly is null && fable is null
            ? null
            : new ClaudeDesktopUsage(fiveHour, weekly, fable, now, false);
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

    private static IEnumerable<AutomationElement> FindClaudeWindows()
    {
        var seen = new HashSet<int>();
        var windows = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition);
        foreach (AutomationElement window in windows)
        {
            if (IsClaudeWindow(window) && seen.Add(window.Current.NativeWindowHandle))
            {
                yield return window;
            }
        }

        var handles = new List<nint>();
        EnumWindows((handle, _) =>
        {
            handles.Add(handle);
            return true;
        }, nint.Zero);

        foreach (var handle in handles)
        {
            if (!seen.Add(handle.ToInt32()))
            {
                continue;
            }

            AutomationElement? window = null;
            try
            {
                window = AutomationElement.FromHandle(handle);
            }
            catch (ElementNotAvailableException)
            {
            }

            if (window is not null && IsClaudeWindow(window))
            {
                yield return window;
            }
        }
    }

    private static bool IsClaudeWindow(AutomationElement window)
    {
        try
        {
            var process = Process.GetProcessById(window.Current.ProcessId);
            if (!process.ProcessName.Equals("claude", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var path = process.MainModule?.FileName;
            return path?.Contains(@"\WindowsApps\Claude_", StringComparison.OrdinalIgnoreCase) == true ||
                   window.Current.Name.Equals("Claude", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
                                         or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static ClaudeDesktopUsage? TryReadUsageLabels(AutomationElement window)
    {
        // Chromium/WebView accessibility trees expose some rows as one combined
        // element (for example, "Resets in ... 10%") rather than separate text nodes.
        var elements = window.FindAll(TreeScope.Descendants, new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Custom)));
        var labels = new List<string>(elements.Count);
        foreach (AutomationElement element in elements)
        {
            try
            {
                if (!element.Current.IsOffscreen && !string.IsNullOrWhiteSpace(element.Current.Name))
                {
                    labels.Add(element.Current.Name);
                }
            }
            catch (ElementNotAvailableException)
            {
            }
        }

        return ParseUsageLabels(labels, DateTimeOffset.Now);
    }

    private static ClaudeDesktopUsage? TryReadAnyUsageWindow()
    {
        ClaudeDesktopUsage? partialUsage = null;
        foreach (var window in FindClaudeWindows())
        {
            var usage = TryReadUsageLabels(window);
            if (usage?.IsComplete == true)
            {
                return usage;
            }

            partialUsage ??= usage;
        }

        return partialUsage;
    }

    private static AutomationElement? FindUsageButton(AutomationElement window)
    {
        var buttons = window.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        foreach (AutomationElement button in buttons)
        {
            if (!button.Current.IsOffscreen &&
                button.Current.Name.Contains("Usage", StringComparison.OrdinalIgnoreCase))
            {
                return button;
            }
        }

        return null;
    }

    private static double? TryReadPlanUsage(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var match = PlanUsagePattern.Match(name);
        return match.Success && double.TryParse(match.Groups["value"].Value,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(value, 0d, 100d)
            : null;
    }

    private static double? ReadPercentAfterLabel(IReadOnlyList<string> labels,
        params string[] expectedLabels)
    {
        var index = -1;
        for (var current = 0; current < labels.Count; current++)
        {
            if (expectedLabels.Any(expected =>
                    IsUsageLabel(labels[current], expected)))
            {
                index = current;
                break;
            }
        }

        if (index < 0)
        {
            return null;
        }

        for (var current = index; current < Math.Min(labels.Count, index + 8); current++)
        {
            if (current != index && IsAnyUsageLabel(labels[current]))
            {
                break;
            }

            var matches = PercentPattern.Matches(labels[current]);
            for (var matchIndex = matches.Count - 1; matchIndex >= 0; matchIndex--)
            {
                var match = matches[matchIndex];
                if (double.TryParse(match.Groups["value"].Value,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var value))
                {
                    return Math.Clamp(value, 0d, 100d);
                }
            }
        }

        return null;
    }

    private static bool IsAnyUsageLabel(string label) =>
        IsUsageLabel(label, "5-hour limit") ||
        IsUsageLabel(label, "Weekly · all models") ||
        IsUsageLabel(label, "Weekly · Fable");

    private static bool IsUsageLabel(string actual, string expected)
    {
        var normalizedActual = NormalizeLabel(actual);
        var normalizedExpected = NormalizeLabel(expected);
        return normalizedActual.Equals(normalizedExpected, StringComparison.Ordinal) ||
               normalizedActual.StartsWith(normalizedExpected + " ", StringComparison.Ordinal);
    }

    private static string NormalizeLabel(string value)
    {
        var normalized = Regex.Replace(value.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ");
        return normalized.Trim();
    }

    private static void TryCloseUsagePopover(AutomationElement window)
    {
        try
        {
            var dialogCondition = new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, "Usage"),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window));
            var dialog = window.FindFirst(TreeScope.Descendants, dialogCondition);
            if (dialog?.TryGetCurrentPattern(WindowPattern.Pattern, out var pattern) == true &&
                pattern is WindowPattern windowPattern)
            {
                windowPattern.Close();
                return;
            }

            foreach (var usageWindow in FindClaudeWindows())
            {
                if (usageWindow.Current.Name.Contains("Usage", StringComparison.OrdinalIgnoreCase) &&
                    usageWindow.TryGetCurrentPattern(WindowPattern.Pattern, out var usagePattern) &&
                    usagePattern is WindowPattern usageWindowPattern)
                {
                    usageWindowPattern.Close();
                    return;
                }
            }

            var handle = new nint(window.Current.NativeWindowHandle);
            if (handle != nint.Zero)
            {
                PostMessage(handle, WindowKeyDown, new nint(VirtualKeyEscape), nint.Zero);
                PostMessage(handle, WindowKeyUp, new nint(VirtualKeyEscape), nint.Zero);
            }
        }
        catch (Exception exception) when (exception is ElementNotAvailableException or InvalidOperationException)
        {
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

    private delegate bool EnumWindowsCallback(nint windowHandle, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint windowHandle, uint message, nint wordParameter,
        nint longParameter);
}
