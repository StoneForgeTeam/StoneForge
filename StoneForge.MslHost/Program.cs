using ModShardLauncher;
using ModShardLauncher.Controls;
using ModShardLauncher.Mods;
using Serilog;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using UndertaleModLib;

// (MSL rewritten to share decompile contexts before anything loads it - so in its own method, which is where MSL's types
// are first met.)
StoneForge.MslHost.SharedDecompile.Install();
return StoneForge.MslHost.Host.Run(args);

namespace StoneForge.MslHost
{
    internal static class Host
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Run(string[] args)
        {
            if (args.Length != 1) { Console.Error.WriteLine("Expected an MSL patch request JSON file."); return 1; }
            if (SharedDecompile.Installed && typeof(Main).Assembly.Location.Length > 0)
                Console.WriteLine("MSL: (the rewritten MSL wasn't the one loaded - decompiling as MSL does)");
            try
            {
                var failures = new StoneForge.MslHost.EnhancedFailures();
                Log.Logger = new LoggerConfiguration().WriteTo.Console().WriteTo.Sink(failures).CreateLogger();
                using var request = JsonDocument.Parse(File.ReadAllText(args[0]));
                var root = request.RootElement;
                string input = root.GetProperty("Input").GetString()!;
                string output = root.GetProperty("Output").GetString()!;
                bool enhanced = root.TryGetProperty("Enhanced", out var selected) && selected.GetBoolean();
                // (A later pass, on data an earlier pass's MSL patched: MSL's one-time additions - its log objects, loot scripts,
                // disclaimer room and mods menu - are there already; added again, MSL stops: "Cannot add the event Create_0 in
                // o_msl_timer since it already exists".)
                bool continuation = root.TryGetProperty("Continuation", out var continued) && continued.GetBoolean();
                // (The mods' settings tab is built by the last pass, from every pass's menus: see MenuCarry.)
                var menuPass = new StoneForge.MslHost.MenuPass(
                    !root.TryGetProperty("LastPass", out var last) || last.GetBoolean(),
                    root.TryGetProperty("EarlierMenus", out var earlier) && earlier.ValueKind == JsonValueKind.String ? earlier.GetString() : null,
                    root.TryGetProperty("Menus", out var menus) && menus.ValueKind == JsonValueKind.String ? menus.GetString() : null);
                StoneForge.MslHost.EnhancedSupport.ResolveDependencies();
                if (Path.GetFullPath(input).Equals(Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("MSL output must be separate from the preserved base.");
                Console.WriteLine("MSL: Reading preserved game data...");
                using (var stream = File.OpenRead(input)) DataLoader.data = UndertaleIO.Read(stream);
                if (DataLoader.data.IsYYC()) throw new NotSupportedException("MSL mods require the VM modbranch.");
                // (MSL's patching reads its launcher's window and mod list: stand-ins, never shown - their constructors, which build
                // the WPF UI, aren't run. The window only gives MSL's version, for its "built with another MSL" warning.)
                var main = (Main)RuntimeHelpers.GetUninitializedObject(typeof(Main));
                main.mslVersion = "v" + FileVersionInfo.GetVersionInfo(typeof(Main).Assembly.Location is { Length: > 0 } location ? location
                    : Path.Combine(AppContext.BaseDirectory, "ModShardLauncher.dll")).FileVersion;
                Main.Instance = main;
                var modList = (ModInfos)RuntimeHelpers.GetUninitializedObject(typeof(ModInfos));
                modList.Mods = new();
                ModInfos.Instance = modList;
                if (enhanced) StoneForge.MslHost.EnhancedSupport.Initialize(main, modList, output);
                ModLoader.Initalize();
                LootUtils.ResetLootTables();
                var metadata = new System.Collections.Generic.Dictionary<string, object>();
                // MSL's default author and description are "unknown" in Chinese; omit that placeholder.
                const string Unknown = "\u672a\u77e5";
                string ReadDetail(Func<string> read)
                {
                    try
                    {
                        string value = read()?.Trim() ?? "";
                        return value == Unknown ? "" : value;
                    }
                    catch (Exception error) { Console.WriteLine("MSL metadata: " + error.Message); return ""; }
                }
                foreach (var entry in root.GetProperty("Packages").EnumerateArray())
                {
                    string path = entry.GetString()!;
                    Console.WriteLine("MSL: " + Path.GetFileName(path));
                    var file = FileReader.Read(path) ?? throw new InvalidDataException("Not an MSL package: " + path);
                    StoneForge.MslHost.EnhancedSupport.EnsureCodeLoaded(file);
                    var types = file.Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Mod))).ToArray();
                    if (types.Length != 1) throw new InvalidDataException("Expected one MSL Mod class: " + path);
                    var mod = (Mod)Activator.CreateInstance(types[0])!;
                    mod.ModFiles = file;
                    file.instance = mod;
                    file.isEnabled = true;
                    mod.LoadAssembly();
                    modList.Mods.Add(file);
                    using var bytes = File.OpenRead(path);
                    metadata["sml:" + Path.GetFileName(path).ToLowerInvariant()] = new {
                        Hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),
                        Name = ReadDetail(() => mod.Name), Author = ReadDetail(() => mod.Author),
                        Version = ReadDetail(() => mod.Version), Description = ReadDetail(() => mod.Description), Runtime = enhanced ? "MSLE" : "MSL"
                    };
                }
                if (continuation && DataLoader.data.GameObjects.ByName("o_msl_log") != null)
                    Console.WriteLine("MSL: Log objects already added by the earlier pass.");
                else
                    LogUtils.InjectLog();
                Console.WriteLine("MSL: Applying mod patches...");
                if (enhanced) StoneForge.MslHost.EnhancedSupport.CheckConflicts(modList);
                if (enhanced && failures.Count > 0) throw new InvalidOperationException("MSL Enhanced dependency/resource checks reported errors. See the preceding log.");
                if (enhanced) StoneForge.MslHost.EnhancedSupport.PatchMods(modList, output, failures, continuation, menuPass);
                else StoneForge.MslHost.StandardSupport.PatchMods(modList, continuation, menuPass);
                if (enhanced && failures.Count > 0)
                    throw new InvalidOperationException("MSL Enhanced reported patch/resource errors. See the preceding log; game files were not replaced.");
                Console.WriteLine("MSL: Finalizing loot and script ordering...");
                // (MSL names an added function's code by the bare name.)
                if (continuation && StoneForge.MslHost.LootCarry.HasFunction("scr_msl_resolve_items"))
                    Console.WriteLine("MSL: Loot scripts already added by the earlier pass - this pass's loot tables aren't added again.");
                else
                    StoneForge.MslHost.LootCarry.InjectScripts();
                // (The tables themselves: files the game reads, written here with the earlier pass's - see LootCarry.)
                StoneForge.MslHost.LootCarry.Finish(
                    root.TryGetProperty("EarlierLoot", out var earlierLoot) && earlierLoot.ValueKind == JsonValueKind.String ? earlierLoot.GetString() : null,
                    Path.GetDirectoryName(Path.GetFullPath(output))!);
                StoneForge.MslHost.CodeOrdering.Normalize(DataLoader.data.Code);
                Console.WriteLine("MSL: Saving patched game data...");
                using (var stream = File.Create(output)) UndertaleIO.Write(stream, DataLoader.data);
                File.WriteAllText(root.GetProperty("Metadata").GetString()!, JsonSerializer.Serialize(metadata));
                Console.WriteLine("MSL: Finished.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 2;
            }
        }
    }
}
