using StoneForge.Patcher;

// An update is installed only when the download matches the SHA-256 GitHub lists for it.
public class UpdaterDigestTests
{
    [Theory]
    [InlineData("sha256:8326976F913BDB246917E4CF4B0DB60A09D7A231D7898944C005422499867B6B", "8326976f913bdb246917e4cf4b0db60a09d7a231d7898944c005422499867b6b")]
    [InlineData("SHA256:8326976f913bdb246917e4cf4b0db60a09d7a231d7898944c005422499867b6b", "8326976f913bdb246917e4cf4b0db60a09d7a231d7898944c005422499867b6b")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("sha1:da39a3ee5e6b4b0d3255bfef95601890afd80709", null)]
    [InlineData("sha256:1234", null)]
    [InlineData("sha256:zz26976f913bdb246917e4cf4b0db60a09d7a231d7898944c005422499867b6b", null)]
    public void Reads_the_digest(string? digest, string? expected) => Assert.Equal(expected, Updater.ExpectedSha256(digest));

    [Fact]
    public void Hashes_the_file()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "abc");
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Updater.Sha256Of(file));
        }
        finally { File.Delete(file); }
    }
}

public class UpdaterPolicyTests
{
    [Theory]
    [InlineData("1.0.0", "1.0.1", true)]
    [InlineData("1.0.0", "1.4.2", true)]
    [InlineData("1.9.0", "2.0.0", false)]
    [InlineData("1.2.0", "1.1.0", false)]
    [InlineData("0.9.12", "0.9.13", true)]
    [InlineData("0.9.18", "0.10.0", false)]
    [InlineData("0.9.18", "1.0.0", false)]
    public void Installs_within_the_major_version_from_1_0(string installed, string latest, bool installs)
        => Assert.Equal(installs, Updater.AutoInstalls(Version.Parse(installed), Version.Parse(latest)));
}

public class UpdaterPreReleaseTests
{
    [Theory]
    [InlineData("1.0.0", true, "1.0.0", true)]
    [InlineData("1.0.0", false, "1.0.0", false)]
    [InlineData("1.0.0", true, "1.0.1", true)]
    [InlineData("1.0.1", true, "1.0.0", false)]
    public void A_pre_release_updates_to_its_release(string installed, bool pre, string latest, bool newer)
        => Assert.Equal(newer, Updater.IsNewer(Version.Parse(installed), pre, Version.Parse(latest)));
}
