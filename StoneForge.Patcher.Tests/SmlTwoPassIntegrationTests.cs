using System.Text.Json;
using Microsoft.CodeAnalysis;
using StoneForge;
using StoneForge.Patcher;
using UndertaleModLib;
using UndertaleModLib.Models;

// MSL Enhanced's packages and standard MSL's run in two passes. What MSL makes once from every mod - the settings tab
// (Settings > MODS), and the loot tables its scripts read beside data.win - has both passes' mods, and MSL's loot
// scripts are called where this game rolls loot now.
public sealed class SmlTwoPassIntegrationTests
{
    private static byte[] Package(string runtime, string name, bool enhanced)
    {
        string source = "using ModShardLauncher; using ModShardLauncher.Mods; public class " + name + " : Mod { public override void PatchMod() { "
            + "Msl.AddMenu(\"" + name + " menu\", new UIComponent(\"A rather long " + name + " slider label\", \"sf_" + name + "\", UIComponentType.Slider, (0, 10), 5)); "
            + "Msl.AddLootTable(\"sf_loot_" + name + "\", new ItemsTable(new[] { \"Gold\" }, new[] { -1 }, new[] { -1 }), 0, 1, 1, "
            + "new RandomItemsTable(new[] { 1 }, new ItemsTable(new[] { \"Gold\" }, new[] { -1 }, new[] { -1 }))); "
            + "Msl.AddReferenceTable(\"o_sf_chest_" + name + "\", \"sf_loot_" + name + "\"); } }";
        string dotnet = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var assembly = SmlEnhancedTests.Assembly(name, source,
            MetadataReference.CreateFromFile(Path.Combine(runtime, "ModShardLauncher.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtime, "UndertaleModLib.dll")),
            MetadataReference.CreateFromFile(Path.Combine(dotnet, "System.Collections.dll")),
            MetadataReference.CreateFromFile(Path.Combine(dotnet, "System.Runtime.dll")));
        return SmlEnhancedTests.Package(assembly, enhanced);
    }

    [SkippableFact]
    public void Both_passes_mods_get_their_settings_and_loot_tables()
    {
        string? source = Environment.GetEnvironmentVariable("STONEFORGE_TEST_DATA");
        string? msle = Environment.GetEnvironmentVariable("STONEFORGE_TEST_MSLE");
        Skip.If(!File.Exists(source) || !Directory.Exists(msle), "Set trusted STONEFORGE_TEST_DATA and STONEFORGE_TEST_MSLE fixtures.");
        string folder = Path.Combine(Path.GetTempPath(), "sf-msl-two-pass-" + Guid.NewGuid().ToString("N"));
        var game = new GameFolder(folder, Path.Combine(folder, "user-data"));
        Directory.CreateDirectory(game.Dotnet); Directory.CreateDirectory(game.Mods);
        File.Copy(source!, game.Data);
        File.WriteAllText(Path.Combine(game.Dotnet, SmlRuntimeSelection.ConfigFile), JsonSerializer.Serialize(new { EnhancedDirectory = msle }));
        File.WriteAllBytes(Path.Combine(game.Mods, "EnhancedOne.sml"), Package(msle!, "EnhancedOne", enhanced: true));
        File.WriteAllBytes(Path.Combine(game.Mods, "StandardOne.sml"), Package(SmlPatches.HostDirectory, "StandardOne", enhanced: false));
        bool passed = false;
        try
        {
            GameDataBuilder.Prepare(game);
            string log = File.ReadAllText(Path.Combine(game.Dotnet, "msl-patch.log"));
            Assert.Contains("==== MSL Enhanced: EnhancedOne", log);
            Assert.Contains("==== standard MSL: StandardOne", log);

            using (var stream = File.OpenRead(game.Data))
            using (var data = UndertaleIO.Read(stream))
            {
                // (Two sliders, one a mod: each its own control, both in the tab's layout.)
                Assert.NotNull(data.GameObjects.ByName("o_msl_component_0"));
                Assert.NotNull(data.GameObjects.ByName("o_msl_component_1"));
                // (Each menu's header text: compiled only into the tab's layout.)
                Assert.Contains(data.Strings, s => s.Content == "EnhancedOne menu");
                Assert.Contains(data.Strings, s => s.Content == "StandardOne menu");
                // (MSL's loot script, called where the game rolls a chest's, a container's and a unit's loot.)
                foreach (string code in new[] { "gml_Object_o_chest_Alarm_1", "gml_Object_c_container_Other_13", "gml_Object_o_unit_Destroy_0" })
                    Assert.Contains(data.Code.ByName(code).Instructions, i => i.Kind == UndertaleInstruction.Opcode.Call
                        && i.ValueFunction?.Name?.Content == "gml_Script_scr_msl_resolve_loot_table");
            }

            var loot = JsonDocument.Parse(File.ReadAllText(Path.Combine(game.Dir, "loot_table.json"))).RootElement;
            Assert.True(loot.TryGetProperty("sf_loot_EnhancedOne", out var table));
            Assert.Equal(1, table.GetProperty("RandomItemsTable").GetProperty("ListWeight")[0].GetInt32());
            Assert.Equal("Gold", table.GetProperty("GuaranteedItems").GetProperty("ListItems")[0].GetString());
            Assert.True(loot.TryGetProperty("sf_loot_StandardOne", out _));
            var references = JsonDocument.Parse(File.ReadAllText(Path.Combine(game.Dir, "reference_table.json"))).RootElement;
            Assert.Equal("sf_loot_EnhancedOne", references.GetProperty("o_sf_chest_EnhancedOne").GetProperty("DefaultTable").GetString());
            Assert.Equal("sf_loot_StandardOne", references.GetProperty("o_sf_chest_StandardOne").GetProperty("DefaultTable").GetString());

            // (With the MSL mods gone, so are their tables.)
            File.Delete(Path.Combine(game.Mods, "EnhancedOne.sml"));
            File.Delete(Path.Combine(game.Mods, "StandardOne.sml"));
            GameDataBuilder.Prepare(game);
            Assert.False(File.Exists(Path.Combine(game.Dir, "loot_table.json")));
            Assert.False(File.Exists(Path.Combine(game.Dir, "reference_table.json")));

            passed = true;
        }
        finally { if (passed) Directory.Delete(folder, true); }
    }
}
