using StoneForge;

public class SaveModsTests
{
    private static SaveMods.Entry Mod(string id, string version = "1.0") => new(id, id, version);

    [Fact]
    public void Missing_and_changed_mods_are_told_apart()
    {
        var changes = SaveMods.Compare(new[] { Mod("a"), Mod("b", "1.0"), Mod("sml:pack.sml") }, new[] { Mod("b", "2.0"), Mod("c") });
        Assert.Equal(new[] { "a", "sml:pack.sml" }, changes.Missing.Select(m => m.Id));
        var (saved, running) = Assert.Single(changes.Changed);
        Assert.Equal(("1.0", "2.0"), (saved.Version, running.Version));
        Assert.True(changes.Any);
    }

    [Fact]
    public void The_same_mods_are_no_change()
        => Assert.False(SaveMods.Compare(new[] { Mod("a"), Mod("B") }, new[] { Mod("b"), Mod("a") }).Any);

    [Fact]
    public void A_mods_content_is_counted_by_its_whole_id()
    {
        string json = "{\"idName\":\"mymod__blade\",\"x\":[\"mymod__shield\",\"othermymod__cup\",\"o_inv_mymod__ring\"]}";
        Assert.Equal(3, SaveMods.References(json, "mymod"));
        Assert.Equal(1, SaveMods.References(json, "othermymod"));
        Assert.Equal(0, SaveMods.References(json, "sml:mymod.sml"));
    }
}
