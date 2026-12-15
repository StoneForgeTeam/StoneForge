using System.Diagnostics;
using System.Text.Json;

namespace StoneForge.Patcher;

internal static class SmlPatches
{
    internal static string HostDirectory => Path.Combine(AppContext.BaseDirectory, "msl");

    /// <summary>How long the MSL helper may go with neither output nor CPU use before it's taken as stuck and
    /// ended. There's no overall limit: a large package can take an hour while it's still working.</summary>
    internal static readonly TimeSpan StallLimit = TimeSpan.FromMinutes(5);

    // CPU use over a second that counts as working (a stuck process uses next to none).
    private static readonly TimeSpan CpuProgress = TimeSpan.FromMilliseconds(100);

    // The helper's CPU time so far (all its threads).
    private static TimeSpan CpuTime(HelperProcess process) => process.TotalProcessorTime;

    // Defender scans each staged package before any of it runs. A detection stops patching; a scan that can't run
    // (Defender off, another antivirus in charge) is logged and patching goes on, as without the setting.
    private static string Scan(SmlPass pass, List<string> copies, StreamWriter log)
    {
        string? scanner = DefenderScan.Find();
        if (scanner == null)
        {
            log.WriteLine("MSL: Defender scan skipped - MpCmdRun.exe not found.");
            return "unavailable (Microsoft Defender not found)";
        }
        int failed = 0;
        for (int i = 0; i < copies.Count; i++)
        {
            PatcherConsole.Log("MSL: Scanning " + pass.Packages[i].Name + " with Microsoft Defender...");
            var result = DefenderScan.Scan(scanner, copies[i], out string output);
            log.WriteLine($"Defender scan of {pass.Packages[i].Name}: {result}" + (output.Length > 0 ? Environment.NewLine + output : ""));
            if (result == DefenderScan.Result.Threat)
                throw new InvalidOperationException($"Microsoft Defender found a threat in the MSL package {pass.Packages[i].Name} ({Path.GetFileName(pass.Packages[i].Path)}). "
                    + "It was not run and game data was not replaced. Remove or disable it, or check it with your antivirus. See dotnet/msl-patch.log.");
            if (result == DefenderScan.Result.Failed) failed++;
        }
        return failed == 0 ? "on" : $"on ({failed} of {copies.Count} scan(s) couldn't run - see the log)";
    }

    private static string Hms(TimeSpan time) => time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");

    internal static string HostKey()
    {
        // Version the helper and its dependencies as well as the package input.
        if (!Directory.Exists(HostDirectory)) return "missing-msl-host";
        return string.Join("|", Directory.EnumerateFiles(HostDirectory, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal).Select(p =>
            {
                using var stream = File.OpenRead(p);
                return Path.GetRelativePath(HostDirectory, p) + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
            }));
    }

    internal static UndertaleModLib.UndertaleData Apply(GameFolder game, List<SmlPackage> packages,
        SmlRuntimeSelection runtime, SmlAudioFiles audio, out Dictionary<string, SmlMetadata> metadata)
    {
        string host = Path.Combine(HostDirectory, "StoneForge.MslHost.exe");
        if (!File.Exists(host)) throw new FileNotFoundException("MSL compatibility helper missing. Reinstall the complete StoneForge release.", host);
        Preflight.RequireMslRuntime();
        // (Each pass on the last one's output: standard MSL's packages, then MSL Enhanced's.)
        var passes = runtime.Passes(packages);
        string? key = CacheKey(game, passes);
        if (key != null && Cached(game, key, out metadata) is { } saved)
            return saved;
        string work = Path.Combine(game.Dotnet, "msl-work", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            metadata = new();
            string input = game.BaseData;
            using var log = new StreamWriter(Path.Combine(game.Dotnet, "msl-patch.log"), false) { AutoFlush = true };
            int lastPass = passes.FindLastIndex(p => p.Packages.Count > 0);
            string? menus = null, loot = null;
            for (int i = 0; i < passes.Count; i++)
            {
                if (passes[i].Packages.Count == 0)
                    continue;
                string passWork = Path.Combine(work, "pass" + i);
                Directory.CreateDirectory(passWork);
                input = RunPass(game, passes[i], input, passWork, audio, log, metadata, continuation: i > 0, last: i == lastPass, ref menus, ref loot);
            }
            LootFiles.Install(game, loot);
            PatcherConsole.Log("MSL: Checking patched game data...");
            UndertaleModLib.UndertaleData patched;
            using (var stream = File.OpenRead(input))
                patched = UndertaleModLib.UndertaleIO.Read(stream);
            if (key != null)
                Save(game, key, input, metadata);
            return patched;
        }
        finally { Directory.Delete(work, recursive: true); }
    }

