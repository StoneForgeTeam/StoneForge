using System.Globalization;

namespace StoneForge;

/// <summary>A mod's kind of unit: inherit from <see cref="ModEnemy"/> (an enemy or an animal) or <see cref="ModNpc"/>
/// (a person to talk to). It starts as one of the game's mob records (<see cref="BasedOn"/>: "Wolf", "Bandit Thug",
/// "Generic NPC"...) - its stats, resistances, faction, skills, loot and look - under its own name; its constructor
/// changes what it likes (<see cref="SetStat(string, double)"/>, <see cref="Sprite"/>, <see cref="AddSkill"/>...), and
/// its <c>On...</c> methods react to what happens to each one in game. Add it with
/// <see cref="UnitTypes.Add{T}(ModContext, T)"/>, make one with <see cref="UnitTypes.Spawn"/>.
/// <para>Each one is the game's own object for its record (a wolf's o_wolf), with the mod's record in place of the
/// game's: what the game does with that object - its AI, its sounds, its attacks - it does with this. Saved and loaded
/// with the place it's in, it stays this kind; with its mod gone, it loads as the game's.</para></summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public abstract class ModUnit
{
    private readonly Dictionary<string, string> _stats = new(StringComparer.Ordinal);
    private readonly List<string> _skills = new();

    private protected ModUnit(string key, string basedOn)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("A unit type needs a key", nameof(key));
        if (string.IsNullOrWhiteSpace(basedOn))
            throw new ArgumentException("A unit type needs a mob record to start from", nameof(basedOn));
        CheckText(key, nameof(key));
        ModIdentity.CheckKey(key, "unit");
        Key = key;
        BasedOn = basedOn;
    }

    /// <summary>Its key in its mod ("Frost Wolf"): saves refer to it by this and the mod's ID, so don't change it once
    /// players have met one.</summary>
    public string Key { get; }
    /// <summary>Its full ID, "yourmod:Frost Wolf" (set when it's added).</summary>
    public string Id { get; private set; } = "";
    // Its record's name in the game's mob table and in saves: "yourmod__Frost Wolf".
    internal string GameKey { get; private set; } = "";
    /// <summary>The game's mob record it starts as (the first column of the game's mob table: "Wolf", "Bandit Thug",
    /// "Generic NPC").</summary>
    public string BasedOn { get; }

    /// <summary>The name shown in game - its tooltip, the action log, its corpse (default: the record's). A key in the
    /// mod's Localization files is shown translated.</summary>
    public string? DisplayName { get; protected set; }
    /// <summary>Its description in its tooltip (default: the record's), as <see cref="DisplayName"/>.</summary>
    public string? Description { get; protected set; }
    /// <summary>Its picture, a PNG strip in the mod's Assets folder: the game unit's frames side by side, each the
    /// game's size, lined up as the game's (it keeps the game sprite's origin). Copy the game's to start from - a
    /// unit's own sprite and its idle frames (most have one or two). Default: the game unit's.</summary>
    public string? Sprite { get; protected set; }
    /// <summary>How many frames <see cref="Sprite"/> has.</summary>
    public int SpriteFrames { get; protected set; } = 1;
    /// <summary>Its corpse's picture, a PNG in the mod's Assets folder (default: the game unit's).</summary>
    public string? CorpseSprite { get; protected set; }

    /// <summary>The mod that added it (for <see cref="ModContext.Log"/>, its files...); set by
    /// <see cref="UnitTypes.Add{T}(ModContext, T)"/>.</summary>
    protected internal ModContext Context { get; private set; } = null!;

    /// <summary>Sets one of its record's columns (the game's mob table: "HP", "XP", "STR", "Hit_Chance", "EVS",
    /// "Slashing_Resistance", "Morale", "Tier", "faction", "VIS"...) - as the game reads it for each new one.</summary>
    protected void SetStat(string column, double value) => SetStat(column, value.ToString(CultureInfo.InvariantCulture));

    /// <inheritdoc cref="SetStat(string, double)"/>
    protected void SetStat(string column, string value)
    {
        if (string.IsNullOrWhiteSpace(column))
            throw new ArgumentException("No column", nameof(column));
        CheckText(value, nameof(value));
        if (column.Equals("name", StringComparison.OrdinalIgnoreCase) || column.Equals("ID", StringComparison.Ordinal))
            throw new ArgumentException($"\"{column}\" is set by StoneForge: use DisplayName for the name shown", nameof(column));
        _stats[column] = value;
    }

    /// <summary>Gives each new one a skill of the game's (or a mod's), by its name in the game's skill table
    /// ("Lacerate", "Charge"), beside the record's own. Loaded from a save, it has what it had.</summary>
    protected void AddSkill(string skill)
    {
        if (string.IsNullOrWhiteSpace(skill))
            throw new ArgumentException("No skill", nameof(skill));
        _skills.Add(skill);
    }

    internal IReadOnlyDictionary<string, string> Stats => _stats;
    internal IReadOnlyList<string> Skills => _skills;

    /// <summary>Whether a unit is one of these.</summary>
    public bool Is(Instance unit) => UnitTypes.TypeOf(unit) == this;

    /// <summary>Every one of these in the room now.</summary>
    public IEnumerable<Instance> InRoom => UnitTypes.InRoom(this);

    // ---- what happens to one: override these ----

    /// <summary>A new one came into play (made by <see cref="UnitTypes.Spawn"/>, or spawned by the game in place of its
    /// own) - the frame after, set up.</summary>
    protected internal virtual void OnSpawned(Instance unit) { }
    /// <summary>One was loaded with the place it's in (a save, or coming back to the place) - the frame after.</summary>
    protected internal virtual void OnLoaded(Instance unit) { }
    /// <summary>One died - before it's destroyed, its loot dropped and its corpse left: the unit, and who killed it
    /// (none if nobody did).</summary>
    protected internal virtual void OnDied(Instance unit, Instance killer) { }

    // ---- the loader ----

    // The game object each one is (null: the record's own, from the mob table's ID column).
    internal virtual string? ObjectName => null;

    internal void Attach(ModContext context)
    {
        Context = context;
        Id = context.ContentId(Key);
        GameKey = context.GameKey(Key);
    }

    // (A key, or the mod's translation of it.)
    internal string? Text(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        try { return Context.Localization.GetTemplate(text); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return text; }
    }

    // (The mob table is ';'-separated: a ';' in a value would shift every column after it.)
    private static void CheckText(string text, string what)
    {
        ArgumentNullException.ThrowIfNull(text, what);
        if (text.IndexOfAny(new[] { ';', '\n', '\r' }) >= 0)
            throw new ArgumentException($"{what} can't hold ';' or line breaks: \"{text}\"", what);
    }
}

