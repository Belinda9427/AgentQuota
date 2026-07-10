using AgentQuota.Windows.Models;

namespace AgentQuota.Windows.ViewModels;

public sealed class QuotaMetricViewModel
{
    public QuotaMetricViewModel(QuotaMetric metric)
    {
        Id = metric.Id;
        Label = metric.Label;
        IsAvailable = metric.RemainingPercent is not null;
        RemainingPercent = metric.RemainingPercent ?? 0d;
        RemainingText = metric.RemainingPercent is { } remaining ? $"{remaining:0}%" : "N/A";
        CompactLabel = FormatCompactLabel(metric.Id, metric.Label);
        UsedText = metric.UsedPercent is { } used ? $"已用 {used:0}%" : "暂无真实额度数据";
        ResetText = FormatReset(metric.ResetsAt);
    }

    public string Id { get; }
    public string Label { get; }
    public bool IsAvailable { get; }
    public double RemainingPercent { get; }
    public string RemainingText { get; }
    public string CompactLabel { get; }
    public string UsedText { get; }
    public string ResetText { get; }

    private static string FormatCompactLabel(string id, string label)
    {
        if (id.Contains("session", StringComparison.OrdinalIgnoreCase))
        {
            return "5H";
        }

        if (id.Contains("weekly", StringComparison.OrdinalIgnoreCase))
        {
            return "7D";
        }

        if (id.Contains("api", StringComparison.OrdinalIgnoreCase))
        {
            return "API";
        }

        if (id.Contains("cycle", StringComparison.OrdinalIgnoreCase) ||
            id.Contains("billing", StringComparison.OrdinalIgnoreCase))
        {
            return "周期";
        }

        return label.Length <= 4 ? label : label[..4];
    }

    private static string FormatReset(DateTimeOffset? reset)
    {
        if (reset is null)
        {
            return "重置时间未知";
        }

        var remaining = reset.Value - DateTimeOffset.Now;
        if (remaining <= TimeSpan.Zero)
        {
            return "即将重置";
        }

        if (remaining.TotalDays >= 1)
        {
            return $"{remaining.Days} 天 {remaining.Hours} 小时后重置";
        }

        if (remaining.TotalHours >= 1)
        {
            return $"{(int)remaining.TotalHours} 小时 {remaining.Minutes} 分后重置";
        }

        return $"{Math.Max(1, remaining.Minutes)} 分钟后重置";
    }
}
