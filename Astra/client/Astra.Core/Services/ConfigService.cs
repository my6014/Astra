using System.Text.Json;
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
        var path = Path.Combine(_configDir, "setting.json");
        if (!File.Exists(path)) return new AppSettings();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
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
}
