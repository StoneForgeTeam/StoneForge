using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using StoneForge;
using StoneForge.Loader;

/// <summary>A stand-in for the native bridge: the game's builtins and variables answered in C#, so the loader
/// runs without the game. A test class deriving from it has the game "running" on its test's thread.</summary>
public abstract unsafe class FakeGame : IDisposable
{
    // (The bridge's function table lives in native memory, as the real one does.)
    private static readonly BridgeApi* Api = Create();

    protected static bool Alive = true, Fail, ReplaceFails;
    protected static int Reads, Adds, Replaces;
    // Sprite copies made (sprite_duplicate: ids from 700 up), and pictures put back (sprite_assign: target <- source).
    protected static int Duplicates;
    protected static readonly List<(int Target, int Source)> Assigned = new();
    protected static readonly List<string> Calls = new();
    // Consumable instances for cleanup tests: instance id -> object index (null: not modelled).
    protected static Dictionary<int, int>? ConsumableInstances;
    // A room with culling, for the culled-instance tests (null: not modelled).
    protected static FakeWorld? World;
    // The game's ds_maps and ds_lists, for the DsMap / DsList tests (null: not modelled).
    protected static FakeDs? Ds;
    // The game's random generator, for the seeded random tests (null: not modelled).
    protected static FakeRandom? Rng;
    protected static FakeSprites? Sprites;
    // The game's scripts, for the script hook tests (null: not modelled).
    protected static FakeScripts? GameScripts;
    protected static bool SteamInitialized;
    protected static GmValue SteamAccount;
    protected static int SteamAccountReads;
    // What's on screen, for the busy / cutscene tests (null: not modelled).
    protected static FakeScene? Scene;
    // The game's arrays and structs, for the game value JSON tests (null: not modelled).
    protected static FakeRefs? Refs;
    /// <summary>The mouse and what's under it (Mouse): its button, the window's focus, the game's UI under it, the
    /// units on the room's cells.</summary>
    protected static FakeInput? Input;
    // Global variables read by name (any not here reads as the number 55, as before).
    protected static readonly Dictionary<string, GmValue> Globals = new();
    // Whether globals set from C# are kept in Globals (otherwise set and forgotten, as before).
    protected static bool KeepGlobalWrites;

    /// <summary>The game's arrays and structs, as the bridge hands them to C#: by an id (kind 7 array, 8 struct), with
    /// the game's pointer standing for which one it is. An element or member that's itself an array or struct is kept by
    /// its id, as the game keeps a reference.</summary>
    protected sealed class FakeRefs
    {
        // (An element: a plain value, or an array / struct by id.)
        private readonly record struct Item(GmValue Plain, int Ref, bool IsArray);

        private readonly Dictionary<int, List<Item>> _arrays = new();
        private readonly Dictionary<int, List<KeyValuePair<string, Item>>> _structs = new();
        public readonly HashSet<int> Methods = new();
        private int _next = 1;
        private readonly List<IntPtr> _strings = new();

        public int NewArray() { _arrays[_next] = new(); return _next++; }
        public int NewStruct() { _structs[_next] = new(); return _next++; }
        public void Push(int array, GmValue value) => _arrays[array].Add(Keep(value));
        public void PushRef(int array, int reference, bool isArray) => _arrays[array].Add(new Item(default, reference, isArray));
        public void SetMember(int strukt, string name, GmValue value) => Put(strukt, name, Keep(value));
        public void SetRef(int strukt, string name, int reference, bool isArray) => Put(strukt, name, new Item(default, reference, isArray));
        public GmValue Array(int id) => Game.FromNative(new NValue { Kind = 7, Real = id, Ptr = id });
        public GmValue Struct(int id) => Game.FromNative(new NValue { Kind = 8, Real = id, Ptr = id });
        public int Count(int array) => _arrays[array].Count;

        private void Put(int strukt, string name, Item item)
        {
            var members = _structs[strukt];
            int at = members.FindIndex(m => m.Key == name);
            if (at >= 0)
                members[at] = new(name, item);
            else
                members.Add(new(name, item));
        }

        // An array or struct handed in is kept by its id: the C# handle may be let go of after.
        private static Item Keep(GmValue value) => value.Kind switch
        {
            GmKind.Array => new Item(default, (int)value.AsArray!.Id, true),
            GmKind.Struct => new Item(default, (int)value.AsStruct!.Id, false),
            _ => new Item(value, 0, false),
        };

        private NValue Out(Item item) => item.Ref == 0 ? Game.ToNative(item.Plain, _strings)
            : new NValue { Kind = item.IsArray ? 7 : 8, Real = item.Ref, Ptr = item.Ref };

