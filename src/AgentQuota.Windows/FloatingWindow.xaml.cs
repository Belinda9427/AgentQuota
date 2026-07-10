using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WpfButton = System.Windows.Controls.Button;
using AgentQuota.Windows.ViewModels;

namespace AgentQuota.Windows;

public sealed class WindowPositionEventArgs(double left, double top) : EventArgs
{
    public double Left { get; } = left;
    public double Top { get; } = top;
}

public partial class FloatingWindow : Window
{
    public FloatingWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    public event EventHandler? OpenDashboardRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? HideRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<WindowPositionEventArgs>? PositionCommitted;

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        if (FindAncestor<WpfButton>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            OpenDashboardRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        DragMove();
        PositionCommitted?.Invoke(this, new WindowPositionEventArgs(Left, Top));
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null)
        {
            if (element is T match)
            {
                return match;
            }

            element = VisualTreeHelper.GetParent(element);
        }

        return null;
    }

    private void OnOpenDashboardClick(object sender, RoutedEventArgs e) =>
        OpenDashboardRequested?.Invoke(this, EventArgs.Empty);

    private void OnRefreshClick(object sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnHideClick(object sender, RoutedEventArgs e) =>
        HideRequested?.Invoke(this, EventArgs.Empty);

    private void OnExitClick(object sender, RoutedEventArgs e) =>
        ExitRequested?.Invoke(this, EventArgs.Empty);
}
