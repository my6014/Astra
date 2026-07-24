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

    /// <summary>ReAct thinking steps attached to this assistant message.</summary>
    public List<ReActStepInfo> Steps { get; set; } = new();

    /// <summary>Whether this message has ReAct steps to display.</summary>
    public bool HasSteps => Steps.Count > 0;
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
    Done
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
}
