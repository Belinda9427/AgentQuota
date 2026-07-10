using System.Collections.ObjectModel;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushConverter = System.Windows.Media.BrushConverter;
using MediaBrushes = System.Windows.Media.Brushes;
using System.Windows.Media;
using AgentQuota.Windows.Models;
using AgentQuota.Windows.Services;

namespace AgentQuota.Windows.ViewModels;

public sealed class ProviderViewModel : ObservableObject
{
    private string _name = string.Empty;
    private string _badge = "--";
    private string _plan = "检测中";
    private string _error = string.Empty;
    private string _freshness = string.Empty;
    private MediaBrush _accentBrush = MediaBrushes.Gray;

    public ProviderViewModel(ProviderSnapshot snapshot)
    {
        Id = snapshot.Id;
        IconSource = AgentIconProvider.Get(snapshot.Id);
        Apply(snapshot);
    }

    public string Id { get; }
    public ImageSource? IconSource { get; }
    public bool HasIcon => IconSource is not null;
    public string Name { get => _name; private set => SetProperty(ref _name, value); }
    public string Badge { get => _badge; private set => SetProperty(ref _badge, value); }
    public string Plan { get => _plan; private set => SetProperty(ref _plan, value); }
    public string Error { get => _error; private set => SetProperty(ref _error, value); }
    public bool HasError => !string.IsNullOrEmpty(Error);
    public string Freshness { get => _freshness; private set => SetProperty(ref _freshness, value); }
    public MediaBrush AccentBrush { get => _accentBrush; private set => SetProperty(ref _accentBrush, value); }
    public ObservableCollection<QuotaMetricViewModel> Metrics { get; } = [];
    public ObservableCollection<QuotaMetricViewModel> CompactMetrics { get; } = [];

    public void Apply(ProviderSnapshot snapshot)
    {
        Name = snapshot.Name;
        Badge = snapshot.Badge;
        Plan = string.IsNullOrWhiteSpace(snapshot.Plan) ? "已连接" : snapshot.Plan;
        Error = snapshot.Error ?? string.Empty;
        RaisePropertyChanged(nameof(HasError));
        AccentBrush = (MediaBrush)new MediaBrushConverter().ConvertFromString(snapshot.Accent)!;
        Freshness = snapshot.IsCached
            ? "缓存数据"
            : $"{snapshot.UpdatedAt.LocalDateTime:HH:mm} 更新";

        Metrics.Clear();
        CompactMetrics.Clear();
        foreach (var metric in snapshot.Metrics)
        {
            var item = new QuotaMetricViewModel(metric);
            Metrics.Add(item);
            if (CompactMetrics.Count < 2)
            {
                CompactMetrics.Add(item);
            }
        }
    }
}