        // A builtin, as the game answers it (false: not one modelled here).
        internal bool Answer(string function, NValue* args, int count, NValue* result)
        {
            int id = count > 0 ? (int)args[0].Real : -1;
            GmValue A(int i) => Game.FromNative(args[i]);
            switch (function)
            {
                case "array_create":
                    int made = NewArray();
                    for (int i = 0; i < (int)args[0].Real; i++)
                        _arrays[made].Add(count > 1 ? Keep(A(1)) : default);
                    *result = new NValue { Kind = 7, Real = made, Ptr = made };
                    return true;
                case "array_length": *result = new NValue { Kind = 0, Real = _arrays[id].Count }; return true;
                case "array_get": *result = Out(_arrays[id][(int)args[1].Real]); return true;
                case "array_set":
                    var items = _arrays[id];
                    while (items.Count <= (int)args[1].Real)
                        items.Add(default);
                    items[(int)args[1].Real] = Keep(A(2));
                    *result = new NValue { Kind = 5 };
                    return true;
                case "array_push":
                    for (int i = 1; i < count; i++)
                        _arrays[id].Add(Keep(A(i)));
                    *result = new NValue { Kind = 5 };
                    return true;
                case "array_insert":
                    for (int i = 2; i < count; i++) _arrays[id].Insert((int)args[1].Real + i - 2, Keep(A(i)));
                    *result = new NValue { Kind = 5 }; return true;
                case "array_delete":
                    _arrays[id].RemoveRange((int)args[1].Real, (int)args[2].Real);
                    *result = new NValue { Kind = 5 }; return true;
                case "json_parse" when Marshal.PtrToStringUTF8(args[0].Str) == "{}":
                    int strukt = NewStruct();
                    *result = new NValue { Kind = 8, Real = strukt, Ptr = strukt };
                    return true;
                case "variable_struct_get":
                    string name = A(1).AsString;
                    *result = _structs[id].FirstOrDefault(m => m.Key == name) is { Key: not null } found ? Out(found.Value) : new NValue { Kind = 5 };
                    return true;
                case "variable_struct_set":
                    Put(id, A(1).AsString, Keep(A(2)));
                    *result = new NValue { Kind = 5 };
                    return true;
                case "variable_struct_get_names":
                    int names = NewArray();
                    foreach (var member in _structs[id])
                        _arrays[names].Add(new Item(member.Key, 0, false));
                    *result = new NValue { Kind = 7, Real = names, Ptr = names };
                    return true;
                case "variable_struct_names_count": *result = new NValue { Kind = 0, Real = _structs[id].Count }; return true;
                case "is_method": *result = new NValue { Kind = 13, Real = args[0].Kind == 8 && Methods.Contains(id) ? 1 : 0 }; return true;
                default: return false;
            }
        }
    }

    /// <summary>A room: instances (id -> object), which are active, object parents, and one culling controller whose
    /// deactivatedInstancesList holds the culled ones' ids - as the game keeps them.</summary>
    protected sealed class FakeWorld
    {
        public const int ControllerId = 900, ListId = 500, PointerBase = 1_000_000;
        public readonly Dictionary<int, int> Objects = new();
        public readonly HashSet<int> Active = new();
        public readonly Dictionary<int, int> Parents = new();
        public readonly List<int> Culled = new();
        public readonly List<int> Destroyed = new();
        // Instances whose pointer the bridge can't find (as before it looked among the room's deactivated ones).
        public readonly HashSet<int> Unresolvable = new();
        public double CachedSize;
        // Whether instance_exists also answers for an object index: any active instance of it (or of a child).
        public bool ExistsByObject;
        // Whether an instance's pointer goes by its id (as a code event's self does in game).
        public bool LendsIds;
        // Instances' variables (variable_instance_get/set on an active one), and the user events run (instance, event).
        public readonly Dictionary<int, Dictionary<string, GmValue>> Vars = new();
        public readonly List<(int Instance, int Event)> UserEvents = new();
        public Action<int, int, int>? OnEventPerform;
        // Objects and rooms known by name (asset_get_index, object_exists, room_exists, object_get_name).
        public readonly Dictionary<string, int> Assets = new();

        public FakeWorld()
        {
            Objects[ControllerId] = (int)GameObjectId.o_cullingController;
            Active.Add(ControllerId);
        }

        public void Add(int id, int obj, bool culled = false)
        {
            Objects[id] = obj;
            if (culled)
                Culled.Add(id);
            else
                Active.Add(id);
            CachedSize = Culled.Count;
        }

        public bool IsA(int obj, int of)
        {
            for (int o = obj, guard = 0; guard < 32; guard++)
            {
                if (o == of)
                    return true;
                if (!Parents.TryGetValue(o, out o))
                    return false;
            }
            return false;
        }

