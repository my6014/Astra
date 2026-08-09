using System.Windows;
using System.Windows.Media.Animation;
using Astra.Core.Services;

namespace Astra.Hud;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;

    static App()
    {
        Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(Timeline),
            new FrameworkPropertyMetadata(60));
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstanceMutex = new Mutex(
            initiallyOwned: true,
            name: "Local\\Astra.DesktopCompanion",
            createdNew: out var isFirstInstance);

        if (!isFirstInstance)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown(0);
            return;
        }

        AppLogger.Initialize();
        AppLogger.Info("application", "Astra client starting");

        DispatcherUnhandledException += (_, args) =>
            AppLogger.Error("dispatcher", "Unhandled UI exception", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                AppLogger.Error("app-domain", "Unhandled application exception", exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLogger.Error("task-scheduler", "Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        base.OnStartup(e);

        try
        {
            var mainWindow = new HUDWindow();
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception exception)
        {
            AppLogger.Error("application", "Unable to create the Astra companion window", exception);
            System.Windows.MessageBox.Show(
                $"Astra 启动失败。\n\n{exception.Message}\n\n日志：{AppLogger.CurrentLogPath}",
                "Astra 启动错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLogger.Info("application", "Astra client stopped");

        if (_singleInstanceMutex != null)
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }

        base.OnExit(e);
    }
}
