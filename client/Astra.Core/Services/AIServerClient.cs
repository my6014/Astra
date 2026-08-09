using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Astra.Core.Models;

namespace Astra.Core.Services;

public sealed class AIServerClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string _authToken;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public AIServerClient(ServerConfig server)
    {
        _baseUrl = $"http://{server.Host}:{server.Port}";
        _authToken = server.AuthToken;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.Add("X-Auth-Token", _authToken);
    }

    public async Task<bool> HealthCheckAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        try
        {
            using var resp = await _http.GetAsync($"{_baseUrl}/health", timeout.Token);
            return resp.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    public async Task<ChatResponse> ChatAsync(ChatRequest request, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(request, _jsonOptions);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync($"{_baseUrl}/chat", content, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<ChatResponse>(body, _jsonOptions) ?? new ChatResponse();
    }

    public async IAsyncEnumerable<string> ChatStreamAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(request, _jsonOptions);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var requestMsg = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/chat/stream") { Content = content };
        using var resp = await _http.SendAsync(requestMsg, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        using var cancellationRegistration = ct.Register(
            static state => ((Stream)state!).Dispose(),
            stream);

        while (true)
        {
            var line = await ReadStreamLineAsync(reader, ct);
            if (line == null)
                break;
            if (string.IsNullOrWhiteSpace(line))
                continue;
            if (line.StartsWith("data: "))
                line = line[6..];
            if (line == "[DONE]")
                break;
            yield return line;
        }
    }

    private static async Task<string?> ReadStreamLineAsync(StreamReader reader, CancellationToken ct)
    {
        try
        {
            return await reader.ReadLineAsync(ct);
        }
        catch (Exception exception) when (
            ct.IsCancellationRequested &&
            exception is ObjectDisposedException or IOException)
        {
            throw new OperationCanceledException("Chat stream was cancelled", exception, ct);
        }
    }

    /// <summary>
    /// Structured SSE streaming that distinguishes text chunks from ReAct step events.
    /// </summary>
    public async IAsyncEnumerable<StreamEvent> ChatStreamEventsAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var line in ChatStreamAsync(request, ct))
        {
            if (line.StartsWith("{"))
            {
                var evt = TryParseSseJson(line);
                if (evt != null)
                {
                    yield return evt;
                    continue;
                }
            }
            yield return new StreamEvent { Type = StreamEventType.Text, Text = line };
        }
        yield return new StreamEvent { Type = StreamEventType.Done };
    }

    private static StreamEvent? TryParseSseJson(string line)
    {
        try
        {
            var blob = JsonSerializer.Deserialize<SseJsonBlob>(line, _jsonOptions);
            if (blob?.Type == null) return null;

            return blob.Type switch
            {
                "step_start"       => new StreamEvent { Type = StreamEventType.StepStart,       Turn = blob.Turn },
                "step_thought"     => new StreamEvent { Type = StreamEventType.StepThought,     Text = blob.Text, Turn = blob.Turn },
                "step_action"      => new StreamEvent { Type = StreamEventType.StepAction,      Tool = blob.Tool, Args = blob.Args, Turn = blob.Turn },
                "step_observation" => new StreamEvent { Type = StreamEventType.StepObservation, Result = blob.Result, Turn = blob.Turn },
                "tool_log"         => new StreamEvent { Type = StreamEventType.StepAction,      Tool = blob.Tool, Args = blob.Args },
                "plan_created"     => new StreamEvent { Type = StreamEventType.PlanCreated,     Overview = blob.Overview, SubTasks = blob.Subtasks?.Select(s => new PlanSubTaskInfo { Id = s.Id ?? "", Description = s.Description ?? "" }).ToList() },
                "subtask_start"    => new StreamEvent { Type = StreamEventType.SubTaskStart,    SubTaskId = blob.SubtaskId, Description = blob.Description },
                "subtask_done"     => new StreamEvent { Type = StreamEventType.SubTaskDone,     SubTaskId = blob.SubtaskId, Answer = blob.Answer, Ok = blob.Ok },
                "plan_complete"    => new StreamEvent { Type = StreamEventType.PlanComplete,    Overview = blob.Overview },
                _                  => null
            };
        }
        catch (JsonException exception)
        {
            AppLogger.Warning(
                "sse-parser",
                $"Ignored malformed SSE event: {line[..Math.Min(line.Length, 256)]}",
                exception);
            return null;
        }
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}
