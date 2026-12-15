using System.Text.Json;
using Microsoft.CodeAnalysis;
using StoneForge;
using StoneForge.Patcher;
using UndertaleModLib;

// MSL Enhanced's packages and standard MSL's run in two passes. The settings tab (Settings > MODS), which MSL builds
// once from every mod's menus, has both passes' mods.
public sealed class SmlTwoPassIntegrationTests
{
    private static byte[] Package(string runtime, string name, bool enhanced)
    {
        string source = "using ModShardLauncher; using ModShardLauncher.Mods; public class " + name + " : Mod { public override void PatchMod() { "
            + "Msl.AddMenu(\"" + name + " menu\", new UIComponent(\"A rather long " + name + " slider label\", \"sf_" + name + "\", UIComponentType.Slider, (0, 10), 5)); } }";
        string dotnet = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var assembly = SmlEnhancedTests.Assembly(name, source,
            MetadataReference.CreateFromFile(Path.Combine(runtime, "ModShardLauncher.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtime, "UndertaleModLib.dll")),
            MetadataReference.CreateFromFile(Path.Combine(dotnet, "System.Collections.dll")),
            MetadataReference.CreateFromFile(Path.Combine(dotnet, "System.Runtime.dll")));
        return SmlEnhancedTests.Package(assembly, enhanced);
    }

    [SkippableFact]
    public void Both_passes_mods_get_their_settings()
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
            }

            passed = true;
        }
        finally { if (passed) Directory.Delete(folder, true); }
    }
}
