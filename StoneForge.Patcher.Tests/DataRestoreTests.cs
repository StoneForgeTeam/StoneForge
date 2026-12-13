using StoneForge.Patcher;

// Uninstall puts the game's own data.win back whole, and never deletes the game's copy while data.win is still ours.
public class DataRestoreTests : IDisposable
{
    private readonly GameFolder _game = new(Path.Combine(Path.GetTempPath(), "sf-restore-" + Guid.NewGuid().ToString("N")));

    public DataRestoreTests()
    {
        Directory.CreateDirectory(_game.Dotnet);
        File.WriteAllText(_game.Data, "patched");
        File.WriteAllText(_game.BaseData, "vanilla");
    }

    public void Dispose()
    {
        try { Directory.Delete(_game.Dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Ours_as_written_is_restored()
    {
        File.WriteAllLines(_game.DataKey, new[] { GameDataBuilder.Stamp(_game.Data), "key" });
        GameDataBuilder.Restore(_game);
        Assert.Equal("vanilla", File.ReadAllText(_game.Data));
        Assert.False(File.Exists(_game.BaseData));
        Assert.False(File.Exists(_game.Data + ".restore"));
    }

    [Fact]
    public void Unreadable_and_not_as_written_keeps_the_base()
    {
        // (Its time changed since we wrote it, and it can't be read to tell: nothing is deleted.)
        File.WriteAllLines(_game.DataKey, new[] { "0|0", "key" });
        Assert.Throws<InvalidOperationException>(() => GameDataBuilder.Restore(_game));
        Assert.True(File.Exists(_game.BaseData));
        Assert.Equal("patched", File.ReadAllText(_game.Data));
    }

    [Fact]
    public void Ours_without_the_base_stops()
    {
        File.WriteAllLines(_game.DataKey, new[] { GameDataBuilder.Stamp(_game.Data), "key" });
        File.Delete(_game.BaseData);
        Assert.Throws<InvalidOperationException>(() => GameDataBuilder.Restore(_game));
        Assert.Equal("patched", File.ReadAllText(_game.Data));
    }
}
