using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using ModShardLauncher;

namespace StoneForge.MslHost;

/// <summary>From the request: whether this is the last pass, the earlier passes' menus, where to save them for the next.</summary>
internal sealed record MenuPass(bool Last, string? Earlier, string? SaveTo);

// MSL's settings tab (the game's Settings > MODS, o_msl_menu_mod) is built once, from every mod's AddMenu, after the mods
// have patched. With two passes (MSL Enhanced's packages, then standard MSL's) each pass has only its own mods' menus,
// and the tab can be built only once - so the last pass builds it, from every pass's menus. An earlier pass saves its
// menus (with the ones before it) for the next one instead of building it. (Before, the first pass built it and the
// later pass's mods' settings were dropped.)
internal static class MenuCarry
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal sealed record Component(int Type, string Name, string Global, int Default, int Min, int Max, string[] Values, bool OnlyInMainMenu);
    internal sealed record SavedMenu(string Name, Component[] Components);

    /// <summary>The settings tab: built here if this is the last pass, else this pass's menus saved to <paramref name="saveTo"/>.
    /// <paramref name="earlier"/>: the earlier passes' menus, put before this pass's.</summary>
    internal static void Finish(bool continuation, bool last, string? earlier, string? saveTo)
    {
        var menus = (IList)typeof(ModLoader).GetField("Menus", Static)!.GetValue(null)!;
        if (earlier != null && File.Exists(earlier))
        {
            var saved = JsonSerializer.Deserialize<SavedMenu[]>(File.ReadAllText(earlier)) ?? Array.Empty<SavedMenu>();
            for (int i = 0; i < saved.Length; i++)
                menus.Insert(i, Make(menus.GetType().GetGenericArguments()[0], saved[i]));
            if (saved.Length > 0)
                Console.WriteLine($"MSL: {saved.Length} mod settings menu(s) from the earlier pass.");
        }
        if (!last && saveTo != null)
        {
            File.WriteAllText(saveTo, JsonSerializer.Serialize(menus.Cast<object>().Select(Save).ToArray()));
            Console.WriteLine($"MSL: {menus.Count} mod settings menu(s) kept for the last pass, which builds the MODS tab.");
            return;
        }
        EnhancedSupport.Once(continuation, "mods menu", () => EnhancedSupport.InvokeMsl("CreateMenu", menus));
    }

    private static SavedMenu Save(object menu)
    {
        var type = menu.GetType();
        var components = (UIComponent[])type.GetProperty("Components", Instance)!.GetValue(menu)!;
        return new SavedMenu((string)type.GetProperty("Name", Instance)!.GetValue(menu)!, components.Select(c =>
        {
            var values = (string[]?)typeof(UIComponent).GetProperty("DropDownValues", Instance)!.GetValue(c) ?? Array.Empty<string>();
            return new Component((int)c.CompomentType, c.Name, c.AssociatedGlobal, c.DefaultValue, c.SliderValues.Item1, c.SliderValues.Item2, values, c.OnlyInMainMenu);
        }).ToArray());
    }

    private static object Make(Type menuType, SavedMenu saved)
    {
        var components = saved.Components.Select(c => (UIComponentType)c.Type switch
        {
            UIComponentType.ComboBox => new UIComponent(c.Name, c.Global, UIComponentType.ComboBox, c.Values, c.OnlyInMainMenu),
            UIComponentType.Slider => new UIComponent(c.Name, c.Global, UIComponentType.Slider, (c.Min, c.Max), c.Default, c.OnlyInMainMenu),
            _ => new UIComponent(c.Name, c.Global, UIComponentType.CheckBox, c.Default, c.OnlyInMainMenu),
        }).ToArray();
        return Activator.CreateInstance(menuType, Instance, null, new object[] { saved.Name, components }, null)!;
    }
}
