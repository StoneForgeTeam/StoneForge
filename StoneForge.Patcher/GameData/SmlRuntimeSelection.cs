using System.Security.Cryptography;
using System.Text.Json;

namespace StoneForge.Patcher;

// Enhanced: an MSL Enhanced pass is needed. NeedsEnhanced: the packages (by path) that can't run on standard MSL - the
// others run on it first, in their own pass, and these on MSL Enhanced after, on its output (a mix of the two kinds used
// to put every package on MSL Enhanced, where a standard one's types - LocalizationWeaponText - don't exist). Forced:
// msl-runtime.json's Mode "enhanced" - every package on it, in one pass.
internal sealed record SmlRuntimeSelection(bool Enhanced, string? Directory, Dictionary<string, string> Files, string[]? PackageOrder = null,
    HashSet<string>? NeedsEnhanced = null, bool Forced = false)
{
    internal const string ConfigFile = "msl-runtime.json";
    private sealed record Settings(string Mode = "auto", string? EnhancedDirectory = null, string[]? PackageOrder = null,
        bool Sandbox = true, bool DefenderScan = false, long? SandboxMemoryLimitMB = null);

    /// <summary>How the helper that runs the packages is confined (msl-runtime.json's Sandbox, DefenderScan and
    /// SandboxMemoryLimitMB). Not part of Key: it changes how packages are run, not what they make.</summary>
    internal MslSandboxOptions Sandbox { get; init; } = MslSandboxOptions.Default;

    // The MSL Enhanced builds the host has been run against, each by its files' hashes. 1.18 adds its own Msl helpers
    // (FixSelfMethodCalls and the rest - packages built for it call them) and loads a package's code only when asked:
    // the host loads it (MslHost's EnsureCodeLoaded). Its Sandbox and data.win backups are its launcher's own: our
    // patcher runs packages in its own helper, from its own preserved base.
    private static readonly (string Name, Dictionary<string, string> Files)[] TestedBuilds =
    {
        ("September 17, 2026", new()
        {
            ["ModShardLauncher.dll"] = "26168221007AD5F0ADEF8B9474D8D8263FA477FD50F3622AB543560FDBCA1D4E",
            ["UndertaleModLib.dll"] = "EBFC4AC77ABABE4BAB27FCB717DA6DBC23D246F8E0FD7A08CC63AF13D53604A8",
            ["UndertaleModTool.dll"] = "3E90401CCFBE4257F193ECA65315F29A5765B953F66A31991721A773F6BBF745",
        }),
        ("1.18", new()
        {
            ["ModShardLauncher.dll"] = "5B639F57C8BF0DAE776E33FABC14CE6F868489BD3B37B7883A633912E24ED7DF",
            ["UndertaleModLib.dll"] = "EBFC4AC77ABABE4BAB27FCB717DA6DBC23D246F8E0FD7A08CC63AF13D53604A8",
            ["UndertaleModTool.dll"] = "3E90401CCFBE4257F193ECA65315F29A5765B953F66A31991721A773F6BBF745",
        }),
    };

    internal static SmlRuntimeSelection Select(GameFolder game, IEnumerable<SmlPackage> packages)
    {
        var enabled = packages.Where(p => p.Enabled).ToArray();
        if (enabled.Length == 0) return new(false, null, new());
        string config = Path.Combine(game.Dotnet, ConfigFile);
        var settings = File.Exists(config) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(config),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Invalid " + ConfigFile) : new Settings();
        string mode = settings.Mode?.ToLowerInvariant() ?? "";
        if (mode is not ("auto" or "standard" or "enhanced")) throw new InvalidDataException("msl-runtime.json Mode must be auto, standard or enhanced.");
        if (settings.PackageOrder is { } order && (order.Any(n => string.IsNullOrWhiteSpace(n) || Path.GetFileName(n) != n || !n.EndsWith(".sml", StringComparison.OrdinalIgnoreCase)) ||
            order.Distinct(StringComparer.OrdinalIgnoreCase).Count() != order.Length))
            throw new InvalidDataException("msl-runtime.json PackageOrder must contain unique .sml filenames.");
        if (settings.SandboxMemoryLimitMB is < 512)
            throw new InvalidDataException("msl-runtime.json SandboxMemoryLimitMB must be at least 512.");
        var sandbox = new MslSandboxOptions(settings.Sandbox, settings.DefenderScan,
            settings.SandboxMemoryLimitMB is { } megabytes ? (ulong)megabytes << 20 : MslSandboxOptions.DefaultMemoryLimit);
        string baseline = Path.Combine(SmlPatches.HostDirectory, "ModShardLauncher.dll");
        var needs = enabled.Where(p => SmlPackageInspection.RequiresEnhanced(SmlPackageInspection.Read(p.Path), baseline))
            .Select(p => p.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool required = needs.Count > 0;
        if (required && mode == "standard") throw new InvalidOperationException("An enabled package requires MSL Enhanced, but msl-runtime.json selects standard MSL.");
        if (!required && mode != "enhanced") return new(false, null, new(), settings.PackageOrder) { Sandbox = sandbox };
        string directory = Path.GetFullPath(settings.EnhancedDirectory ?? "msle", game.Dotnet);
        if (!System.IO.Directory.Exists(directory)) throw new DirectoryNotFoundException("MSL Enhanced is required. Set EnhancedDirectory in dotnet/msl-runtime.json to your MSLE installation, or copy it to dotnet/msle.");
        // Pin the supplied fork: same version numbers do not guarantee the adapter's API or headless behavior.
        string? build = TestedBuilds.FirstOrDefault(b => b.Files.All(pair =>
            File.Exists(Path.Combine(directory, pair.Key)) && Hash(Path.Combine(directory, pair.Key)) == pair.Value)).Name;
        if (build == null)
            throw new InvalidDataException("Unsupported MSL Enhanced build or missing dependency in " + directory + ". Use one of the tested builds: "
                + string.Join(", ", TestedBuilds.Select(b => b.Name)) + ".");
        var files = System.IO.Directory.EnumerateFiles(directory, "*.dll")
            .Where(p => Path.GetFileName(p).StartsWith("ModShard", StringComparison.Ordinal) ||
                Path.GetFileName(p).StartsWith("Undertale", StringComparison.Ordinal) ||
                Path.GetFileName(p).StartsWith("Magick.NET", StringComparison.Ordinal) ||
                Path.GetFileName(p) is "ICSharpCode.SharpZipLib.dll" or "XamlAnimatedGif.dll")
            .Concat(new[] { "win", "win-x64" }.Select(rid => Path.Combine(directory, "runtimes", rid))
                .Where(System.IO.Directory.Exists).SelectMany(p => System.IO.Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories)))
            .OrderBy(p => p, StringComparer.Ordinal).ToDictionary(p => Path.GetRelativePath(directory, p), Hash);
        return new(true, directory, files, settings.PackageOrder, needs, Forced: mode == "enhanced") { Sandbox = sandbox };
    }

    /// <summary>The runs of the MSL helper, in order, each with its runtime and its packages (enabled, in order): MSL
    /// Enhanced's first, on the game's own data, then standard MSL's on that output. One run if one runtime does for all.</summary>
    internal List<SmlPass> Passes(IEnumerable<SmlPackage> ordered)
    {
        var enabled = ordered.Where(p => p.Enabled).ToList();
        if (!Enhanced)
            return new() { new(this, enabled) };
        if (Forced || NeedsEnhanced == null || enabled.All(p => NeedsEnhanced.Contains(p.Path)))
            return new() { new(this, enabled) };
        var standard = this with { Enhanced = false, Directory = null, Files = new() };
        // (MSL Enhanced's first, on the game's own data: its packages - the big ones, RogueShard - were written against
        // what MSL Enhanced reads there. Second, on data standard MSL had written, they read it otherwise, and their own
        // edits no longer compiled: RogueShard's scr_contattack.)
        return new()
        {
            new(this, enabled.Where(p => NeedsEnhanced.Contains(p.Path)).ToList()),
            new(standard, enabled.Where(p => !NeedsEnhanced.Contains(p.Path)).ToList()),
        };
    }

    internal string Key => (Enhanced ? "enhanced|" : "standard|") + string.Join("|", Files.Select(p => p.Key + ":" + p.Value))
        + "|order:" + string.Join(",", PackageOrder ?? Array.Empty<string>())
        + (Forced ? "|forced" : "|enhanced-only:" + string.Join(",", (NeedsEnhanced ?? new()).Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase)));
    internal List<SmlPackage> OrderPackages(IEnumerable<SmlPackage> packages)
    {
        var positions = (PackageOrder ?? Array.Empty<string>()).Select((name, index) => (name, index))
            .ToDictionary(p => p.name, p => p.index, StringComparer.OrdinalIgnoreCase);
        return packages.OrderBy(p => positions.GetValueOrDefault(Path.GetFileName(p.Path), int.MaxValue))
            .ThenBy(p => p.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }
    internal static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal string Stage(string work)
    {
        if (!Enhanced) return SmlPatches.HostDirectory;
        string runtime = Path.Combine(work, "runtime");
        foreach (string source in System.IO.Directory.EnumerateFiles(SmlPatches.HostDirectory, "*", SearchOption.AllDirectories))
            Copy(source, Path.Combine(runtime, Path.GetRelativePath(SmlPatches.HostDirectory, source)));
        foreach (var pair in Files)
        {
            string target = Path.Combine(runtime, pair.Key);
            Copy(Path.Combine(Directory!, pair.Key), target);
            if (Hash(target) != pair.Value) throw new IOException("MSL Enhanced dependency changed during preparation: " + pair.Key);
        }
        return runtime;
    }

    private static void Copy(string source, string target)
    {
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, true);
    }
}

