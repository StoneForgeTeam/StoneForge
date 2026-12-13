namespace StoneForge.Loader;

/// <summary>A mod's settings (<see cref="ModSettings"/>) on its page in the Mods window: under a Settings
/// header, each with the game's control for it - a checkbox, a slider, a dropdown, a text box - and a button
/// putting them all back to their defaults. Changed, they're set (saved, and the mod told) at once.
/// <para>Labels, tooltips and a choice's options that are keys in the mod's Localization files are shown translated,
/// in the language of the moment (the page is made again when it changes); any other text is shown as it is.</para></summary>
internal static class SettingsPage
{
    // Where a setting's control starts, right of its name; how wide it is (the game's Settings comboboxes',
    // a slider's bar a little shorter for its value beside it).
    private const double ControlX = 110, ControlWidth = 125, SliderWidth = 120, RowWidth = 280;

    // Its settings on the page (nothing if it has none to show - or isn't loaded, so none are declared).
    // reopen shows the page again (after a reset, with the defaults).
    internal static void Add(UIScrollArea page, string mod, Action reopen)
    {
        if (!ModSettings.ByMod.TryGetValue(mod, out var settings))
            return;
        var shown = settings.All.Where(s => s.Visible).ToList();
        if (shown.Count == 0)
            return;
        page.AddHeader(Localization.Get("settings.title"));
        var texts = ModContext.Find(mod)?.Localization;
        string T(string? text) => texts != null && !string.IsNullOrWhiteSpace(text) ? texts.GetTemplate(text) : text ?? "";
        string? Tip(string? text) => text == null ? null : T(text);
        foreach (var setting in shown)
        {
            switch (setting)
            {
                case ToggleSetting toggle:
                    page.AddCheckbox(T(toggle.Label), toggle.Value, Tip(toggle.Tooltip)).Changed += on => toggle.Value = on;
                    break;
                case SliderSetting slider:
                {
                    var row = Row(page, slider, T);
                    var control = row.Add(new UISlider(ControlX, 1, slider.Min, slider.Max, slider.Value, SliderWidth)
                    {
                        Step = slider.Step,
                        Format = slider.Format,
                        Tooltip = Tip(slider.Tooltip),
                    });
                    control.Changed += value => slider.Value = value;
                    break;
                }
                case ChoiceSetting choice:
                {
                    var row = Row(page, choice, T);
                    var control = row.Add(new UIDropdown(choice.Options.Select(T).ToList(), ControlX, 0, ControlWidth, choice.Value) { Tooltip = Tip(choice.Tooltip) });
                    control.Changed += index => choice.Value = index;
                    break;
                }
                case NumberSetting number:
                {
                    // (Digits only - and a minus, if it can be below 0. Typed past its Max, it's its Max; below its Min
                    // or empty - as one's typed - it's left as it was, and Enter shows what it is.)
                    var row = Row(page, number, T);
                    int digits = Math.Max(number.Min.ToString().Length, number.Max.ToString().Length);
                    var control = row.Add(new UITextBox(ControlX, 0, ControlWidth, number.Value.ToString())
                    {
                        MaxLength = digits,
                        Accepts = c => char.IsDigit(c) || (c == '-' && number.Min < 0),
                        Tooltip = Tip(number.Tooltip),
                    });
                    control.TextChanged += typed =>
                    {
                        if (!long.TryParse(typed, out long value))
                            return;
                        if (value > number.Max)
                        {
                            number.Value = number.Max;
                            control.Text = number.Max.ToString();
                        }
                        else if (value >= number.Min)
                            number.Value = (int)value;
                    };
                    control.Submitted += _ => control.Text = number.Value.ToString();
                    break;
                }
                case TextSetting text:
                {
                    var row = Row(page, text, T);
                    var control = row.Add(new UITextBox(ControlX, 0, ControlWidth, text.Value) { MaxLength = text.MaxLength, Tooltip = Tip(text.Tooltip) });
                    control.TextChanged += value => text.Value = value;
                    break;
                }
            }
        }
        var buttons = page.Add(new UIGroup(5, 0, RowWidth, 26));
        buttons.Add(new UIButton(Localization.Get("settings.reset"), 0, 0, onClick: () =>
        {
            settings.ResetAll();
            reopen();
        }) { Tooltip = Localization.Get("settings.reset_tooltip") });
    }

    // A row: the setting's name, its control right of it.
    private static UIGroup Row(UIScrollArea page, ModSetting setting, Func<string?, string> text)
    {
        var row = page.Add(new UIGroup(5, 0, RowWidth, 16) { Tooltip = setting.Tooltip == null ? null : text(setting.Tooltip) });
        row.Add(new UILabel(text(setting.Label), 0, 2, Draw.Muted));
        return row;
    }
}
