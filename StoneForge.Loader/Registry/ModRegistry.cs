using System.Text.Json;

namespace StoneForge.Loader;

/// <summary>Which mods are switched off, and which trusted mods (full access) the player has allowed (dotnet\mods.json,
/// beside the loader - by mod ID), and every mod found this run.</summary>
internal static class ModRegistry
{
    internal static readonly List<ModInfo> All = new();
    private static string ConfigPath => Path.Combine(Path.GetDirectoryName(typeof(Bridge).Assembly.Location)!, "mods.json");
    private static HashSet<string>? _disabled;
    private static HashSet<string>? _allowed;
    private static Dictionary<string, string>? _granted;

    private sealed class Config
    {
        public List<string> Disabled { get; set; } = new();
        public List<string> Allowed { get; set; } = new();
        // What each allowed mod was allowed with: "trusted", or the permissions ("clipboard,network"). A mod that later
        // asks for more (its mod.json changed) needs allowing again.
        public Dictionary<string, string> Granted { get; set; } = new();
    }

    private static void Read()
    {
        _disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _granted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(ConfigPath) && JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigPath)) is { } config)
            {
                _disabled.UnionWith(config.Disabled ?? new());
                _allowed.UnionWith(config.Allowed ?? new());
                foreach (var (id, grant) in config.Granted ?? new())
                    _granted[id] = grant;
            }
        }
        catch (Exception e) { Game.Log("mods.json unreadable, every mod on (trusted ones not allowed): " + e.Message); }
    }

    /// <summary>The trusted mods (full access) the player has allowed to run.</summary>
    internal static HashSet<string> Allowed
    {
        get
        {
            if (_allowed == null)
                Read();
            return _allowed!;
        }
    }

    /// <summary>Whether a mod may run: switched on, and - if it asks for full access or permissions - allowed with at
    /// least what it asks for now.</summary>
    internal static bool MayRun(string id, bool trusted, IReadOnlyCollection<string>? permissions)
        => !Disabled.Contains(id) && IsAllowed(id, trusted, permissions);

    /// <summary>Whether a mod asking for this has been allowed it: nothing to allow, or allowed with at least as much.
    /// (Allowed before what was allowed was kept - an older mods.json: what it asks for now, recorded.)</summary>
    internal static bool IsAllowed(string id, bool trusted, IReadOnlyCollection<string>? permissions)
    {
        if (!trusted && permissions is not { Count: > 0 })
            return true;
        if (!Allowed.Contains(id))
            return false;
        if (_granted!.TryGetValue(id, out string? grant))
            return Covers(grant, trusted, permissions);
        _granted[id] = Grant(trusted, permissions);
        Save();
        return true;
    }

    internal static string Grant(bool trusted, IReadOnlyCollection<string>? permissions)
        => trusted ? "trusted" : string.Join(",", (permissions ?? Array.Empty<string>()).Select(p => p.Trim().ToLowerInvariant()).Distinct().Order());

    private static bool Covers(string grant, bool trusted, IReadOnlyCollection<string>? permissions)
    {
        if (grant == "trusted")
            return true;
        if (trusted)
            return false;
        var granted = grant.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (permissions ?? Array.Empty<string>()).All(p => granted.Contains(p.Trim()));
    }

    internal static HashSet<string> Disabled
    {
        get
        {
            if (_disabled == null)
                Read();
            return _disabled!;
        }
    }

    /// <summary>Goes up each time a mod's entry or its being switched on changes (the Mods window, open, shows it again).</summary>
    internal static int Changes { get; private set; }

    // Its entry this run (the Mods window shows it).
    internal static void Update(string id, bool enabled)
    {
        Changes++;
        int index = All.FindIndex(m => m.Id == id);
        if (index >= 0)
            All[index] = All[index] with { Enabled = enabled };
    }

    // Hook conflicts found this session (Hooks.Conflicted), each on both mods' pages.
    private static readonly List<HookConflict> HookConflicts = new();

    internal static void AddConflict(HookConflict conflict) => HookConflicts.Add(conflict);

    /// <summary>The hook conflicts a mod is in, by the other mod (its name): each call, and whose result the game got.</summary>
    internal static List<(string With, List<string> Calls)> ConflictsOf(string id)
        => HookConflicts.Where(c => c.Earlier == id || c.Winner == id)
            .GroupBy(c => c.Earlier == id ? c.Winner : c.Earlier)
            .Select(g => (NameOf(g.Key), g.Select(c => c.IsScript ? $"{c.Name} - {NameOf(c.Winner)}'s result is used" : $"{c.Name} - skipped for both")
                .Distinct().ToList()))
            .ToList();

    /// <summary>Where a mod might conflict (Hooks.Overlaps, as the hooks are now), by each other mod (its name): the calls
    /// both hook before they run, at the same order.</summary>
    internal static List<(string With, List<string> Calls)> OverlapsOf(string id)
        => Hooks.Overlaps().Where(o => o.Mods.Contains(id))
            .SelectMany(o => o.Mods.Where(other => other != id).Select(other => (Other: other, Call: $"{o.Name} ({HookOrder.Name(o.Order)})")))
            .GroupBy(pair => pair.Other)
            .Select(g => (NameOf(g.Key), g.Select(pair => pair.Call).Distinct().ToList()))
            .ToList();

    private static string NameOf(string id) => All.FirstOrDefault(m => m.Id == id)?.Name ?? id;

    internal static void SetFault(string id, string? reason)
    {
        Changes++;
        int index = All.FindIndex(m => m.Id == id);
        if (index >= 0) All[index] = All[index] with { RuntimeError = reason };
    }

    /// <summary>Clears why a mod didn't load at the start (hot reload: it compiles now), if it's still switched on. Whether it was.</summary>
    internal static bool ClearLoadError(string id)
    {
        int index = All.FindIndex(m => m.Id == id && !m.IsSml);
        if (index < 0 || !All[index].Enabled || All[index].Error == null)
            return false;
        Changes++;
        All[index] = All[index] with { Error = null };
        return true;
    }

    /// <summary>Switches a mod on or off for the next start.</summary>
    internal static void SetEnabled(string id, bool enabled)
    {
        Changes++;
        if (enabled)
            Disabled.Remove(id);
        else
            Disabled.Add(id);
        Save();
    }

    /// <summary>Allows a mod asking for full access or permissions to run with what it asks for (or takes that back), for
    /// this start and the next.</summary>
    internal static void SetAllowed(string id, bool allowed, bool trusted, IReadOnlyCollection<string>? permissions)
    {
        Changes++;
        _ = Allowed;
        if (allowed)
        {
            Allowed.Add(id);
            _granted![id] = Grant(trusted, permissions);
        }
        else
        {
            Allowed.Remove(id);
            _granted!.Remove(id);
        }
        Save();
    }

    private static void Save()
    {
        var config = new Config { Disabled = Disabled.OrderBy(n => n).ToList(), Allowed = Allowed.OrderBy(n => n).ToList(),
            Granted = _granted!.Where(g => Allowed.Contains(g.Key)).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Value) };
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
    }
}
