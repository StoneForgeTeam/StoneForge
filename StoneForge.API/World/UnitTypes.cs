namespace StoneForge;

/// <summary>Mods' kinds of unit (<see cref="ModEnemy"/>, <see cref="ModNpc"/>): added, made, and told apart.
/// <code>
/// var wolf = context.UnitTypes.Add(new FrostWolf());
/// Instance one = UnitTypes.Spawn(wolf, Units.CellOf(Player.Instance).Offset(3, 0));
/// </code>
/// Each type is a row of its own in the game's mob table (its record: the game's it's based on, changed by its
/// <c>SetStat</c>s) and each one of it the game's object for that record, given the mod's record as it's made: the
/// game's own Create reads it, so its stats, name and faction are the game's way. Saved with its place, it's marked
/// with its type, and loads as it again.</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public static class UnitTypes
{
    private sealed class Entry
    {
        public required ModContext Context;
        public required ModUnit Type;
    }

    private static readonly List<Entry> Added = new();
    private static readonly Dictionary<string, ModUnit> ByKey = new(StringComparer.Ordinal);

    // (The instance variable marking one of a mod's units with its type's GameKey; and the key in its saved entity.)
    internal const string Mark = "sf_unit";

    /// <summary>Adds a mod's type of unit: once the game has its mob table it's a record there, and
    /// <see cref="Spawn"/> makes one (as, by <see cref="ModEnemy.SpawnChance"/>, the game's spawns can). Call it from
    /// <see cref="IStoneMod.Load"/>. Returns the type.</summary>
    public static T Add<T>(ModContext context, T type) where T : ModUnit
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(type);
        string gameKey = context.GameKey(type.Key);
        if (ByKey.TryGetValue(gameKey, out var existing))
            throw new ArgumentException($"There's already a unit type \"{context.ContentId(type.Key)}\" (from {Added.First(e => e.Type == existing).Context.Name})");
        type.Attach(context);
        Added.Add(new Entry { Context = context, Type = type });
        ByKey[gameKey] = type;
        _pending = true;
        return type;
    }

    /// <summary>A mod's type by its class (one added by a mod that's loaded).</summary>
    public static T Get<T>() where T : ModUnit
        => Added.Select(e => e.Type).OfType<T>().FirstOrDefault()
           ?? throw new InvalidOperationException($"No unit type {typeof(T).Name} has been added");

    /// <summary>Every type the mods running now have added.</summary>
    public static IReadOnlyList<ModUnit> All => Added.Select(e => e.Type).ToList();

    /// <summary>Makes one of a type on a cell, as the game spawns one (scr_enemy_create, with its check of the cell);
    /// none if it wasn't made: no game, the game's mob table not loaded yet, or the cell taken - a unit on it or next to
    /// it, a wall, a tile mark. (<see cref="Units.NearestFreeCell"/> finds one that's free.)</summary>
    public static Instance Spawn(ModUnit type, Cell cell)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!ByKey.ContainsKey(type.GameKey))
            throw new InvalidOperationException($"{type.GetType().Name} hasn't been added (UnitTypes.Add)");
        if (!_defined)
            return default;
        int obj = ObjectOf(type);
        if (obj < 0)
        {
            type.Context?.Log($"{type.Id}: no game object for \"{type.BasedOn}\"");
            return default;
        }
        _pending_ = new Pending(type.GameKey, obj);
        try { return Units.Create(obj, cell, checkCell: true); }
        finally { _pending_ = null; }
    }

    /// <summary>Which mod's type a unit is (null: one of the game's, or of a mod that isn't loaded).</summary>
    public static ModUnit? TypeOf(Instance unit)
        => KeyOf(unit) is string key && ByKey.TryGetValue(key, out var type) ? type : null;

    // (Its type's GameKey, if it's marked - by a mod that's loaded or not.)
    internal static string? KeyOf(Instance unit)
    {
        if (unit.IsNone || !unit.Exists)
            return null;
        GmValue mark = unit.Get(Mark);
        return mark.Kind == GmKind.String && mark.AsString.Length > 0 ? mark.AsString : null;
    }

    internal static IEnumerable<Instance> InRoom(ModUnit type)
    {
        int enemy = Asset("o_enemy");
        if (enemy < 0)
            yield break;
        foreach (Instance unit in Instances.All(enemy))
            if (KeyOf(unit) == type.GameKey)
                yield return unit;
    }

    internal static void RemoveMod(string mod)
    {
        foreach (var entry in Added.Where(e => e.Context.Id == mod).ToList())
        {
            Added.Remove(entry);
            ByKey.Remove(entry.Type.GameKey);
        }
        foreach (var key in Sprites.Keys.Where(k => k.StartsWith(mod + "__", StringComparison.Ordinal)).ToList())
            Sprites.Remove(key);
    }

    // ---- the loader ----

    private readonly record struct Pending(string GameKey, int Object);
    // The record the next unit of that object made takes (one being made by Spawn, or loaded marked).
    private static Pending? _pending_;
    private static bool _pending, _defined, _resolving;
    // (Inside scr_enemy_create; inside a place's units being loaded.)
    private static int _creating, _loading;
    private static readonly List<(Instance Unit, bool Loaded)> Made = new();
    private static readonly Random Roll = new();
    private static readonly Dictionary<string, (int Sprite, int Corpse)> Sprites = new(StringComparer.Ordinal);
    private static int _namesRevision = -1;

    internal static Func<bool> ModsLoaded = () => true;

    internal static void Install(ModContext loader)
    {
        // The game's mob table loaded (o_textLoader's step 30): the mods' records go in. Its names (step 13, again as
        // the language changes): the mods' names go in.
        Events.o_textLoader.Other_25.After(loader, textLoader =>
        {
            int step = textLoader.Instance.Get("number").AsInt;
            if (step == 30 && ModsLoaded())
                Define();
            else if (step == 13 && _defined)
                SetNames();
        });
        loader.Frame += () =>
        {
            if (_pending && ModsLoaded() && TableLoaded)
                Define();
            if (_defined && _namesRevision != Localization.Revision)
                SetNames();
            if (Made.Count > 0)
                Announce();
        };

        // A unit's record: the mod's, if it's one of a mod's being made (or loaded marked), or one of the game's spawns
        // that's become one (SpawnChance).
        loader.OnScript("scr_param", before: call =>
        {
            if (_resolving || call.Self.IsNone)
                return false;
            string? key = Claim(call);
            if (key == null)
                return false;
            var args = call.Args.ToArray();
            if (args.Length < 3)
                Array.Resize(ref args, 3);
            string record = args[0].AsString;
            args[0] = key;
            if (args[1].IsUndefined) args[1] = true;
            // (An animal's AI - who it's afraid of, who it hunts - is looked up by its record's name: the game's.)
            if ((args[2].IsUndefined || args[2].AsString.Length == 0) && IsAnimal(call.Self))
                args[2] = BaseRecordOf(key) ?? record;
            else if (args[2].IsUndefined)
                args[2] = "";
            _resolving = true;
            try { call.Result = Game.CallScript("scr_param", call.Self, args); }
            finally { _resolving = false; }
            var self = call.Self;
            self[Mark] = key;
            return true;
        });

        // Units made (spawned, summoned, loaded): a mod's set up - its picture, its skills, its name - once made.
        loader.OnScript("scr_enemy_create", before: _ => { _creating++; return false; }, after: call =>
        {
            _creating = Math.Max(0, _creating - 1);
            if (_creating == 0)
                _pending_ = null;
            Instance unit = Instance.Of(call.Result);
            if (unit.IsNone || KeyOf(unit) is not string key || !ByKey.TryGetValue(key, out var type))
                return;
            SetUp(unit, type, fresh: _loading == 0);
            Made.Add((unit.Persist(), _loading > 0));
        });

        // A place's units loaded: one saved marked takes its type's record again (a mod that isn't loaded: its stand-in
        // record, the game's copy - and keeps its mark for when the mod's back).
        foreach (string script in new[] { "scr_locationRoomEntityMobsInstanceCreate", "scr_locationRoomEntityNpcInstanceCreate" })
            loader.OnScript(script, before: call =>
            {
                _loading++;
                if (DsMap.From(call.Args.FirstOrDefault()) is { } saved && saved.Exists && saved.Get(Mark, default) is { Kind: GmKind.String } mark
                    && Asset(saved.Get("object_name", "").AsString) is int obj && obj >= 0)
                    _pending_ = new Pending(mark.AsString, obj);
                return false;
            }, after: _ =>
            {
                _loading = Math.Max(0, _loading - 1);
                _pending_ = null;
            });
        // ...and saved marked.
        foreach (string script in new[] { "scr_locationRoomEntityMobsSaveDataGet", "scr_locationRoomEntityNpcSaveDataGet" })
            loader.OnScript(script, after: call =>
            {
                if (call.Args.Length > 0 && KeyOf(Instance.Of(call.Args[0])) is string key && DsMap.From(call.Result) is { } saved && saved.Exists)
                    saved[Mark] = key;
            });

        // A loaded unit's picture: put back (its save names the game's, or a picture that's gone) before the game sets
        // its sprites up again (o_enemy's user event 11).
        loader.OnCode("gml_Object_o_enemy_Other_21", before: (unit, _) =>
        {
            if (TypeOf(unit) is { } type && SpriteOf(type, unit).Sprite is int sprite && sprite >= 0)
            {
                unit["sprite_index"] = sprite;
                unit["spr"] = sprite;
            }
            return false;
        });
        // An NPC's name: picked as they're set up (o_NPC's alarm 1) - a mod's NPC has theirs.
        loader.OnCode("gml_Object_o_NPC_Alarm_1", after: (unit, _) =>
        {
            if (TypeOf(unit) is { } type && type.Text(type.DisplayName) is string name)
                unit["name"] = name;
        });
        Units.OnDied(loader, death =>
        {
            if (TypeOf(death.Unit) is { } type)
                Run(type, "OnDied", () => type.OnDied(death.Unit, death.Killer));
        });
    }

    private static bool TableLoaded => Game.Global["enemy_balance_csv"].Kind == GmKind.Array;

    // The record a unit being given one (scr_param) takes instead of its own: null for the game's.
    private static string? Claim(ScriptCall call)
    {
        int obj = call.Self.Get("object_index").AsInt;
        if (_pending_ is { } pending && pending.Object == obj)
        {
            _pending_ = null;
            return HasRow(pending.GameKey) ? pending.GameKey : null;
        }
        // (One of the game's spawns - not a place's units loading, nor those it's built with.)
        if (_creating == 0 || _loading > 0 || call.Args.Length == 0 || call.Args[0].Kind != GmKind.String)
            return null;
        string record = call.Args[0].AsString;
        foreach (var entry in Added)
            if (entry.Type is ModEnemy { SpawnChance: > 0 } enemy && enemy.BasedOn == record && ObjectOf(enemy) == obj
                && Roll.NextDouble() < enemy.SpawnChance)
                return enemy.GameKey;
        return null;
    }

    private static void SetUp(Instance unit, ModUnit type, bool fresh)
    {
        try
        {
            var (sprite, corpse) = SpriteOf(type, unit);
            if (sprite >= 0)
            {
                unit["sprite_index"] = sprite;
                Game.CallScript("scr_units_sprites_init", unit);
            }
            if (corpse >= 0)
                unit["corpse_sprite"] = corpse;
            if (type.Text(type.DisplayName) is string name)
                unit["name"] = name;
            if (type.Text(type.Description) is string description)
                unit["desc"] = description;
            if (type is ModNpc)
                unit["id_name"] = type.GameKey;
            if (fresh)
                foreach (string skill in type.Skills)
                    Game.CallScript("scr_create_skill_map", unit, skill);
        }
        catch (Exception e) { type.Context.Log($"{type.Id}: couldn't set one up: {e.Message}"); }
    }

    // Its pictures, loaded once (each the game sprite's origin: the unit's own picture's as it's made).
    private static (int Sprite, int Corpse) SpriteOf(ModUnit type, Instance unit)
    {
        if (Sprites.TryGetValue(type.GameKey, out var loaded))
            return loaded;
        int sprite = -1, corpse = -1;
        try
        {
            GmValue game = unit.Get("sprite_index");
            int x = game.Kind == GmKind.Real ? Game.CallBuiltin("sprite_get_xoffset", game).AsInt : 0;
            int y = game.Kind == GmKind.Real ? Game.CallBuiltin("sprite_get_yoffset", game).AsInt : 0;
            if (type.Sprite != null && (sprite = type.Context.LoadSprite(type.Sprite, Math.Max(1, type.SpriteFrames), x, y)) < 0)
                type.Context.Log($"{type.Id}: no {type.Sprite} in Assets");
            if (type.CorpseSprite != null && (corpse = type.Context.LoadSprite(type.CorpseSprite, 1, x, y)) < 0)
                type.Context.Log($"{type.Id}: no {type.CorpseSprite} in Assets");
        }
        catch (Exception e) { type.Context.Log($"{type.Id}: couldn't load its pictures: {e.Message}"); }
        return Sprites[type.GameKey] = (sprite, corpse);
    }

    // The frame after: told, set up.
    private static void Announce()
    {
        var made = Made.ToArray();
        Made.Clear();
        foreach (var (unit, loaded) in made)
            if (unit.Exists && TypeOf(unit) is { } type)
                Run(type, loaded ? "OnLoaded" : "OnSpawned", () => { if (loaded) type.OnLoaded(unit); else type.OnSpawned(unit); });
    }

    private static void Run(ModUnit type, string what, Action action)
    {
        try { action(); }
        catch (Exception e) { type.Context.Log($"{type.Id}.{what} threw: {e}"); }
    }

    // ---- the mob table ----

    // Every type ever added (dotnet\mod_units.json), in the order first added: their rows go at the table's end in that
    // order every run, so a row's place - which a saved corpse keeps - is the same each time; a type whose mod is gone
    // keeps its row, a copy of its old base, so what's saved of it still loads.
    private sealed record Known(string Key, string Mod, string BasedOn);
    private static List<Known>? _known;
    private static string KnownPath => Path.Combine(Path.GetDirectoryName(typeof(UnitTypes).Assembly.Location)!, "mod_units.json");

    private static List<Known> KnownTypes
    {
        get
        {
            if (_known != null)
                return _known;
            try
            {
                _known = File.Exists(KnownPath)
                    ? System.Text.Json.JsonSerializer.Deserialize<List<Known>>(File.ReadAllText(KnownPath)) ?? new()
                    : new();
            }
            catch (Exception e)
            {
                Game.Log("mod_units.json unreadable, starting a new one: " + e.Message);
                _known = new();
            }
            return _known;
        }
    }

    private static void Remember()
    {
        bool changed = false;
        foreach (var entry in Added)
        {
            var known = new Known(entry.Type.GameKey, entry.Context.Id, entry.Type.BasedOn);
            int at = KnownTypes.FindIndex(k => k.Key == known.Key);
            if (at < 0) { KnownTypes.Add(known); changed = true; }
            else if (KnownTypes[at] != known) { KnownTypes[at] = known; changed = true; }
        }
        if (!changed)
            return;
        try
        {
            File.WriteAllText(KnownPath, System.Text.Json.JsonSerializer.Serialize(KnownTypes, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Game.Log("couldn't write mod_units.json: " + e.Message); }
    }

    // The records, into the game's mob table: each known type's row - the mods' running now from their base and their
    // stats, the others' a copy of their old base - at the table's end, or where it already is (a mod reloaded).
    private static void Define()
    {
        _pending = false;
        if (Game.Global["enemy_balance_csv"].AsArray is not { } table)
            return;
        Remember();
        var header = table[0].AsArray;
        if (header == null)
            return;
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var headerValues = header.ToArray();
        for (int i = 0; i < headerValues.Length; i++)
            columns.TryAdd(headerValues[i].AsString, i);
        var rows = new Dictionary<string, int>(StringComparer.Ordinal);
        int length = table.Length;
        for (int i = 1; i < length; i++)
            if (table[i].AsArray is { } row && row.Length > 0 && row[0].Kind == GmKind.String)
                rows.TryAdd(row[0].AsString, i);
        foreach (var known in KnownTypes)
        {
            ByKey.TryGetValue(known.Key, out var type);
            string basedOn = type?.BasedOn ?? known.BasedOn;
            if (!rows.TryGetValue(basedOn, out int baseIndex) || table[baseIndex].AsArray is not { } baseRow)
            {
                if (type != null)
                    type.Context.Log($"{type.Id}: the game has no mob record \"{basedOn}\"");
                continue;
            }
            var values = baseRow.ToArray();
            values[0] = known.Key;
            if (type != null)
                foreach (var (column, value) in type.Stats)
                {
                    if (!columns.TryGetValue(column, out int at))
                        type.Context.Log($"{type.Id}: the mob table has no column \"{column}\"");
                    else if (at < values.Length)
                        values[at] = value;
                }
            var newRow = GmArray.From(values);
            if (rows.TryGetValue(known.Key, out int existing))
                table[existing] = newRow;
            else
            {
                table.Push(newRow);
                rows[known.Key] = length++;
            }
        }
        _rows = rows;
        _defined = true;
        SetNames();
    }

    private static Dictionary<string, int> _rows = new(StringComparer.Ordinal);
    private static bool HasRow(string key) => _rows.ContainsKey(key);

    private static string? BaseRecordOf(string key)
        => ByKey.TryGetValue(key, out var type) ? type.BasedOn : KnownTypes.FirstOrDefault(k => k.Key == key)?.BasedOn;

    // The records' names and descriptions in the game's (enemy_name, enemy_desc: by record): what's shown for one -
    // its corpse too. A type whose mod is gone shows its old base's.
    private static void SetNames()
    {
        _namesRevision = Localization.Revision;
        if (DsMap.From(Game.Global["enemy_name"]) is not { } names || !names.Exists)
            return;
        var descriptions = DsMap.From(Game.Global["enemy_desc"]);
        foreach (var known in KnownTypes)
        {
            ByKey.TryGetValue(known.Key, out var type);
            string basedOn = type?.BasedOn ?? known.BasedOn;
            names[known.Key] = type?.Text(type.DisplayName) ?? names.Get(basedOn, basedOn);
            if (descriptions is { Exists: true } desc)
                desc[known.Key] = type?.Text(type.Description) ?? desc.Get(basedOn, "");
        }
    }

    // The game object a type's units are: an NPC's peasant, an enemy's record's own (the mob table's ID column).
    private static readonly Dictionary<string, int> Objects = new(StringComparer.Ordinal);
    private static int ObjectOf(ModUnit type)
    {
        if (Objects.TryGetValue(type.GameKey, out int known))
            return known;
        string? name = type.ObjectName;
        if (name == null && Game.Global["enemy_balance_csv"].AsArray is { } table && _rows.TryGetValue(type.BasedOn, out int index)
            && table[index].AsArray is { } row && row.Length > 2)
            name = row[2].AsString;
        if (name == null && !_defined)
            return -1;
        return Objects[type.GameKey] = name == null ? -1 : Asset(name);
    }

    private static int Asset(string name)
    {
        if (string.IsNullOrEmpty(name))
            return -1;
        GmValue index = Game.CallBuiltin("asset_get_index", name);
        return index.Kind == GmKind.Real ? index.AsInt : -1;
    }

    // (As scr_param tells an animal: an AI of its own, by its record's name.)
    private static readonly string[] AnimalParents = { "o_animals", "o_stupid_beast", "o_dummy_parent", "o_bird_parent" };
    private static readonly string[] AnimalObjects = { "o_ancientTroll", "o_npc_miller_dog", "o_npc_hunter_dogRW" };
    private static bool IsAnimal(Instance unit)
    {
        int obj = unit.Get("object_index").AsInt;
        foreach (string parent in AnimalParents)
            if (Asset(parent) is int p && p >= 0 && Game.CallBuiltin("object_is_ancestor", obj, p).AsBool)
                return true;
        return AnimalObjects.Any(o => Asset(o) == obj);
    }
}

/// <summary>Unit types accessed through <see cref="ModContext.UnitTypes"/>: registrations belong to that context.</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class ModUnitTypes
{
    private readonly ModContext _context;
    internal ModUnitTypes(ModContext context) => _context = context;

    /// <inheritdoc cref="UnitTypes.Add{T}(ModContext, T)"/>
    public T Add<T>(T type) where T : ModUnit => UnitTypes.Add(_context, type);
    /// <inheritdoc cref="UnitTypes.Get{T}"/>
    public T Get<T>() where T : ModUnit => UnitTypes.Get<T>();
    /// <inheritdoc cref="UnitTypes.All"/>
    public IReadOnlyList<ModUnit> All => UnitTypes.All;
    /// <inheritdoc cref="UnitTypes.Spawn"/>
    public Instance Spawn(ModUnit type, Cell cell) => UnitTypes.Spawn(type, cell);
    /// <inheritdoc cref="UnitTypes.TypeOf"/>
    public ModUnit? TypeOf(Instance unit) => UnitTypes.TypeOf(unit);
}
