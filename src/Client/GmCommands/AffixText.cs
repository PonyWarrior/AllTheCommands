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

    /// <summary>The text without <paramref name="prefix"/>; the whole text when nothing would be left.</summary>
    public static string Short(string text, string prefix)
    {
        if (prefix.Length == 0 || !text.StartsWith(prefix + " ", StringComparison.Ordinal)) return text;
        string rest = text[(prefix.Length + 1)..].Trim();
        return rest.Length > 0 ? rest : text;
    }
}
