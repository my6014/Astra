using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Astra.Core.Models;
using Astra.Core.Services;

namespace Astra.Core.ViewModels;

public partial class ChatViewModel : ObservableObject
{
    private readonly AIServerClient _client;
    private ChatMessage? _currentStreamingMessage;

    public ObservableCollection<ChatMessage> Messages { get; } = new();

    [ObservableProperty]
    private string _inputText = string.Empty;

    [ObservableProperty]
    private bool _isSending;

    public IRelayCommand SendCommand { get; }
    public IRelayCommand ClearCommand { get; }

    public ChatViewModel(AIServerClient client)
    {
        _client = client;
        SendCommand = new RelayCommand(OnSend, CanSend);
        ClearCommand = new RelayCommand(OnClear);
    }

    private bool CanSend() => !string.IsNullOrWhiteSpace(InputText) && !IsSending;

    private async void OnSend()
    {
        if (!CanSend()) return;

        var userContent = InputText.Trim();
        InputText = string.Empty;
        IsSending = true;
        SendCommand.NotifyCanExecuteChanged();

        var history = Messages
            .Where(m => !string.IsNullOrEmpty(m.Content))
            .Select(m => new ChatMessage { Role = m.Role, Content = m.Content })
            .ToList();

        var userMessage = new ChatMessage { Role = "user", Content = userContent };
        Messages.Add(userMessage);

        _currentStreamingMessage = new ChatMessage
        {
            Role = "assistant",
            Content = string.Empty,
            IsStreaming = true
        };
        Messages.Add(_currentStreamingMessage);

        try
        {
            var request = new ChatRequest
            {
                Message = userContent,
                History = history
            };

            await foreach (var chunk in _client.ChatStreamAsync(request))
            {
                _currentStreamingMessage.Content += chunk;
            }
        }
        catch (Exception ex)
        {
            if (_currentStreamingMessage != null)
                _currentStreamingMessage.Content = $"\u26a0\uFE0F {ex.Message}";
        }
        finally
        {
            if (_currentStreamingMessage != null)
                _currentStreamingMessage.IsStreaming = false;
            _currentStreamingMessage = null;
            IsSending = false;
            SendCommand.NotifyCanExecuteChanged();
        }
    }

    private void OnClear()
    {
        Messages.Clear();
    }

    partial void OnInputTextChanged(string value)
    {
        SendCommand.NotifyCanExecuteChanged();
    }
}
