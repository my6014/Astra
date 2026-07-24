using System.Collections.ObjectModel;
using System.Linq;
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

    /// <summary>
    /// Raised when the server returns a tool result that requires client-side execution
    /// (e.g., open_application). Subscribe to handle local tool calls.
    /// </summary>
    public event Action<ToolLog>? ClientActionRequested;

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

            // ReAct step building state
            var buildingStep = false;
            var currentStep = new ReActStepInfo();

            // Plan tracking state
            var hasPlan = false;

            await foreach (var evt in _client.ChatStreamEventsAsync(request))
            {
                switch (evt.Type)
                {
                    case StreamEventType.PlanCreated:
                        hasPlan = true;
                        _currentStreamingMessage.HasPlan = true;
                        _currentStreamingMessage.PlanOverview = evt.Overview ?? string.Empty;

                        if (evt.SubTasks != null)
                        {
                            foreach (var st in evt.SubTasks)
                            {
                                _currentStreamingMessage.PlanSubTasks.Add(new PlanSubTaskItem
                                {
                                    SubtaskId = st.Id,
                                    Description = st.Description,
                                    Status = "pending",
                                    StatusIcon = "○"
                                });
                            }
                        }
                        break;

                    case StreamEventType.SubTaskStart:
                        if (hasPlan)
                        {
                            var item = _currentStreamingMessage.PlanSubTasks
                                .FirstOrDefault(s => s.SubtaskId == evt.SubTaskId);
                            if (item != null)
                            {
                                item.Status = "active";
                                item.StatusIcon = "◉";
                                // Trigger status color update
                                item.OnPropertyChanged(nameof(item.StatusColor));
                            }
                        }
                        break;

                    case StreamEventType.SubTaskDone:
                        if (hasPlan)
                        {
                            var item = _currentStreamingMessage.PlanSubTasks
                                .FirstOrDefault(s => s.SubtaskId == evt.SubTaskId);
                            if (item != null)
                            {
                                item.Status = evt.Ok ? "done" : "failed";
                                item.StatusIcon = evt.Ok ? "✓" : "✗";
                                item.OnPropertyChanged(nameof(item.StatusColor));
                            }
                        }
                        break;

                    case StreamEventType.PlanComplete:
                        // All subtasks done – plan summary will be in the text content
                        break;

                    case StreamEventType.StepStart:
                        buildingStep = true;
                        currentStep = new ReActStepInfo { Turn = evt.Turn };
                        break;

                    case StreamEventType.StepThought:
                        if (buildingStep)
                            currentStep.Thought = evt.Text ?? string.Empty;
                        break;

                    case StreamEventType.StepAction:
                        if (buildingStep)
                        {
                            currentStep.Actions.Add(new ReActActionItem
                            {
                                Tool = evt.Tool ?? string.Empty,
                                Args = evt.Args
                            });

                            // Check for client-side tool execution
                            if (evt.Tool == "open_application")
                            {
                                var clientArgs = evt.Args ?? new Dictionary<string, object>();
                                ClientActionRequested?.Invoke(new ToolLog
                                {
                                    Tool = evt.Tool,
                                    Args = clientArgs
                                });
                            }
                        }
                        break;

                    case StreamEventType.StepObservation:
                        if (buildingStep && evt.Result != null)
                        {
                            // Format observation result as string
                            var obsStr = evt.Result.TryGetValue("result", out var r)
                                ? r?.ToString() ?? ""
                                : System.Text.Json.JsonSerializer.Serialize(evt.Result);
                            currentStep.Observations.Add(obsStr);

                            // Finish this step and add to message
                            _currentStreamingMessage.Steps.Add(currentStep);
                            buildingStep = false;
                        }
                        break;

                    case StreamEventType.Text:
                        _currentStreamingMessage.Content += evt.Text ?? string.Empty;
                        break;

                    case StreamEventType.Done:
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            if (_currentStreamingMessage != null)
                _currentStreamingMessage.Content = $"\u26a0\ufe0f {ex.Message}";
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
