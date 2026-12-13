using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using StoneForge;
using Xunit;

// StoneForge.API's public surface, locked: StoneForge.API\PublicAPI.txt lists every public (and, on types mods can
// derive from, protected) type and member. Removing or changing one breaks mods built for 1.x, so it needs a major
// version; adding one is fine in a minor release, but the file is updated with it, knowingly.
// Checked on the stub build (CI's, StoneForgeStubGameData=true): its generated game names are the fixed handful in
// build\StubGameData, so the list is the hand-written API and doesn't follow the game.
// To accept a change: set STONEFORGE_UPDATE_PUBLIC_API=1 and run this test once (it rewrites the file), then review
// the diff.
public class PublicApiTests
{
    private static readonly Assembly Api = typeof(Instance).Assembly;

    [Fact]
    public void The_public_API_is_the_one_listed_in_PublicAPI_txt()
    {
        if (!Api.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "StoneForge.StubGameData"))
            return; // (The real game data's generated API follows the game: not listed.)
        string file = Path.Combine(RepositoryRoot(), "StoneForge.API", "PublicAPI.txt");
        var actual = Surface();
        if (Environment.GetEnvironmentVariable("STONEFORGE_UPDATE_PUBLIC_API") == "1")
        {
            File.WriteAllLines(file, actual);
            return;
        }
        var listed = File.Exists(file) ? File.ReadAllLines(file).Where(l => l.Length > 0).ToList() : new List<string>();
        var removed = listed.Except(actual).ToList();
        var added = actual.Except(listed).ToList();
        if (removed.Count == 0 && added.Count == 0)
            return;
        var message = new StringBuilder("StoneForge.API's public API isn't the one in StoneForge.API\\PublicAPI.txt.\n");
        if (removed.Count > 0)
            message.Append($"\nRemoved or changed ({removed.Count}) - this breaks mods built for 1.x:\n  ")
                .Append(string.Join("\n  ", removed.Take(60))).Append(removed.Count > 60 ? "\n  ..." : "");
        if (added.Count > 0)
            message.Append($"\n\nAdded ({added.Count}):\n  ").Append(string.Join("\n  ", added.Take(60))).Append(added.Count > 60 ? "\n  ..." : "");
        message.Append("\n\nIf that's intended, run with STONEFORGE_UPDATE_PUBLIC_API=1 to rewrite the file.");
        Assert.Fail(message.ToString());
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "StoneForge.slnx")))
                return dir.FullName;
        throw new DirectoryNotFoundException("StoneForge.slnx not found above " + AppContext.BaseDirectory);
    }

    internal static List<string> Surface()
    {
        var lines = new List<string>();
        foreach (var type in Api.GetExportedTypes())
        {
            string t = Name(type);
            lines.Add(Experimental(type) + Kind(type) + " " + t + Bases(type));
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (var member in type.GetMembers(all))
            {
                if (member is Type || !Visible(member, type))
                    continue;
                string? text = member switch
                {
                    ConstructorInfo c => $"{t}.ctor({Parameters(c.GetParameters())})",
                    MethodInfo m when !m.IsSpecialName || m.Name.StartsWith("op_", StringComparison.Ordinal)
                        => $"{Modifiers(m)}{t}.{m.Name}{GenericArguments(m)}({Parameters(m.GetParameters())}) -> {Name(m.ReturnType)}",
                    PropertyInfo p => $"{Static(p.GetMethod ?? p.SetMethod)}{t}.{p.Name}{Indexer(p)} : {Name(p.PropertyType)} {{{Accessors(p, type)} }}",
                    FieldInfo f when type.IsEnum => f.IsSpecialName ? null : $"{t}.{f.Name} = {Convert.ToInt64(f.GetRawConstantValue())}",
                    FieldInfo f => $"{(f.IsLiteral ? "const " : f.IsStatic ? "static " : "")}{(f.IsInitOnly ? "readonly " : "")}{t}.{f.Name} : {Name(f.FieldType)}"
                        + (f.IsLiteral ? " = " + f.GetRawConstantValue() : ""),
                    EventInfo e => $"event {t}.{e.Name} : {Name(e.EventHandlerType!)}",
                    _ => null,
                };
                if (text != null)
                    lines.Add(Experimental(member) + Protected(member) + text);
            }
        }
        return lines.Distinct().OrderBy(l => l, StringComparer.Ordinal).ToList();
    }

    // Public, or protected on a type a mod can derive from.
    private static bool Visible(MemberInfo member, Type type)
    {
        bool Shown(MethodBase? m) => m != null && (m.IsPublic || ((m.IsFamily || m.IsFamilyOrAssembly) && !type.IsSealed));
        return member switch
        {
            MethodBase m => Shown(m),
            PropertyInfo p => Shown(p.GetMethod) || Shown(p.SetMethod),
            EventInfo e => Shown(e.AddMethod),
            FieldInfo f => f.IsPublic || ((f.IsFamily || f.IsFamilyOrAssembly) && !type.IsSealed),
            _ => false,
        };
    }

    private static string Protected(MemberInfo member)
    {
        bool family = member switch
        {
            MethodBase m => !m.IsPublic,
            PropertyInfo p => !((p.GetMethod?.IsPublic ?? false) || (p.SetMethod?.IsPublic ?? false)),
            FieldInfo f => !f.IsPublic,
            _ => false,
        };
        return family ? "protected " : "";
    }

    private static string Experimental(MemberInfo member)
        => member.CustomAttributes.Any(a => a.AttributeType.Name == "ExperimentalAttribute") ? "[SF0001] " : "";

    private static string Kind(Type type) => type.IsEnum ? "enum" : type.IsInterface ? "interface"
        : type.IsValueType ? (type.IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute)) ? "readonly struct" : "struct")
        : typeof(Delegate).IsAssignableFrom(type) ? "delegate"
        : type.IsAbstract && type.IsSealed ? "static class" : type.IsAbstract ? "abstract class" : type.IsSealed ? "sealed class" : "class";

    private static string Bases(Type type)
    {
        var bases = new List<string>();
        if (type.BaseType is { } b && b != typeof(object) && b != typeof(ValueType) && b != typeof(Enum) && !typeof(Delegate).IsAssignableFrom(type))
            bases.Add(Name(b));
        bases.AddRange(type.GetInterfaces().Where(i => i.IsPublic || i.IsNestedPublic).Select(Name).Order(StringComparer.Ordinal));
        if (typeof(Delegate).IsAssignableFrom(type) && type.GetMethod("Invoke") is { } invoke)
            return $"({Parameters(invoke.GetParameters())}) -> {Name(invoke.ReturnType)}";
        return bases.Count > 0 ? " : " + string.Join(", ", bases) : "";
    }

    private static string Modifiers(MethodInfo m)
        => Static(m) + (m.IsAbstract && !m.DeclaringType!.IsInterface ? "abstract " : m.IsVirtual && !m.IsFinal && m.GetBaseDefinition() == m ? "virtual " : "")
            + (m.IsVirtual && m.GetBaseDefinition() != m ? "override " : "");

    private static string Static(MethodBase? m) => m?.IsStatic == true ? "static " : "";

    private static string Accessors(PropertyInfo p, Type type)
    {
        string Accessor(MethodInfo? m, string name) => m == null || !Visible(m, type) ? "" : " " + (m.IsPublic || Protected(p) != "" ? "" : "protected ") + name + ";";
        return Accessor(p.GetMethod, "get") + Accessor(p.SetMethod, p.SetMethod?.ReturnParameter.GetRequiredCustomModifiers()
            .Any(t => t.Name == "IsExternalInit") == true ? "init" : "set");
    }

    private static string Indexer(PropertyInfo p) => p.GetIndexParameters() is { Length: > 0 } index ? "[" + Parameters(index) + "]" : "";

    private static string GenericArguments(MethodInfo m) => m.IsGenericMethodDefinition
        ? "<" + string.Join(", ", m.GetGenericArguments().Select(a => a.Name + Constraints(a))) + ">" : "";

    private static string Constraints(Type parameter)
    {
        var parts = parameter.GetGenericParameterConstraints().Select(Name).ToList();
        var flags = parameter.GenericParameterAttributes;
        if (flags.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint)) parts.Insert(0, "class");
        if (flags.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint)) parts.Insert(0, "struct");
        else if (flags.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint)) parts.Add("new()");
        return parts.Count > 0 ? " : " + string.Join(", ", parts.Distinct()) : "";
    }

    private static string Parameters(ParameterInfo[] parameters) => string.Join(", ", parameters.Select(p =>
        (p.IsOut ? "out " : p.ParameterType.IsByRef ? (p.IsIn ? "in " : "ref ") : "")
        + (p.IsDefined(typeof(ParamArrayAttribute)) ? "params " : "")
        + Name(p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType) + " " + p.Name
        + (p.HasDefaultValue ? " = " + Default(p.DefaultValue) : "")));

    private static string Default(object? value) => value switch
    {
        null => "null",
        string s => "\"" + s + "\"",
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    internal static string Name(Type type)
    {
        if (type.IsByRef) return "ref " + Name(type.GetElementType()!);
        if (type.IsArray) return Name(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsPointer) return Name(type.GetElementType()!) + "*";
        if (type.IsGenericParameter) return type.Name;
        if (Nullable.GetUnderlyingType(type) is { } inner) return Name(inner) + "?";
        string name = type.IsNested ? Name(type.DeclaringType!) + "." + type.Name : (type.Namespace is { } ns ? ns + "." : "") + type.Name;
        if (type.IsGenericType)
        {
            int tick = name.IndexOf('`');
            if (tick >= 0) name = name[..tick] + name[(name.IndexOf('.', tick) is var dot and >= 0 ? dot : name.Length)..];
            var own = type.GetGenericArguments().Skip(type.IsNested ? type.DeclaringType!.GetGenericArguments().Length : 0);
            name += "<" + string.Join(", ", own.Select(Name)) + ">";
        }
        return name;
    }
}