    // ---- MSL's result, kept: MSL runs again only when what it patches changes ----
    // (Its packages and their order, the game's data, MSL itself. What StoneForge adds after it - mods' hooks, a new
    // StoneForge - starts from the kept result.)

    // The sandbox is on but low integrity can't be had: MSL's packages aren't run with the player's full rights unless
    // they've said so (msl-runtime.json "Sandbox": false).
    private static InvalidOperationException Unsandboxed(string? why)
        => new($"MSL patching stopped: the MSL sandbox couldn't run the helper at low integrity ({why ?? "unknown reason"}). "
            + "MSL packages were not run and game data was not replaced. To run them with your full user rights instead, set "
            + "\"Sandbox\": false in dotnet/msl-runtime.json - only for packages you trust.");

    internal static string CacheDirectory(GameFolder game) => Path.Combine(game.Dotnet, "msl-cache");

    // What MSL's result follows from (null: not kept - MSL Enhanced's passes also make audio and AppData files).
    private static string? CacheKey(GameFolder game, List<SmlPass> passes)
    {
        if (passes.Any(p => p.Runtime.Enhanced && p.Packages.Count > 0))
            return null;
        var info = new FileInfo(game.BaseData);
        return string.Join("\n", new[] { "2", info.Length + "|" + info.LastWriteTimeUtc.Ticks, HostKey() }
            .Concat(passes.Where(p => p.Packages.Count > 0).Select(p => p.Runtime.Key + "|"
                + string.Join(",", p.Packages.Select(package => Path.GetFileName(package.Path) + ":" + package.Hash)))));
    }

    private static UndertaleModLib.UndertaleData? Cached(GameFolder game, string key, out Dictionary<string, SmlMetadata> metadata)
    {
        metadata = new();
        string dir = CacheDirectory(game), data = Path.Combine(dir, "patched.win"), keyFile = Path.Combine(dir, "key.txt");
        try
        {
            if (!File.Exists(data) || !File.Exists(keyFile) || File.ReadAllText(keyFile) != key)
                return null;
            metadata = JsonSerializer.Deserialize<Dictionary<string, SmlMetadata>>(File.ReadAllText(Path.Combine(dir, "metadata.json"))) ?? new();
            PatcherConsole.Log("MSL: The MSL mods and the game are as last time - using MSL's result from then (dotnet/msl-cache).");
            LootFiles.Install(game, dir);
            using var stream = File.OpenRead(data);
            return UndertaleModLib.UndertaleIO.Read(stream);
        }
        catch (Exception error)
        {
            PatcherConsole.Log("MSL: Couldn't use the kept result (" + error.Message + ") - patching again.");
            metadata = new();
            return null;
        }
    }

    private static void Save(GameFolder game, string key, string patched, Dictionary<string, SmlMetadata> metadata)
    {
        string dir = CacheDirectory(game), keyFile = Path.Combine(dir, "key.txt");
        try
        {
            Directory.CreateDirectory(dir);
            // (The key last: a result half-written never matches.)
            if (File.Exists(keyFile)) File.Delete(keyFile);
            File.Copy(patched, Path.Combine(dir, "patched.win"), overwrite: true);
            File.WriteAllText(Path.Combine(dir, "metadata.json"), JsonSerializer.Serialize(metadata));
            LootFiles.Keep(game, dir);
            File.WriteAllText(keyFile, key);
        }
        catch (Exception error) { PatcherConsole.Log("MSL: Couldn't keep MSL's result for next time: " + error.Message); }
    }