        // A builtin, as the game answers it in this room (false: not one modelled here).
        internal bool Answer(string function, IntPtr self, NValue* args, int count, NValue* result)
        {
            double A(int i) => i < count ? args[i].Real : -1;
            int arg = (int)A(0);
            switch (function)
            {
                case "instance_number": result->Real = Active.Count(i => IsA(Objects[i], arg)); return true;
                case "instance_find":
                    // (As the game: noone, -4, when there isn't one that many in.)
                    var matches = Active.Where(i => IsA(Objects[i], arg)).OrderBy(i => i).ToList();
                    int found = (int)A(1) < matches.Count ? matches[(int)A(1)] : -1;
                    if (found < 0)
                        *result = new NValue { Kind = 0, Real = -4 };
                    else
                    {
                        result->Kind = 15;
                        result->Real = found;
                    }
                    return true;
                case "instance_exists":
                    result->Kind = 13;
                    result->Real = Active.Contains(arg) || ExistsByObject && Active.Any(i => IsA(Objects[i], arg)) ? 1 : 0;
                    return true;
                case "object_is_ancestor": result->Kind = 13; result->Real = arg != (int)A(1) && IsA(arg, (int)A(1)) ? 1 : 0; return true;
                case "ds_exists": result->Kind = 13; result->Real = arg == ListId ? 1 : 0; return true;
                case "ds_list_size": result->Real = Culled.Count; return true;
                case "ds_list_find_value": result->Kind = 15; result->Real = Culled[(int)A(1)]; return true;
                case "ds_list_delete": Culled.RemoveAt((int)A(1)); return true;
                case "instance_activate_object": Active.Add(arg); Culled.Remove(arg); return true;
                case "asset_get_index" when Assets.Count > 0:
                    result->Real = Assets.TryGetValue(Marshal.PtrToStringUTF8(args[0].Str)!, out int asset) ? asset : -1;
                    return true;
                case "room_exists" when Assets.Count > 0: result->Kind = 13; result->Real = Assets.ContainsValue(arg) ? 1 : 0; return true;
                case "object_exists" when Assets.Count > 0: result->Kind = 13; result->Real = Assets.ContainsValue(arg) ? 1 : 0; return true;
                case "object_get_name" when Assets.Count > 0:
                    *result = Game.ToNative(Assets.FirstOrDefault(a => a.Value == arg).Key ?? "<undefined>", new List<IntPtr>());
                    return true;
                // (Back off screen: in the controller's list again.)
                case "instance_deactivate_object":
                    if (Active.Remove(arg))
                        Culled.Add(arg);
                    return true;
                case "event_user":
                    UserEvents.Add(((int)((long)self - PointerBase), arg));
                    return true;
                case "event_perform":
                    OnEventPerform?.Invoke((int)((long)self - PointerBase), arg, (int)A(1));
                    return true;
                // (Made: the next id, active, with no variables yet.)
                case "instance_create_depth":
                {
                    int made = Objects.Keys.DefaultIfEmpty(100_000).Max() + 1;
                    Add(made, (int)A(3));
                    Vars[made] = new();
                    result->Kind = 15;
                    result->Real = made;
                    return true;
                }
                // (The game's: an instance that's deactivated isn't found, and nothing happens.)
                case "instance_destroy":
                    if (Active.Remove(arg))
                        Destroyed.Add(arg);
                    return true;
                case "variable_instance_get":
                    if (arg != ControllerId && Vars.TryGetValue(arg, out var vars))
                    {
                        // (Its own variables only while it's active, as the game.)
                        string name = Marshal.PtrToStringUTF8(args[1].Str)!;
                        *result = Active.Contains(arg) && vars.TryGetValue(name, out GmValue value)
                            ? Game.ToNative(value, new List<IntPtr>()) : new NValue { Kind = 5 };
                        return true;
                    }
                    result->Real = arg == ControllerId ? ListId : -1;
                    return true;
                case "variable_instance_set":
                    if (arg == ControllerId)
                        CachedSize = args[2].Real;
                    else if (Active.Contains(arg))
                    {
                        if (!Vars.TryGetValue(arg, out var own))
                            Vars[arg] = own = new();
                        own[Marshal.PtrToStringUTF8(args[1].Str)!] = Game.FromNative(args[2]);
                    }
                    return true;
            }
            return false;
        }
    }

    /// <summary>The game's ds_maps and ds_lists, as GameMaker keeps them: maps and lists numbered apart, each key or element
    /// marked as a nested map or list or not. As the game does (seen by the reliability probe): ds_map_delete and
    /// ds_list_delete leave a nested one undestroyed, a mark moves with its element, ds_list_replace clears it, and
    /// json_decode makes a map of anything. ds_map_set keeps a key's mark (the worst it could do).</summary>
    protected sealed class FakeDs
    {
        public sealed class Slot
        {
            public GmValue Value;
            public int Mark;
        }

        public readonly Dictionary<int, List<KeyValuePair<GmValue, Slot>>> Maps = new();
        public readonly Dictionary<int, List<Slot>> Lists = new();
        private int _nextMap, _nextList;
        // (Strings handed back to the API: kept, as the game keeps its own.)
        private readonly List<IntPtr> _strings = new();

        public int NewMap() { Maps[_nextMap] = new(); return _nextMap++; }
        public int NewList() { Lists[_nextList] = new(); return _nextList++; }

        private Slot? Find(int map, GmValue key) => Maps[map].FirstOrDefault(p => p.Key == key).Value;

        public void DestroyMap(int id)
        {
            if (!Maps.Remove(id, out var map))
                return;
            foreach (var (_, slot) in map)
                DestroyNested(slot);
        }

        public void DestroyList(int id)
        {
            if (!Lists.Remove(id, out var list))
                return;
            foreach (var slot in list)
                DestroyNested(slot);
        }

        private void DestroyNested(Slot slot)
        {
            if (slot.Mark == 1)
                DestroyMap(slot.Value.AsInt);
            else if (slot.Mark == 2)
                DestroyList(slot.Value.AsInt);
        }

        public string Encode(int map) => EncodeMap(map).ToJsonString();

        private JsonNode? EncodeSlot(Slot slot) => slot.Mark switch
        {
            1 => EncodeMap(slot.Value.AsInt),
            2 => new JsonArray(Lists[slot.Value.AsInt].Select(EncodeSlot).ToArray()),
            _ => slot.Value.Kind switch
            {
                GmKind.Real => JsonValue.Create(slot.Value.AsReal),
                GmKind.Bool => JsonValue.Create(slot.Value.AsBool),
                GmKind.Undefined => null,
                _ => JsonValue.Create(slot.Value.AsString),
            },
        };

        private JsonObject EncodeMap(int map)
        {
            var o = new JsonObject();
            foreach (var (key, slot) in Maps[map])
                o[key.AsString] = EncodeSlot(slot);
            return o;
        }

