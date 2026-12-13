using StoneForge;
using Xunit;

public class BuiltinPolicyTests
{
    [Theory]
    [InlineData("file_text_open_write")]
    [InlineData("ds_map_secure_save")]
    [InlineData("ds_map_secure_load")]
    [InlineData("DS_MAP_SECURE_SAVE")]
    [InlineData("http_get")]
    public void Builtins_that_reach_outside_the_game_are_refused(string name)
        => Assert.False(BuiltinPolicy.Allowed(name, out _));

    [Theory]
    [InlineData("ds_map_create")]
    [InlineData("ds_map_write")]
    [InlineData("instance_exists")]
    public void Builtins_inside_the_game_are_allowed(string name)
        => Assert.True(BuiltinPolicy.Allowed(name, out _));
}
