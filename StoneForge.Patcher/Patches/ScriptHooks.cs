namespace StoneForge.Patcher;

/// <summary>Script hooks for C# mods: the scripts mods declare ([assembly: HookScript("...")] in their source -
/// <see cref="ModSources.DeclaredHooks"/>) and the loader's own get a small block at the top of their body.
/// For script &lt;name&gt;:
///     if (variable_global_exists("__smh_&lt;name&gt;"))
///     if (global.__smh_&lt;name&gt;)
///     {
///         (its arguments into an array)
///         global.__smr = string_concat("__stonemod_script__", "&lt;name&gt;", &lt;the array&gt;)
///         if is_array(global.__smr)
///             return global.__smr[0];
///     }
/// string_concat is a built-in Stoneshard never calls; the native bridge intercepts it and hands marked calls to
/// C#. A script nobody subscribes to (its flag unset) only pays the one check.</summary>
internal static class ScriptHooks
{
    /// <summary>Scripts the loader itself hooks, whatever mods there are: an attack's outcome (scr_attack runs one
    /// of these as the attacker; each applies its damage and returns it) - for items' OnAttack / OnAttacked; an item's
    /// worn pictures being picked (scr_itemCharSpritesInit) - for mod items' female and per-character ones.</summary>
    public static readonly string[] LoaderHooks =
    {
        "scr_attack_result_hit", "scr_attack_result_block", "scr_attack_result_dodge", "scr_attack_result_fumble",
        "scr_itemCharSpritesInit",
        "scr_cast_spell", "scr_cast_aoe_spell", "scr_skill_reparse_locked",
        // (SaveSlots.OnInfoSaving.)
        "scr_slotMapSave",
        // (ContextMenus: a menu as it opens.)
        "scr_create_context_menu",
        // (Turns.OnTurn: the world's turn.)
        "scr_global_turn",
        // (SaveData.OnLoaded / OnSaving: a save read, or about to be written. SaveBackups: one written over or deleted.)
        "scr_slotLoad", "scr_slotSaveUpdate", "scr_slotSaveDelete",
        // (Quests: started, a step on, done, failed.)
        "scr_quest_start", "scr_quest_set_progress", "scr_quest_set_complete", "scr_quest_set_failed",
        // Custom quest definitions, journal text and native contract lifecycle.
        "questText", "scr_quest_definitions_create", "scr_contractsMapInit", "scr_contract_find_text",
        "scr_contract_add", "scr_contract_target_number_change", "scr_contract_finish",
        // Native mod dialogue topics and response callbacks.
        "scr_dialogue_advance", "dialogue_create_option_buttons",
        // NPC-attached editor: presentation only, after the game's option sorting/text resolution.
        "scr_create_contract_button", "scr_dialogue_sort_options", "scr_dialogue_set_text",
        // (LootTables: a table's slots beyond the game's nine, rolled after its own roll.)
        "scr_loot_from_tables",
        // (UnitTypes: a unit given its record, made, and a place's units loaded and saved.)
        "scr_param", "scr_enemy_create",
        "scr_locationRoomEntityMobsInstanceCreate", "scr_locationRoomEntityNpcInstanceCreate",
        "scr_locationRoomEntityMobsSaveDataGet", "scr_locationRoomEntityNpcSaveDataGet",
        // (Traders: prices worked out, what a trader buys, a trade.)
        "scr_trade_parametrs_update", "scr_is_buying", "scr_trade_item",
    };

    /// <summary>Each script made hookable; how many could be.</summary>
    public static int HookAll(GameDataEditor editor, IEnumerable<string> names, List<string>? hooked = null)
    {
        int made = 0;
        var list = names.ToList();
        // (Every stub compiled together - one compile, not one a script. If that fails, each is compiled as it's
        // spliced in, so the one that can't be is named.)
        List<List<UndertaleModLib.Models.UndertaleInstruction>>? stubs = null;
        try { stubs = editor.CompileFragments(list.Select(Stub).ToList()); }
        catch (Exception) { }
        for (int i = 0; i < list.Count; i++)
        {
            string name = list[i];
            try
            {
                ScriptEditor.InsertBytecodeAtFunctionStart(editor, name, Stub(name), stubs?[i]);
                made++;
                hooked?.Add(name);
                PatcherConsole.Log($"  {name}: hookable");
            }
            catch (Exception e)
            {
                PatcherConsole.Log($"  {name}: can't be hooked - {e.Message.Split('\n')[0]}");
            }
        }
        return made;
    }

    private static string Stub(string name) =>
        // Modded data can compile boolean operators without short-circuiting. Never read an unset hook flag.
        "    if (variable_global_exists(\"__smh_" + name + "\"))\n" +
        "    if (global.__smh_" + name + ")\n" +
        "    {\n" +
        // Globals, not locals: this goes into the function as bytecode, which can't add locals to it. Each is read
        // straight after it's set, so a hooked call made from inside the hook can't change it underneath.
        "        global.__sma = array_create(argument_count)\n" +
        "        for (global.__smi = 0; global.__smi < argument_count; global.__smi++)\n" +
        "            global.__sma[global.__smi] = argument[global.__smi]\n" +
        "        global.__smr = string_concat(\"__stonemod_script__\", \"" + name + "\", global.__sma)\n" +
        "        if is_array(global.__smr)\n" +
        "            return global.__smr[0];\n" +
        "    }";
}
