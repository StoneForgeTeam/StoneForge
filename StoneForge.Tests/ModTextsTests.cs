using System.Text.Json;
using System.Text.RegularExpressions;
using StoneForge;
using StoneForge.Loader;

[Collection("MainMenu")]
public sealed class ModTextsTests
{
    private static ModInfo Mod(string folder) => new("texts_test", "Plain Name", "Plain description", "", "1.0", true, folder);

    [Fact]
    public void A_mods_name_and_description_come_from_its_localization_in_the_games_language()
    {
        string folder = Path.Combine(Path.GetTempPath(), "sf-modtexts-" + Guid.NewGuid().ToString("N"));
        string previous = Localization.Language;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "Localization"));
            File.WriteAllText(Path.Combine(folder, "Localization", "en-US.json"), "{\"mod.name\":\"English Name\"}");
            File.WriteAllText(Path.Combine(folder, "Localization", "de-DE.json"), "{\"mod.name\":\"Deutscher Name\",\"mod.description\":\"Beschreibung\"}");
            var mod = Mod(folder);
            ModTexts.Forget();
            Localization.SetLanguage("de-DE");
            Assert.Equal("Deutscher Name", ModTexts.Name(mod));
            Assert.Equal("Beschreibung", ModTexts.Description(mod));
            // (No French file: English's name; no English description: mod.json's.)
            Localization.SetLanguage("fr-FR");
            Assert.Equal("English Name", ModTexts.Name(mod));
            Assert.Equal("Plain description", ModTexts.Description(mod));
        }
        finally
        {
            Localization.SetLanguage(previous);
            ModTexts.Forget();
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Without_localization_or_for_msl_packages_mod_json_is_used()
    {
        ModTexts.Forget();
        var missing = Mod(Path.Combine(Path.GetTempPath(), "sf-modtexts-none-" + Guid.NewGuid().ToString("N")));
        Assert.Equal("Plain Name", ModTexts.Name(missing));
        Assert.Equal("Plain description", ModTexts.Description(missing));
        Assert.Equal("Plain Name", ModTexts.Name(missing with { IsSml = true }));
    }

    // StoneForge's own UI in every language it ships: each file has English's keys and no others, and each text has the
    // same placeholders as English's - a mismatched one is dropped for English when the game loads it.
    [Fact]
    public void Built_in_translations_have_every_key_and_matching_placeholders()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "StoneForge.API", "Localization");
        var english = Read(Path.Combine(folder, "en-US.json"));
        var files = Directory.GetFiles(folder, "*.json").Where(f => Path.GetFileName(f) != "en-US.json").ToList();
        Assert.NotEmpty(files);
        foreach (string file in files)
        {
            var texts = Read(file);
            string name = Path.GetFileName(file);
            Assert.True(english.Keys.ToHashSet().SetEquals(texts.Keys), $"{name}: keys differ from en-US.json: "
                + string.Join(", ", english.Keys.Except(texts.Keys).Select(k => "-" + k).Concat(texts.Keys.Except(english.Keys).Select(k => "+" + k))));
            foreach (var (key, text) in texts)
                Assert.True(Placeholders(english[key]).SetEquals(Placeholders(text)), $"{name}: {key}'s placeholders differ from English");
        }
    }

    private static Dictionary<string, string> Read(string path)
        => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;

    private static HashSet<string> Placeholders(string text)
        => Regex.Matches(text.Replace("{{", "").Replace("}}", ""), @"\{(\d+)").Select(m => m.Groups[1].Value).ToHashSet();
}
