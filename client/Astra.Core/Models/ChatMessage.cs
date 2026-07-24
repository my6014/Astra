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
