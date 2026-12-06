using System.Text;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>Reads the usage lines commands register (<c>/name args (explanation)</c>).</summary>
public static class UsageText
{
    /// <summary>The usage without its " (explanation)".</summary>
    public static string ShortUsage(string usage)
    {
        int i = ExplanationStart(usage);
        return (i < 0 ? usage : usage[..i]).Trim();
    }

    /// <summary>The explanation in the usage's trailing parentheses, without a leading "dev: ", sentence-cased; empty when none.</summary>
    public static string Explanation(string usage)
    {
        int i = ExplanationStart(usage);
        if (i < 0) return string.Empty;
        string text = usage[(i + 2)..].Trim();
        if (text.EndsWith(')')) text = text[..^1];
        if (text.StartsWith("dev:", StringComparison.OrdinalIgnoreCase)) text = text[4..].TrimStart();
        if (text.Length == 0) return text;
        text = char.ToUpperInvariant(text[0]) + text[1..];
        return text.EndsWith('.') ? text : text + ".";
    }

    /// <summary>A readable title from a command name: <c>add_passive_points</c> → "Add Passive Points".</summary>
    public static string TitleFromName(string name)
    {
        var sb = new StringBuilder();
        foreach (string part in name.Split('_', StringSplitOptions.RemoveEmptyEntries))
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(part.ToLowerInvariant() switch
            {
                "xp" => "XP",
                "aoe" => "AoE",
                "npc" => "NPC",
                "npcs" => "NPCs",
                "wp" => "Waypoint",
                "tp" => "Teleport",
                "ui" => "UI",
                "ai" => "AI",
                _ => char.ToUpperInvariant(part[0]) + part[1..],
            });
        }
        return sb.ToString();
    }

    /// <summary>Splits text into at most <paramref name="maxLines"/> lines of about <paramref name="width"/> characters,
    /// breaking between words; the last line ends with "..." when text was left out.</summary>
    public static IReadOnlyList<string> Wrap(string text, int width, int maxLines)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int consumed = 0;
        foreach (string word in words)
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                lines.Add(line.ToString());
                line.Clear();
                if (lines.Count == maxLines) break;
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(word);
            consumed++;
        }
        if (lines.Count < maxLines && line.Length > 0)
            lines.Add(line.ToString());
        if (consumed < words.Length && lines.Count > 0)
        {
            string last = lines[^1];
            lines[^1] = (last.Length > width - 3 ? last[..Math.Max(0, width - 3)] : last).TrimEnd() + "...";
        }
        return lines;
    }

    private static int ExplanationStart(string usage) => usage.IndexOf(" (", StringComparison.Ordinal);
}
