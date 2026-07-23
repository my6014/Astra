using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Astra.Core.ViewModels;
using Astra.Core.Services;
using Astra.Agent.SystemMonitor;

namespace Astra.Hud;

public partial class HUDWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly SystemMonitorService _monitor;
    private readonly ConfigService _config;
    private PeriodicTimer? _statusTimer;

    public HUDWindow()
    {
        InitializeComponent();

        _config = new ConfigService();
        _vm = new MainViewModel();
        _monitor = new SystemMonitorService();
        DataContext = _vm;

        Loaded += HUDWindow_Loaded;
        Closing += HUDWindow_Closing;
    }

    private void HUDWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (TryFindResource("CoreRotate") is Storyboard sb1)
            sb1.Begin();
        if (TryFindResource("ScanLine") is Storyboard sb2)
            sb2.Begin();
        if (TryFindResource("PulseRing") is Storyboard sb3)
            sb3.Begin();

        _ = StartStatusPollingAsync();
        _ = CheckServerHealthAsync();
    }

    private void HUDWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _statusTimer?.Dispose();
    }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private async Task StartStatusPollingAsync()
    {
        var settings = _config.LoadSettings();
        var interval = TimeSpan.FromMilliseconds(settings.System.StatusPollIntervalMs);
        _statusTimer = new PeriodicTimer(interval);

        while (await _statusTimer.WaitForNextTickAsync())
        {
            try
            {
                var status = _monitor.GetStatus();
                Dispatcher.Invoke(() =>
                {
                    _vm.CpuUsage = status.CpuUsage;
                    _vm.MemoryUsage = status.MemoryUsage;
                    _vm.IsOnline = status.IsOnline;
                });
            }
            catch
            {
            }
        }
    }

    private async Task CheckServerHealthAsync()
    {
        try
        {
            var settings = _config.LoadSettings();
            var client = new AIServerClient(settings.Server);
            var ok = await client.HealthCheckAsync();
            _vm.StatusText = ok ? "Server connected" : "Server offline";
        }
        catch
        {
            _vm.StatusText = "Server unreachable";
        }
    }
}
