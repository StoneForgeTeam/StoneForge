using StoneForge;

// Removed mods' consumables: read from the patcher's list of the consumables the game data has objects for.
public class ConsumableOrphanTests
{
    [Fact]
    public void Reads_the_known_keys()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(file, new[] { "mymod__tonic|Consumable|potion02_water", "", "other__ale|Beer|", "  spaced__x|Consumable|wine  " });
            Assert.Equal(new[] { "mymod__tonic", "other__ale", "spaced__x" }, Consumables.KnownKeys(file));
        }
        finally { File.Delete(file); }
        Assert.Empty(Consumables.KnownKeys(file));
    }
}
