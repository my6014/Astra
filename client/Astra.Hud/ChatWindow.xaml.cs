using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Astra.Core.ViewModels;
using Astra.Core.Services;

namespace Astra.Hud;

public partial class ChatWindow : Window
{
    private readonly ChatViewModel _vm;

    public ChatWindow(AIServerClient client)
    {
        InitializeComponent();
        _vm = new ChatViewModel(client);
        DataContext = _vm;

        _vm.Messages.CollectionChanged += (s, e) =>
        {
            Dispatcher.Invoke(() =>
            {
                MessageScroll.ScrollToEnd();
            });
        };

        Loaded += (s, e) => InputBox.Focus();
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
