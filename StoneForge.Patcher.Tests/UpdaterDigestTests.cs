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
