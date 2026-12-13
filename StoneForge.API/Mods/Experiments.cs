namespace StoneForge;

// Experimental APIs: [Experimental(Experiments.Id, UrlFormat = Experiments.Url)]. Using one is an error in an editor until
// the mod opts in (<NoWarn>SF0001</NoWarn>); the game compiles mods with it allowed. They can change in a minor release.
internal static class Experiments
{
    internal const string Id = "SF0001";
    internal const string Url = "https://github.com/StoneForgeTeam/StoneForgeDocs/blob/main/docs/modding/compatibility.md";
}
