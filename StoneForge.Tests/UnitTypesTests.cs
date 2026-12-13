using StoneForge;

public sealed class UnitTypesTests
{
    private sealed class Wolf : ModEnemy
    {
        public Wolf(string key = "Frost Wolf") : base(key, "Wolf")
        {
            DisplayName = "Frost Wolf";
            SetStat("HP", 90.5);
            SetStat("faction", "Animals");
            AddSkill("Lacerate");
            SpawnChance = 2;
        }
        public void Stat(string column, string value) => SetStat(column, value);
    }

    private sealed class Hermit : ModNpc
    {
        public Hermit() : base("Hermit", female: true) { }
    }

    [Fact]
    public void Types_keep_their_stats_skills_and_ids_and_clamp_their_spawn_chance()
    {
        var context = new ModContext("unit_types_test");
        try
        {
            var wolf = UnitTypes.Add(context, new Wolf());
            Assert.Equal("unit_types_test:Frost Wolf", wolf.Id);
            Assert.Equal("90.5", wolf.Stats["HP"]);
            Assert.Equal("Animals", wolf.Stats["faction"]);
            Assert.Equal(new[] { "Lacerate" }, wolf.Skills);
            Assert.Equal(1, wolf.SpawnChance);
            Assert.Null(wolf.ObjectName);
            Assert.Same(wolf, UnitTypes.Get<Wolf>());
            var hermit = UnitTypes.Add(context, new Hermit());
            Assert.Equal("o_npc_peasantfemale", hermit.ObjectName);
            Assert.Equal("Generic NPC", hermit.BasedOn);
            Assert.Throws<ArgumentException>(() => UnitTypes.Add(context, new Wolf()));
        }
        finally { UnitTypes.RemoveMod(context.Id); }
        Assert.DoesNotContain(UnitTypes.All, t => t.Id.StartsWith("unit_types_test:"));
    }

    [Fact]
    public void Values_that_would_break_the_mob_table_and_reserved_columns_are_refused()
    {
        var wolf = new Wolf();
        Assert.Throws<ArgumentException>(() => wolf.Stat("HP", "1;2"));
        Assert.Throws<ArgumentException>(() => wolf.Stat("name", "Other"));
        Assert.Throws<ArgumentException>(() => wolf.Stat("ID", "o_bear"));
        Assert.Throws<ArgumentException>(() => new Wolf("Bad;Key"));
        Assert.Throws<ArgumentException>(() => new Wolf(" "));
    }
}
