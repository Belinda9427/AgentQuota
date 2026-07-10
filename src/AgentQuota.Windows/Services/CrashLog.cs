namespace AgentQuota.Windows.Services;

internal static class CrashLog
{
    public static void Write(string stage, Exception exception)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AgentQuotaWindows");
            Directory.CreateDirectory(directory);
            var entry = $"[{DateTimeOffset.Now:O}] {stage}{Environment.NewLine}" +
                        SecretRedactor.Redact(exception.ToString()) + Environment.NewLine + Environment.NewLine;
            File.AppendAllText(Path.Combine(directory, "crash.log"), entry);
        }
        catch
        {
            // Crash reporting must never cause a second failure.
        }
    }
}
