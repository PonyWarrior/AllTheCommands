namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Keeps text on one line inside a fixed-width native Label. A 3.29 Label wraps text that is too wide and the extra
/// lines spill over whatever sits below it, so every runtime text is cut to fit first, ending in "...".
/// The game cannot be asked how wide a text is, so widths are estimated per font, on the generous side (measured in
/// game: Fonts.Normal fits 45-52 characters in 660 units depending on the letters, Fonts.SmallNormal 11 in 140).
/// </summary>
public static class TextFit
{
    /// <summary>Average width of one character, in .ui units.</summary>
    public const float Normal = 15f;
    public const float Small = 12.5f;
    public const float SmallCaps = 14f;

    /// <summary>How many characters fit in <paramref name="width"/> units.</summary>
    public static int Chars(float width, float charWidth) => Math.Max(4, (int)(width / charWidth));

    /// <summary><paramref name="text"/> cut to <paramref name="maxChars"/> characters, ending in "..." when cut.</summary>
    public static string Fit(string? text, int maxChars)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        text = text.ReplaceLineEndings(" ");
        if (text.Length <= maxChars) return text;
        return text[..Math.Max(1, maxChars - 3)].TrimEnd() + "...";
    }

    /// <summary><paramref name="text"/> cut to fit a Label <paramref name="width"/> units wide in a font of
    /// <paramref name="charWidth"/>.</summary>
    public static string Fit(string? text, float width, float charWidth) => Fit(text, Chars(width, charWidth));

    /// <summary><paramref name="text"/> broken into lines of at most <paramref name="maxChars"/> characters, at spaces
    /// where it can be (a word longer than a line is cut), for showing a long text as several one-line rows.</summary>
    public static IReadOnlyList<string> Wrap(string? text, int maxChars)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return lines;
        maxChars = Math.Max(4, maxChars);
        var line = new System.Text.StringBuilder();
        foreach (string word in text.ReplaceLineEndings(" ").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string rest = word;
            if (line.Length > 0 && line.Length + 1 + rest.Length > maxChars)
            {
                lines.Add(line.ToString());
                line.Clear();
            }
            while (rest.Length > maxChars)
            {
                lines.Add(rest[..maxChars]);
                rest = rest[maxChars..];
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(rest);
        }
        if (line.Length > 0) lines.Add(line.ToString());
        return lines;
    }

    /// <summary><see cref="Wrap(string?, int)"/> kept to <paramref name="maxLines"/> lines, the last ending in "..."
    /// when text was left out.</summary>
    public static IReadOnlyList<string> Wrap(string? text, int maxChars, int maxLines)
    {
        IReadOnlyList<string> lines = Wrap(text, maxChars);
        if (lines.Count <= maxLines) return lines;
        var kept = lines.Take(Math.Max(1, maxLines)).ToList();
        string last = kept[^1];
        int room = Math.Max(1, Math.Max(4, maxChars) - 3);
        kept[^1] = (last.Length > room ? last[..room] : last).TrimEnd() + "...";
        return kept;
    }

    /// <summary><see cref="Wrap(string?, int)"/> for a row <paramref name="width"/> units wide.</summary>
    public static IReadOnlyList<string> Wrap(string? text, float width, float charWidth) => Wrap(text, Chars(width, charWidth));
}