        // (The game's: an object's a map, anything else goes in a map's "default" key; a map, empty, if it isn't JSON; and
        // -1 for JSON with escapes it can't read - .NET's backslash-u codes for ' and <, as seen in a save the game gave
        // up on.)
        public int Decode(string json)
        {
            if (json.Contains(@"\u0027", StringComparison.OrdinalIgnoreCase) || json.Contains(@"\u003C", StringComparison.OrdinalIgnoreCase))
                return -1;
            JsonNode? node;
            try { node = JsonNode.Parse(json); }
            catch (System.Text.Json.JsonException) { return NewMap(); }
            if (node is JsonObject)
                return Read(node).Value.AsInt;
            int map = NewMap();
            Maps[map].Add(new("default", Read(node)));
            return map;
        }

        private Slot Read(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject o:
                    int map = NewMap();
                    foreach (var (key, value) in o)
                        Maps[map].Add(new(key, Read(value)));
                    return new Slot { Value = map, Mark = 1 };
                case JsonArray a:
                    int list = NewList();
                    foreach (var value in a)
                        Lists[list].Add(Read(value));
                    return new Slot { Value = list, Mark = 2 };
                case JsonValue v when v.TryGetValue(out bool b):
                    return new Slot { Value = b };
                case JsonValue v when v.TryGetValue(out string? text):
                    return new Slot { Value = text };
                case JsonValue v:
                    return new Slot { Value = v.GetValue<double>() };
                default:
                    return new Slot();
            }
        }

