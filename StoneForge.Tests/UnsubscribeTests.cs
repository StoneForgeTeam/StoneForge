using System.Reflection;
using StoneForge;

// Registrations hand back a handle: disposing it removes just that registration (once - again does nothing), while
// unloading the mod still removes everything it registered (laid out with FakeGame's scripts and code entries).
public class UnsubscribeTests : FakeGame
{
    private const string Double = "scr_sf_test_unsub_double", Code = "gml_Object_o_sf_test_unsub_Step_0";
    private readonly FakeScripts _scripts = new();
    private readonly ModContext _context = new("unsub_test"), _other = new("unsub_other");

    public UnsubscribeTests()
    {
        GameScripts = _scripts;
        KeepGlobalWrites = true;
        _scripts.Add(Double, args => args[0].AsReal * 2);
    }

    public override void Dispose()
    {
        Hooks.RemoveMod(_context.Id);
        Hooks.RemoveMod(_other.Id);
        base.Dispose();
    }

    private static double Call(double arg) => Game.CallScript(Double, default, arg).AsReal;

    [Fact]
    public void A_code_hook_disposed_is_no_longer_called_and_the_others_still_are()
    {
        var ran = new List<string>();
        var first = _context.OnCode(Code, after: (_, _) => ran.Add("first"));
        _context.OnCode(Code, after: (_, _) => ran.Add("second"));
        _other.OnCode(Code, after: (_, _) => ran.Add("other"));
        RunCode(Code, 1);
        first.Dispose();
        first.Dispose();
        RunCode(Code, 1);
        Assert.Equal(new[] { "first", "second", "other", "second", "other" }, ran);
    }

    [Fact]
    public void Of_two_hooks_alike_disposing_one_removes_only_it()
    {
        int runs = 0;
        Func<Instance, Instance, bool> skip = (_, _) => { runs++; return true; };
        var one = _context.OnCode(Code, before: skip);
        _context.OnCode(Code, before: skip);
        one.Dispose();
        Assert.Equal(1, RunBefore(Code, 1));
        Assert.Equal(1, runs);
    }

    [Fact]
    public void A_script_hook_disposed_is_no_longer_called_and_the_last_one_clears_its_flag()
    {
        var ran = new List<string>();
        var replace = _context.OnScript(Double, call => { ran.Add("replace"); call.Result = 1; return true; });
        var after = Scripts(Double).After(_other, _ => ran.Add("after"));
        Assert.True(Globals["__smh_" + Double].AsBool);
        Assert.Equal(1, Call(5));
        replace.Dispose();
        Assert.Equal(10, Call(5));
        Assert.True(Globals["__smh_" + Double].AsBool);
        after.Dispose();
        after.Dispose();
        Assert.False(Globals["__smh_" + Double].AsBool);
        Assert.Equal(10, Call(5));
        Assert.Equal(new[] { "replace", "after", "after" }, ran);
        // (Hooked again afterwards: its flag set again.)
        _context.OnScript(Double, after: call => call.Result = 3);
        Assert.True(Globals["__smh_" + Double].AsBool);
        Assert.Equal(3, Call(5));
    }

    [Fact]
    public void A_handle_disposed_inside_its_own_call_is_safe()
    {
        int runs = 0;
        IDisposable? hook = null;
        hook = _context.OnScript(Double, after: _ => { runs++; hook!.Dispose(); });
        _context.OnScript(Double, after: call => call.Result = call.Result + 1);
        Assert.Equal(11, Call(5));
        Assert.Equal(11, Call(5));
        Assert.Equal(1, runs);
    }

    [Fact]
    public void Unloading_the_mod_still_removes_what_it_registered_and_its_handles_do_nothing_after()
    {
        var hook = _context.OnScript(Double, after: call => call.Result = 1);
        Hooks.RemoveMod(_context.Id);
        Assert.False(Globals["__smh_" + Double].AsBool);
        _other.OnScript(Double, after: call => call.Result = 2);
        hook.Dispose();
        Assert.Equal(2, Call(5));
    }

    [Fact]
    public void A_frame_handler_disposed_mid_frame_doesnt_skip_the_next_one()
    {
        var ran = new List<string>();
        IDisposable? first = null;
        first = Registration.Frame(_context, () => { ran.Add("first"); first!.Dispose(); });
        Registration.Frame(_context, () => ran.Add("second"));
        RunFrame();
        RunFrame();
        Assert.Equal(new[] { "first", "second", "second" }, ran);
    }

    [Fact]
    public void A_composite_registration_removes_every_hook_it_made()
    {
        int turns = 0, attacks = 0;
        var turn = Turns.OnTurn(_context, () => turns++);
        var attack = Combat.OnAttack(_context, _ => attacks++);
        attack.Dispose();
        Assert.False(Globals.TryGetValue("__smh_scr_attack_result_hit", out var flag) && flag.AsBool);
        Assert.True(Globals["__smh_scr_global_turn"].AsBool);
        turn.Dispose();
        Assert.False(Globals["__smh_scr_global_turn"].AsBool);
        Assert.Equal(0, turns + attacks);
    }

    [Fact]
    public void A_screen_of_the_mods_own_is_taken_away_by_disposing_it()
    {
        var screen = _context.UI.When(() => true);
        Assert.Contains(Hooks.DrawGuiHandlers, h => h.Mod == _context.Id);
        screen.Dispose();
        screen.Dispose();
        Assert.DoesNotContain(Hooks.DrawGuiHandlers, h => h.Mod == _context.Id);
    }

    // The game's scripts as the generated Scripts class names them (a script by name, here).
    private static Script Scripts(string name) => new(name, 1);

    // Each context wrapper mirrors its area: every public static member taking the mod's context first, by the same name
    // and return type, less that parameter.
    [Theory]
    [InlineData(typeof(Items), typeof(ModItems))]
    [InlineData(typeof(Buffs), typeof(ModBuffs))]
    [InlineData(typeof(Skills), typeof(ModSkills))]
    [InlineData(typeof(UnitTypes), typeof(ModUnitTypes))]
    [InlineData(typeof(Traders), typeof(ModTraders))]
    [InlineData(typeof(Quests), typeof(ModQuests))]
    [InlineData(typeof(Contracts), typeof(ModContracts))]
    [InlineData(typeof(Dialogues), typeof(ModDialogues))]
    public void A_context_wrapper_mirrors_its_areas_registrations(Type area, Type wrapper)
    {
        var mirrored = wrapper.GetMethods(BindingFlags.Public | BindingFlags.Instance).Select(Signature).ToHashSet();
        var missing = area.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.GetParameters() is [{ ParameterType: var first }, ..] && first == typeof(ModContext))
            .Select(m => Signature(m, skipFirst: true))
            .Where(s => !mirrored.Contains(s))
            .ToList();
        Assert.Empty(missing);
    }

    private static string Signature(MethodInfo method) => Signature(method, skipFirst: false);

    private static string Signature(MethodInfo method, bool skipFirst)
    {
        static string Name(Type type) => type.IsGenericParameter ? "!!" + type.GenericParameterPosition
            : type.IsGenericType ? type.GetGenericTypeDefinition().FullName + "[" + string.Join(",", type.GetGenericArguments().Select(Name)) + "]"
            : type.FullName ?? type.Name;
        var parameters = method.GetParameters().Skip(skipFirst ? 1 : 0).Select(p => Name(p.ParameterType));
        return $"{Name(method.ReturnType)} {method.Name}`{method.GetGenericArguments().Length}({string.Join(", ", parameters)})";
    }
}
