namespace AgentQuota.Windows.Models;

public sealed record QuotaMetric(
    string Id,
    string Label,
    double? UsedPercent,
    DateTimeOffset? ResetsAt = null,
    string? Detail = null)
{
    public double? RemainingPercent => UsedPercent is null
        ? null
        : Math.Clamp(100d - UsedPercent.Value, 0d, 100d);
}