        // A builtin, as the game answers it (false: not one modelled here).
        internal bool Answer(string function, NValue* args, int count, NValue* result)
        {
            var a = new GmValue[count];
            for (int i = 0; i < count; i++)
                a[i] = Game.FromNative(args[i]);
            int id = count > 0 ? a[0].AsInt : -1;
            GmValue answer = GmValue.Undefined;
            switch (function)
            {
                case "ds_exists": answer = a[1].AsInt == 1 ? Maps.ContainsKey(id) : a[1].AsInt == 2 && Lists.ContainsKey(id); break;
                case "ds_map_create": answer = NewMap(); break;
                case "ds_map_destroy": DestroyMap(id); break;
                case "ds_map_size": answer = Maps[id].Count; break;
                case "ds_map_exists": answer = Find(id, a[1]) != null; break;
                case "ds_map_find_value": answer = Find(id, a[1])?.Value ?? GmValue.Undefined; break;
                case "ds_map_is_map": answer = Find(id, a[1])?.Mark == 1; break;
                case "ds_map_is_list": answer = Find(id, a[1])?.Mark == 2; break;
                case "ds_map_set":
                    if (Find(id, a[1]) is { } set)
                        set.Value = a[2];
                    else
                        Maps[id].Add(new(a[1], new Slot { Value = a[2] }));
                    break;
                case "ds_map_add_map":
                case "ds_map_add_list":
                    if (Find(id, a[1]) == null)
                        Maps[id].Add(new(a[1], new Slot { Value = a[2], Mark = function == "ds_map_add_map" ? 1 : 2 }));
                    break;
                case "ds_map_delete":
                    int at = Maps[id].FindIndex(p => p.Key == a[1]);
                    if (at >= 0)
                        Maps[id].RemoveAt(at);
                    break;
                case "ds_map_find_first": answer = Maps[id].Count > 0 ? Maps[id][0].Key : GmValue.Undefined; break;
                case "ds_map_find_next":
                    int next = Maps[id].FindIndex(p => p.Key == a[1]) + 1;
                    answer = next > 0 && next < Maps[id].Count ? Maps[id][next].Key : GmValue.Undefined;
                    break;
                case "ds_list_create": answer = NewList(); break;
                case "ds_list_destroy": DestroyList(id); break;
                case "ds_list_size": answer = Lists[id].Count; break;
                case "ds_list_find_value": answer = a[1].AsInt < Lists[id].Count ? Lists[id][a[1].AsInt].Value : GmValue.Undefined; break;
                case "ds_list_is_map": answer = Lists[id][a[1].AsInt].Mark == 1; break;
                case "ds_list_is_list": answer = Lists[id][a[1].AsInt].Mark == 2; break;
                case "ds_list_add": Lists[id].Add(new Slot { Value = a[1] }); break;
                case "ds_list_insert": Lists[id].Insert(a[1].AsInt, new Slot { Value = a[2] }); break;
                case "ds_list_replace": Lists[id][a[1].AsInt] = new Slot { Value = a[2] }; break;
                case "ds_list_delete": Lists[id].RemoveAt(a[1].AsInt); break;
                case "ds_list_mark_as_map": Lists[id][a[1].AsInt].Mark = 1; break;
                case "ds_list_mark_as_list": Lists[id][a[1].AsInt].Mark = 2; break;
                case "json_encode": answer = Encode(id); break;
                case "json_decode": answer = Decode(a[0].AsString); break;
                default: return false;
            }
            *result = Game.ToNative(answer, _strings);
            return true;
        }
    }

    /// <summary>The game's random generator, as GameMaker's: random_get_seed gives the seed it was last set to (not where
    /// it is), and setting a seed starts its sequence over.</summary>
    protected sealed class FakeRandom
    {
        public long Seed;
        public readonly List<long> SeedsSet = new();
        private ulong _state;

        public FakeRandom(long seed) => Set(seed);

        public void Set(long seed)
        {
            Seed = seed;
            SeedsSet.Add(seed);
            _state = (ulong)seed * 6364136223846793005UL + 1442695040888963407UL;
        }

        public long Next(long max)
        {
            _state = _state * 6364136223846793005UL + 1442695040888963407UL;
            return (long)((_state >> 33) % (ulong)(max + 1));
        }

        // A builtin, as the game answers it (false: not one modelled here).
        internal bool Answer(string function, NValue* args, int count, NValue* result)
        {
            switch (function)
            {
                case "random_set_seed": Set((long)args[0].Real); return true;
                case "random_get_seed": result->Real = Seed; return true;
                case "irandom": result->Real = Next((long)args[0].Real); return true;
                case "randomize": Set(Environment.TickCount64 % int.MaxValue); return true;
            }
            return false;
        }
    }

    /// <summary>GML scripts, each a C# body, called with script_execute. A hooked one calls in first, as the patcher's
    /// block at the top of its body does (unless it's <see cref="Unhooked"/>: not hookable in the game data).</summary>
    /// <summary>The game's sprites: each one's origin, which ones were deleted, and every origin set in turn.</summary>
    protected sealed class FakeSprites
    {
        public readonly Dictionary<int, Point> Origins = new();
        public readonly List<int> Deleted = new();
        public readonly List<(int Sprite, double X, double Y)> Set = new();

        internal bool Answer(string function, NValue* args, int count, NValue* result)
        {
            int sprite = count > 0 ? (int)args[0].Real : -1;
            switch (function)
            {
                case "sprite_exists": result->Kind = 13; result->Real = Origins.ContainsKey(sprite) ? 1 : 0; return true;
                case "sprite_get_xoffset": result->Real = Origins[sprite].X; return true;
                case "sprite_get_yoffset": result->Real = Origins[sprite].Y; return true;
                case "sprite_set_offset":
                    Origins[sprite] = new Point(args[1].Real, args[2].Real);
                    Set.Add((sprite, args[1].Real, args[2].Real));
                    return true;
                case "sprite_delete":
                    Origins.Remove(sprite);
                    Deleted.Add(sprite);
                    return true;
            }
            return false;
        }
    }

    protected sealed class FakeScripts
    {
        private const int FirstIndex = 5000;
        // Each script name's index, the same in every test: the game's calls keep a name's index once they've asked for
        // it (Game.CallScript), across tests.
        private static readonly List<string> AllNames = new();
        private readonly Dictionary<string, Func<GmValue[], GmValue>> _bodies = new();
        public readonly HashSet<string> Unhooked = new();
        // How many times each one's own code ran; the self and other of the last run.
        public readonly Dictionary<string, int> Runs = new();
        public IntPtr LastSelf, LastOther;

        public void Add(string name, Func<GmValue[], GmValue> body)
        {
            if (!AllNames.Contains(name))
                AllNames.Add(name);
            _bodies[name] = body;
            Runs[name] = 0;
        }

        internal bool Answer(string function, IntPtr self, IntPtr other, NValue* args, int count, NValue* result)
        {
            if (function == "asset_get_index" && Game.FromNative(args[0]).AsString is var asset && _bodies.ContainsKey(asset))
            {
                result->Real = FirstIndex + AllNames.IndexOf(asset);
                return true;
            }
            int index = count > 0 ? (int)args[0].Real - FirstIndex : -1;
            if (function != "script_execute" || index < 0 || index >= AllNames.Count || !_bodies.ContainsKey(AllNames[index]))
                return false;
            string name = AllNames[index];
            var values = new GmValue[count - 1];
            for (int i = 1; i < count; i++)
                values[i - 1] = Game.FromNative(args[i]);
            GmValue value;
            if (Unhooked.Contains(name) || !Hooks.ScriptCalled(name, new Instance(self), new Instance(other), values, out value))
            {
                Runs[name]++;
                (LastSelf, LastOther) = (self, other);
                value = _bodies[name](values);
            }
            *result = Game.ToNative(value, new List<IntPtr>());
            return true;
        }
    }

    /// <summary>The objects in the room, and scr_is_cutscene's answer - which, as the game's, needs to run as an instance
    /// (it reads object_index): run with none, it fails.</summary>
    protected sealed class FakeInput
    {
        public const int GuiObject = 7001, BlockerObject = 7002, ControllerObject = 7003, Controller = 7100, Grid = 7200, List = 7300;
        public bool Pressed, Down, Focused = true;
        public double WindowWidth = 1280, WindowHeight = 720, MouseX, MouseY;
        public readonly HashSet<int> PressedKeys = new();
        public readonly HashSet<int> HeldKeys = new();
        public string Clipboard = "";
        public int ClipboardReads;
        public bool KeyboardOnly;
        // The game's GUI elements under the mouse: their id, object, whether shown, depth.
        public readonly List<(int Id, int Object, bool Visible, double Depth)> GuiUnderMouse = new();
        // The controller's position grid (who stands on each cell: an instance id, or -4), and the units that exist.
        public int[,]? Positions;
        public readonly HashSet<int> Units = new();

        internal bool Answer(string function, NValue* args, int count, NValue* result)
        {
            if (KeyboardOnly && function is not ("keyboard_check_pressed" or "keyboard_check" or "clipboard_get_text" or "clipboard_set_text")) return false;
            GmValue Arg(int i) => i < count ? Game.FromNative(args[i]) : GmValue.Undefined;
            void Real(double value) { result->Kind = 0; result->Real = value; }
            void Bool(bool value) { result->Kind = 13; result->Real = value ? 1 : 0; }
            switch (function)
            {
                case "asset_get_index":
                    switch (Arg(0).AsString)
                    {
                        case "c_GUI": Real(GuiObject); return true;
                        case "o_stonemod_blocker": Real(BlockerObject); return true;
                        case "o_controller": Real(ControllerObject); return true;
                    }
                    return false;
                case "mouse_check_button_pressed": Bool(Pressed); return true;
                case "mouse_check_button": Bool(Down); return true;
                case "keyboard_check_pressed": Bool(PressedKeys.Contains(Arg(0).AsInt)); return true;
                case "keyboard_check": Bool(HeldKeys.Contains(Arg(0).AsInt)); return true;
                case "clipboard_get_text": ClipboardReads++; *result = Game.ToNative(Clipboard, new List<IntPtr>()); return true;
                case "clipboard_set_text": Clipboard = Arg(0).AsString; return true;
                case "window_has_focus": Bool(Focused); return true;
                case "window_get_width": Real(WindowWidth); return true;
                case "window_get_height": Real(WindowHeight); return true;
                case "window_mouse_get_x": Real(MouseX); return true;
                case "window_mouse_get_y": Real(MouseY); return true;
                case "ds_list_create": Real(List); return true;
                case "ds_list_destroy": return true;
                case "instance_position_list": Real(GuiUnderMouse.Count); return true;
                case "ds_list_find_value" when Arg(0).AsInt == List: Real(GuiUnderMouse[Arg(1).AsInt].Id); return true;
                case "variable_instance_get":
                {
                    int id = Arg(0).AsInt;
                    string name = Arg(1).AsString;
                    if (id == Controller && name == "posgrid") { Real(Grid); return true; }
                    if (GuiUnderMouse.FirstOrDefault(g => g.Id == id) is { Id: > 0 } gui)
                    {
                        if (name == "object_index") Real(gui.Object);
                        else if (name == "visible") Bool(gui.Visible);
                        else Real(gui.Depth);
                        return true;
                    }
                    return false;
                }
                case "instance_find" when Arg(0).AsInt == ControllerObject: Real(Positions != null ? Controller : -4); return true;
                case "instance_exists":
                {
                    int id = Arg(0).AsInt;
                    Bool(id == Controller ? Positions != null : Units.Contains(id));
                    return true;
                }
                case "ds_exists" when Arg(0).AsInt == Grid: Bool(Positions != null && Arg(1).AsInt == 5); return true;
                case "ds_grid_width": Real(Positions!.GetLength(0)); return true;
                case "ds_grid_height": Real(Positions!.GetLength(1)); return true;
                case "ds_grid_get": Real(Positions![Arg(1).AsInt, Arg(2).AsInt]); return true;
            }
            return false;
        }
    }

    protected sealed class FakeScene
    {
        public const int PlayerPointer = 0x600;
        public readonly HashSet<GameObjectId> Present = new();
        public bool Cutscene;
        public int CutsceneChecks;
        public IntPtr CheckedAs;

        internal bool Answer(string function, IntPtr self, NValue* args, int count, NValue* result)
        {
            switch (function)
            {
                case "instance_exists":
                    result->Kind = 13;
                    result->Real = Present.Contains((GameObjectId)(int)args[0].Real) ? 1 : 0;
                    return true;
                case "instance_find":
                    if ((int)args[0].Real == (int)GameObjectId.o_player && Present.Contains(GameObjectId.o_player))
                        *result = new NValue { Kind = 6, Ptr = PlayerPointer };
                    else
                        result->Kind = 5;
                    return true;
                case "asset_get_index": result->Real = 777; return true;
                case "script_execute":
                    CutsceneChecks++;
                    CheckedAs = self;
                    if (self == IntPtr.Zero)
                        return false;
                    result->Kind = 13;
                    result->Real = Cutscene ? 1 : 0;
                    return true;
            }
            return false;
        }
    }

    // (Code entries' names, each at one address for good - as the game's are, which the hooks cache by address.)
    private static readonly Dictionary<string, IntPtr> CodeNames = new();

    /// <summary>A code entry run as the game runs it, on a room instance of the fake world (its pointer lent, by id) -
    /// with <paramref name="other"/>, that one as its other: the mods' before, the game's own - <paramref name="game"/>,
    /// what it changes - and their after.</summary>
    protected static void RunCode(string code, int self, Action? game = null, int other = -1)
    {
        if (!CodeNames.TryGetValue(code, out IntPtr name))
            CodeNames[code] = name = (IntPtr)Game.Utf8(code);
        IntPtr otherPointer = other < 0 ? IntPtr.Zero : (IntPtr)(FakeWorld.PointerBase + other);
        delegate* unmanaged<byte*, IntPtr, IntPtr, int> before = &Hooks.OnCodeBefore;
        delegate* unmanaged<byte*, IntPtr, IntPtr, void> after = &Hooks.OnCodeAfter;
        before((byte*)name, (IntPtr)(FakeWorld.PointerBase + self), otherPointer);
        game?.Invoke();
        after((byte*)name, (IntPtr)(FakeWorld.PointerBase + self), otherPointer);
    }

    /// <summary>The mods' before handlers of a code entry alone, as the bridge runs them: 1 if one of them stops the game's
    /// own code.</summary>
    protected static int RunBefore(string code, int self)
    {
        if (!CodeNames.TryGetValue(code, out IntPtr name))
            CodeNames[code] = name = (IntPtr)Game.Utf8(code);
        delegate* unmanaged<byte*, IntPtr, IntPtr, int> before = &Hooks.OnCodeBefore;
        return before((byte*)name, (IntPtr)(FakeWorld.PointerBase + self), IntPtr.Zero);
    }

    /// <summary>A frame, as the game's: the mods' frame handlers.</summary>
    protected static void RunFrame()
    {
        delegate* unmanaged<void> frame = &Hooks.OnFrame;
        frame();
    }

    // Native dialogue entry points: fake the engine boundary while using the real C# conversation and hooks.
    protected static void InstallNativeDialogue(FakeWorld world, FakeScripts scripts)
    {
        Refs = new FakeRefs();
        scripts.Add("scr_dialog_create", args =>
        {
            int id = world.Objects.Keys.Max() + 1; world.Add(id, (int)GameObjectId.o_dialogue);
            world.Vars[id] = new() { ["owner"] = args[0], ["render"] = id };
            return id;
        });
        scripts.Add("scr_player_answer", _ => "Leave");
        scripts.Add("scr_npc_dialogue_name_tag", _ => "villager");
        scripts.Add("scr_dialogue_context_set", _ => GmValue.Undefined);
        scripts.Add("scr_dialogue_set_option_lock", _ => GmValue.Undefined);
        scripts.Add("scr_guiContainerChildrenDestroy", _ => GmValue.Undefined);
        scripts.Add("scr_dialogue_set_text", args =>
        {
            var panel = Instance.FromId((int)((long)scripts.LastSelf - FakeWorld.PointerBase));
            using var ctx = panel.Get("dialog_id").AsStruct!;
            using var strings = ctx["Strings"].AsStruct!;
            panel.Set("full_text", strings[args[0].AsString]);
            panel.Set("text_fragment", args[0]);
            return GmValue.Undefined;
        });
        scripts.Add("dialogue_create_option_buttons", _ => GmValue.Undefined);
        scripts.Add("scr_dialogue_advance", args =>
        {
            var panel = Instance.FromId((int)((long)scripts.LastSelf - FakeWorld.PointerBase));
            using var ctx = panel.Get("dialog_id").AsStruct!;
            using var fragments = ctx["Fragments"].AsStruct;
            if (fragments == null || fragments[args[0].AsString].Kind != GmKind.String) return GmValue.Undefined;
            string line = fragments[args[0].AsString].AsString;
            using var options = fragments[line].AsArray!;
            panel.Set("topic", args[0]);
            if (panel.Get("text_fragment").AsString != line) Game.CallScript("scr_dialogue_set_text", panel, line);
            Game.CallScript("dialogue_create_option_buttons", panel, options, false, false);
            return GmValue.Undefined;
        });
        scripts.Add("scr_dialogue_get_root_name", _ =>
        {
            var panel = Instance.FromId((int)((long)scripts.LastSelf - FakeWorld.PointerBase));
            using var ctx = panel.Get("dialog_id").AsStruct!; return ctx["RootFragment"];
        });
        scripts.Add("scr_dialogue_change_context", args =>
        {
            var panel = Instance.FromId((int)((long)scripts.LastSelf - FakeWorld.PointerBase));
            panel.Set("test_parent_context", panel.Get("dialog_id")); panel.Set("dialog_id", args[0]);
            Game.CallScript("scr_dialogue_advance", panel, args[1]); return GmValue.Undefined;
        });
        scripts.Add("scr_dialogue_exit_context", _ =>
        {
            var panel = Instance.FromId((int)((long)scripts.LastSelf - FakeWorld.PointerBase));
            if (panel.Get("test_parent_context").Kind != GmKind.Struct) return false;
            panel.Set("dialog_id", panel.Get("test_parent_context")); return true;
        });
    }

    protected FakeGame()
    {
        Game.ResetScriptIndexesForTests();
        Game.Api = Api;
        Game.MarkGameThread();
        Game.Running = true;
        Alive = true;
        Fail = ReplaceFails = false;
        Culling.Reset();
    }

    public virtual void Dispose()
    {
        Game.Api = null;
        Game.Running = false;
        Hooks.Faulted = null;
        ConsumableInstances = null;
        World = null;
        Ds = null;
        Rng = null;
        Sprites = null;
        GameScripts = null;
        SteamInitialized = false; SteamAccount = GmValue.Undefined; SteamAccountReads = 0;
        Scene = null;
        Refs = null;
        Input = null;
        Globals.Clear();
        KeepGlobalWrites = false;
    }

    private static BridgeApi* Create()
    {
        var api = (BridgeApi*)NativeMemory.AllocZeroed((nuint)sizeof(BridgeApi));
        *api = new BridgeApi { Size = sizeof(BridgeApi), Version = BridgeApi.ExpectedVersion,
            Log = &Log, CallBuiltin = &Call, CallScript = &Call, GetVar = &Get, SetVar = &Set,
            HookCode = &Hook, InstanceFromId = &Resolve, LastError = &Error, InstanceId = &Id,
            InactiveInstances = &Inactive };
        return api;
    }

    [UnmanagedCallersOnly] private static void Log(byte* text) { }
    [UnmanagedCallersOnly] private static byte* Error() => null;
    [UnmanagedCallersOnly] private static int Hook(byte* name) => 1;
    [UnmanagedCallersOnly] private static IntPtr Resolve(int id) => World is { } world && world.Objects.ContainsKey(id) && !world.Unresolvable.Contains(id) ? (IntPtr)(FakeWorld.PointerBase + id) : IntPtr.Zero;
    // The room's deactivated instances: the world's culled ones (those the bridge can find).
    [UnmanagedCallersOnly] private static int Inactive(int* ids, int* objects, int capacity)
    {
        if (World is not { } world)
            return 0;
        var culled = world.Culled.Where(id => !world.Unresolvable.Contains(id)).ToList();
        for (int i = 0; i < culled.Count && i < capacity && ids != null; i++)
        {
            ids[i] = culled[i];
            objects[i] = world.Objects[culled[i]];
        }
        return culled.Count;
    }
    // (A room instance's pointer - one the fake world lent - goes by its id, as the bridge reads it.)
    [UnmanagedCallersOnly] private static int Id(IntPtr ptr) => ptr == (IntPtr)42 ? 123
        : World is { } world && (long)ptr >= FakeWorld.PointerBase && world.LendsIds && world.Objects.ContainsKey((int)((long)ptr - FakeWorld.PointerBase))
            ? (int)((long)ptr - FakeWorld.PointerBase) : -1;
    [UnmanagedCallersOnly] private static int Get(IntPtr ptr, byte* name, NValue* result)
    {
        Reads++;
        if (ptr == IntPtr.Zero && Globals.TryGetValue(Marshal.PtrToStringUTF8((IntPtr)name)!, out GmValue global))
        {
            *result = Game.ToNative(global, new List<IntPtr>());
            return 1;
        }
        // (A world instance's built-in, read through its pointer - a culled one's object_index.)
        if (World is { } world && (long)ptr >= FakeWorld.PointerBase
            && world.Objects.TryGetValue((int)((long)ptr - FakeWorld.PointerBase), out int obj))
        {
            string variable = Marshal.PtrToStringUTF8((IntPtr)name)!;
            int id = (int)((long)ptr - FakeWorld.PointerBase);
            *result = variable == "object_index" ? new NValue { Kind = 0, Real = obj }
                : world.Vars.TryGetValue(id, out var vars) && vars.TryGetValue(variable, out GmValue value) ? Game.ToNative(value, new List<IntPtr>())
                : new NValue { Kind = 5 };
            return 1;
        }
        *result = new NValue { Kind = 0, Real = 55 };
        return 1;
    }
    [UnmanagedCallersOnly] private static int Set(IntPtr ptr, byte* name, NValue* value)
    {
        if (ptr == IntPtr.Zero && KeepGlobalWrites)
            Globals[Marshal.PtrToStringUTF8((IntPtr)name)!] = Game.FromNative(*value);
        return 1;
    }
    [UnmanagedCallersOnly] private static int Call(byte* name, IntPtr self, IntPtr other, NValue* args, int count, NValue* result)
    {
        string function = Marshal.PtrToStringUTF8((IntPtr)name)!;
        Calls.Add(function);
        *result = new NValue { Kind = 0 };
        if (function == "steam_initialised") { *result = Game.ToNative(SteamInitialized, new List<IntPtr>()); return 1; }
        if (function == "steam_get_user_account_id") { SteamAccountReads++; *result = Game.ToNative(SteamAccount, new List<IntPtr>()); return 1; }
        if (GameScripts is { } scripts && scripts.Answer(function, self, other, args, count, result))
            return 1;
        if (Input is { } input && input.Answer(function, args, count, result))
            return 1;
        if (Scene is { } scene)
            return scene.Answer(function, self, args, count, result) ? 1 : 0;
        if (Sprites is { } sprites && sprites.Answer(function, args, count, result))
            return 1;
        if (Rng is { } rng && rng.Answer(function, args, count, result))
            return 1;
        if (Ds is { } ds && ds.Answer(function, args, count, result))
            return 1;
        if (Refs is { } refs && refs.Answer(function, args, count, result))
            return 1;
        if (World is { } world && world.Answer(function, self, args, count, result))
            return 1;
        if (ConsumableInstances is { } instances)
        {
            int arg = count > 0 ? (int)args[0].Real : -1;
            switch (function)
            {
                case "instance_number": result->Real = instances.Values.Count(v => v == arg); return 1;
                case "instance_find": result->Kind = 15; result->Real = instances.Where(p => p.Value == arg).ElementAt((int)args[1].Real).Key; return 1;
                case "instance_exists": result->Real = instances.ContainsKey(arg) ? 1 : 0; return 1;
                case "variable_instance_get": result->Real = instances.GetValueOrDefault(arg, -1); return 1;
                case "script_execute": instances.Remove((int)args[1].Real); return 1;
                case "instance_destroy": instances.Remove(arg); return 1;
            }
        }
        if (Fail || function == "sprite_replace" && ReplaceFails) return 0;
        switch (function)
        {
            case "instance_exists": result->Kind = 13; result->Real = Alive ? 1 : 0; break;
            case "sprite_exists": result->Kind = 13; result->Real = 1; break;
            case "variable_instance_get": result->Real = 55; break;
            case "asset_get_index": result->Real = 1; break;
            case "sprite_add": Adds++; result->Real = 99; break;
            case "sprite_replace": Replaces++; result->Real = args[0].Real; break;
            case "sprite_duplicate": result->Real = 700 + Duplicates++; break;
            case "sprite_assign": Assigned.Add(((int)args[0].Real, (int)args[1].Real)); break;
        }
        return 1;
    }
}
