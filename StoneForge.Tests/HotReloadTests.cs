using StoneForge.Loader;

public class HotReloadTests
{
    private static readonly string Mods = Path.Combine(Path.GetTempPath(), "sf-mods");

    private static string? Folder(params string[] parts) => HotReload.ModFolder(Path.Combine(new[] { Mods }.Concat(parts).ToArray()), Mods);

    [Theory]
    [InlineData("MyMod", "MyMod.cs")]
    [InlineData("MyMod", "Code", "Thing.cs")]
    [InlineData("MyMod", "mod.json")]
    [InlineData("MyMod", "Assets", "icon.png")]
    [InlineData("MyMod", "Assets", "Replace", "Sprites", "s_x.png")]
    [InlineData("MyMod", "Localization", "en-US.json")]
    public void What_a_mod_is_made_from_reloads_it(params string[] parts)
        => Assert.Equal(Path.Combine(Mods, "MyMod"), Folder(parts));

    [Theory]
    [InlineData("MyMod", "bin", "Debug", "MyMod.cs")]
    [InlineData("MyMod", "obj", "project.assets.json")]
    [InlineData("MyMod", "notes.txt")]
    [InlineData("MyMod", "~MyMod.cs")]
    [InlineData("MyMod", "MyMod.cs.tmp")]
    [InlineData("Package.sml")]
    public void Build_output_editor_files_and_packages_do_not(params string[] parts)
        => Assert.Null(Folder(parts));

    [Fact]
    public void Outside_the_mods_folder_does_not()
        => Assert.Null(HotReload.ModFolder(Path.Combine(Path.GetTempPath(), "elsewhere", "x.cs"), Mods));
}
