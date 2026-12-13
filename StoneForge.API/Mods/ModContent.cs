namespace StoneForge;

// Every import is owned, including imports made before Load fails. Retired sprite IDs stay valid:
// game objects can retain them, so replace their pixels instead of deleting them underneath the game.
internal static class ModContent
{
    private sealed record SpriteKey(string Owner, string Path, int Frames, int X, int Y);
    private static readonly Dictionary<SpriteKey, int> Active = new();
    private static readonly Dictionary<SpriteKey, int> Retired = new();
    private static readonly Dictionary<string, List<int>> Sounds = new();
    private static readonly Dictionary<string, List<int>> Fonts = new();
    // The game's own sprites mods have replaced (ModAssets.ReplaceSprite): each, in the order they were replaced, with the
    // mod that did it and a copy of the picture it replaced - so switching any of them off puts back what was under it.
    private static readonly Dictionary<int, List<(string Owner, int Backup)>> Replaced = new();
    internal static int ReplacedSprites => Replaced.Count;
    private static string? _transparent;
    internal static int ActiveSprites => Active.Count;
    internal static int RetiredSprites => Retired.Count;

    internal static int LoadSprite(string owner, string path, int frames, int x, int y)
    {
        Game.EnsureGameThread();
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);
        var key = new SpriteKey(owner, path, frames, x, y);
        if (Active.TryGetValue(key, out int existing)) return existing;
        int id;
        if (Retired.TryGetValue(key, out id))
        {
            // Reuse only the same owner's asset, never let an old reference show another mod's picture.
            if (Game.CallBuiltinTrusted("sprite_exists", default, default, id).AsBool)
                Replace(id, path, frames, x, y);
            else
                id = Add(path, frames, x, y);
        }
        else id = Add(path, frames, x, y);
        if (id < 0) return -1;
        if (!Game.CallBuiltinTrusted("sprite_exists", default, default, id).AsBool)
            throw new GameCallException("sprite_add", $"could not load {Path.GetFileName(path)}");
        Active.Add(key, id);
        Retired.Remove(key);
        return id;
    }

    private static int Add(string path, int frames, int x, int y)
        => Game.CallBuiltinTrusted("sprite_add", default, default, path, frames, false, false, x, y).AsInt;

    internal static int LoadSound(string owner, string path)
    {
        Game.EnsureGameThread();
        int id = Game.CallBuiltinTrusted("audio_create_stream", default, default, path).AsInt;
        if (id >= 0)
        {
            if (!Sounds.TryGetValue(owner, out var sounds)) Sounds[owner] = sounds = new();
            sounds.Add(id);
        }
        return id;
    }

    internal static void ReplaceGameSprite(string owner, int sprite, string path, int frames, int x, int y)
    {
        Game.EnsureGameThread();
        if (!Game.CallBuiltinTrusted("sprite_exists", default, default, sprite).AsBool)
            throw new ArgumentException($"There's no sprite {sprite}.", nameof(sprite));
        if (!Replaced.TryGetValue(sprite, out var stack))
            Replaced[sprite] = stack = new();
        // (Its own again: replaced in place, over the copy it took the first time.)
        if (stack.Count == 0 || stack[^1].Owner != owner)
        {
            if (stack.Any(e => e.Owner == owner))
                throw new InvalidOperationException($"Sprite {sprite} was replaced by another mod after this one: switch that one off first.");
            int backup = Game.CallBuiltinTrusted("sprite_duplicate", default, default, sprite).AsInt;
            if (backup < 0)
                throw new GameCallException("sprite_duplicate", $"could not keep a copy of sprite {sprite}");
            stack.Add((owner, backup));
        }
        try { Replace(sprite, path, frames, x, y); }
        catch
        {
            if (stack[^1].Owner == owner)
                Unwind(sprite, stack, stack.Count - 1);
            throw;
        }
    }

    internal static int LoadFont(string owner, string path, int size, bool bold, bool italic, int first, int last)
        => Owned(owner, Game.CallBuiltinTrusted("font_add", default, default, path, size, bold, italic, first, last).AsInt);

    internal static int LoadSpriteFont(string owner, int sprite, string glyphs, bool proportional, int separation)
        => Owned(owner, Game.CallBuiltinTrusted("font_add_sprite_ext", default, default, sprite, glyphs, proportional, separation).AsInt);

    private static int Owned(string owner, int font)
    {
        Game.EnsureGameThread();
        if (font < 0)
            return -1;
        if (!Fonts.TryGetValue(owner, out var fonts))
            Fonts[owner] = fonts = new();
        fonts.Add(font);
        return font;
    }

    // A mod's replacement of a game sprite taken back (at its place in the sprite's stack): the top one's picture goes
    // back to what it replaced; one under another's has the one above it put back to what it replaced instead.
    private static void Unwind(int sprite, List<(string Owner, int Backup)> stack, int at)
    {
        var (_, backup) = stack[at];
        if (at == stack.Count - 1)
        {
            Game.CallBuiltinTrusted("sprite_assign", default, default, sprite, backup);
            Game.CallBuiltinTrusted("sprite_delete", default, default, backup);
        }
        else
        {
            Game.CallBuiltinTrusted("sprite_delete", default, default, stack[at + 1].Backup);
            stack[at + 1] = (stack[at + 1].Owner, backup);
        }
        stack.RemoveAt(at);
        if (stack.Count == 0)
            Replaced.Remove(sprite);
    }

    internal static void RemoveMod(string owner)
    {
        foreach (var (sprite, stack) in Replaced.ToArray())
        {
            int at = stack.FindIndex(e => e.Owner == owner);
            if (at < 0)
                continue;
            try { Unwind(sprite, stack, at); }
            catch (Exception e) { Game.Log($"[{owner}] Putting back sprite {sprite} failed: {e.Message}"); }
        }
        if (Fonts.Remove(owner, out var fonts))
            foreach (int font in fonts)
            {
                try { Game.CallBuiltinTrusted("font_delete", default, default, font); }
                catch (Exception e) { Game.Log($"[{owner}] Releasing font {font} failed: {e.Message}"); }
            }
        foreach (var pair in Active.Where(p => p.Key.Owner == owner).ToArray())
        {
            try
            {
                if (Game.CallBuiltinTrusted("sprite_exists", default, default, pair.Value).AsBool)
                    Replace(pair.Value, Transparent(), 1, 0, 0);
                Retired[pair.Key] = pair.Value;
                Active.Remove(pair.Key);
            }
            catch (Exception e) { Game.Log($"[{owner}] Retiring sprite {pair.Value} failed (kept for retry): {e.Message}"); }
        }
        if (!Sounds.TryGetValue(owner, out var sounds)) return;
        foreach (int id in sounds.ToArray())
        {
            try
            {
                Game.CallBuiltinTrusted("audio_stop_sound", default, default, id);
                Game.CallBuiltinTrusted("audio_destroy_stream", default, default, id);
                sounds.Remove(id);
            }
            catch (Exception e) { Game.Log($"[{owner}] Releasing sound {id} failed (kept for retry): {e.Message}"); }
        }
        if (sounds.Count == 0) Sounds.Remove(owner);
    }

    private static string Transparent()
    {
        if (_transparent != null) return _transparent;
        string path = Path.Combine(Path.GetDirectoryName(typeof(ModContent).Assembly.Location)!, "transparent.png");
        File.WriteAllBytes(path, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII="));
        return _transparent = path;
    }

    private static void Replace(int id, string path, int frames, int x, int y)
    {
        var result = Game.CallBuiltinTrusted("sprite_replace", default, default, id, path, frames, false, false, x, y);
        if (result.Kind == GmKind.Real && result.AsReal < 0)
            throw new GameCallException("sprite_replace", $"could not load {Path.GetFileName(path)} into sprite {id}");
    }
}
