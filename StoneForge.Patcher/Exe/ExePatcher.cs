using System.Diagnostics;
using System.IO;

namespace StoneForge.Patcher;

/// <summary>StoneShard.exe patched with Aurie's patcher (AuriePatcher.exe, installed beside us): a section that
/// loads AurieCore.dll before the game's own code. The game's own exe is kept as StoneShard.exe.vanilla.</summary>
internal static class ExePatcher
{
    public static bool IsPatched(GameFolder game) => PeFile.HasSection(game.Exe, ".aurie");

    public static void Patch(GameFolder game)
    {
        if (!File.Exists(game.AurieCore))
            throw new FileNotFoundException("AurieCore.dll not found beside the game: " + game.AurieCore);
        // The game's own exe kept (refreshed when it isn't ours - after a game update, say).
        if (!IsPatched(game))
        {
            // (Whole or not at all, so a stop part way never leaves a broken backup.)
            ReplaceWhole(game.Exe, game.ExeBackup);
            PatcherConsole.Log($"Backed up {Path.GetFileName(game.Exe)} -> {Path.GetFileName(game.ExeBackup)}");
        }
        else
        {
            // The .aurie section already loads AurieCore.dll by its stable path. Re-running AuriePatcher on an
            // executable that has that section fails (and is unnecessary); only an unpatched exe, such as one
            // restored by Steam, needs patching again.
            PatcherConsole.Log(File.Exists(game.ExeBackup)
                ? "StoneShard.exe is already patched."
                : "StoneShard.exe is already patched, and there's no backup of the original (Steam's 'Verify integrity' restores it).");
            return;
        }

        string aurie = Path.Combine(game.PatcherDir, "AuriePatcher.exe");
        if (!File.Exists(aurie))
            throw new FileNotFoundException("AuriePatcher.exe missing: " + aurie);
        // Patched as a copy, put in place only once it's patched: a stop part way (killed, power lost) never leaves a
        // half-written StoneShard.exe - which the next run would take for the game's own and back up.
        string patching = game.Exe + ".patching";
        File.Copy(game.Exe, patching, overwrite: true);
        var patcher = Process.Start(new ProcessStartInfo(aurie)
        {
            ArgumentList = { patching, game.AurieCore, "install" },
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        })!;
        string output = patcher.StandardOutput.ReadToEnd();
        patcher.WaitForExit();
        if (patcher.ExitCode != 0 || !PeFile.HasSection(patching, ".aurie"))
        {
            File.Delete(patching);
            throw new InvalidOperationException("Patching the exe failed: " + output.Trim());
        }
        File.Move(patching, game.Exe, overwrite: true);
        PatcherConsole.Log("Patched StoneShard.exe: StoneForge now starts with the game.");
    }

    /// <summary>The game's own exe back, and its backup gone. False if it wasn't patched.</summary>
    public static bool Restore(GameFolder game)
    {
        if (!IsPatched(game))
        {
            // (A backup left beside the game's own exe - Steam already put it back - is no longer needed.)
            if (File.Exists(game.ExeBackup))
                File.Delete(game.ExeBackup);
            return false;
        }
        if (!File.Exists(game.ExeBackup))
            throw new FileNotFoundException("No backup of the original exe (" + game.ExeBackup + ") - use Steam's 'Verify integrity of game files' instead.");
        ReplaceWhole(game.ExeBackup, game.Exe);
        File.Delete(game.ExeBackup);
        return true;
    }

    // A file copied over another whole: beside it first, then renamed over it.
    private static void ReplaceWhole(string source, string target)
    {
        string written = target + ".new";
        File.Copy(source, written, overwrite: true);
        File.Move(written, target, overwrite: true);
    }
}
