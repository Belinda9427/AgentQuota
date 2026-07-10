using System.Windows;
using AgentQuota.Windows.Providers;
using AgentQuota.Windows.Services;
using AgentQuota.Windows.ViewModels;

namespace AgentQuota.Windows;

public sealed class AppController : IDisposable
{
    private readonly UsageCoordinator _coordinator;
    private readonly MainViewModel _viewModel;
    private readonly MainWindow _mainWindow;
    private readonly FloatingWindow _floatingWindow;
    private readonly TrayIconService _trayIcon;
    private bool _isExiting;
    private bool _disposed;

    private AppController(UsageCoordinator coordinator, MainViewModel viewModel,
        MainWindow mainWindow, FloatingWindow floatingWindow, TrayIconService trayIcon)
    {
        _coordinator = coordinator;
        _viewModel = viewModel;
        _mainWindow = mainWindow;
        _floatingWindow = floatingWindow;
        _trayIcon = trayIcon;

        _viewModel.FloatingVisibilityChanged += (_, visible) => SetFloatingVisible(visible);
        _floatingWindow.OpenDashboardRequested += (_, _) => ShowDashboard();
        _floatingWindow.RefreshRequested += async (_, _) => await _viewModel.RefreshAsync();
        _floatingWindow.HideRequested += (_, _) => _viewModel.ShowFloatingWidget = false;
        _floatingWindow.ExitRequested += (_, _) => Exit();
        _floatingWindow.PositionCommitted += (_, position) =>
            _viewModel.SaveFloatingPosition(position.Left, position.Top);
    }

    public static async Task<AppController> CreateAsync(bool background)
    {
        var settingsStore = new AppSettingsStore();
        var settings = await settingsStore.LoadAsync();
        var startupManager = new StartupManager();
        var providers = new IUsageProvider[]
        {
            new ClaudeUsageProvider(),
            new CodexUsageProvider(),
            new CursorUsageProvider()
        };
        var coordinator = new UsageCoordinator(providers, settingsStore.DataDirectory);
        var viewModel = new MainViewModel(coordinator, settingsStore, startupManager, settings);
        var mainWindow = new MainWindow(viewModel);
        var floatingWindow = new FloatingWindow(viewModel);

        AppController? controller = null;
        var tray = new TrayIconService(
            () => controller?.ShowDashboard(),
            () => _ = viewModel.RefreshAsync(),
            () => controller?.ToggleFloating(),
            () => controller?.Exit());
        controller = new AppController(coordinator, viewModel, mainWindow, floatingWindow, tray);
        controller.PositionFloatingWindow();

        if (!background)
        {
            controller.ShowDashboard();
        }

        controller.SetFloatingVisible(viewModel.ShowFloatingWidget);
        await viewModel.InitializeAsync();
        return controller;
    }

    public void ShowDashboard()
    {
        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
    }

    public void ToggleFloating() => _viewModel.ShowFloatingWidget = !_viewModel.ShowFloatingWidget;

    private void SetFloatingVisible(bool visible)
    {
        if (visible)
        {
            if (!_floatingWindow.IsVisible)
            {
                _floatingWindow.Show();
            }
        }
        else
        {
            _floatingWindow.Hide();
        }
    }

    private void PositionFloatingWindow()
    {
        var position = _viewModel.FloatingPosition;
        if (position.Left is { } left && position.Top is { } top)
        {
            _floatingWindow.Left = left;
            _floatingWindow.Top = top;
            return;
        }

        var workArea = SystemParameters.WorkArea;
        _floatingWindow.Left = workArea.Right - _floatingWindow.Width - 20;
        _floatingWindow.Top = workArea.Top + 18;
    }

    public void Exit()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _mainWindow.AllowClose = true;
        _mainWindow.Close();
        _floatingWindow.Close();
        Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _trayIcon.Dispose();
        _coordinator.Dispose();
    }
}