    /// <summary>Removes the kept result (uninstalling).</summary>
    internal static void ForgetCache(GameFolder game)
    {
        string dir = CacheDirectory(game);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    // One run of the MSL helper: its packages, on its runtime, applied to input - the patched data's path.
    // continuation: input was patched by MSL already (an earlier pass) - its one-time additions are there.
    private static string RunPass(GameFolder game, SmlPass pass, string input, string work, SmlAudioFiles audio,
        StreamWriter log, Dictionary<string, SmlMetadata> metadata, bool continuation, bool last, ref string? menus, ref string? loot)
    {
        var runtime = pass.Runtime;
        var sandbox = runtime.Sandbox;
        // (Labeled before anything's staged in it, so all of it - and what the helper writes - is writable at low
        // integrity; nothing else is.)
        string? integrityProblem = null;
        bool labeled = sandbox.Enabled && LowIntegrity.Label(work, out integrityProblem);
        if (sandbox.Enabled && !labeled)
            throw Unsandboxed(integrityProblem);
        string host = Path.Combine(runtime.Stage(work), "StoneForge.MslHost.exe");
        if (runtime.Enhanced) audio.StageTo(work);
        var copies = new List<string>();
        foreach (var package in pass.Packages)
        {
            // Snapshot bytes so the fingerprint describes exactly what the helper executes.
            string copy = Path.Combine(work, Path.GetFileName(package.Path));
            File.Copy(package.Path, copy);
            using var stream = File.OpenRead(copy);
            if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)) != package.Hash)
                throw new IOException("MSL package changed during preparation: " + package.Name);
            copies.Add(copy);
            PatcherConsole.Log(package.Name + ": " + SmlCatalog.Warning);
        }
        string defender = sandbox.DefenderScan ? Scan(pass, copies, log) : "off";
        string output = Path.Combine(work, "patched.win");
        string request = Path.Combine(work, "request.json");
        string details = Path.Combine(work, "metadata.json");
        // (The mods' settings menus: the earlier passes' given to this one - in its own folder, which it can read - and
        // this one's saved for the next, unless it's the last, which builds the settings tab from all of them.)
        string? earlierMenus = null;
        if (menus != null && File.Exists(menus))
            File.Copy(menus, earlierMenus = Path.Combine(work, "earlier-menus.json"));
        string savedMenus = Path.Combine(work, "menus.json");
        // (And the loot tables MSL's scripts read: the earlier passes' given to this one, which writes them with its own.)
        string? earlierLoot = null;
        foreach (string name in LootFiles.Names)
        {
            if (loot == null || !File.Exists(Path.Combine(loot, name)))
                continue;
            earlierLoot ??= Directory.CreateDirectory(Path.Combine(work, "earlier-loot")).FullName;
            File.Copy(Path.Combine(loot, name), Path.Combine(earlierLoot, name));
        }
        loot = work;
        File.WriteAllText(request, JsonSerializer.Serialize(new { Input = input, Output = output, Packages = copies, Metadata = details, Enhanced = runtime.Enhanced, Continuation = continuation,
            LastPass = last, EarlierMenus = earlierMenus, Menus = last ? null : savedMenus, EarlierLoot = earlierLoot }));
        menus = last ? null : savedMenus;
        PatcherConsole.Log($"MSL: Using {(runtime.Enhanced ? "MSL Enhanced" : "standard MSL")}. Preparing {copies.Count} package(s). Detailed log: dotnet/msl-patch.log");
        PatcherConsole.Log("MSL: Large packages can take a long time (up to an hour); the game starts once it's done.");
        log.WriteLine($"==== {(runtime.Enhanced ? "MSL Enhanced" : "standard MSL")}: {string.Join(", ", pass.Packages.Select(p => p.Name))}");
        var elapsed = Stopwatch.StartNew();
        // (The helper dies with us, however we end - the console window closed, killed: it never runs on orphaned.
        // Sandboxed, the job also keeps it to one process and caps its memory.)
        using var job = new KillOnExitJob(sandbox.Enabled ? sandbox.MemoryLimit : null);
        using var token = labeled ? LowIntegrity.Token(out integrityProblem) : null;
        if (sandbox.Enabled && token == null)
            throw Unsandboxed(integrityProblem);
        // (At low integrity its temporary files go in its work folder too: it can't write the user's temp folder.)
        string temp = Path.Combine(work, "temp");
        Directory.CreateDirectory(temp);
        var environment = token != null ? new Dictionary<string, string> { ["TEMP"] = temp, ["TMP"] = temp } : null;
        HelperProcess process;
        bool inJob;
        try { process = HelperProcess.Start(host, HelperProcess.Quote(request), work, environment, token, job, out inJob); }
        catch (IOException error) when (token != null)
        {
            // (Windows wouldn't start it with the lowered token: not run as the user instead, unless asked.)
            throw Unsandboxed(error.Message);
        }
        using var _ = process;
        if (!inJob)
            PatcherConsole.Log("MSL: (couldn't tie the helper to the patcher - if this window is closed, end StoneForge.MslHost.exe yourself)");
        bool limited = inJob && job.Limited;
        bool lowIntegrity = environment != null;
        string summary = !sandbox.Enabled
            ? $"MSL sandbox: off (msl-runtime.json Sandbox is false), Defender scan {defender}"
            : $"MSL sandbox: job limits {(limited ? "on" : "off")}, low integrity {(lowIntegrity ? "on" : "off")}, Defender scan {defender}"
                + (limited ? $" (memory cap {MslSandboxOptions.Size(sandbox.MemoryLimit)})" : "")
                + (!lowIntegrity && integrityProblem != null ? " - low integrity unavailable: " + integrityProblem : "");
        log.WriteLine(summary);
        PatcherConsole.Log(summary);
        // Drain both pipes concurrently, keeping live console output and the complete diagnostic log.
        object gate = new();
        // Progress: the last time the helper wrote a line or used CPU. No time limit while it makes progress -
        // patching can take an hour - only a stall (neither, for StallLimit) ends it.
        long lastProgress = 0, lastHeartbeat = 0;
        var lastCpu = TimeSpan.Zero;
        Task Pump(StreamReader reader) => Task.Run(async () =>
        {
            while (await reader.ReadLineAsync() is { } line)
                lock (gate)
                {
                    log.WriteLine(line);
                    PatcherConsole.Log(line);
                    lastProgress = elapsed.ElapsedMilliseconds;
                }
        });
        var stdout = Pump(process.StandardOutput);
        var stderr = Pump(process.StandardError);
        while (!process.WaitForExit(1000))
        {
            var cpu = CpuTime(process);
            lock (gate)
            {
                long now = elapsed.ElapsedMilliseconds;
                // (More than a stalled process's idle trickle: it's working, if quietly.)
                if (cpu - lastCpu >= CpuProgress)
                {
                    lastCpu = cpu;
                    lastProgress = now;
                }
                if (now - lastProgress >= StallLimit.TotalMilliseconds)
                {
                    job.Terminate();
                    process.Kill();
                    process.WaitForExit();
                    Task.WaitAll(stdout, stderr);
                    throw new TimeoutException($"MSL stopped making progress (no output and no CPU use for {StallLimit.TotalMinutes:0} minutes, after {Hms(elapsed.Elapsed)}). Game data was not replaced. See dotnet/msl-patch.log.");
                }
                if (now - lastHeartbeat >= 10_000 && now - lastProgress >= 10_000)
                {
                    PatcherConsole.Log($"MSL: Still working ({Hms(elapsed.Elapsed)} elapsed, {cpu.TotalSeconds:0}s CPU)...");
                    lastHeartbeat = now;
                }
            }
        }
        Task.WaitAll(stdout, stderr);
        ulong peak = job.PeakMemory();
        if (peak > 0) log.WriteLine("MSL helper peak memory: " + MslSandboxOptions.Size(peak));
        if (process.ExitCode != 0)
        {
            // (Out of memory near the cap: the cap, most likely, not the machine.)
            if (limited && peak >= sandbox.MemoryLimit / 10 * 9)
                throw new InvalidOperationException($"MSL patching failed: the helper reached the sandbox's memory cap ({MslSandboxOptions.Size(sandbox.MemoryLimit)}). Raise SandboxMemoryLimitMB in dotnet/msl-runtime.json. Game data was not replaced. See dotnet/msl-patch.log.");
            throw new InvalidOperationException("MSL patching failed. Game data was not replaced. See dotnet/msl-patch.log.");
        }
        if (runtime.Enhanced) audio.Collect(work);
        foreach (var pair in JsonSerializer.Deserialize<Dictionary<string, SmlMetadata>>(File.ReadAllText(details)) ?? new())
            metadata[pair.Key] = pair.Value;
        return output;
    }
}
