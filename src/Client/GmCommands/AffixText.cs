namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// Short affix names for the roll editor's affix picker: the words every option opens with ("Passive Skills in Radius
/// also grant", The Light of Meaning) go in the picker's caption once, and each option shows only what tells it apart.
/// </summary>
public static class AffixText
{
    /// <summary>The whole words all <paramref name="texts"/> open with; empty for fewer than two texts.</summary>
    public static string CommonPrefix(IReadOnlyList<string> texts)
    {
        if (texts.Count < 2) return string.Empty;
        string[][] words = [.. texts.Select(t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries))];
        int shared = 0;
        while (words.All(w => shared < w.Length) && words.All(w => w[shared] == words[0][shared]))
            shared++;
        // Every text keeps at least one word of its own.
        if (words.Any(w => w.Length == shared)) shared = Math.Max(0, shared - 1);
        return string.Join(' ', words[0].Take(shared));
    }

    /// <summary>
    /// Every text broken into lines of at most <paramref name="maxChars"/> characters (a list row is one line), the
    /// lines after a text's first indented by two spaces; <c>Owners[i]</c> is the text line <c>i</c> belongs to.
    /// </summary>
    public static (List<string> Lines, List<int> Owners) WrapAll(IReadOnlyList<string> texts, int maxChars)
    {
        const string Indent = "  ";
        var lines = new List<string>();
        var owners = new List<int>();
        for (int t = 0; t < texts.Count; t++)
        {
            IReadOnlyList<string> first = Ui.TextFit.Wrap(texts[t], maxChars);
            if (first.Count == 0) continue;
            lines.Add(first[0]);
            owners.Add(t);
            // The rest is wrapped again at the indented width, so no line runs past maxChars.
            string rest = string.Join(' ', first.Skip(1));
            foreach (string line in Ui.TextFit.Wrap(rest, maxChars - Indent.Length))
            {
                lines.Add(Indent + line);
                owners.Add(t);
            }
        }
        return (lines, owners);
    }

    /// <summary>The text without <paramref name="prefix"/>; the whole text when nothing would be left.</summary>
    public static string Short(string text, string prefix)
    {
        if (prefix.Length == 0 || !text.StartsWith(prefix + " ", StringComparison.Ordinal)) return text;
        string rest = text[(prefix.Length + 1)..].Trim();
        return rest.Length > 0 ? rest : text;
    }
}
