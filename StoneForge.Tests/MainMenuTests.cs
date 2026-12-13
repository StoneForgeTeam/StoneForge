using StoneForge;

// The main menu's layout: what mods' calls make of the game's four buttons (laid out without the game).
[Collection("MainMenu")]
public class MainMenuTests : IDisposable
{
    private static readonly ModContext A = new("moda"), B = new("modb");

    public MainMenuTests() => MainMenu.ResetForTests();
    public void Dispose() => MainMenu.ResetForTests();

    private static void Nothing() { }

    [Fact]
    public void Untouched_it_is_the_games()
        => Assert.Equal(new[] { "Play", "Settings", "Credits", "Exit" }, MainMenu.Describe());

    [Fact]
    public void AddButton_goes_above_Exit()
    {
        MainMenu.AddButton(A, "Mods+", Nothing);
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Mods+", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void A_buttons_text_is_changed_by_its_handle_in_place_and_others_alike_stay()
    {
        var mods = MainMenu.AddButton(A, "Mods", Nothing);
        MainMenu.AddButton(B, "Mods", Nothing);
        mods.Text = "Modifications";
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Modifications", "Mods", "Exit" }, MainMenu.Describe());
        mods.Text = "Modifications";
        Assert.Equal(6, MainMenu.Describe().Count);
    }

    [Fact]
    public void A_translated_button_follows_its_translations_until_its_text_is_set()
    {
        string text = "Mods";
        var mods = MainMenu.AddButton(A, () => text, Nothing);
        text = "Modifications";
        MainMenu.RefreshLocalizedButtons(A.Id);
        Assert.Equal("Modifications", mods.Text);
        mods.Text = "Fixed";
        text = "Other";
        MainMenu.RefreshLocalizedButtons(A.Id);
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Fixed", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void Before_and_after_a_game_button()
    {
        MainMenu.AddBefore(A, VanillaButton.Play, "Multiplayer", Nothing);
        MainMenu.AddAfter(A, VanillaButton.Settings, () => "Mods", Nothing);
        Assert.Equal(new[] { "Multiplayer", "Play", "Settings", "Mods", "Credits", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void Anchors_on_another_mods_button_by_its_handle_not_its_text()
    {
        var multiplayer = MainMenu.AddAfter(A, VanillaButton.Play, "Multiplayer", Nothing);
        MainMenu.AddAfter(B, multiplayer, "Lobby", Nothing);
        MainMenu.AddBefore(B, multiplayer, VanillaButton.Credits);
        // (The same text from another mod is another button.)
        MainMenu.AddButton(B, "Multiplayer", Nothing);
        Assert.Equal(new[] { "Play", "Credits", "Multiplayer", "Lobby", "Settings", "Multiplayer", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void An_anchor_taken_out_falls_back_above_Exit()
    {
        var lobby = MainMenu.AddBefore(B, VanillaButton.Exit, "Lobby", Nothing);
        MainMenu.AddAfter(A, lobby, "Chat", Nothing);
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Lobby", "Chat", "Exit" }, MainMenu.Describe());
        lobby.Dispose();
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Chat", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void A_missing_anchor_falls_back_above_Exit()
    {
        MainMenu.AddBefore(A, VanillaButton.Continue, "X", Nothing);
        Assert.Equal(new[] { "Play", "Settings", "Credits", "X", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void A_handle_from_the_Esc_menu_isnt_an_anchor_here()
    {
        try
        {
            var players = EscMenu.AddButton(A, "Players", Nothing);
            Assert.Throws<ArgumentException>(() => MainMenu.AddAfter(A, players, "X", Nothing));
        }
        finally { EscMenu.ResetForTests(); }
    }

    [Fact]
    public void A_button_is_removed_by_name_and_put_back_by_adding_it()
    {
        MainMenu.RemoveButton(A, VanillaButton.Credits);
        Assert.Equal(new[] { "Play", "Settings", "Exit" }, MainMenu.Describe());
        MainMenu.AddButton(B, VanillaButton.Credits);
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void A_mods_button_is_taken_out_by_its_handle_only()
    {
        var mine = MainMenu.AddButton(A, "Lobby", Nothing);
        MainMenu.AddButton(B, "Lobby", Nothing);
        mine.Dispose();
        mine.Dispose();
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Lobby", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void Clear_empties_it_and_the_games_buttons_are_added_like_any()
    {
        MainMenu.AddButton(A, "Old", Nothing);
        MainMenu.AddButton(B, "Theirs", Nothing);
        MainMenu.ClearButtons(A);
        MainMenu.AddButton(A, VanillaButton.Play);
        MainMenu.AddButton(A, "Multiplayer", Nothing);
        MainMenu.AddButton(A, VanillaButton.Exit);
        MainMenu.AddBefore(A, VanillaButton.Exit, VanillaButton.Settings);
        MainMenu.AddAfter(A, VanillaButton.Play, VanillaButton.Credits);
        Assert.Equal(new[] { "Play", "Credits", "Multiplayer", "Settings", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void Restore_puts_back_the_menu_as_the_mods_loaded_it()
    {
        MainMenu.BeginLoad();
        MainMenu.AddAfter(A, VanillaButton.Play, "Test1", Nothing);
        MainMenu.EndLoad();
        // (Later - a click: cleared, the game's Play put back.)
        MainMenu.ClearButtons(A);
        MainMenu.AddButton(A, VanillaButton.Play);
        Assert.Equal(new[] { "Play" }, MainMenu.Describe());
        MainMenu.RestoreButtons(B);
        Assert.Equal(new[] { "Play", "Test1", "Settings", "Credits", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void A_mod_switched_off_takes_what_it_did_with_it()
    {
        MainMenu.ClearButtons(A);
        MainMenu.AddButton(A, "Only", Nothing);
        MainMenu.AddButton(B, "Theirs", Nothing);
        MainMenu.RemoveMod("moda");
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Theirs", "Exit" }, MainMenu.Describe());
    }

    [Fact]
    public void Back_goes_back_one_menu()
    {
        MainMenu.BeginLoad();
        MainMenu.AddButton(A, "Example Button", Nothing);
        MainMenu.EndLoad();
        MainMenu.ClearButtons(A);
        MainMenu.AddButton(A, VanillaButton.Play);
        MainMenu.AddButton(A, "Play Options", Nothing);
        MainMenu.AddButton(A, VanillaButton.Back);
        MainMenu.ClearButtons(A);
        MainMenu.AddButton(A, VanillaButton.NewGame);
        MainMenu.AddButton(A, VanillaButton.Back);
        Assert.True(MainMenu.UndoLastClear());
        Assert.Equal(new[] { "Play", "Play Options", "Back" }, MainMenu.Describe());
        Assert.True(MainMenu.UndoLastClear());
        Assert.Equal(new[] { "Play", "Settings", "Credits", "Example Button", "Exit" }, MainMenu.Describe());
        // (At the menu as it started: nothing to undo.)
        Assert.False(MainMenu.UndoLastClear());
    }

    [Theory]
    [InlineData(VanillaButton.NewGame)]
    [InlineData(VanillaButton.LoadGame)]
    [InlineData(VanillaButton.Continue)]
    public void The_play_screens_buttons_are_anchors_too(VanillaButton which)
    {
        MainMenu.ClearButtons(A);
        MainMenu.AddButton(A, which);
        MainMenu.AddBefore(A, which, "Mine", Nothing);
        Assert.Equal(new[] { "Mine", which.ToString() }, MainMenu.Describe());
    }

    [Fact]
    public void Only_the_games_buttons_are_game_buttons()
        => Assert.Throws<ArgumentOutOfRangeException>(() => MainMenu.AddButton(A, (VanillaButton)9));
}
