using StoneForge;
using StoneForge.Loader;

// A mod can't give itself what the player didn't allow: it can't write its own mod.json, code or libraries, and an
// allowance covers what was allowed, not whatever the mod asks for later.
public class ModSelfEscalationTests
{
    [Theory]
    [InlineData("mod.json")]
    [InlineData("MOD.JSON")]
    [InlineData("sub/mod.json")]
    [InlineData("Evil.cs")]
    [InlineData("lib/Evil.dll")]
    [InlineData("Scripts/x.gml")]
    [InlineData("Evil.cs.")]
    [InlineData("Mod.csproj")]
    public void A_mod_cant_write_what_it_runs_as(string path)
    {
        var files = new ModFiles(Path.Combine(ModFiles.GameFolder, "mods", "TestMod"));
        Assert.Throws<UnauthorizedAccessException>(() => files.Resolve(path, write: true));
        // (Reading them is fine.)
        files.Resolve(path, write: false);
    }

    [Theory]
    [InlineData("config.json")]
    [InlineData("Data/save.txt")]
    [InlineData("Assets/cache.png")]
    public void A_mod_can_still_write_its_own_files(string path)
    {
        var files = new ModFiles(Path.Combine(ModFiles.GameFolder, "mods", "TestMod"));
        files.Resolve(path, write: true);
    }

    [Fact]
    public void An_allowance_covers_what_was_allowed()
    {
        string id = "escalation_test_" + Guid.NewGuid().ToString("N");
        try
        {
            ModRegistry.SetAllowed(id, true, trusted: false, new[] { "clipboard" });
            Assert.True(ModRegistry.IsAllowed(id, false, new[] { "clipboard" }));
            Assert.True(ModRegistry.IsAllowed(id, false, Array.Empty<string>()));
            Assert.False(ModRegistry.IsAllowed(id, false, new[] { "clipboard", "network" }));
            Assert.False(ModRegistry.IsAllowed(id, true, null));

            ModRegistry.SetAllowed(id, true, trusted: true, null);
            Assert.True(ModRegistry.IsAllowed(id, true, null));
            Assert.True(ModRegistry.IsAllowed(id, false, new[] { "network" }));

            ModRegistry.SetAllowed(id, false, trusted: true, null);
            Assert.False(ModRegistry.IsAllowed(id, true, null));
        }
        finally { ModRegistry.SetAllowed(id, false, false, null); }
    }
}

// A switched-off mod's context isn't kept: nothing reaches it by its ID.
public class ModContextLifetimeTests
{
    [Fact]
    public void Forgotten_contexts_are_not_found()
    {
        string id = "lifetime_" + Guid.NewGuid().ToString("N");
        var first = new ModContext(id);
        Assert.Same(first, ModContext.Find(id));
        var second = new ModContext(id);
        Assert.Same(second, ModContext.Find(id));
        ModContext.Forget(id);
        Assert.Null(ModContext.Find(id));
    }
}
