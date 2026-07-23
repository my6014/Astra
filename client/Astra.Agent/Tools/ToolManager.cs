using System.Diagnostics;
using System.IO;
using Astra.Core.Models;

namespace Astra.Agent.Tools;

public class ToolManager
{
    public object ExecuteTool(string toolName, Dictionary<string, object> args)
    {
        return toolName switch
        {
            "open_application" => OpenApplication(args),
            "close_application" => CloseApplication(args),
            "get_system_status" => new { ok = true, message = "use SystemMonitorService instead" },
            "send_notification" => SendNotification(args),
            _ => new { ok = false, error = $"unknown tool: {toolName}" }
        };
    }

    private static object OpenApplication(Dictionary<string, object> args)
    {
        try
        {
            var app = args.GetValueOrDefault("app")?.ToString() ?? string.Empty;
            if (string.IsNullOrEmpty(app))
                return new { ok = false, error = "app name required" };

            var appMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["chrome"] = "chrome.exe",
                ["firefox"] = "firefox.exe",
                ["vscode"] = "code",
                ["notepad"] = "notepad.exe",
                ["calculator"] = "calc.exe",
                ["explorer"] = "explorer.exe"
            };

            var exe = appMap.GetValueOrDefault(app, app);
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            return new { ok = true, message = $"opened {app}" };
        }
        catch (Exception ex)
        {
            return new { ok = false, error = ex.Message };
        }
    }

    private static object CloseApplication(Dictionary<string, object> args)
    {
        try
        {
            var name = args.GetValueOrDefault("app")?.ToString() ?? string.Empty;
            if (string.IsNullOrEmpty(name))
                return new { ok = false, error = "app name required" };

            var procs = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(name));
            foreach (var p in procs) p.Kill();
            return new { ok = true, message = $"closed {procs.Length} instances of {name}" };
        }
        catch (Exception ex)
        {
            return new { ok = false, error = ex.Message };
        }
    }

    private static object SendNotification(Dictionary<string, object> args)
    {
        var title = args.GetValueOrDefault("title")?.ToString() ?? "Astra";
        var message = args.GetValueOrDefault("message")?.ToString() ?? string.Empty;
        return new { ok = true, title, message, note = "HUD notification stub" };
    }
}
