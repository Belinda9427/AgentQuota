using System.Windows;
using AgentQuota.Windows.Services;

namespace AgentQuota.Windows;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private AppController? _controller;

    public App()
    {
        DispatcherUnhandledException += (_, args) =>
            CrashLog.Write("dispatcher", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                CrashLog.Write("app-domain", exception);
            }
        };
    }

    private async void OnStartup(object sender, StartupEventArgs e)
    {
        _singleInstanceMutex = new Mutex(true, @"Local\AgentQuotaWindows.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show("AgentQuota 已经在运行，请从系统托盘打开。", "AgentQuota",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        try
        {
            var background = e.Args.Any(arg => arg.Equals("--background", StringComparison.OrdinalIgnoreCase));
            _controller = await AppController.CreateAsync(background);
        }
        catch (Exception exception)
        {
            CrashLog.Write("startup", exception);
            System.Windows.MessageBox.Show("AgentQuota 启动失败。应用未读取或上传任何凭据。", "AgentQuota",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _controller?.Dispose();
        _singleInstanceMutex?.Dispose();
    }
}
