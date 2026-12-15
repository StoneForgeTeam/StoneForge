namespace StoneForge.Patcher;

/// <summary>MSL's loot tables: loot_table.json and reference_table.json, which MSL's loot scripts read beside data.win
/// (where MSL's launcher writes them). The MSL helper writes them; here they're put in the game folder, or the old ones
/// taken away when the MSL mods now have none.</summary>
internal static class LootFiles
{
    internal static readonly string[] Names = { "loot_table.json", "reference_table.json" };

    /// <summary>The files in <paramref name="from"/> (null: none) become the game's.</summary>
    internal static void Install(GameFolder game, string? from)
    {
        foreach (string name in Names)
        {
            string source = from == null ? "" : Path.Combine(from, name), target = Path.Combine(game.Dir, name);
            if (source.Length > 0 && File.Exists(source))
            {
                // (Whole: via .new and a move.)
                File.Copy(source, target + ".new", overwrite: true);
                File.Move(target + ".new", target, overwrite: true);
            }
            else if (File.Exists(target))
                File.Delete(target);
        }
    }

    /// <summary>The game's files copied to <paramref name="to"/> (and ones it doesn't have removed there).</summary>
    internal static void Keep(GameFolder game, string to)
    {
        foreach (string name in Names)
        {
            string source = Path.Combine(game.Dir, name), target = Path.Combine(to, name);
            if (File.Exists(source)) File.Copy(source, target, overwrite: true);
            else if (File.Exists(target)) File.Delete(target);
        }
    }
}