/// <summary>A mod's enemy or animal, starting as one of the game's mob records (see <see cref="ModUnit"/>):
/// <code>
/// public sealed class FrostWolf : ModEnemy
/// {
///     public FrostWolf() : base("Frost Wolf", basedOn: "Wolf")
///     {
///         DisplayName = "Frost Wolf";
///         Sprite = "frost_wolf.png";
///         SetStat("HP", 90);
///         SetStat("Frost_Resistance", 50);
///         SpawnChance = 0.2;   // one wolf in five the game spawns is one of these
///     }
/// }
/// // In Load: context.UnitTypes.Add(new FrostWolf());
/// </code></summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public abstract class ModEnemy : ModUnit
{
    /// <summary>A type starting as <paramref name="basedOn"/>, a record in the game's mob table ("Wolf").</summary>
    protected ModEnemy(string key, string basedOn) : base(key, basedOn) { }

    /// <summary>How often one of the game's spawns of its <see cref="ModUnit.BasedOn"/> - a place filled, a group
    /// called in - is one of these instead (0, the default: never; 1: always). Units a place is built with and those
    /// loaded from a save stay what they were.</summary>
    public double SpawnChance
    {
        get => _spawnChance;
        protected set => _spawnChance = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : throw new ArgumentOutOfRangeException(nameof(value));
    }
    private double _spawnChance;
}

/// <summary>A mod's NPC: a person who stands about (and wanders) where they're made, starting as a village peasant of
/// the game's with one of its NPC records (<see cref="ModUnit.BasedOn"/>, by default "Generic NPC") - see
/// <see cref="ModUnit"/>. Give them things to say with a dialogue's topic
/// (<see cref="RegisteredDialogue.AddTopic(Func{Instance, bool}, Func{Instance, string}, Func{Instance, string?}?)"/>,
/// <c>appliesTo: npc => MyNpc.Is(npc)</c>).
/// <code>
/// public sealed class Hermit : ModNpc
/// {
///     public Hermit() : base("Hermit") { DisplayName = "Old Hermit"; Sprite = "hermit.png"; }
/// }
/// </code></summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public abstract class ModNpc : ModUnit
{
    /// <summary>An NPC type starting as a village peasant (<paramref name="female"/>: a woman) with the game's NPC
    /// record <paramref name="basedOn"/> (its stats: "Generic NPC", "RW NPC Club"...).</summary>
    protected ModNpc(string key, bool female = false, string basedOn = "Generic NPC") : base(key, basedOn)
        => Female = female;

    /// <summary>Whether they're a woman (the game's peasant woman: her look, her voice).</summary>
    public bool Female { get; }

    internal override string ObjectName => Female ? "o_npc_peasantfemale" : "o_npc_peasantmale";
}
