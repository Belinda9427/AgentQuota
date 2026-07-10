using System.Text.Json;
using AgentQuota.Windows.Models;
using AgentQuota.Windows.Providers;

namespace AgentQuota.Windows.Services;

public sealed class UsageCoordinator : IDisposable
{
    private static readonly JsonSerializerOptions CacheOptions = new() { WriteIndented = false };
    private static readonly TimeSpan MaximumErrorCacheAge = TimeSpan.FromMinutes(15);
    private readonly IReadOnlyList<IUsageProvider> _providers;
    private readonly string _cachePath;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private System.Threading.Timer? _timer;
    private IReadOnlyList<ProviderSnapshot> _snapshots = [];

    public UsageCoordinator(IEnumerable<IUsageProvider> providers, string dataDirectory)
    {
        _providers = providers.ToArray();
        _cachePath = Path.Combine(dataDirectory, "quota-cache.json");
    }

    public event EventHandler<IReadOnlyList<ProviderSnapshot>>? SnapshotsChanged;

    public IReadOnlyList<ProviderSnapshot> Snapshots => _snapshots;

    public async Task LoadCacheAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(_cachePath))
            {
                return;
            }

            await using var stream = File.OpenRead(_cachePath);
            var cached = await JsonSerializer.DeserializeAsync<List<ProviderSnapshot>>(stream, CacheOptions,
                cancellationToken);
            if (cached is { Count: > 0 })
            {
                _snapshots = cached.Select(snapshot => snapshot with { IsCached = true }).ToArray();
                SnapshotsChanged?.Invoke(this, _snapshots);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // A corrupt cache is disposable. Live refresh remains the source of truth.
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!await _refreshLock.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            var tasks = _providers.Select(provider => SafeRefreshAsync(provider, timeout.Token));
            var refreshed = await Task.WhenAll(tasks);
            _snapshots = refreshed.Select(KeepLastKnownQuotaOnError).ToArray();
            SnapshotsChanged?.Invoke(this, _snapshots);
            await SaveCacheAsync(_snapshots, cancellationToken);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private ProviderSnapshot KeepLastKnownQuotaOnError(ProviderSnapshot current)
    {
        if (string.IsNullOrWhiteSpace(current.Error))
        {
            return current;
        }

        var prior = _snapshots.FirstOrDefault(snapshot => snapshot.Id == current.Id);
        return prior?.Metrics.Any(metric => metric.UsedPercent is not null) == true &&
               DateTimeOffset.Now - prior.UpdatedAt <= MaximumErrorCacheAge
            ? prior with { Error = current.Error, IsCached = true }
            : current;
    }

    public void SetRefreshInterval(int minutes)
    {
        var safeMinutes = Math.Clamp(minutes, 1, 60);
        _timer?.Dispose();
        _timer = new System.Threading.Timer(_ => _ = RefreshAsync(), null,
            TimeSpan.FromMinutes(safeMinutes), TimeSpan.FromMinutes(safeMinutes));
    }

    private async Task<ProviderSnapshot> SafeRefreshAsync(IUsageProvider provider,
        CancellationToken cancellationToken)
    {
        try
        {
            return await provider.RefreshAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            var prior = _snapshots.FirstOrDefault(snapshot => snapshot.Id == provider.Id);
            return prior is null
                ? new ProviderSnapshot(provider.Id, provider.Id, "--", "#8B93A7", null, [],
                    DateTimeOffset.Now, "查询超时")
                : prior with { Error = "查询超时", IsCached = true };
        }
        catch
        {
            var prior = _snapshots.FirstOrDefault(snapshot => snapshot.Id == provider.Id);
            return prior is null
                ? new ProviderSnapshot(provider.Id, provider.Id, "--", "#8B93A7", null, [],
                    DateTimeOffset.Now, "额度查询发生异常")
                : prior with { Error = "额度查询发生异常", IsCached = true };
        }
    }

    private async Task SaveCacheAsync(IReadOnlyList<ProviderSnapshot> snapshots,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_cachePath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = _cachePath + ".tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(stream, snapshots, CacheOptions, cancellationToken);
        }

        File.Move(temporaryPath, _cachePath, true);
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _refreshLock.Dispose();
        foreach (var disposable in _providers.OfType<IDisposable>())
        {
            disposable.Dispose();
        }
    }
}
