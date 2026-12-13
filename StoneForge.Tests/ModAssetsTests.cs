using StoneForge;

public class ModAssetsTests : FakeGame
{
    [Fact]
    public void Replaced_game_sprites_unwind_in_any_order()
    {
        Duplicates = 0;
        Assigned.Clear();
        int start = Calls.Count;
        // Two mods replace sprite 40: a first (copy 700 of the game's), then b (copy 701, of a's).
        ModContent.ReplaceGameSprite("a", 40, "a.png", 1, 0, 0);
        ModContent.ReplaceGameSprite("b", 40, "b.png", 1, 0, 0);
        // a switched off first: nothing is drawn differently yet (b's is on top), but b now restores the game's.
        ModContent.RemoveMod("a");
        Assert.Empty(Assigned);
        Assert.Contains("sprite_delete", Calls.Skip(start));
        ModContent.RemoveMod("b");
        Assert.Equal(new[] { (40, 700) }, Assigned);
        Assert.Equal(0, ModContent.ReplacedSprites);
    }

    [Fact]
    public void A_mod_replacing_its_own_sprite_again_keeps_the_first_copy()
    {
        Duplicates = 0;
        Assigned.Clear();
        ModContent.ReplaceGameSprite("a", 41, "a.png", 1, 0, 0);
        ModContent.ReplaceGameSprite("a", 41, "a2.png", 1, 0, 0);
        Assert.Equal(1, Duplicates);
        ModContent.RemoveMod("a");
        Assert.Equal(new[] { (41, 700) }, Assigned);
    }

    [Fact]
    public void A_mod_under_another_cannot_replace_the_sprite_again()
    {
        Duplicates = 0;
        ModContent.ReplaceGameSprite("a", 42, "a.png", 1, 0, 0);
        ModContent.ReplaceGameSprite("b", 42, "b.png", 1, 0, 0);
        Assert.Throws<InvalidOperationException>(() => ModContent.ReplaceGameSprite("a", 42, "a2.png", 1, 0, 0));
        ModContent.RemoveMod("b");
        ModContent.RemoveMod("a");
        Assert.Equal(0, ModContent.ReplacedSprites);
    }

    [Fact]
    public void Png_width_is_read_from_the_header()
    {
        string path = Path.Combine(Path.GetTempPath(), "sf-width-" + Guid.NewGuid().ToString("N") + ".png");
        // (A 1x1 PNG.)
        File.WriteAllBytes(path, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII="));
        try { Assert.Equal(1, ModAssets.PngWidth(path)); }
        finally { File.Delete(path); }
    }
}
