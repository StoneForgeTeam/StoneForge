namespace StoneForge;

/// <summary>Registers a synchronous static void method as a selectable dialogue action, named modid:key.
/// The method takes no arguments, or one <see cref="DialogOptionContext"/>.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class DialogOptionAttribute : Attribute
{
    public DialogOptionAttribute(string key) { ModIdentity.CheckKey(key, "dialogue action"); Key = key; }
    public string Key { get; }
    public string? TextKey { get; set; }
}

/// <summary>The mod and native NPC conversation whose code option the player selected.</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class DialogOptionContext
{
    internal DialogOptionContext(ModContext mod, string id, Instance speaker, Instance panel)
    { Mod = mod; Id = id; Speaker = speaker.Persist(); Panel = panel.Persist(); }
    public ModContext Mod { get; }
    public string Id { get; }
    public Instance Speaker { get; }
    public Instance Panel { get; }
    public Instance Player => StoneForge.Player.Instance;
    /// <summary>Opens a registered conversation in this NPC's existing dialogue window.</summary>
    public DialogueConversation? Open(RegisteredDialogue dialogue, string? node = null) => dialogue.StartOnPanel(Speaker, Panel, node);
    /// <summary>The active conversation owned by this mod in this NPC's window, if any.</summary>
    public DialogueConversation? Conversation => Dialogues.Active is { } active && active.Dialogue.Context == Mod &&
        active.Speaker.Equals(Speaker) && active.Native is { OwnsPanel: true } native && native.Panel.Equals(Panel) ? active : null;
}
