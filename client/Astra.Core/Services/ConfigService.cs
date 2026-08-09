using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Astra.Core.Models;

namespace Astra.Core.Services;

public sealed class ConfigService
{
    private const string ConfigDirectoryEnvironmentVariable = "ASTRA_CONFIG_DIR";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    public string ConfigDirectory { get; }

    public IReadOnlyList<string> LastWarnings { get; private set; } = Array.Empty<string>();

    public ConfigService(string? configDirectory = null)
    {
        ConfigDirectory = configDirectory == null
            ? ResolveConfigDirectory()
            : Path.GetFullPath(configDirectory);
    }

    public AppSettings LoadSettings()
    {
        var basePath = Path.Combine(ConfigDirectory, "setting.json");
        var localPath = Path.Combine(ConfigDirectory, "setting.local.json");

        var merged = LoadRequiredObject(basePath);
        if (File.Exists(localPath))
            MergeJson(merged, LoadRequiredObject(localPath));

        AppSettings settings;
        try
        {
            settings = merged.Deserialize<AppSettings>(JsonOptions)
                ?? throw new ConfigurationException("配置内容为空。");
        }
        catch (JsonException ex)
        {
            throw new ConfigurationException($"无法解析配置模型：{ex.Message}", ex);
        }

        LastWarnings = Validate(settings);
        return settings;
    }

    public PersonalityConfig LoadPersonality()
    {
        var path = Path.Combine(ConfigDirectory, "personality.json");
        if (!File.Exists(path))
            return new PersonalityConfig();

        try
        {
            return JsonSerializer.Deserialize<PersonalityConfig>(File.ReadAllText(path, Encoding.UTF8), JsonOptions)
                ?? new PersonalityConfig();
        }
        catch (JsonException ex)
        {
            throw new ConfigurationException($"人格配置格式错误：{path}。{ex.Message}", ex);
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        Validate(settings);
        Directory.CreateDirectory(ConfigDirectory);

        var path = Path.Combine(ConfigDirectory, "setting.local.json");
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, JsonOptions), Encoding.UTF8);
        File.Move(temporaryPath, path, overwrite: true);
    }

    private static JsonObject LoadRequiredObject(string path)
    {
        if (!File.Exists(path))
            throw new ConfigurationException($"找不到配置文件：{path}");

        try
        {
            return JsonNode.Parse(
                File.ReadAllText(path, Encoding.UTF8),
                documentOptions: new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip,
                })?.AsObject() ?? new JsonObject();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new ConfigurationException($"配置文件格式错误：{path}。{ex.Message}", ex);
        }
    }

    private static IReadOnlyList<string> Validate(AppSettings settings)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (string.IsNullOrWhiteSpace(settings.Server.Host))
            errors.Add("server.host 不能为空");
        if (settings.Server.Port is < 1 or > 65535)
            errors.Add("server.port 必须在 1-65535 之间");
        if (string.IsNullOrWhiteSpace(settings.Server.AuthToken))
            warnings.Add("server.auth_token 为空，本地 API 将不启用 Token 校验");

        if (!Uri.TryCreate(settings.Llm.BaseUrl, UriKind.Absolute, out var llmUri) ||
            (llmUri.Scheme != Uri.UriSchemeHttp && llmUri.Scheme != Uri.UriSchemeHttps))
            errors.Add("llm.base_url 必须是有效的 HTTP(S) URL");
        if (string.IsNullOrWhiteSpace(settings.Llm.Model))
            errors.Add("llm.model 不能为空");
        if (settings.Llm.Temperature is < 0 or > 2)
            errors.Add("llm.temperature 必须在 0-2 之间");
        if (settings.Llm.MaxTokens <= 0)
            errors.Add("llm.max_tokens 必须大于 0");
        if (string.IsNullOrWhiteSpace(settings.Llm.ApiKey))
            warnings.Add("llm.api_key 未配置，AI 对话暂不可用");

        if (settings.Hud.Opacity is < 0.1 or > 1)
            errors.Add("hud.opacity 必须在 0.1-1 之间");
        if (settings.System.StatusPollIntervalMs is < 250 or > 60000)
            errors.Add("system.status_poll_interval_ms 必须在 250-60000 之间");
        if (settings.Memory.ShortTermMaxTurns <= 0)
            errors.Add("memory.short_term_max_turns 必须大于 0");
        if (settings.Memory.EventRetentionDays < 0)
            errors.Add("memory.event_retention_days 不能小于 0");

        if (errors.Count > 0)
            throw new ConfigurationException("配置校验失败：" + string.Join("；", errors));

        return warnings;
    }

    private static string ResolveConfigDirectory()
    {
        var environmentPath = Environment.GetEnvironmentVariable(ConfigDirectoryEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(environmentPath))
        {
            var resolved = Path.GetFullPath(environmentPath);
            if (File.Exists(Path.Combine(resolved, "setting.json")))
                return resolved;
            throw new ConfigurationException(
                $"环境变量 {ConfigDirectoryEnvironmentVariable} 指向的目录缺少 setting.json：{resolved}");
        }

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var anchor in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var directory = new DirectoryInfo(Path.GetFullPath(anchor));
            while (directory != null)
            {
                foreach (var candidate in new[] { directory.FullName, Path.Combine(directory.FullName, "config") })
                {
                    if (visited.Add(candidate) && File.Exists(Path.Combine(candidate, "setting.json")))
                        return candidate;
                }
                directory = directory.Parent;
            }
        }

        throw new ConfigurationException(
            $"无法找到 Astra 配置目录。请设置 {ConfigDirectoryEnvironmentVariable}，或确保仓库 config/setting.json 存在。");
    }

    private static void MergeJson(JsonObject target, JsonObject source)
    {
        foreach (var property in source)
        {
            if (property.Value == null) continue;

            if (target[property.Key] is JsonObject targetObject && property.Value is JsonObject sourceObject)
                MergeJson(targetObject, sourceObject);
            else
                target[property.Key] = property.Value.DeepClone();
        }
    }
}

public sealed class ConfigurationException : Exception
{
    public ConfigurationException(string message) : base(message)
    {
    }

    public ConfigurationException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
