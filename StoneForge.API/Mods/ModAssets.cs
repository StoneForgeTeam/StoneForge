namespace StoneForge;

/// <summary>A mod's assets beyond a picture or a sound of its own (<see cref="ModContext.LoadSprite"/>,
/// <see cref="ModContext.LoadSound"/>): the game's own sprites replaced, its sounds by name, its fonts - all from the
/// mod's Assets folder, while the game runs (both branches, no repatch), and all put back or released when the mod is
/// switched off.
/// <para>By folder, with no code: every <c>Assets\Replace\Sprites\&lt;sprite&gt;.png</c> replaces the game's sprite of
/// that name as the mod loads (a strip of its frames side by side, as many as the game's has, its origin kept), and
/// every <c>Assets\Sounds\&lt;name&gt;.ogg</c> is <see cref="Sound"/>(name). Replacing the game's own sounds is done by
/// the patcher, from <c>Assets\Replace\Sounds\&lt;sound&gt;.ogg</c> (or .wav): the game's sounds are in its audio
/// group files, which only the patcher rewrites.</para></summary>
public sealed class ModAssets
{
    internal const string ReplaceSprites = "Replace/Sprites";
    internal const string ReplaceSounds = "Replace/Sounds";
    internal const string SoundsFolder = "Sounds";

    private readonly ModContext _context;
    private readonly Dictionary<string, int> _sounds = new(StringComparer.OrdinalIgnoreCase);

    internal ModAssets(ModContext context) => _context = context;

    /// <summary>Replaces one of the game's sprites (by its name: "s_inv_sword") with an image in the mod's Assets
    /// folder - a strip of <paramref name="frames"/> frames side by side (by default as many as the game's sprite has),
    /// with the game's origin unless <paramref name="xOrigin"/>/<paramref name="yOrigin"/> are given. Everything drawing
    /// it - objects, the game's UI - shows the new picture at once. The game's picture comes back when the mod is
    /// switched off (and, if another mod replaced it too, the order they were replaced in is unwound). The sprite's id,
    /// or -1 if the image is missing.</summary>
    public int ReplaceSprite(string gameSprite, string relativePath, int? frames = null, int? xOrigin = null, int? yOrigin = null)
    {
        string? full = AssetFile(relativePath, ".png");
        if (full == null)
            return -1;
        int sprite = GameSprite(gameSprite);
        int count = frames ?? Game.CallBuiltin("sprite_get_number", sprite).AsInt;
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1, nameof(frames));
        if (PngWidth(full) is int width && width % count != 0)
            throw new ArgumentException($"{relativePath} is {width} pixels wide: not a strip of {count} frame(s) of {gameSprite}.", nameof(relativePath));
        int x = xOrigin ?? Game.CallBuiltin("sprite_get_xoffset", sprite).AsInt;
        int y = yOrigin ?? Game.CallBuiltin("sprite_get_yoffset", sprite).AsInt;
        ModContent.ReplaceGameSprite(_context.Id, sprite, full, count, x, y);
        return sprite;
    }

    /// <summary>A sound in the mod's Assets\Sounds folder, by its file's name without ".ogg" ("click" for
    /// Sounds\click.ogg) - loaded the first time it's asked for, for the game's audio functions
    /// (<c>Gm.AudioPlaySound</c>). Released when the mod is switched off. -1 if there's no such file.</summary>
    public int Sound(string name)
    {
        if (_sounds.TryGetValue(name, out int known))
            return known;
        int id = _context.LoadSound(Path.Combine(SoundsFolder, name + ".ogg"));
        if (id >= 0)
            _sounds[name] = id;
        return id;
    }

    /// <summary>A font from a .ttf or .otf in the mod's Assets folder, at <paramref name="size"/> points, for the
    /// game's text drawing (<c>draw_set_font</c>). Glyphs <paramref name="firstChar"/> to <paramref name="lastChar"/>
    /// are made (Latin by default; widen it for other writing). Released when the mod is switched off. -1 if the file is
    /// missing.</summary>
    public int Font(string relativePath, int size, bool bold = false, bool italic = false, int firstChar = 32, int lastChar = 255)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        if (lastChar < firstChar)
            throw new ArgumentOutOfRangeException(nameof(lastChar));
        string? full = AssetFile(relativePath, ".ttf", ".otf");
        return full == null ? -1 : ModContent.LoadFont(_context.Id, full, size, bold, italic, firstChar, lastChar);
    }

    /// <summary>A pixel font from a strip of glyph images in the mod's Assets folder (as the game's own are made): one
    /// frame per character of <paramref name="glyphs"/>, in that order. Proportional: each glyph as wide as it's drawn;
    /// otherwise all as wide as the widest. Released when the mod is switched off. -1 if the image is missing.</summary>
    public int SpriteFont(string relativePath, string glyphs, bool proportional = true, int separation = 1)
    {
        if (string.IsNullOrEmpty(glyphs))
            throw new ArgumentException("A sprite font needs its glyphs.", nameof(glyphs));
        int sprite = _context.LoadSprite(relativePath, glyphs.Length);
        return sprite < 0 ? -1 : ModContent.LoadSpriteFont(_context.Id, sprite, glyphs, proportional, separation);
    }

    /// <summary>The game's sprites replaced from Assets\Replace\Sprites (each file named for the sprite it replaces),
    /// as the mod loads. One that names no sprite of the game's, or doesn't fit it, is logged and skipped.</summary>
    internal void ApplyReplacements()
    {
        if (_context.OptionalFiles is not { } files)
            return;
        string folder = Path.Combine(files.AssetsFolder, ReplaceSprites);
        if (!Directory.Exists(folder))
            return;
        int done = 0;
        foreach (string file in Directory.GetFiles(folder, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            try
            {
                ReplaceSprite(name, Path.Combine(ReplaceSprites, Path.GetFileName(file)));
                done++;
            }
            catch (Exception e) { _context.Log($"Replace\\Sprites\\{Path.GetFileName(file)}: {e.Message} - skipped"); }
        }
        if (done > 0)
            _context.Log($"Replaced {done} of the game's sprite(s)");
    }

    // A file in the mod's Assets folder, by its path there, of one of these kinds (null: it isn't there).
    private string? AssetFile(string relativePath, params string[] extensions)
    {
        var files = _context.Files;
        string full = files.Resolve(files.AssetPath(relativePath), write: false);
        if (!full.StartsWith(files.AssetsFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !extensions.Contains(Path.GetExtension(full), StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException($"Only {string.Join(" or ", extensions)} files in the mod's Assets folder");
        return File.Exists(full) ? full : null;
    }

    // One of the game's sprites, by name.
    private static int GameSprite(string name)
    {
        int index = Gm.AssetGetIndex(name);
        // (asset_sprite: 1.)
        if (index < 0 || Game.CallBuiltin("asset_get_type", name).AsInt != 1)
            throw new ArgumentException($"The game has no sprite named {name}.", nameof(name));
        return index;
    }

    // A PNG's width, from its header (null: not a PNG we can read).
    internal static int? PngWidth(string path)
    {
        Span<byte> header = stackalloc byte[24];
        using var stream = File.OpenRead(path);
        if (stream.Read(header) < 24 || header[1] != 'P' || header[2] != 'N' || header[3] != 'G')
            return null;
        return header[16] << 24 | header[17] << 16 | header[18] << 8 | header[19];
    }
}
