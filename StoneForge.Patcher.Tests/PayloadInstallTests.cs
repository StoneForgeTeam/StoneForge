using StoneForge.Patcher;

// Installing StoneForge's files over an older StoneForge is all or nothing: a stopped install is undone at the next start.
public class PayloadInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sf-payload-" + Guid.NewGuid().ToString("N"));
    private readonly GameFolder _game;
    private readonly string _release;

    public PayloadInstallTests()
    {
        _game = new GameFolder(Path.Combine(_root, "game"));
        _release = Path.Combine(_root, "release");
        Write(_game.Dir, @"dotnet\patcher\StoneForge.Patcher.exe", "old patcher");
        Write(_game.Dir, @"dotnet\StoneForge.API.dll", "old api");
        Write(_game.Dir, @"dotnet\Gone.dll", "dropped in the new release");
        File.WriteAllLines(_game.Manifest, new[] { @"dotnet\patcher\StoneForge.Patcher.exe", @"dotnet\StoneForge.API.dll", @"dotnet\Gone.dll" });
        Write(_release, @"dotnet\patcher\StoneForge.Patcher.exe", "new patcher");
        Write(_release, @"dotnet\StoneForge.API.dll", "new api");
        Write(_release, @"dotnet\New.dll", "new file");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static void Write(string dir, string file, string text)
    {
        string path = Path.Combine(dir, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string Read(string file) => File.ReadAllText(Path.Combine(_game.Dir, file));
    private bool Has(string file) => File.Exists(Path.Combine(_game.Dir, file));
    private string BackupDir => Path.Combine(_game.Dotnet, "stoneforge-backup");

    [Fact]
    public void Installs_and_leaves_no_backup()
    {
        Payload.Install(_release, _game);
        Assert.Equal("new patcher", Read(@"dotnet\patcher\StoneForge.Patcher.exe"));
        Assert.Equal("new file", Read(@"dotnet\New.dll"));
        Assert.False(Has(@"dotnet\Gone.dll"));
        Assert.False(Directory.Exists(BackupDir));
        Assert.False(Payload.RepairInterrupted(_game));
        Assert.Equal("new api", Read(@"dotnet\StoneForge.API.dll"));
    }

    [Fact]
    public void A_stopped_install_is_undone()
    {
        var files = new List<string> { @"dotnet\patcher\StoneForge.Patcher.exe", @"dotnet\StoneForge.API.dll", @"dotnet\New.dll" };
        Payload.Backup(_game, files.Append(@"dotnet\Gone.dll").Append(@"dotnet\stoneforge-files.txt").ToList(), files);
        // (Stopped part way: two files copied in, one dropped.)
        Write(_game.Dir, @"dotnet\patcher\StoneForge.Patcher.exe", "new patcher");
        Write(_game.Dir, @"dotnet\New.dll", "new file");
        File.Delete(Path.Combine(_game.Dir, @"dotnet\Gone.dll"));

        Assert.True(Payload.RepairInterrupted(_game));
        Assert.Equal("old patcher", Read(@"dotnet\patcher\StoneForge.Patcher.exe"));
        Assert.Equal("old api", Read(@"dotnet\StoneForge.API.dll"));
        Assert.Equal("dropped in the new release", Read(@"dotnet\Gone.dll"));
        Assert.False(Has(@"dotnet\New.dll"));
        Assert.False(Directory.Exists(BackupDir));
    }

    [Fact]
    public void A_file_the_updater_moved_aside_is_backed_up_from_its_old()
    {
        string exe = Path.Combine(_game.Dir, @"dotnet\patcher\StoneForge.Patcher.exe");
        File.Move(exe, exe + ".old");
        var files = new List<string> { @"dotnet\patcher\StoneForge.Patcher.exe" };
        Payload.Backup(_game, files, files);
        Write(_game.Dir, @"dotnet\patcher\StoneForge.Patcher.exe", "new pat");
        Assert.True(Payload.RepairInterrupted(_game));
        Assert.Equal("old patcher", Read(@"dotnet\patcher\StoneForge.Patcher.exe"));
    }

    [Fact]
    public void Replace_goes_round_a_file_in_use()
    {
        string target = Path.Combine(_game.Dir, @"dotnet\StoneForge.API.dll");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            Payload.Replace(Path.Combine(_release, @"dotnet\StoneForge.API.dll"), target);
        Assert.Equal("new api", File.ReadAllText(target));
    }
}
