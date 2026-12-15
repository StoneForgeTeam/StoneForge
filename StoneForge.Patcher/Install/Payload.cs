using System.Diagnostics;
using System.IO;

namespace StoneForge.Patcher;

/// <summary>StoneForge's files in the game folder: copied there from a release (its files\ folder, which mirrors
/// the game folder - this patcher sits in its dotnet\patcher\), listed in a manifest (dotnet\stoneforge-files.txt)
/// so an upgrade can drop what a newer release no longer ships and uninstall removes exactly what was installed.
/// Never touched: mods\ and the loader's settings (which mods are off, the mod item and buff records).</summary>
internal static class Payload
{
    // Made by StoneForge as it runs (not shipped): removed on uninstall too.
    // (bridge-2.log... are the logs of more games running at once.)
    private static readonly string[] Generated = new[] { @"dotnet\bridge.log", "aurie.log", "YYToolkit.log", @"dotnet\msl-patch.log",
            @"dotnet\stoneforge-update-check.txt", "loot_table.json", "reference_table.json" }
        .Concat(Enumerable.Range(2, 7).Select(n => $@"dotnet\bridge-{n}.log")).ToArray();

    /// <summary>The release's files\ folder, when this patcher is a release's copy (not installed in a game).</summary>
    public static string? ReleaseRoot()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", ".."));
        return File.Exists(Path.Combine(root, "AurieCore.dll")) && Directory.Exists(Path.Combine(root, "aurie")) && !File.Exists(Path.Combine(root, "StoneShard.exe"))
            ? root
            : null;
    }

    /// <summary>The release's files copied into the game (over an older StoneForge), what it no longer ships
    /// removed, the manifest written. All or nothing: every file it replaces or removes is backed up first
    /// (dotnet\stoneforge-backup\), and put back if anything fails - or, if the install was stopped (killed, power
    /// lost), at the next start (<see cref="RepairInterrupted"/>).</summary>
    public static void Install(string releaseRoot, GameFolder game)
    {
        RepairInterrupted(game);
        var files = Directory.GetFiles(releaseRoot, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(releaseRoot, f))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var earlier = ReadManifest(game);
        var dropped = earlier.Except(files, StringComparer.OrdinalIgnoreCase).ToList();
        string manifest = Path.GetRelativePath(game.Dir, game.Manifest);
        Backup(game, files.Concat(dropped).Append(manifest).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), files);
        int removed = 0;
        try
        {
            foreach (string file in files)
                Replace(Path.Combine(releaseRoot, file), Path.Combine(game.Dir, file));
            foreach (string file in dropped)
                removed += Delete(Path.Combine(game.Dir, file)) ? 1 : 0;
            Directory.CreateDirectory(game.Mods);
            string written = game.Manifest + ".new";
            File.WriteAllLines(written, files);
            File.Move(written, game.Manifest, overwrite: true);
        }
        catch (Exception e)
        {
            PatcherConsole.Log("The install failed (" + e.Message + ") - putting back the StoneForge that was there...");
            Restore(game);
            throw;
        }
        DeleteBackup(game);
        PatcherConsole.Log($"Copied StoneForge's {files.Count} files into {game.Dir}" + (removed > 0 ? $" (and removed {removed} it no longer uses)" : ""));
    }

    private static string BackupDir(GameFolder game) => Path.Combine(game.Dotnet, "stoneforge-backup");
    // Written once the backup's complete, deleted once the install is: there while files are being replaced.
    private static string Incomplete(GameFolder game) => Path.Combine(BackupDir(game), "install-incomplete");

    /// <summary>An install that was stopped part way (its backup still marked incomplete): the files from before it,
    /// put back. Run at each start (run) and before each install. Whether it put anything back.</summary>
    public static bool RepairInterrupted(GameFolder game)
    {
        if (!File.Exists(Incomplete(game)))
        {
            // (A backup that never got as far as being complete: nothing was replaced yet.)
            if (Directory.Exists(BackupDir(game)))
                DeleteBackup(game);
            return false;
        }
        PatcherConsole.Show();
        PatcherConsole.Log("An install or update of StoneForge was stopped part way - putting back the StoneForge that was there...");
        Restore(game);
        return true;
    }

    // Each file there now (or, moved out of the way by the updater because it was in use, its .old) copied into the
    // backup, with the lists of what was backed up and what the install adds; then marked complete.
    internal static void Backup(GameFolder game, List<string> touched, List<string> installing)
    {
        string dir = BackupDir(game);
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
        var kept = new List<string>();
        foreach (string file in touched)
        {
            string path = Path.Combine(game.Dir, file);
            string? from = File.Exists(path) ? path : File.Exists(path + ".old") ? path + ".old" : null;
            if (from == null)
                continue;
            string to = Path.Combine(dir, "files", file);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to, overwrite: true);
            kept.Add(file);
        }
        File.WriteAllLines(Path.Combine(dir, "kept.txt"), kept);
        File.WriteAllLines(Path.Combine(dir, "added.txt"), installing.Except(kept, StringComparer.OrdinalIgnoreCase));
        File.WriteAllText(Incomplete(game), DateTime.UtcNow.ToString("o"));
    }

    // The backup put back: what it kept copied back, what the install added removed. A file that can't be is logged,
    // and the rest still done.
    private static void Restore(GameFolder game)
    {
        string dir = BackupDir(game);
        int failed = 0;
        void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failed++;
                PatcherConsole.Log($"  couldn't put back {what}: {e.Message}");
            }
        }
        foreach (string file in ReadLines(Path.Combine(dir, "added.txt")))
            Try(file, () => Delete(Path.Combine(game.Dir, file)));
        foreach (string file in ReadLines(Path.Combine(dir, "kept.txt")))
            Try(file, () => Replace(Path.Combine(dir, "files", file), Path.Combine(game.Dir, file)));
        if (failed == 0)
        {
            DeleteBackup(game);
            PatcherConsole.Log("Put back the StoneForge that was installed before.");
        }
        else
            PatcherConsole.Log($"{failed} file(s) couldn't be put back - the backup stays in {dir}, and is tried again at the next start.");
    }

    private static IEnumerable<string> ReadLines(string file) => File.Exists(file) ? File.ReadAllLines(file).Where(l => l.Length > 0) : Array.Empty<string>();

    private static void DeleteBackup(GameFolder game)
    {
        try
        {
            // (The mark first: a backup half deleted is never taken for one to put back.)
            if (File.Exists(Incomplete(game)))
                File.Delete(Incomplete(game));
            if (Directory.Exists(BackupDir(game)))
                Directory.Delete(BackupDir(game), recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A file put in place whole or not at all: copied beside it, then renamed over it. One in use (a running
    /// exe, its loaded DLLs) renamed out of the way to .old first (deleted at the next start).</summary>
    internal static void Replace(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string written = target + ".new";
        File.Copy(source, written, overwrite: true);
        try { File.Move(written, target, overwrite: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Move(target, target + ".old", overwrite: true);
            File.Move(written, target);
        }
    }

    /// <summary>Everything StoneForge installed, gone (mods\ and the loader's settings kept). What's in use - this
    /// patcher itself, run from the game - goes once it has exited.</summary>
    public static void Uninstall(GameFolder game)
    {
        var files = ReadManifest(game);
        if (files.Count == 0)
            // (No manifest - deleted, or lost: what StoneForge puts there.)
            files = KnownLayout(game);
        var inUse = new List<string>();
        foreach (string file in files.Concat(Generated).Append(Path.GetRelativePath(game.Dir, game.Manifest)))
        {
            string path = Path.Combine(game.Dir, file);
            try { Delete(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { inUse.Add(path); }
        }
        DeleteBackup(game);
        // (MSL's scratch folders: what a run was working in. Its preserved audio, msl-audio-base, stays - the game's own
        // sounds, if a restore didn't finish.)
        string work = Path.Combine(game.Dotnet, "msl-work");
        try { if (Directory.Exists(work)) Directory.Delete(work, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        RemoveEmptyFolders(game);
        if (inUse.Count > 0)
            DeleteAfterExit(inUse, game);
        PatcherConsole.Log("Removed StoneForge's files. Your mods (mods\\) and their settings were kept.");
    }

    private static List<string> ReadManifest(GameFolder game)
        => File.Exists(game.Manifest) ? File.ReadAllLines(game.Manifest).Where(l => l.Length > 0).ToList() : new();

    // An install without a manifest: AurieCore, the Aurie modules, the loader and the patcher.
    private static List<string> KnownLayout(GameFolder game)
    {
        var files = new List<string> { "AurieCore.dll", @"aurie\YYToolkit.dll", @"aurie\StoneForge.Bridge.dll" };
        foreach (string pattern in new[] { "StoneForge.*", "Microsoft.CodeAnalysis*.dll" })
            if (Directory.Exists(game.Dotnet))
                files.AddRange(Directory.GetFiles(game.Dotnet, pattern).Select(f => Path.GetRelativePath(game.Dir, f)));
        if (Directory.Exists(game.PatcherDir))
            files.AddRange(Directory.GetFiles(game.PatcherDir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(game.Dir, f)));
        return files;
    }

    private static bool Delete(string path)
    {
        if (!File.Exists(path))
            return false;
        File.Delete(path);
        return true;
    }

    // StoneForge's folders, once nothing's left in them (dotnet\ stays while it holds the loader's settings).
    private static void RemoveEmptyFolders(GameFolder game)
    {
        foreach (string dir in new[] { game.PatcherDir, game.Dotnet, Path.Combine(game.Dir, "aurie") })
        {
            if (!Directory.Exists(dir))
                continue;
            foreach (string sub in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                if (!Directory.EnumerateFileSystemEntries(sub).Any())
                    Directory.Delete(sub);
            if (!Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
    }

    // Files in use now (this patcher's own): deleted by a small background command a few seconds after we exit.
    private static void DeleteAfterExit(List<string> paths, GameFolder game)
    {
        string cmd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
        string deletes = string.Join(" & ", paths.Select(p => $"del /f /q \"{p}\""));
        string folders = string.Join(" & ", new[] { game.PatcherDir, game.Dotnet, Path.Combine(game.Dir, "aurie") }.Select(d => $"rmdir \"{d}\" 2>nul"));
        Process.Start(new ProcessStartInfo(cmd, $"/c ping -n 4 127.0.0.1 >nul & {deletes} & rmdir /s /q \"{game.PatcherDir}\" 2>nul & {folders}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = game.Dir,
        });
    }
}
