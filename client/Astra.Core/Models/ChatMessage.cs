using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Astra.Core.Models;

public partial class ChatMessage : ObservableObject
{
    [ObservableProperty]
    private string _role = string.Empty;

    [ObservableProperty]
    private string _content = string.Empty;

    public DateTime Timestamp { get; set; } = DateTime.Now;

    [ObservableProperty]
    private bool _isStreaming;

    [ObservableProperty]
    private bool _wasCancelled;

    /// <summary>ReAct thinking steps attached to this assistant message.</summary>
    public ObservableCollection<ReActStepInfo> Steps { get; } = new();

    /// <summary>Whether this message has ReAct steps to display.</summary>
    public bool HasSteps => Steps.Count > 0;

    public ChatMessage()
    {
        Steps.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSteps));
    }

    // ── Plan tracking (for multi-step planning) ──────────────

    /// <summary>Plan overview text (set when plan_created arrives).</summary>
    [ObservableProperty]
    private string _planOverview = string.Empty;

    /// <summary>Whether a plan is being executed.</summary>
    [ObservableProperty]
    private bool _hasPlan;

    /// <summary>Subtask progress items.</summary>
    public ObservableCollection<PlanSubTaskItem> PlanSubTasks { get; set; } = new();
}

public class ChatRequest
{
    public string Message { get; set; } = string.Empty;
    public List<ChatMessage> History { get; set; } = new();
}

public class ChatResponse
{
    public string Reply { get; set; } = string.Empty;
    public string? ToolName { get; set; }
    public Dictionary<string, object>? ToolArgs { get; set; }
}

// ── ReAct Step models ──────────────────────────────────────────────

/// <summary>A single ReAct thinking step (Thought → Actions → Observations).</summary>
public class ReActStepInfo
{
    public int Turn { get; set; }
    public string? Thought { get; set; }
    public List<ReActActionItem> Actions { get; set; } = new();
    public List<string> Observations { get; set; } = new();
}

public class ReActActionItem
{
    public string Tool { get; set; } = string.Empty;
    public Dictionary<string, object>? Args { get; set; }
}

/// <summary>A tool execution record (for client-side tool dispatch).</summary>
public class ToolLog
{
    public string Tool { get; set; } = string.Empty;
    public Dictionary<string, object>? Args { get; set; }
    public string? Result { get; set; }
}

// ── SSE Stream events ──────────────────────────────────────────────

public enum StreamEventType
{
    Text,
    StepStart,
    StepThought,
    StepAction,
    StepObservation,
    PlanCreated,
    SubTaskStart,
    SubTaskDone,
    PlanComplete,
    Done
}

public class PlanSubTaskInfo
{
    public string Id { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public class StreamEvent
{
    public StreamEventType Type { get; set; }
    public string? Text { get; set; }
    /// <summary>ReAct turn number (for step events).</summary>
    public int Turn { get; set; }
    /// <summary>Tool name (for StepAction).</summary>
    public string? Tool { get; set; }
    /// <summary>Tool args (for StepAction).</summary>
    public Dictionary<string, object>? Args { get; set; }
    /// <summary>Tool result (for StepObservation).</summary>
    public Dictionary<string, object>? Result { get; set; }
    // Plan-related fields
    public string? Overview { get; set; }
    public List<PlanSubTaskInfo>? SubTasks { get; set; }
    public string? SubTaskId { get; set; }
    public string? Description { get; set; }
    public string? Answer { get; set; }
    public bool Ok { get; set; }
}

// ── Plan models ───────────────────────────────────────────────────

public partial class PlanSubTaskItem : ObservableObject
{
    [ObservableProperty]
    private string _subtaskId = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _status = "pending"; // pending | active | done | failed

    [ObservableProperty]
    private string _statusIcon = "○";

    // Status-dependent colors
    public string StatusColor => Status switch
    {
        "active" => "#FF00FFFF",
        "done" => "#FF00FF88",
        "failed" => "#FFFF4444",
        _ => "#66E0FFFF"
    };

    partial void OnStatusChanged(string value)
    {
        StatusIcon = value switch
        {
            "active" => "◉",
            "done" => "✓",
            "failed" => "✗",
            _ => "○"
        };
        OnPropertyChanged(nameof(StatusColor));
    }
}

/// <summary>A parsed JSON blob from SSE (used for deserialization).</summary>
internal class SseJsonBlob
{
    public string? Type { get; set; }
    public int Turn { get; set; }
    public string? Text { get; set; }
    public string? Tool { get; set; }
    public Dictionary<string, object>? Args { get; set; }
    public Dictionary<string, object>? Result { get; set; }
    // Plan-related fields
    public string? Overview { get; set; }
    public List<SubTaskBlob>? Subtasks { get; set; }
    public string? SubtaskId { get; set; }
    public string? Description { get; set; }
    public string? Answer { get; set; }
    public bool Ok { get; set; }
    public List<SubtaskSummaryBlob>? Summary { get; set; }
}

internal class SubTaskBlob
{
    public string? Id { get; set; }
    public string? Description { get; set; }
    public List<string>? DependsOn { get; set; }
}

internal class SubtaskSummaryBlob
{
    public string? SubtaskId { get; set; }
    public string? Description { get; set; }
    public bool Ok { get; set; }
}
