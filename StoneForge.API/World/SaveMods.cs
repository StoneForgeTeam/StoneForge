namespace StoneForge;

/// <summary>Which mods each save was made with. Every save keeps the mods running as it was written - their IDs, names and
/// versions (C# mods and MSL packages). Loading one made with a mod that isn't running now, the save being played is kept
/// (<see cref="SaveBackups.Keep"/>, never deleted with the other backups), the log says what of each missing mod's is in
/// it, and the player is asked whether to go back to the main menu without saving: its things are still in the save, and
/// saving without the mod may lose them for good. A mod that's only a different version now is said in the log and the
/// game's action log. A save made before StoneForge kept this has nothing to compare, and nothing is said.</summary>
public static class SaveMods
{
    /// <summary>A mod a save was made with, or one running now.</summary>
    public sealed record Entry(string Id, string Name, string Version);

    /// <summary>What's different between a save's mods and those running: mods missing, and mods at another version
    /// (as saved, then running).</summary>
    public sealed record Changes(IReadOnlyList<Entry> Missing, IReadOnlyList<(Entry Saved, Entry Running)> Changed)
    {
        public bool Any => Missing.Count > 0 || Changed.Count > 0;
    }

    // (The save data's map for it - one of the mods' own, not the game's.)
    private const string Key = "stoneforge_save_mods";

    private static Func<IEnumerable<Entry>> _running = () => Array.Empty<Entry>();
    private static string? _ask;
    private static bool _asking;

    /// <summary>The mods a save was made with, as it was loaded (empty: none recorded - a save from before, or no game).</summary>
    public static IReadOnlyList<Entry> Loaded { get; private set; } = Array.Empty<Entry>();

    /// <summary>The mods running now.</summary>
    public static IReadOnlyList<Entry> Running => _running().ToArray();

    // The loader's: running, the mods it has loaded and the MSL packages it applied.
    internal static void Install(ModContext loader, Func<IEnumerable<Entry>> running)
    {
        _running = running;
        SaveData.OnSaving(loader, _ => Record());
        SaveData.OnLoaded(loader, _ => Check());
        loader.Frame += () =>
        {
            if (_ask == null || _asking || !Gm.InGame)
                return;
            _asking = true;
            string question = _ask;
            _ask = null;
            if (!GameDialogs.Confirm(loader, question, () => Rooms.ToMainMenu(save: false)))
                Game.Log("Save mods: couldn't ask about the missing mods - the game's panel didn't open");
            _asking = false;
        };
    }

    // The mods running, written into the save data as it's saved.
    private static void Record()
    {
        try
        {
            var map = SaveData.ModMap(Key);
            foreach (var key in map.Keys)
                map.Remove(key);
            foreach (var mod in _running())
                map[mod.Id] = mod.Name + "\n" + mod.Version;
        }
        catch (Exception e) { Game.Log("Save mods: couldn't record the mods in the save: " + e.Message); }
    }

    // A save just read: its mods against those running.
    private static void Check()
    {
        try
        {
            Loaded = SaveData.Map?.GetMap(Key) is { } map ? Read(map) : Array.Empty<Entry>();
            if (Loaded.Count == 0)
                return;
            var changes = Compare(Loaded, _running());
            if (!changes.Any)
                return;
            foreach (var (saved, running) in changes.Changed)
                Game.Log($"Save mods: this save was made with {saved.Name} {saved.Version}; it's {running.Version} now");
            if (changes.Changed.Count > 0)
                Tell("Made with other versions of: " + string.Join(", ", changes.Changed.Select(c => $"{c.Saved.Name} ({c.Saved.Version} -> {c.Running.Version})")));
            if (changes.Missing.Count == 0)
                return;
            string json = SaveData.ToJson() ?? "";
            string? kept = SaveBackups.Keep("missing-mods");
            var named = changes.Missing.Select(m => (Mod: m, Things: References(json, m.Id))).ToList();
            foreach (var (mod, things) in named)
                Game.Log($"Save mods: this save was made with {mod.Name} {mod.Version} ({mod.Id}), which isn't running - "
                    + (things > 0 ? $"{things} of its things are in the save" : "nothing of its own found in the save data"));
            Game.Log("Save mods: " + (kept != null ? $"the save is kept at {kept}" : "there's no save file to keep"));
            _ask = "This save was made with mods that aren't running now: "
                + string.Join(", ", named.Select(n => n.Mod.Name + (n.Things > 0 ? $" ({n.Things} of its things are in it)" : "")))
                + ". Saving without them may lose their things for good. Your save is backed up. Go back to the main menu without saving?";
        }
        catch (Exception e) { Game.Log("Save mods: couldn't check the save's mods: " + e.Message); }
    }

    private static IReadOnlyList<Entry> Read(DsMap map)
    {
        var entries = new List<Entry>();
        foreach (var key in map.Keys)
        {
            if (key.Kind != GmKind.String || map[key] is not { Kind: GmKind.String } value)
                continue;
            string[] parts = value.AsString.Split('\n', 2);
            entries.Add(new Entry(key.AsString, parts[0], parts.Length > 1 ? parts[1] : ""));
        }
        return entries;
    }

    /// <summary>A save's mods against those running: the missing (by ID), and those at another version.</summary>
    public static Changes Compare(IEnumerable<Entry> saved, IEnumerable<Entry> running)
    {
        var now = running.GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var missing = new List<Entry>();
        var changed = new List<(Entry, Entry)>();
        foreach (var mod in saved)
        {
            if (!now.TryGetValue(mod.Id, out var current))
                missing.Add(mod);
            else if (!string.Equals(mod.Version, current.Version, StringComparison.Ordinal))
                changed.Add((mod, current));
        }
        return new Changes(missing, changed);
    }

    /// <summary>How many times a mod's content (its names in the game: "&lt;mod id&gt;__key") appears in save data's
    /// JSON. An MSL package (an "sml:" ID) has no such names: 0.</summary>
    public static int References(string json, string modId)
    {
        if (modId.StartsWith("sml:", StringComparison.OrdinalIgnoreCase) || json.Length == 0)
            return 0;
        string needle = modId + "__";
        int count = 0;
        for (int at = json.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = json.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
            // (The whole ID: "mymod__" in "othermymod__x" isn't mymod's - but its objects and sprites, "o_inv_mymod__x",
            // "o_loot_mymod__x", are.)
            if (at == 0 || !(char.IsLetterOrDigit(json[at - 1]) || json[at - 1] == '_') || GamePrefixed(json, at))
                count++;
        return count;
    }

    // Whether what's just before a match is one of the game's name prefixes, right after a quote or the start.
    private static bool GamePrefixed(string json, int at)
    {
        foreach (string prefix in new[] { "o_inv_", "o_loot_", "o_", "s_" })
        {
            int start = at - prefix.Length;
            if (start >= 0 && string.CompareOrdinal(json, start, prefix, 0, prefix.Length) == 0
                && (start == 0 || !(char.IsLetterOrDigit(json[start - 1]) || json[start - 1] == '_')))
                return true;
        }
        return false;
    }

    private static void Tell(string text)
    {
        try { Game.CallScript("scr_actionsLogAddMessage", default, text); }
        catch { }
    }
}
