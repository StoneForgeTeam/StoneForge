using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UndertaleModLib;
using UndertaleModLib.Decompiler;

namespace StoneForge.MslHost;

/// <summary>One decompile context for a mod's patches, as MSL Enhanced keeps (its Msl.DecompileContext, reset before
/// each mod). Standard MSL makes a new one for every function it decompiles, and a new context decompiles again every
/// script the function calls to work out their arguments' types: 10-25 seconds a function on Stoneshard. Shared, each
/// script is decompiled once for the mod. (What differs: a script whose decompiling fails is noted in a comment at the
/// top of the first function that meets it, not of each.)</summary>
public static class SharedDecompile
{
    private static GlobalDecompileContext? _context;
    private static UndertaleData? _data;

    /// <summary>Whether standard MSL was rewritten to share it (MSL Enhanced shares its own).</summary>
    internal static bool Installed { get; private set; }

    /// <summary>What MSL's <c>new GlobalDecompileContext(data, labels)</c> is rewritten to call.</summary>
    public static GlobalDecompileContext Context(UndertaleData data, bool enableStringLabels)
    {
        if (enableStringLabels)
            return new GlobalDecompileContext(data, enableStringLabels);
        if (_context == null || !ReferenceEquals(_data, data))
        {
            _data = data;
            _context = new GlobalDecompileContext(data, false);
        }
        return _context;
    }

    /// <summary>A new context for what's next (each mod, then MSL's own additions), as MSL Enhanced resets its own.</summary>
    internal static void Reset()
    {
        _context = null;
        _data = null;
    }

    /// <summary>Loads standard MSL with its <c>new GlobalDecompileContext(...)</c>s calling <see cref="Context"/>. The
    /// file beside the helper stays as it is (its checksum is pinned): it's rewritten as it's read. Must run before
    /// anything touches MSL's types. MSL Enhanced (it has Msl.ResetDecompileContext) is left as it is.</summary>
    internal static void Install()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ModShardLauncher.dll");
        // (MSL isn't one of the helper's listed dependencies - .NET would load the file before it could be rewritten - so
        // it's given here: the rewritten copy, or the file as it is.)
        System.Reflection.Assembly? msl = null;
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            name.Name == "ModShardLauncher" && File.Exists(path) ? msl ??= context.LoadFromAssemblyPath(path) : null;
        if (Environment.GetEnvironmentVariable("STONEFORGE_MSL_FRESH_CONTEXTS") == "1" || !File.Exists(path))
            return;
        try
        {
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(AppContext.BaseDirectory);
            using var module = ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = false });
            var type = module.GetType("ModShardLauncher.Msl");
            if (type == null || type.Methods.Any(m => m.Name == "ResetDecompileContext"))
                return;
            var shared = module.ImportReference(typeof(SharedDecompile).GetMethod(nameof(Context))!);
            int replaced = 0;
            foreach (var each in module.GetTypes())
                foreach (var method in each.Methods.Where(m => m.HasBody))
                    foreach (var instruction in method.Body.Instructions)
                        if (instruction.OpCode == OpCodes.Newobj && instruction.Operand is MethodReference ctor
                            && ctor.DeclaringType.FullName == "UndertaleModLib.Decompiler.GlobalDecompileContext" && ctor.Parameters.Count == 2)
                        {
                            instruction.OpCode = OpCodes.Call;
                            instruction.Operand = shared;
                            replaced++;
                        }
            if (replaced == 0)
                return;
            using var output = new MemoryStream();
            module.Write(output);
            output.Position = 0;
            msl = AssemblyLoadContext.Default.LoadFromStream(output);
            Installed = true;
            Console.WriteLine($"MSL: Sharing a decompile context per mod ({replaced} place(s) in MSL).");
        }
        catch (Exception error)
        {
            // (As MSL is, then: slower, the same result.)
            Console.WriteLine("MSL: Couldn't share decompile contexts, decompiling as MSL does: " + error.Message);
        }
    }
}
