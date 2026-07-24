using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Astra.Core.ViewModels;
using Astra.Core.Services;
using Astra.Agent.Tools;

namespace Astra.Hud;

public partial class ChatWindow : Window
{
    private readonly ChatViewModel _vm;
    private readonly ToolManager? _toolManager;

    public ChatWindow(AIServerClient client, ToolManager? toolManager = null)
    {
        InitializeComponent();
        _vm = new ChatViewModel(client);
        _toolManager = toolManager;
        DataContext = _vm;

        _vm.Messages.CollectionChanged += (s, e) =>
        {
            Dispatcher.Invoke(() =>
            {
                MessageScroll.ScrollToEnd();
            });
        };

        // Handle client-side tool execution requests from the server
        _vm.ClientActionRequested += OnClientActionRequested;

        Loaded += (s, e) => InputBox.Focus();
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
        catch
        {
            // Silently fail – server-side execution already logged the attempt
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            if (_vm.SendCommand.CanExecute(null))
                _vm.SendCommand.Execute(null);
        }
    }
}
