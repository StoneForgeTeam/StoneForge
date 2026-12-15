using System;
using System.IO;
using System.Reflection;
using ModShardLauncher;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UndertaleModLib;

namespace StoneForge.MslHost;

// MSL's loot tables (Msl.AddLootTable / AddReferenceTable).
// - Its loot scripts call them from the game's chest, container and unit code. MSL (35fec305, and MSL Enhanced 1.18)
//   hooks o_chest_p's Alarm 1 and c_container's Other 10, which this game no longer has: its chests are o_chest, and a
//   container's loot is rolled in c_container's Other 13. There, the same lines go in where the game rolls loot now.
// - The tables aren't in the game data: the scripts read loot_table.json and reference_table.json beside data.win, which
//   MSL's launcher writes after patching (LootUtils.SaveLootTables, the same JSON as here). Here they're written to the
//   pass's folder, with the earlier pass's entries (this pass's win where both have one), and the patcher puts the last
//   pass's beside data.win. (Merged as JSON: MSL's ItemsTable has an empty constructor and read-only properties, so read
//   back as objects it would be empty.)
internal static class LootCarry
{
    private const string MissingChest = "gml_Object_o_chest_p_Alarm_1";

    internal static void InjectScripts()
    {
        try { LootUtils.InjectLootScripts(); }
        catch (Exception error) when (Innermost(error).Message.Contains(MissingChest) && DataLoader.data.Code.ByName(MissingChest) == null)
        {
            Console.WriteLine("MSL: This game has no o_chest_p for MSL's loot hook (MSL's error above): hooking o_chest's Alarm 1, "
                + "c_container's Other 13 and o_unit's Destroy, where the game rolls loot now.");
            Msl.LoadGML("gml_Object_o_chest_Alarm_1").MatchFrom("script_execute").InsertBelow("scr_msl_resolve_loot_table(other, 0)").Save();
            Msl.LoadGML("gml_Object_c_container_Other_13").MatchFrom("script_execute").InsertBelow("scr_msl_resolve_loot_table(other, 0)").Save();
            Msl.LoadGML("gml_Object_o_unit_Destroy_0").MatchAll().InsertBelow("scr_msl_resolve_loot_table(self, 1)").Save();
        }
    }

    /// <summary>An earlier pass added this function: MSL names its code by the bare name (gml_GlobalScript_ too, to be sure).</summary>
    internal static bool HasFunction(string name) => DataLoader.data.Code.ByName(name) != null || DataLoader.data.Code.ByName("gml_GlobalScript_" + name) != null;

    private static Exception Innermost(Exception error) => error.InnerException == null ? error : Innermost(error.InnerException);

    internal static void Finish(string? earlier, string folder)
    {
        Write(earlier, folder, "loot_table.json", "LootTables");
        Write(earlier, folder, "reference_table.json", "ReferenceTables");
    }

    private static void Write(string? earlier, string folder, string file, string field)
    {
        var tables = typeof(LootUtils).GetField(field, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;
        var merged = JObject.Parse(JsonConvert.SerializeObject(tables));
        string before = earlier == null ? "" : Path.Combine(earlier, file);
        if (before.Length > 0 && File.Exists(before))
        {
            int added = 0;
            foreach (var entry in JObject.Parse(File.ReadAllText(before)).Properties())
            {
                if (merged.ContainsKey(entry.Name))
                    Console.WriteLine($"MSL: {file}: '{entry.Name}' is in both passes - this pass's is used.");
                else
                {
                    merged.Add(entry.Name, entry.Value);
                    added++;
                }
            }
            Console.WriteLine($"MSL: {added} entr(ies) of {file} from the earlier pass.");
        }
        // (As MSL: no file without entries.)
        if (merged.Count > 0)
            File.WriteAllText(Path.Combine(folder, file), merged.ToString(Formatting.None));
    }
}
