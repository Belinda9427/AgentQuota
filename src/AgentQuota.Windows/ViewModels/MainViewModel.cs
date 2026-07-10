using System.Collections.ObjectModel;
using System.Windows;
using AgentQuota.Windows.Models;
using AgentQuota.Windows.Services;

namespace AgentQuota.Windows.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly UsageCoordinator _coordinator;
    private readonly AppSettingsStore _settingsStore;
    private readonly StartupManager _startupManager;
    private readonly AppSettings _settings;
    private bool _isRefreshing;
    private string _statusText = "正在读取本机额度";
    private string _lastUpdatedText = "尚未更新";
    private bool _showFloatingWidget;
    private bool _launchAtLogin;
    private int _refreshIntervalMinutes;

    public MainViewModel(UsageCoordinator coordinator, AppSettingsStore settingsStore,
        StartupManager startupManager, AppSettings settings)
    {
        _coordinator = coordinator;
        _settingsStore = settingsStore;
        _startupManager = startupManager;
        _settings = settings;
        _showFloatingWidget = settings.ShowFloatingWidget;
        _launchAtLogin = startupManager.IsEnabled();
        _refreshIntervalMinutes = NormalizeInterval(settings.RefreshIntervalMinutes);
        _coordinator.SnapshotsChanged += OnSnapshotsChanged;
    }

    public event EventHandler<bool>? FloatingVisibilityChanged;

    public ObservableCollection<ProviderViewModel> Providers { get; } = [];
    public IReadOnlyList<int> RefreshIntervals { get; } = [1, 5, 10, 15];

    public bool IsRefreshing
    {
        get => _isRefreshing;
        private set => SetProperty(ref _isRefreshing, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    public bool ShowFloatingWidget
    {
        get => _showFloatingWidget;
        set
        {
            if (!SetProperty(ref _showFloatingWidget, value))
            {
                return;
            }

            _settings.ShowFloatingWidget = value;
            FloatingVisibilityChanged?.Invoke(this, value);
            _ = SaveSettingsAsync();
        }
    }

    public bool LaunchAtLogin
    {
        get => _launchAtLogin;
        set
        {
            if (!SetProperty(ref _launchAtLogin, value))
            {
                return;
            }

            try
            {
                _startupManager.SetEnabled(value);
                _settings.LaunchAtLogin = value;
                StatusText = value ? "已设置开机启动" : "已关闭开机启动";
            }
            catch
            {
                _launchAtLogin = !value;
                RaisePropertyChanged();
                StatusText = "开机启动设置失败";
            }

            _ = SaveSettingsAsync();
        }
    }

    public int RefreshIntervalMinutes
    {
        get => _refreshIntervalMinutes;
        set
        {
            value = NormalizeInterval(value);
            if (!SetProperty(ref _refreshIntervalMinutes, value))
            {
                return;
            }

            _settings.RefreshIntervalMinutes = value;
            _coordinator.SetRefreshInterval(value);
            _ = SaveSettingsAsync();
        }
    }

    public async Task InitializeAsync()
    {
        await _coordinator.LoadCacheAsync();
        _coordinator.SetRefreshInterval(RefreshIntervalMinutes);
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (IsRefreshing)
        {
            return;
        }

        IsRefreshing = true;
        StatusText = "正在更新真实剩余额度";
        try
        {
            await _coordinator.RefreshAsync();
            StatusText = Providers.Any(provider => provider.HasError)
                ? "部分 Agent 暂时无法读取额度"
                : "全部 Agent 已更新";
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    public void SaveFloatingPosition(double left, double top)
    {
        _settings.FloatingLeft = left;
        _settings.FloatingTop = top;
        _ = SaveSettingsAsync();
    }

    public (double? Left, double? Top) FloatingPosition =>
        (_settings.FloatingLeft, _settings.FloatingTop);

    private void OnSnapshotsChanged(object? sender, IReadOnlyList<ProviderSnapshot> snapshots)
    {
        _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(() => ApplySnapshots(snapshots));
    }

    private void ApplySnapshots(IReadOnlyList<ProviderSnapshot> snapshots)
    {
        var order = new[] { "claude", "codex", "cursor" };
        foreach (var snapshot in snapshots.OrderBy(snapshot => Array.IndexOf(order, snapshot.Id)))
        {
            var existing = Providers.FirstOrDefault(provider => provider.Id == snapshot.Id);
            if (existing is null)
            {
                Providers.Add(new ProviderViewModel(snapshot));
            }
            else
            {
                existing.Apply(snapshot);
            }
        }

        var latest = snapshots.Select(snapshot => snapshot.UpdatedAt).DefaultIfEmpty().Max();
        LastUpdatedText = latest == default ? "尚未更新" : $"最后更新 {latest.LocalDateTime:HH:mm:ss}";
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            await _settingsStore.SaveAsync(_settings);
        }
        catch
        {
            StatusText = "本地设置保存失败";
        }
    }

    private static int NormalizeInterval(int value) => value is 1 or 5 or 10 or 15 ? value : 5;
}
