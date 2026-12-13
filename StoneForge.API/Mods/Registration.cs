namespace StoneForge;

// What a registration hands back: disposing it undoes it - once (disposing again does nothing).
internal sealed class Registration : IDisposable
{
    private Action? _undo;

    internal Registration(Action undo) => _undo = undo;

    public void Dispose()
    {
        var undo = _undo;
        _undo = null;
        undo?.Invoke();
    }

    // Several registrations as one: disposing it disposes each.
    internal static IDisposable Of(params IDisposable[] parts) => new Registration(() =>
    {
        foreach (var part in parts)
            part.Dispose();
    });

    internal static IDisposable Of(IEnumerable<IDisposable> parts) => Of(parts.ToArray());

    // A handler run every frame for a mod (its context's Frame), until disposed.
    internal static IDisposable Frame(ModContext context, Action handler)
    {
        Hooks.FrameHandlers.Add((context.Id, handler));
        return new Registration(() => Hooks.RemoveFrameHandler(context.Id, handler));
    }
}
