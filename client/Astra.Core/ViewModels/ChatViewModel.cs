using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Astra.Core.Models;
using Astra.Core.Services;

namespace Astra.Core.ViewModels;

public partial class ChatViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan StreamUiInterval = TimeSpan.FromMilliseconds(33);

    private readonly AIServerClient _client;
    private CancellationTokenSource? _sendCancellation;
    private ChatMessage? _currentStreamingMessage;

    public ObservableCollection<ChatMessage> Messages { get; } = new();

    [ObservableProperty]
    private string _inputText = string.Empty;

    [ObservableProperty]
    private bool _isSending;

    public event Action<ToolLog>? ClientActionRequested;

    public event Action? StreamUpdated;

    public IAsyncRelayCommand SendCommand { get; }
    public IAsyncRelayCommand RegenerateCommand { get; }
    public IRelayCommand StopCommand { get; }
    public IRelayCommand ClearCommand { get; }

    public ChatViewModel(AIServerClient client)
    {
        _client = client;
        SendCommand = new AsyncRelayCommand(OnSendAsync, CanSend);
        RegenerateCommand = new AsyncRelayCommand(OnRegenerateAsync, CanRegenerate);
        StopCommand = new RelayCommand(CancelPendingRequest, CanStop);
        ClearCommand = new RelayCommand(OnClear);

        Messages.CollectionChanged += (_, _) => RegenerateCommand.NotifyCanExecuteChanged();
    }

    private bool CanSend() => !string.IsNullOrWhiteSpace(InputText) && !IsSending;

    private bool CanStop() => IsSending && _sendCancellation is { IsCancellationRequested: false };

    private bool CanRegenerate()
    {
        if (IsSending || Messages.Count < 2 || Messages[^1].Role != "assistant")
            return false;

        return Messages.Take(Messages.Count - 1).Any(message => message.Role == "user");
    }

    private async Task OnSendAsync()
    {
        if (!CanSend())
            return;

        var userContent = InputText.Trim();
        var history = BuildHistory(Messages.Count);

        InputText = string.Empty;
        Messages.Add(new ChatMessage { Role = "user", Content = userContent });
        await GenerateResponseAsync(userContent, history);
    }

    private async Task OnRegenerateAsync()
    {
        if (!CanRegenerate())
            return;

        var userIndex = -1;
        for (var index = Messages.Count - 2; index >= 0; index--)
        {
            if (Messages[index].Role == "user")
            {
                userIndex = index;
                break;
            }
        }

        if (userIndex < 0)
            return;

        var userContent = Messages[userIndex].Content;
        while (Messages.Count > userIndex + 1)
            Messages.RemoveAt(Messages.Count - 1);

        await GenerateResponseAsync(userContent, BuildHistory(userIndex));
    }

    private List<ChatMessage> BuildHistory(int exclusiveEnd)
    {
        return Messages
            .Take(exclusiveEnd)
            .Where(message => !string.IsNullOrEmpty(message.Content))
            .Select(message => new ChatMessage { Role = message.Role, Content = message.Content })
            .ToList();
    }

    private async Task GenerateResponseAsync(string userContent, List<ChatMessage> history)
    {
        if (IsSending)
            return;

        var cancellation = new CancellationTokenSource();
        _sendCancellation = cancellation;
        SetSendingState(true);

        var assistantMessage = new ChatMessage
        {
            Role = "assistant",
            Content = string.Empty,
            IsStreaming = true
        };
        _currentStreamingMessage = assistantMessage;
        Messages.Add(assistantMessage);

        var textBuffer = new StringBuilder();
        var flushTimer = Stopwatch.StartNew();

        void FlushTextBuffer()
        {
            if (textBuffer.Length == 0)
                return;

            assistantMessage.Content += textBuffer.ToString();
            textBuffer.Clear();
            flushTimer.Restart();
            StreamUpdated?.Invoke();
        }

        try
        {
            var request = new ChatRequest
            {
                Message = userContent,
                History = history
            };

            var buildingStep = false;
            var currentStep = new ReActStepInfo();
            var hasPlan = false;

            await foreach (var evt in _client.ChatStreamEventsAsync(request, cancellation.Token))
            {
                cancellation.Token.ThrowIfCancellationRequested();

                if (evt.Type == StreamEventType.Text)
                {
                    textBuffer.Append(evt.Text);
                    if (flushTimer.Elapsed >= StreamUiInterval || textBuffer.Length >= 256)
                        FlushTextBuffer();
                    continue;
                }

                FlushTextBuffer();

                switch (evt.Type)
                {
                    case StreamEventType.PlanCreated:
                        hasPlan = true;
                        assistantMessage.HasPlan = true;
                        assistantMessage.PlanOverview = evt.Overview ?? string.Empty;

                        if (evt.SubTasks != null)
                        {
                            foreach (var subTask in evt.SubTasks)
                            {
                                assistantMessage.PlanSubTasks.Add(new PlanSubTaskItem
                                {
                                    SubtaskId = subTask.Id,
                                    Description = subTask.Description,
                                    Status = "pending"
                                });
                            }
                        }
                        break;

                    case StreamEventType.SubTaskStart:
                        if (hasPlan)
                        {
                            var item = assistantMessage.PlanSubTasks
                                .FirstOrDefault(task => task.SubtaskId == evt.SubTaskId);
                            if (item != null)
                                item.Status = "active";
                        }
                        break;

                    case StreamEventType.SubTaskDone:
                        if (hasPlan)
                        {
                            var item = assistantMessage.PlanSubTasks
                                .FirstOrDefault(task => task.SubtaskId == evt.SubTaskId);
                            if (item != null)
                                item.Status = evt.Ok ? "done" : "failed";
                        }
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

                            if (evt.Tool == "open_application")
                            {
                                ClientActionRequested?.Invoke(new ToolLog
                                {
                                    Tool = evt.Tool,
                                    Args = evt.Args ?? new Dictionary<string, object>()
                                });
                            }
                        }
                        break;

                    case StreamEventType.StepObservation:
                        if (buildingStep && evt.Result != null)
                        {
                            var observation = evt.Result.TryGetValue("result", out var result)
                                ? result?.ToString() ?? string.Empty
                                : System.Text.Json.JsonSerializer.Serialize(evt.Result);
                            currentStep.Observations.Add(observation);
                            assistantMessage.Steps.Add(currentStep);
                            buildingStep = false;
                        }
                        break;
                }

                StreamUpdated?.Invoke();
            }

            FlushTextBuffer();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            FlushTextBuffer();
            assistantMessage.WasCancelled = true;
            AppLogger.Info("chat", "Chat generation cancelled");
        }
        catch (Exception exception)
        {
            FlushTextBuffer();
            assistantMessage.Content = string.IsNullOrEmpty(assistantMessage.Content)
                ? $"⚠️ {exception.Message}"
                : $"{assistantMessage.Content}\n\n⚠️ {exception.Message}";
            AppLogger.Error("chat", "Chat generation failed", exception);
        }
        finally
        {
            assistantMessage.IsStreaming = false;
            StreamUpdated?.Invoke();

            if (ReferenceEquals(_sendCancellation, cancellation))
                _sendCancellation = null;

            cancellation.Dispose();
            _currentStreamingMessage = null;
            SetSendingState(false);
        }
    }

    public void CancelPendingRequest()
    {
        _sendCancellation?.Cancel();
        StopCommand.NotifyCanExecuteChanged();
    }

    private void OnClear()
    {
        CancelPendingRequest();
        Messages.Clear();
    }

    private void SetSendingState(bool value)
    {
        IsSending = value;
        SendCommand.NotifyCanExecuteChanged();
        RegenerateCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    partial void OnInputTextChanged(string value)
    {
        SendCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        CancelPendingRequest();
        _sendCancellation?.Dispose();
        _sendCancellation = null;
    }
}
