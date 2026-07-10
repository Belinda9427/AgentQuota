namespace AgentQuota.Windows.Services;

public sealed class AppSettings
{
    public bool ShowFloatingWidget { get; set; } = true;
    public bool LaunchAtLogin { get; set; }
    public int RefreshIntervalMinutes { get; set; } = 5;
    public double? FloatingLeft { get; set; }
    public double? FloatingTop { get; set; }
}
