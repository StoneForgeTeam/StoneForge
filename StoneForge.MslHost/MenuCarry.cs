using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using ModShardLauncher;
using UndertaleModLib;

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
        if (menus.Count > 0 && DataLoader.data.Code.ByName(LayoutCode) != null)
            EnhancedSupport.InvokeMsl("SetStringGMLInFile", Layout(menus.Cast<object>().Select(Save).ToList()), LayoutCode);
    }

    private const string LayoutCode = "gml_Object_o_msl_menu_mod_Other_10";

    /// <summary>The MODS tab's layout (o_msl_menu_mod's Other_10), as MSL's CreateMenu writes it (MSL 35fec305 and MSL
    /// Enhanced 1.18 write the same), except for sliders. MSL puts every bar at x 118 beside its label, as the game's audio settings do for
    /// their short labels, and a longer label ran under the value drawn left of the bar. Here each slider's label has its own line,
    /// and under it the slider's row starts at the label's edge: its left value there, then the bar (a mod's bars in
    /// one column, after its widest value).</summary>
    internal static string Layout(IReadOnlyList<SavedMenu> menus)
    {
        var text = new System.Text.StringBuilder();
        int index = 0;
        foreach (var menu in menus)
        {
            text.Append("_sectionContainer = scr_guiCreateContainer(rightContainer, o_guiContainerEmpty, depth, 0, 0, 2)\r\nwith (scr_guiCreateSimple(_sectionContainer, o_settings_menu_header, (depth - 1)))\r\n{\r\n    text = \"")
                .Append(menu.Name).Append("\"\r\n    image_xscale = _headerWidth\r\n    image_yscale = 26\r\n    scr_guiSizeUpdate(id, image_xscale, image_yscale)\r\n}\r\n_buttonsContainer = scr_guiCreateContainer(_sectionContainer, o_guiContainerEmpty, depth, 0, 0, 2)\r\nscr_guiContainerSpaceUpdate(_buttonsContainer, 5, 0, 0, 0)\r\nscr_guiContainerChildrenSpaceUpdate(_buttonsContainer, 0, 5)");
            var sliders = menu.Components.Where(c => (UIComponentType)c.Type == UIComponentType.Slider).ToArray();
            if (sliders.Length > 0)
            {
                string widest = sliders.SelectMany(c => new[] { c.Min.ToString(), c.Max.ToString() }).MaxBy(v => v.Length)!;
                text.Append($"\r\n_barX = string_width(\"{widest}\") + 8");
            }
            foreach (var c in menu.Components)
            {
                string create = (UIComponentType)c.Type switch
                {
                    UIComponentType.CheckBox => $"scr_guiCreateCheckbox(_buttonsContainer, o_msl_component_{index}, (depth - 1));",
                    UIComponentType.ComboBox => $"\nscr_guiCreateCombobox(_buttonsContainer, o_msl_component_{index}, (depth - 1), 0, 0, \"{c.Name}\")",
                    _ => Slider(c, index),
                };
                text.Append(c.OnlyInMainMenu
                    ? $"if (room == global.mainMenuRoom)\r\n{{\r\n{create}\r\n}}\r\nelse\r\n{{\r\nscr_guiCreateText(_buttonsContainer, (depth - 1), 0, 0, \"{c.Name} can only be changed from the main menu\", make_colour_rgb(149, 121, 106))\r\n}}"
                    : create);
                index++;
            }
        }
        return "event_inherited();\r\nwith (guiParent)\r\n{\r\n    scr_guiContainerSpaceUpdate(rightContainer, 5, 5, 5, 5)\r\n    scr_guiContainerChildrenSpaceUpdate(rightContainer, 0, 10)\r\n    var _headerWidth = (rightContainerWidth - 10)\r\n    var _sectionContainer;\r\n    var _buttonsContainer;\r\n    var _container;\r\n"
            + "    var _font = draw_get_font()\r\n    var _barX = 118;\r\n    draw_set_font(global.f_dmg)\r\n    "
            + text + "\r\n    draw_set_font(_font)\r\n}\r\n        ";
    }

    private static string Slider(Component c, int index)
    {
        return $"\r\n_container = scr_guiCreateContainer(_buttonsContainer, o_guiContainerEmpty, depth)\r\nscr_guiSizeUpdate(_container, _headerWidth, 14)\r\nscr_guiCreateText(_container, (depth - 1), 0, 2, \"{c.Name}\", make_colour_rgb(149, 121, 106))"
            + "\r\n_container = scr_guiCreateContainer(_buttonsContainer, o_guiContainerEmpty, depth)\r\nscr_guiSizeUpdate(_container, _headerWidth, 14)"
            + $"\r\nwith (scr_guiCreateContainer(_container, o_music_bar, (depth - 1), _barX, 2))\r\n{{\r\n    slider = scr_guiCreateInteractive(id, o_msl_component_{index}, (depth - 1))\r\n    valueRight = {c.Max}\r\n    valueLeft = scr_convertToNewRange(slider.positionPercent, {c.Min}, {c.Max}, 0, 1)\r\n}}";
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
