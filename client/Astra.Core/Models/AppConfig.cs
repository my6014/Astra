namespace Astra.Core.Models;

public class PersonalityConfig
{
    public string Name { get; set; } = "Astra";
    public string Style { get; set; } = "professional";
    public double Humor { get; set; } = 0.5;
    public double Initiative { get; set; } = 0.7;
    public double Professional { get; set; } = 0.8;
    public double Curiosity { get; set; } = 0.7;
    public string Greeting { get; set; } = "Astra 已上线。系统状态良好，随时待命。";
    public string Farewell { get; set; } = "已进入低功耗模式。随时唤醒。";
}

public class AppSettings
{
    public ServerConfig Server { get; set; } = new();
    public LlmConfig Llm { get; set; } = new();
    public HudConfig Hud { get; set; } = new();
    public SystemConfig System { get; set; } = new();
    public MemoryConfig Memory { get; set; } = new();
}

public class ServerConfig
{
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 23333;
    public string AuthToken { get; set; } = "astra-local-dev-token";
}

public class LlmConfig
{
    public string Provider { get; set; } = "deepseek";
    public string BaseUrl { get; set; } = "https://api.deepseek.com/v1";
    public string Model { get; set; } = "deepseek-chat";
    public string ApiKey { get; set; } = string.Empty;
    public double Temperature { get; set; } = 0.7;
    public int MaxTokens { get; set; } = 2048;
}

public class HudConfig
{
    public bool AlwaysOnTop { get; set; } = true;
    public double Opacity { get; set; } = 0.85;
    public string AccentColor { get; set; } = "#00FFFF";
    public string Position { get; set; } = "right_center";
    public double Width { get; set; } = 360;
    public double Height { get; set; } = 520;
}

public class SystemConfig
{
    public int StatusPollIntervalMs { get; set; } = 2000;
    public double IdleCpuThreshold { get; set; } = 5.0;
    public double IdleMemoryMb { get; set; } = 300;
}

public class MemoryConfig
{
    public int ShortTermMaxTurns { get; set; } = 20;
    public bool LongTermEnabled { get; set; } = true;
    public int EventRetentionDays { get; set; } = 90;
}
