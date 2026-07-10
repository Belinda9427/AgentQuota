using AgentQuota.Windows.Models;

namespace AgentQuota.Windows.Providers;

public interface IUsageProvider
{
    string Id { get; }
    Task<ProviderSnapshot> RefreshAsync(CancellationToken cancellationToken);
}
