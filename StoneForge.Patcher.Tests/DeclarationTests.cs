using StoneForge.Patcher;

// The consumables and skills the patcher gives game objects: read from the mods' source, named by their mod's ID.
public class DeclarationTests
{
    [Fact]
    public void Declared_keys_carry_their_mods_ID_and_folders_without_a_manifest_are_skipped()
    {
        string mods = Path.Combine(Path.GetTempPath(), "StoneForgeDeclarations-" + Guid.NewGuid().ToString("N"));
        try
        {
            Mod(mods, "Tonics", """{ "id": "tonics", "name": "Tonics", "version": "1" }""",
                "class Tonic : Consumable { public Tonic() : base(\"my_tonic\", \"wine\") { } }");
            Mod(mods, "MoreTonics", """{ "id": "more_tonics", "name": "More Tonics", "version": "1" }""",
                "class Tonic : Wine { public Tonic() : base(\"my_tonic\") { } }");
            Mod(mods, "NoManifest", null, "class Bolt : ModSkill { public Bolt() : base(\"bolt\", \"jolt\") { } }");
            var declared = ModClassDeclaration.Declared(mods);
            Assert.Equal(new[] { "more_tonics__my_tonic", "tonics__my_tonic" }, declared.Select(d => d.Key).OrderBy(k => k));
            Assert.Equal("wine", declared.Single(d => d.Key == "tonics__my_tonic").BasedOn);
        }
        finally { Directory.Delete(mods, true); }
    }

    [Fact]
    public void A_passive_is_declared_by_its_key_alone()
    {
        string mods = Path.Combine(Path.GetTempPath(), "StoneForgeDeclarations-" + Guid.NewGuid().ToString("N"));
        try
        {
            Mod(mods, "Storm", """{ "id": "storm", "name": "Storm", "version": "1" }""",
                "class Charge : ModPassive { public Charge() : base(\"static_charge\") { } }");
            var passive = Assert.Single(ModClassDeclaration.Declared(mods));
            Assert.Equal(("storm__static_charge", "ModPassive", (string?)null), (passive.Key, passive.BaseType, passive.BasedOn));
        }
        finally { Directory.Delete(mods, true); }
    }

    [Fact]
    public void An_object_is_declared_with_its_parent()
    {
        string mods = Path.Combine(Path.GetTempPath(), "StoneForgeDeclarations-" + Guid.NewGuid().ToString("N"));
        try
        {
            Mod(mods, "Mp", """{ "id": "mp", "name": "MP", "version": "1" }""",
                "class Ghost : GameObject { public Ghost() : base(\"ghost\", parent: \"o_enemy\") { } }");
            var obj = Assert.Single(ModClassDeclaration.Declared(mods));
            Assert.Equal(("mp__ghost", "GameObject", (string?)"o_enemy"), (obj.Key, obj.BaseType, obj.BasedOn));
        }
        finally { Directory.Delete(mods, true); }
    }

    [Fact]
    public void A_skill_and_a_consumable_can_share_a_key()
    {
        string mods = Path.Combine(Path.GetTempPath(), "StoneForgeDeclarations-" + Guid.NewGuid().ToString("N"));
        string known = Path.Combine(mods, "known.txt");
        try
        {
            Mod(mods, "Fire", """{ "id": "fire", "name": "Fire", "version": "1" }""",
                "class Ball : ChainLightning { public Ball() : base(\"fireball\") { } }\n"
                + "class Scroll : Consumable { public Scroll() : base(\"fireball\", \"scroll_fire\") { } }\n"
                + "class Ghost : GameObject { public Ghost() : base(\"fireball\", \"o_enemy\") { } }\n"
                + "class Sword : Weapon { public Sword() : base(\"fireball\", \"Sword\") { } }\n"
                + "class Win : UIWindow { public Win() : base(\"fireball\") { } }\n"
                + "class Ale : Wine { public Ale() : base(\"ale\") { } }\n"
                + "class Zap : ModSkill { public Zap() : base(\"zap\", \"jolt\") { } }");
            var declared = ModClassDeclaration.Declared(mods);
            File.WriteAllLines(known, new[] { "old__gone|Consumable|wine", "fire__fireball|Consumable|wine", "fire__ale|Beer|" });
            Assert.Equal(new[] { "fire__ale|Wine|", "fire__ale|Beer|", "fire__fireball|Consumable|scroll_fire", "old__gone|Consumable|wine" },
                ModClassDeclaration.WithKnown(declared, known, "consumable").Select(d => d.ToString()));
            File.WriteAllLines(known, new[] { "fire__zap|ModSkill|jolt", "fire__old|Jolt|" });
            Assert.Equal(new[] { "fire__ale|Wine|", "fire__fireball|ChainLightning|", "fire__old|Jolt|", "fire__zap|ModSkill|jolt" },
                ModClassDeclaration.WithKnown(declared, known, "skill").Select(d => d.ToString()));
            File.Delete(known);
            Assert.Equal(new[] { "fire__fireball|GameObject|o_enemy" },
                ModClassDeclaration.WithKnown(declared, known, "object").Select(d => d.ToString()));
        }
        finally { Directory.Delete(mods, true); }
    }

    [Theory]
    [InlineData("ModSkill", "skill")]
    [InlineData("ModPassive", "skill")]
    [InlineData("GameObject", "object")]
    [InlineData("Consumable", "consumable")]
    [InlineData("Wine", "class")]
    [InlineData("ChainLightning", "class")]
    [InlineData("UIntegrity", "class")]
    [InlineData("Weapon", null)]
    [InlineData("ModBuff", null)]
    [InlineData("ModNpc", null)]
    [InlineData("UIWindow", null)]
    public void Kinds(string baseType, string? kind) => Assert.Equal(kind, ModClassDeclaration.KindOf(baseType));

    [Fact]
    public void Remembered_ones_not_made_this_time_stay_known()
    {
        string known = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(known, new[] { "a__gone_base|Consumable|removed_in_update", "a__tonic|Consumable|wine" });
            ModClassDeclaration.Remember(known, new List<ModClassDeclaration> { new("a__tonic", "Consumable", "beer"), new("b__new", "Wine", null) });
            Assert.Equal(new[] { "a__gone_base|Consumable|removed_in_update", "a__tonic|Consumable|beer", "b__new|Wine|" }, File.ReadAllLines(known));
        }
        finally { File.Delete(known); }
    }

    private static void Mod(string mods, string folder, string? manifest, string source)
    {
        string dir = Path.Combine(mods, folder);
        Directory.CreateDirectory(dir);
        if (manifest != null)
            File.WriteAllText(Path.Combine(dir, "mod.json"), manifest);
        File.WriteAllText(Path.Combine(dir, "Mod.cs"), source);
    }
}
