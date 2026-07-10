namespace AgentQuota.Windows.Models;

public sealed record ProviderSnapshot(
    string Id,
    string Name,
    string Badge,
    string Accent,
    string? Plan,
    IReadOnlyList<QuotaMetric> Metrics,
    DateTimeOffset UpdatedAt,
    string? Error = null,
    bool IsCached = false)
{
    public static ProviderSnapshot Unavailable(
        string id,
        string name,
        string badge,
        string accent,
        IEnumerable<(string Id, string Label)> metricDefinitions,
        string error) =>
        new(
            id,
            name,
            badge,
            accent,
            null,
            metricDefinitions.Select(metric => new QuotaMetric(metric.Id, metric.Label, null)).ToArray(),
            DateTimeOffset.Now,
            error);
}
