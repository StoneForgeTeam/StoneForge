using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UndertaleModLib;
using UndertaleModLib.Models;

namespace StoneForge.Patcher;

/// <summary>The game's sounds C# mods replace: each enabled mod's Assets\Replace\Sounds\&lt;sound&gt;.ogg (or .wav),
/// named for the game's sound it replaces. The game keeps almost all of its sounds in its audio group files
/// (audiogroup1.dat...), which only the patcher can rewrite - so this is done here, from the preserved originals
/// (<see cref="SmlAudioFiles"/>), and undone the same way when the file or its mod goes.</summary>
internal sealed class ModSoundReplacements
{
    internal sealed record Replacement(string Sound, string File, string Mod, string Hash);

    // By the sound's name: the last mod (in folder order) wins.
    internal readonly Dictionary<string, Replacement> Sounds = new(StringComparer.Ordinal);

    internal bool Any => Sounds.Count > 0;

    internal string Fingerprint => Any
        ? "|sounds:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("\n", Sounds.Values.OrderBy(r => r.Sound, StringComparer.Ordinal).Select(r => r.Sound + "|" + r.Mod + "|" + r.Hash)))))
        : "";

    internal static ModSoundReplacements Read(GameFolder game)
    {
        var result = new ModSoundReplacements();
        var disabled = Disabled(Path.Combine(game.Dotnet, "mods.json"));
        foreach (var (folder, id, _) in ModSources.Mods(game.Mods))
        {
            if (disabled.Contains(id))
                continue;
            string replace = Path.Combine(folder, "Assets", "Replace", "Sounds");
            if (!Directory.Exists(replace))
                continue;
            foreach (string file in Directory.GetFiles(replace).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension is not (".ogg" or ".wav"))
                    continue;
                string sound = Path.GetFileNameWithoutExtension(file);
                if (result.Sounds.TryGetValue(sound, out var earlier))
                    PatcherConsole.Log($"  {sound}: replaced by both {earlier.Mod} and {id} - {id}'s is used");
                using var stream = File.OpenRead(file);
                result.Sounds[sound] = new(sound, Path.GetFullPath(file), id, Convert.ToHexString(SHA256.HashData(stream)));
            }
        }
        return result;
    }

    // The mods switched off in the Mods window (mods.json's Disabled list): theirs aren't put in the game.
    private static HashSet<string> Disabled(string config)
    {
        var disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(config))
            return disabled;
        using var document = JsonDocument.Parse(File.ReadAllText(config));
        if (document.RootElement.TryGetProperty("Disabled", out var values) && values.ValueKind == JsonValueKind.Array)
            foreach (var value in values.EnumerateArray())
                if (value.GetString() is { } id)
                    disabled.Add(id);
        return disabled;
    }

    /// <summary>The replacements put into the game's data: those in its default group into <paramref name="data"/>
    /// itself, the rest into their group files (through <paramref name="audio"/>, from the clean originals or what MSL
    /// made of them). A sound the game hasn't got, or one given in the other format - the game plays a compressed
    /// sound as Ogg Vorbis and an uncompressed one as WAV - is logged and skipped. How many were put in.</summary>
    internal int Apply(UndertaleData data, SmlAudioFiles audio)
    {
        int applied = 0;
        var byGroup = new Dictionary<int, List<(UndertaleSound Sound, Replacement With)>>();
        foreach (var replacement in Sounds.Values.OrderBy(r => r.Sound, StringComparer.Ordinal))
        {
            var sound = data.Sounds.ByName(replacement.Sound);
            if (sound == null)
            {
                PatcherConsole.Log($"  Replace\\Sounds\\{Path.GetFileName(replacement.File)} ({replacement.Mod}): the game has no sound {replacement.Sound} - skipped");
                continue;
            }
            bool ogg = Path.GetExtension(replacement.File).Equals(".ogg", StringComparison.OrdinalIgnoreCase);
            bool compressed = sound.Flags.HasFlag(UndertaleSound.AudioEntryFlags.IsCompressed);
            if (ogg != compressed)
            {
                PatcherConsole.Log($"  {replacement.Sound} ({replacement.Mod}): the game's is {(compressed ? "Ogg Vorbis" : "WAV")}, so its replacement must be {(compressed ? ".ogg" : ".wav")} - skipped");
                continue;
            }
            int group = sound.AudioGroup == null ? 0 : data.AudioGroups.IndexOf(sound.AudioGroup);
            if (group < 0 || sound.AudioID < 0)
            {
                PatcherConsole.Log($"  {replacement.Sound} ({replacement.Mod}): not an embedded sound (streamed from a file) - skipped");
                continue;
            }
            if (!byGroup.TryGetValue(group, out var list))
                byGroup[group] = list = new();
            list.Add((sound, replacement));
        }
        foreach (var (group, replacements) in byGroup.OrderBy(p => p.Key))
        {
            if (group == 0)
            {
                foreach (var (sound, with) in replacements)
                    if (Put(data.EmbeddedAudio, sound, with))
                        applied++;
                continue;
            }
            string name = $"audiogroup{group}.dat";
            applied += audio.Rewrite(name, groupData =>
            {
                int count = 0;
                foreach (var (sound, with) in replacements)
                    if (Put(groupData.EmbeddedAudio, sound, with))
                        count++;
                return count;
            });
        }
        return applied;
    }

    private static bool Put(IList<UndertaleEmbeddedAudio> audio, UndertaleSound sound, Replacement with)
    {
        if (sound.AudioID >= audio.Count)
        {
            PatcherConsole.Log($"  {with.Sound} ({with.Mod}): its audio isn't in its group - skipped");
            return false;
        }
        audio[sound.AudioID].Data = File.ReadAllBytes(with.File);
        return true;
    }
}
