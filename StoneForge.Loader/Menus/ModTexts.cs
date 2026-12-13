namespace StoneForge.Loader;

/// <summary>A mod's name and description as the Mods window shows them: "mod.name" and "mod.description" from the mod's
/// own Localization\&lt;language&gt;.json, in the game's language (falling back as its translations do: the language's
/// parents, then en-US), or its mod.json's when it has none. Read from the folder, so a mod that isn't loaded - switched
/// off, or failed - is shown translated too. <see cref="Forget"/> reads the files again (as the window opens).</summary>
internal static class ModTexts
{
    internal const string NameKey = "mod.name", DescriptionKey = "mod.description";
    private const int MaxBytes = 1024 * 1024;
    private static readonly Dictionary<string, TextCatalog> Catalogs = new(StringComparer.OrdinalIgnoreCase);

    internal static void Forget() => Catalogs.Clear();

    internal static string Name(ModInfo mod) => Text(mod, NameKey, mod.Name);

    internal static string Description(ModInfo mod) => Text(mod, DescriptionKey, mod.Description);

    private static string Text(ModInfo mod, string key, string fallback)
    {
        if (mod.IsSml || string.IsNullOrEmpty(mod.Folder))
            return fallback;
        if (!Catalogs.TryGetValue(mod.Folder, out var catalog))
        {
            string folder = mod.Folder, name = mod.Name;
            Catalogs[folder] = catalog = new TextCatalog(locale => Read(folder, locale), message => Game.Log($"{name}: localization: {message}"));
        }
        string text = catalog.Template(Localization.Language, key);
        return text == key || string.IsNullOrWhiteSpace(text) ? fallback : text;
    }

    // (A language's file, or null: none, too big, or unreadable.)
    private static string? Read(string folder, string locale)
    {
        try
        {
            string path = Path.Combine(folder, "Localization", locale + ".json");
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > MaxBytes)
                return null;
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
