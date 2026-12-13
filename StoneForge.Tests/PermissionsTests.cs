using StoneForge;

public class PermissionsTests
{
    private const string Base = "\"id\": \"pmod\", \"name\": \"P\", \"version\": \"1.0\"";

    private static ModManifest Manifest(string extra = "")
        => new(ModIdentity.ParseManifest("{" + Base + (extra.Length > 0 ? ", " + extra : "") + "}"));

    [Fact]
    public void Permissions_are_read_and_make_the_mod_need_allowing()
    {
        var manifest = Manifest("\"permissions\": [\"network\", \"browser\"]");
        Assert.Equal(new[] { "network", "browser" }, manifest.Permissions);
        Assert.True(manifest.NeedsAllowing);
        Assert.True(manifest.Has("network"));
        Assert.False(manifest.Has("clipboard"));
    }

    [Fact]
    public void A_plain_mod_has_none_and_needs_no_allowing()
    {
        var manifest = Manifest();
        Assert.Empty(manifest.Permissions);
        Assert.False(manifest.NeedsAllowing);
        Assert.False(manifest.Has("network"));
    }

    [Fact]
    public void A_trusted_mod_has_every_permission()
        => Assert.True(Manifest("\"trusted\": true").Has("clipboard"));

    [Theory]
    [InlineData("\"permissions\": [\"files\"]")]
    [InlineData("\"permissions\": [\"network\", \"network\"]")]
    [InlineData("\"permissions\": \"network\"")]
    [InlineData("\"permissions\": [3]")]
    public void Unknown_repeated_or_malformed_permissions_are_refused(string extra)
        => Assert.Throws<InvalidDataException>(() => Manifest(extra));

    [Fact]
    public void Web_requests_need_the_network_permission()
    {
        var context = new ModContext(Manifest());
        Assert.Throws<UnauthorizedAccessException>(() => context.Web.Get("https://example.com", _ => { }));
    }

    [Fact]
    public void Only_web_addresses_are_fetched()
    {
        var context = new ModContext(Manifest("\"permissions\": [\"network\"]"));
        Assert.Throws<ArgumentException>(() => context.Web.Get("file:///C:/Windows/win.ini", _ => { }));
    }

    [Fact]
    public void Opening_a_page_needs_the_browser_permission()
        => Assert.Throws<UnauthorizedAccessException>(() => new ModContext(Manifest()).OpenUrl("https://example.com"));

    [Fact]
    public void A_response_is_ok_only_with_a_2xx_answer()
    {
        Assert.True(new WebResponse(204, "", null).Ok);
        Assert.False(new WebResponse(404, "", null).Ok);
        Assert.False(new WebResponse(0, "", "timed out").Ok);
    }
}
