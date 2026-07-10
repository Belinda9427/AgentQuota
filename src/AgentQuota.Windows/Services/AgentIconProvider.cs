using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentQuota.Windows.Services;

internal static class AgentIconProvider
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object CacheLock = new();

    public static ImageSource? Get(string providerId)
    {
        lock (CacheLock)
        {
            if (!Cache.TryGetValue(providerId, out var cached))
            {
                cached = Load(providerId);
                Cache[providerId] = cached;
            }

            return cached;
        }
    }

    private static ImageSource? Load(string providerId)
    {
        var executable = providerId.ToLowerInvariant() switch
        {
            "claude" => FindProcessExecutable("claude", path =>
                path.Contains("WindowsApps\\Claude_", StringComparison.OrdinalIgnoreCase)),
            "codex" => FindProcessExecutable("ChatGPT", path =>
                path.Contains("WindowsApps\\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)),
            "cursor" => FindProcessExecutable("Cursor", _ => true),
            _ => null
        };

        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
        {
            return null;
        }

        try
        {
            using var icon = Icon.ExtractAssociatedIcon(executable);
            if (icon is null)
            {
                return null;
            }

            var source = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            source.Freeze();
            return source;
        }
        catch (Exception) when (executable is not null)
        {
            return null;
        }
    }

    private static string? FindProcessExecutable(string processName, Func<string, bool> preferred)
    {
        string? fallback = null;
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        continue;
                    }

                    fallback ??= path;
                    if (preferred(path))
                    {
                        return path;
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        return fallback;
    }
}
