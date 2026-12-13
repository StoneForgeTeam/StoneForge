using System.Collections.Concurrent;
using System.Net.Http;

namespace StoneForge;

/// <summary>What a web request got: its HTTP status (0 if it never got an answer), the body as text, and why it failed
/// (null if it got an answer).</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed record WebResponse(int Status, string Body, string? Error)
{
    /// <summary>Whether it got an answer with a 2xx status.</summary>
    public bool Ok => Error == null && Status is >= 200 and < 300;
}

/// <summary>Web requests for a mod with the "network" permission (mod.json <c>"permissions": ["network"]</c>, allowed by
/// the player): fetched in the background - the game doesn't wait - with what came back given to
/// <c>done</c> on the game's thread, at the start of a frame, as any of the mod's handlers (its errors caught and shown
/// as theirs). http and https only, 30 seconds at most, answers up to 8 MB. A request still under way when the mod is
/// switched off is dropped.</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class ModWeb
{
    internal const string Permission = "network";
    private const int MaxBytes = 8 * 1024 * 1024;

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxBytes };
    // Answers waiting for the game's thread: the mod, and the call with its answer.
    private static readonly ConcurrentQueue<(string Mod, ModContext Sender, Action Done)> Answered = new();

    private readonly ModContext _context;

    internal ModWeb(ModContext context) => _context = context;

    /// <summary>GETs <paramref name="url"/>; <paramref name="done"/> gets what came back.</summary>
    public void Get(string url, Action<WebResponse> done)
        => Send(new HttpRequestMessage(HttpMethod.Get, Checked(url)), done);

    /// <summary>POSTs <paramref name="body"/> (of <paramref name="contentType"/>: JSON unless said) to <paramref name="url"/>;
    /// <paramref name="done"/> gets what came back.</summary>
    public void Post(string url, string body, Action<WebResponse> done, string contentType = "application/json")
        => Send(new HttpRequestMessage(HttpMethod.Post, Checked(url)) { Content = new StringContent(body, System.Text.Encoding.UTF8, contentType) }, done);

    private Uri Checked(string url)
    {
        if (!_context.Manifest.Has(Permission))
            throw new UnauthorizedAccessException($"{_context.Name} has no \"network\" permission (mod.json \"permissions\": [\"network\"])");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new ArgumentException("Only http and https addresses: " + url, nameof(url));
        return uri;
    }

    private void Send(HttpRequestMessage request, Action<WebResponse> done)
    {
        ArgumentNullException.ThrowIfNull(done);
        string mod = _context.Id;
        var sender = _context;
        _ = Task.Run(async () =>
        {
            WebResponse response;
            try
            {
                using (request)
                using (var answer = await Client.SendAsync(request).ConfigureAwait(false))
                    response = new WebResponse((int)answer.StatusCode, await answer.Content.ReadAsStringAsync().ConfigureAwait(false), null);
            }
            catch (Exception e) { response = new WebResponse(0, "", e is TaskCanceledException ? "timed out" : e.Message); }
            Answered.Enqueue((mod, sender, () => done(response)));
        });
    }

    // The loader's, each frame: answers handed to their mods (those still running), on the game's thread.
    internal static void Pump()
    {
        while (Answered.TryDequeue(out var answered))
            // (Only the context that asked: not after its mod's switched off, nor to its reloaded copy.)
            if (ReferenceEquals(ModContext.Find(answered.Mod), answered.Sender))
                Hooks.Invoke(answered.Mod, "web request (done)", () => { answered.Done(); return true; });
    }
}

/// <summary>The system clipboard's text, for a mod with the "clipboard" permission (mod.json
/// <c>"permissions": ["clipboard"]</c>, allowed by the player).</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class ModClipboard
{
    internal const string Permission = "clipboard";
    private readonly ModContext _context;

    internal ModClipboard(ModContext context) => _context = context;

    /// <summary>The clipboard's text ("" if there's none); setting it puts text there.</summary>
    public string Text
    {
        get
        {
            Check();
            return Game.CallBuiltinTrusted("clipboard_has_text", default, default).AsBool
                ? Game.CallBuiltinTrusted("clipboard_get_text", default, default).AsString : "";
        }
        set
        {
            Check();
            Game.CallBuiltinTrusted("clipboard_set_text", default, default, value ?? "");
        }
    }

    private void Check()
    {
        if (!_context.Manifest.Has(Permission))
            throw new UnauthorizedAccessException($"{_context.Name} has no \"clipboard\" permission (mod.json \"permissions\": [\"clipboard\"])");
    }
}
