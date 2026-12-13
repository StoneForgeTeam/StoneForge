using System.Collections.Concurrent;

namespace StoneForge.Loader;

/// <summary>For mod developers (stoneforge.json "hotReload": true): a running mod whose folder changes - its C#, its
/// mod.json, its Assets or Localization - is compiled again in the background and, if it compiles, switched off and on
/// with the new code while the game runs (ModManager: everything it registered taken back first, and the mods requiring
/// it switched off and back on with it). If it doesn't compile, the running one is kept and the errors are logged. What
/// the patcher puts in the game's data - scripts made hookable ([assembly: HookScript]), GML, replaced sounds - still
/// needs the game started again.</summary>
internal static class HotReload
{
    // (Saves come in bursts - an editor writes a file, then another: reloaded once it's been quiet this long.)
    private const int QuietMs = 400;

    internal static bool Enabled { get; set; }

    private static FileSystemWatcher? _watcher;
    private static string _mods = "";
    // Changed mod folders, by full path, and when they last changed.
    private static readonly ConcurrentDictionary<string, long> Changed = new(StringComparer.OrdinalIgnoreCase);

    internal static void Start(string modsDir)
    {
        if (!Enabled || _watcher != null)
            return;
        _mods = Path.GetFullPath(modsDir);
        try
        {
            _watcher = new FileSystemWatcher(_mods)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            _watcher.Changed += (_, e) => Note(e.FullPath);
            _watcher.Created += (_, e) => Note(e.FullPath);
            _watcher.Deleted += (_, e) => Note(e.FullPath);
            _watcher.Renamed += (_, e) => { Note(e.OldFullPath); Note(e.FullPath); };
            _watcher.EnableRaisingEvents = true;
            Game.Log("Hot reload on: mods are compiled and reloaded as their files change (stoneforge.json \"hotReload\")");
        }
        catch (Exception e) { Game.Log("Hot reload couldn't watch the mods folder: " + e.Message); }
    }

    // A file changed (on the watcher's thread): its mod folder noted, if it's a file a mod is made from.
    private static void Note(string path)
    {
        if (ModFolder(path) is { } folder)
            Changed[folder] = Environment.TickCount64;
    }

    /// <summary>The mod folder a changed file belongs to, if it's one a running mod is made from (its source, mod.json,
    /// Assets, Localization) - not its build output (bin, obj), an editor's temporary files, or a package (.sml) in
    /// the mods folder itself.</summary>
    internal static string? ModFolder(string path, string? modsDir = null)
    {
        string mods = modsDir ?? _mods;
        string relative = Path.GetRelativePath(mods, path);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            return null;
        string[] parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Length < 2 || parts.Skip(1).Any(p => p is "bin" or "obj" or ".vs" or ".git"))
            return null;
        string name = parts[^1];
        if (name.StartsWith('~') || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith('~'))
            return null;
        string extension = Path.GetExtension(name).ToLowerInvariant();
        bool source = extension == ".cs" || name.Equals("mod.json", StringComparison.OrdinalIgnoreCase);
        bool content = parts.Length > 2 && parts[1] is "Assets" or "Localization";
        // (A folder renamed or deleted under Assets: its files changed with it.)
        return source || content || (parts.Length > 2 && extension == "" && parts[1] is "Assets") ? Path.Combine(mods, parts[0]) : null;
    }

    /// <summary>The mod folders that have changed and been quiet long enough since, taken.</summary>
    internal static List<string> Quiet()
    {
        var ready = new List<string>();
        if (!Enabled || Changed.IsEmpty)
            return ready;
        long now = Environment.TickCount64;
        foreach (var (folder, at) in Changed)
            if (now - at >= QuietMs && Changed.TryRemove(new KeyValuePair<string, long>(folder, at)))
                ready.Add(folder);
        return ready;
    }

    internal static void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
        Changed.Clear();
    }
}
