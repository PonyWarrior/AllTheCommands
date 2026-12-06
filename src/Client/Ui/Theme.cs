namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// The window's palette, in the colour expressions native labels and tooltips take. Muted, Path of Exile-like: charcoal
/// panels, bronze borders, antique gold headings, a dark red accent. The static parts live in the .ui files with the
/// same values; this is for what is coloured at runtime.
/// </summary>
public static class Theme
{
    public const string Gold = "rgb(210, 176, 116)";
    public const string GoldMuted = "rgb(186, 160, 116)";
    public const string Accent = "rgb(150, 92, 70)";
    public const string Text = "rgb(214, 206, 190)";
    public const string TextMuted = "rgb(150, 140, 122)";
    public const string TextFaint = "rgb(112, 104, 92)";
    public const string Success = "rgb(150, 196, 120)";
    public const string Warning = "rgb(222, 170, 84)";
    public const string Error = "rgb(214, 96, 78)";

    /// <summary>A list row's height, in the 1600-high UI space.</summary>
    public const float RowHeight = 30f;
}
