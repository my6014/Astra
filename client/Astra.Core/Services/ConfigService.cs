using System.Text.Json;
using System.Text.Json.Nodes;
using Astra.Core.Models;

namespace Astra.Core.Services;

public class ConfigService
{
    private readonly string _configDir;

    public ConfigService(string? configDir = null)
    {
        _configDir = configDir ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "config");
    }

    public AppSettings LoadSettings()
    {
        var basePath = Path.Combine(_configDir, "setting.json");
        var localPath = Path.Combine(_configDir, "setting.local.json");

        if (!File.Exists(basePath)) return new AppSettings();

        var baseJson = File.ReadAllText(basePath);
        var merged = JsonNode.Parse(baseJson)?.AsObject() ?? new JsonObject();

        if (File.Exists(localPath))
        {
            var localJson = File.ReadAllText(localPath);
            var localObj = JsonNode.Parse(localJson)?.AsObject();
            if (localObj != null)
                MergeJson(merged, localObj);
        }

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return merged.Deserialize<AppSettings>(options) ?? new AppSettings();
    }

    public PersonalityConfig LoadPersonality()
    {
        var path = Path.Combine(_configDir, "personality.json");
        if (!File.Exists(path)) return new PersonalityConfig();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<PersonalityConfig>(json) ?? new PersonalityConfig();
    }

    public void SaveSettings(AppSettings settings)
    {
        var path = Path.Combine(_configDir, "setting.json");
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    private static void MergeJson(JsonObject target, JsonObject source)
    {
        foreach (var kvp in source)
        {
            if (kvp.Value == null) continue;

            if (target[kvp.Key] is JsonObject targetObj && kvp.Value is JsonObject sourceObj)
            {
                MergeJson(targetObj, sourceObj);
            }
            else
            {
                target[kvp.Key] = kvp.Value.DeepClone();
            }
        }
    }
}
