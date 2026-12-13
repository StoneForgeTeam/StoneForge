namespace StoneForge;

/// <summary>A button a mod added to the main menu or the Esc menu (<see cref="MainMenu"/>, <see cref="EscMenu"/>): what
/// it's known by - to put other buttons before or after it, change its text, or take it out (dispose it). A mod switched
/// off takes its buttons with it.</summary>
public sealed class MenuButton : IDisposable
{
    private readonly Action<MenuButton> _remove;
    private readonly Action _changed;
    private string _text;

    internal MenuButton(Type menu, int id, string mod, string text, Action onClick, Func<string>? textProvider,
        Action<MenuButton> remove, Action changed)
    {
        Menu = menu;
        Id = id;
        Mod = mod;
        _text = text;
        OnClick = onClick;
        TextProvider = textProvider;
        _remove = remove;
        _changed = changed;
    }

    // Which menu it's in (typeof(MainMenu), typeof(EscMenu)), its number there, its mod, and what it runs.
    internal Type Menu { get; }
    internal int Id { get; }
    internal string Mod { get; }
    internal Action OnClick { get; }
    // Its text's source, asked again as the mod's translations change (null: a fixed text).
    internal Func<string>? TextProvider { get; private set; }

    /// <summary>The text shown on it. Setting it shows the new text at once, and keeps it: a button added with
    /// translated text no longer follows the mod's translations.</summary>
    public string Text
    {
        get => _text;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            TextProvider = null;
            SetText(value);
        }
    }

    // Its text changed (by its translations, or set): the menu laid out again if it's different.
    internal bool SetText(string text)
    {
        if (text == _text)
            return false;
        _text = text;
        _changed();
        return true;
    }

    /// <summary>Takes the button out of its menu (doing it again does nothing).</summary>
    public void Dispose() => _remove(this);

    public override string ToString() => _text;
}
