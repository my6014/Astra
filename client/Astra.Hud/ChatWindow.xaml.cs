using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Astra.Core.ViewModels;
using Astra.Core.Services;
using Astra.Agent.Tools;

namespace Astra.Hud;

public partial class ChatWindow : Window
{
    private readonly ChatViewModel _vm;
    private readonly ToolManager? _toolManager;
    private ScrollViewer? _messageScroll;
    private bool _followLatest = true;

    public ChatWindow(AIServerClient client, ToolManager? toolManager = null)
    {
        InitializeComponent();
        _vm = new ChatViewModel(client);
        _toolManager = toolManager;
        DataContext = _vm;

        _vm.Messages.CollectionChanged += OnMessagesCollectionChanged;
        _vm.StreamUpdated += OnStreamUpdated;
        _vm.ClientActionRequested += OnClientActionRequested;

        Loaded += ChatWindow_Loaded;
        Closed += ChatWindow_Closed;
    }

    private void ChatWindow_Loaded(object sender, RoutedEventArgs e)
    {
        InputBox.Focus();
        _messageScroll ??= FindVisualChild<ScrollViewer>(MessageList);
        if (_messageScroll != null)
        {
            _messageScroll.ScrollChanged -= MessageScroll_ScrollChanged;
            _messageScroll.ScrollChanged += MessageScroll_ScrollChanged;
        }

        ScrollToLatest();
    }

    private void ChatWindow_Closed(object? sender, EventArgs e)
    {
        if (_messageScroll != null)
            _messageScroll.ScrollChanged -= MessageScroll_ScrollChanged;

        _vm.Messages.CollectionChanged -= OnMessagesCollectionChanged;
        _vm.StreamUpdated -= OnStreamUpdated;
        _vm.ClientActionRequested -= OnClientActionRequested;
        _vm.Dispose();
    }

    private void OnMessagesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        QueueScrollUpdate();
    }

    private void OnStreamUpdated()
    {
        QueueScrollUpdate();
    }

    private void QueueScrollUpdate()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_followLatest)
                ScrollToLatest();
            UpdateScrollToBottomButton();
        }, DispatcherPriority.Background);
    }

    private void MessageScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeightChange == 0)
            _followLatest = IsAtBottom();
        else if (_followLatest)
            QueueScrollUpdate();

        UpdateScrollToBottomButton();
    }

    private bool IsAtBottom()
    {
        return _messageScroll == null ||
               _messageScroll.VerticalOffset >= _messageScroll.ScrollableHeight - 40;
    }

    private void UpdateScrollToBottomButton()
    {
        ScrollToBottomBtn.Visibility = IsAtBottom()
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void ScrollToBottomBtn_Click(object sender, RoutedEventArgs e)
    {
        _followLatest = true;
        ScrollToLatest();
    }

    private void ScrollToLatest()
    {
        if (_vm.Messages.Count > 0)
            MessageList.ScrollIntoView(_vm.Messages[^1]);
    }

    private void OnClientActionRequested(Astra.Core.Models.ToolLog toolLog)
    {
        if (_toolManager == null) return;

        var toolName = toolLog.Tool;
        var args = toolLog.Args ?? new Dictionary<string, object>();
        try
        {
            _toolManager.ExecuteTool(toolName, args);
        }
        catch (Exception exception)
        {
            AppLogger.Error("client-tool", $"Unable to execute {toolName}", exception);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.CancelPendingRequest();
        Hide();
    }

    private void InputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            if (_vm.SendCommand.CanExecute(null))
                _vm.SendCommand.Execute(null);
        }
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match)
                return match;

            var descendant = FindVisualChild<T>(child);
            if (descendant != null)
                return descendant;
        }

        return null;
    }
}
