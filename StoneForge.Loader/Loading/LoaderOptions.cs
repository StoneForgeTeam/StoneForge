using System.Text.Json;

namespace StoneForge.Loader;

internal static class LoaderOptions
{
    internal static void Load()
    {
        string file = Path.Combine(Path.GetDirectoryName(typeof(Bridge).Assembly.Location)!, "stoneforge.json");
        if (!File.Exists(file)) return;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            if (json.RootElement.TryGetProperty("callbackFailureThreshold", out var threshold))
                Hooks.FailureThreshold = Math.Clamp(threshold.GetInt32(), 1, 100);
            // (Windows with the stack trace when a mod throws or C# crashes the game: on unless turned off.)
            if (json.RootElement.TryGetProperty("errorWindows", out var windows) && windows.ValueKind == JsonValueKind.False)
                ErrorWindows.Enabled = false;
            // (For mod developers: mods reloaded as their files change - HotReload. Off unless turned on.)
            if (json.RootElement.TryGetProperty("hotReload", out var reload) && reload.ValueKind == JsonValueKind.True)
                HotReload.Enabled = true;
        }
        catch (Exception e) { Game.Log("stoneforge.json unreadable; using defaults: " + e.Message); }
    }
}
