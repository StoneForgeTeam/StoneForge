namespace StoneForge.Patcher;

/// <summary>uninstall: the game's own exe and data.win put back, and StoneForge's files removed (mods\ and the
/// mods' settings kept).</summary>
internal static class UninstallCommand
{
    public static void Run(GameFolder game)
    {
        PatcherConsole.Log("Uninstalling StoneForge from " + game.Dir);
        Preflight.GameClosed();
        // (The data first: if it can't be put back, StoneForge stays - exe and all - rather than the game's exe on our data.)
        GameDataBuilder.Restore(game);
        PatcherConsole.Log(ExePatcher.Restore(game) ? "Restored the original StoneShard.exe." : "StoneShard.exe isn't patched.");
        Payload.Uninstall(game);
        PatcherConsole.Log("\nDone - Stoneshard is as it was.");
    }
}
