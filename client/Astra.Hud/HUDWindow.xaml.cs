using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Astra.Agent.SystemMonitor;
using Astra.Agent.Tools;
using Astra.Core.Models;
using Astra.Core.Services;
using Astra.Core.ViewModels;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;

namespace Astra.Hud;

public partial class HUDWindow : Window
{
    private const double SnapDistance = 18;

    private readonly MainViewModel _vm;
    private readonly SystemMonitorService _monitor;
    private readonly ConfigService? _config;
    private readonly AppSettings _settings;
    private readonly AIServerClient _aiClient;
    private readonly ToolManager _toolManager;
    private readonly Stopwatch _uptimeStopwatch = Stopwatch.StartNew();
    private readonly CancellationTokenSource _lifetimeCancellation = new();

    private PeriodicTimer? _statusTimer;
    private ChatWindow? _chatWindow;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _trayShowItem;
    private Forms.ToolStripMenuItem? _trayPinItem;
    private bool _isPinned;
    private bool _isExiting;
    private bool? _serverOnline;
    private string? _startupConfigurationError;

    private static readonly string AstraDataDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Astra");

    private static readonly string StateFile =
        Path.Combine(AstraDataDirectory, "companion_state.json");

    private static readonly string LegacyPositionFile =
        Path.Combine(AstraDataDirectory, "hud_position.txt");

    public HUDWindow()
    {
        InitializeComponent();

        _vm = new MainViewModel { StatusText = "STARTING" };
        _monitor = new SystemMonitorService();

        try
        {
            _config = new ConfigService();
            _settings = _config.LoadSettings();
            AppLogger.Info("configuration", $"Loaded configuration from {_config.ConfigDirectory}");
            foreach (var warning in _config.LastWarnings)
                AppLogger.Warning("configuration", warning);
        }
        catch (Exception exception) when (exception is ConfigurationException or IOException or UnauthorizedAccessException)
        {
            _config = null;
            _settings = new AppSettings();
            _startupConfigurationError = exception.Message;
            AppLogger.Error("configuration", "Unable to load Astra configuration; defaults are active", exception);
        }

        _aiClient = new AIServerClient(_settings.Server);
        _toolManager = new ToolManager();
        DataContext = _vm;

        InitializeTrayIcon();

        Loaded += HUDWindow_Loaded;
        Closing += HUDWindow_Closing;
    }

    private void HUDWindow_Loaded(object sender, RoutedEventArgs e)
    {
        RestoreState();
        SetPinned(_isPinned, save: false);

        BeginStoryboard("OrbitOuter");
        BeginStoryboard("OrbitInner");
        BeginStoryboard("CoreBreathe");
        BeginStoryboard("StatusPulse");
        BeginStoryboard("CompanionEnter");

        _ = StartStatusPollingAsync();
        _ = StartHealthMonitoringAsync();

        if (_startupConfigurationError != null)
        {
            _vm.StatusText = "CONFIG ERROR";
            _trayIcon?.ShowBalloonTip(
                5000,
                "Astra 配置错误",
                _startupConfigurationError[..Math.Min(_startupConfigurationError.Length, 220)],
                Forms.ToolTipIcon.Error);
        }
    }

