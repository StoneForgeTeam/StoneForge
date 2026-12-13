using System.Text.Json;

namespace StoneForge;

// The records that keep mods' content the same from run to run (dotnet\mod_items.json, mod_units.json, mod_buffs.json).
// Written whole (beside it, then renamed over it), the last good one kept as .bak; read from the .bak if the file can't
// be, and an unreadable file set aside rather than written over - losing one loses those mods' things in saves.
internal static class RecordFile
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    internal static T Read<T>(string path) where T : new()
    {
        string name = Path.GetFileName(path);
        if (!File.Exists(path) && !File.Exists(path + ".bak"))
            return new T();
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? throw new InvalidDataException("it's empty");
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            string aside = path + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try { File.Move(path, aside); } catch (Exception) { }
            Game.Log($"{name} unreadable ({e.Message}): kept as {Path.GetFileName(aside)}" + (File.Exists(path + ".bak") ? ", using its backup" : ""));
        }
        try
        {
            if (File.Exists(path + ".bak"))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path + ".bak")) ?? new T();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Game.Log($"{name}'s backup unreadable too ({e.Message}): starting a new one");
        }
        return new T();
    }

    internal static void Write<T>(string path, T value)
    {
        try
        {
            string written = path + ".new";
            File.WriteAllText(written, JsonSerializer.Serialize(value, Indented));
            if (File.Exists(path))
                File.Copy(path, path + ".bak", overwrite: true);
            File.Move(written, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Game.Log($"couldn't write {Path.GetFileName(path)}: {e.Message}");
        }
    }
}