    private void InitializeTrayIcon()
    {
        _trayShowItem = new Forms.ToolStripMenuItem("隐藏桌宠");
        _trayShowItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ToggleCompanionVisibility));

        var chatItem = new Forms.ToolStripMenuItem("打开聊天");
        chatItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(OpenChat));

        _trayPinItem = new Forms.ToolStripMenuItem("始终置顶") { CheckOnClick = false };
        _trayPinItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() => SetPinned(!_isPinned)));

        var exitItem = new Forms.ToolStripMenuItem("退出 Astra");
        exitItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ExitApplication));

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(chatItem);
        menu.Items.Add(_trayShowItem);
        menu.Items.Add(_trayPinItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new Forms.NotifyIcon
        {
            ContextMenuStrip = menu,
            Icon = Drawing.SystemIcons.Application,
            Text = "Astra Desktop Companion",
            Visible = true,
        };
        _trayIcon.MouseDoubleClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                Dispatcher.BeginInvoke(new Action(ShowCompanion));
        };
    }

    private void HUDWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_isExiting)
        {
            e.Cancel = true;
            HideCompanion();
            return;
        }

        _statusTimer?.Dispose();
        _lifetimeCancellation.Cancel();
        _lifetimeCancellation.Dispose();
        _aiClient.Dispose();
        SaveState();
        DisposeTrayIcon();
    }

    private void DragSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;

        if (e.ClickCount == 2)
        {
            OpenChat();
            return;
        }

        try
        {
            DragMove();
            SnapToWorkArea();
            SaveState();
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void SnapToWorkArea()
    {
        var workArea = SystemParameters.WorkArea;

        if (Math.Abs(Left - workArea.Left) <= SnapDistance)
            Left = workArea.Left;
        else if (Math.Abs((Left + ActualWidth) - workArea.Right) <= SnapDistance)
            Left = workArea.Right - ActualWidth;

        if (Math.Abs(Top - workArea.Top) <= SnapDistance)
            Top = workArea.Top;
        else if (Math.Abs((Top + ActualHeight) - workArea.Bottom) <= SnapDistance)
            Top = workArea.Bottom - ActualHeight;
    }

    private void CoreButton_Click(object sender, RoutedEventArgs e) => OpenChat();

    private void ChatButton_Click(object sender, RoutedEventArgs e) => OpenChat();

    private void PinButton_Click(object sender, RoutedEventArgs e) => SetPinned(!_isPinned);

    private void HideButton_Click(object sender, RoutedEventArgs e) => HideCompanion();

    private void ChatMenuItem_Click(object sender, RoutedEventArgs e) => OpenChat();

    private void PinMenuItem_Click(object sender, RoutedEventArgs e) => SetPinned(PinMenuItem.IsChecked);

    private void HideMenuItem_Click(object sender, RoutedEventArgs e) => HideCompanion();

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e) => ExitApplication();

    private void CompanionMenu_Opened(object sender, RoutedEventArgs e)
    {
        PinMenuItem.IsChecked = _isPinned;
    }

    private void OpenChat()
    {
        if (_chatWindow == null)
        {
            _chatWindow = new ChatWindow(_aiClient, _toolManager);
            _chatWindow.Closed += (_, _) => _chatWindow = null;
        }

        if (!_chatWindow.IsVisible)
            _chatWindow.Show();

        if (_chatWindow.WindowState == WindowState.Minimized)
            _chatWindow.WindowState = WindowState.Normal;

        _chatWindow.Activate();
    }

    private void SetPinned(bool isPinned, bool save = true)
    {
        _isPinned = isPinned;
        Topmost = isPinned;

        PinButton.Background = isPinned
            ? FindResource("AccentDarkBrush") as Brush
            : Brushes.Transparent;
        PinButton.BorderBrush = isPinned
            ? FindResource("AccentBrush") as Brush
            : FindResource("AccentMutedBrush") as Brush;
        PinButton.ToolTip = isPinned ? "取消置顶" : "始终置顶";
        PinMenuItem.IsChecked = isPinned;

        if (_trayPinItem != null)
            _trayPinItem.Checked = isPinned;

        if (save)
            SaveState();
    }

    private void ToggleCompanionVisibility()
    {
        if (IsVisible)
            HideCompanion();
        else
            ShowCompanion();
    }

    private void ShowCompanion()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        UpdateTrayVisibilityText();
    }

    private void HideCompanion()
    {
        SaveState();
        Hide();
        UpdateTrayVisibilityText();
    }

    private void UpdateTrayVisibilityText()
    {
        if (_trayShowItem != null)
            _trayShowItem.Text = IsVisible ? "隐藏桌宠" : "显示桌宠";
    }

    private void ExitApplication()
    {
        _isExiting = true;
        _statusTimer?.Dispose();
        _lifetimeCancellation.Cancel();
        SaveState();
        DisposeTrayIcon();
        _chatWindow?.Close();
        Close();
        System.Windows.Application.Current.Shutdown();
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon == null) return;

        _trayIcon.Visible = false;
        _trayIcon.ContextMenuStrip?.Dispose();
        _trayIcon.Dispose();
        _trayIcon = null;
    }

    private void BeginStoryboard(string resourceKey)
    {
        if (TryFindResource(resourceKey) is Storyboard storyboard)
            storyboard.Begin(this);
    }

    private static void AnimateGauge(ScaleTransform transform, double percent)
    {
        var animation = new DoubleAnimation
        {
            From = transform.ScaleX,
            To = Math.Clamp(percent / 100.0, 0, 1),
            Duration = TimeSpan.FromMilliseconds(400),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd,
        };

        transform.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            animation,
            HandoffBehavior.SnapshotAndReplace);
    }

    private void SaveState()
    {
        if (!double.IsFinite(Left) || !double.IsFinite(Top))
        {
            AppLogger.Warning("companion-state", "Skipped companion state with non-finite coordinates");
            return;
        }

        try
        {
            Directory.CreateDirectory(AstraDataDirectory);
            var state = new CompanionState
            {
                Left = Left,
                Top = Top,
                IsPinned = _isPinned,
            };
            File.WriteAllText(StateFile, JsonSerializer.Serialize(state));
        }
        catch (Exception exception)
        {
            AppLogger.Warning("companion-state", "Unable to save companion state", exception);
        }
    }

    private void RestoreState()
    {
        var restored = false;

        try
        {
            if (File.Exists(StateFile))
            {
                var state = JsonSerializer.Deserialize<CompanionState>(File.ReadAllText(StateFile));
                if (state != null && double.IsFinite(state.Left) && double.IsFinite(state.Top))
                {
                    Left = state.Left;
                    Top = state.Top;
                    _isPinned = state.IsPinned;
                    restored = true;
                }
            }
            else if (File.Exists(LegacyPositionFile))
            {
                var parts = File.ReadAllText(LegacyPositionFile).Split('|');
                if (parts.Length == 2 &&
                    double.TryParse(parts[0], out var left) &&
                    double.TryParse(parts[1], out var top))
                {
                    Left = left;
                    Top = top;
                    restored = true;
                }
            }
        }
        catch (Exception exception)
        {
            AppLogger.Warning("companion-state", "Unable to restore companion state", exception);
        }

        if (!restored)
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 28;
            Top = workArea.Bottom - Height - 28;
        }

        KeepInsideVirtualScreen();
    }

    private void KeepInsideVirtualScreen()
    {
        var minLeft = SystemParameters.VirtualScreenLeft;
        var minTop = SystemParameters.VirtualScreenTop;
        var maxLeft = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width;
        var maxTop = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height;

        Left = Math.Clamp(Left, minLeft, Math.Max(minLeft, maxLeft));
        Top = Math.Clamp(Top, minTop, Math.Max(minTop, maxTop));
    }

    private async Task StartStatusPollingAsync()
    {
        var interval = TimeSpan.FromMilliseconds(_settings.System.StatusPollIntervalMs);
        _statusTimer = new PeriodicTimer(interval);
        var failureLogged = false;

        while (await _statusTimer.WaitForNextTickAsync().ConfigureAwait(false))
        {
            try
            {
                var status = _monitor.GetStatus();
                await Dispatcher.InvokeAsync(() =>
                {
                    _vm.CpuUsage = status.CpuUsage;
                    _vm.MemoryUsage = status.MemoryUsage;
                    _vm.MemoryUsedGb = status.MemoryUsedMb / 1024.0;
                    _vm.MemoryTotalGb = status.MemoryTotalMb / 1024.0;
                    _vm.ProcessCount = status.ProcessCount;
                    _vm.NetworkOnline = status.IsOnline;
                    _vm.Uptime = _uptimeStopwatch.Elapsed.ToString(@"hh\:mm\:ss");
                    AnimateGauge(CpuBarScale, status.CpuUsage);
                    AnimateGauge(MemoryBarScale, status.MemoryUsage);
                });

                if (failureLogged)
                {
                    AppLogger.Info("system-monitor", "System metrics recovered");
                    failureLogged = false;
                }
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception exception)
            {
                if (!failureLogged)
                {
                    AppLogger.Error("system-monitor", "Unable to read system metrics", exception);
                    failureLogged = true;
                }
            }
        }
    }

    private async Task StartHealthMonitoringAsync()
    {
        var retryDelay = TimeSpan.FromSeconds(1);
        var cancellationToken = _lifetimeCancellation.Token;

        while (!cancellationToken.IsCancellationRequested)
        {
            bool online;
            try
            {
                online = await _aiClient.HealthCheckAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (_serverOnline != online)
            {
                _serverOnline = online;
                await Dispatcher.InvokeAsync(() =>
                {
                    _vm.IsOnline = online;
                    _vm.StatusText = _startupConfigurationError != null
                        ? "CONFIG ERROR"
                        : online
                            ? $"ONLINE // {_settings.Llm.Model}"
                            : "SERVER OFFLINE";
                });

                if (online)
                    AppLogger.Info("server-health", "Astra server is online");
                else
                    AppLogger.Warning("server-health", "Astra server is offline");
            }

            var delay = online ? TimeSpan.FromSeconds(10) : retryDelay;
            retryDelay = online
                ? TimeSpan.FromSeconds(1)
                : TimeSpan.FromSeconds(Math.Min(retryDelay.TotalSeconds * 2, 30));

            try
            {
                await Task.Delay(delay, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private sealed class CompanionState
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public bool IsPinned { get; set; }
    }
}
