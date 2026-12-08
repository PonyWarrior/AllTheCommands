using System.Text;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>A Foulborn modifier of <see cref="Unique"/> as it rolled before patch <see cref="Version"/> made it weaker:
/// the same game modifier with its legacy range per stat (a stat without one keeps the mod's own range).</summary>
/// <param name="Wording">The PoE Wiki's wording of the legacy modifier (for the log and the tests; the Creator words it
/// from the game's stat descriptions).</param>
public sealed record LegacyFoulbornValue(string Version, string Unique, LegacyMod Mod, string Wording);

/// <summary>
/// Legacy values of Foulborn modifiers, shipped in foulborn-legacy-values.tsv: the Creator lists each next to the
/// modifier as it is now, so a Foulborn unique can be made as it dropped before the patch.
/// </summary>
public static class FoulbornLegacyValues
{
    const string ResourceName = "AllTheCommands.foulborn-legacy-values.tsv";
    static IReadOnlyList<LegacyFoulbornValue>? _rows;

    /// <summary>The shipped table.</summary>
    public static IReadOnlyList<LegacyFoulbornValue> Rows => _rows ??= Load();

    static IReadOnlyList<LegacyFoulbornValue> Load()
    {
        using var stream = typeof(FoulbornLegacyValues).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return [];
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>Rows of a tab-separated table: version, unique, "Id[min,max]...", wording; "#" lines are comments. A row
    /// whose modifier is malformed or names no legacy range is left out.</summary>
    public static IReadOnlyList<LegacyFoulbornValue> Parse(string tsv)
    {
        var rows = new List<LegacyFoulbornValue>();
        foreach (string raw in tsv.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#')) continue;
            string[] parts = line.Split('\t');
            if (parts.Length != 4) continue;
            if (LegacyUniques.Mods(parts[2]) is not [{ Ranges.Count: > 0 } mod]) continue;
            rows.Add(new LegacyFoulbornValue(parts[0].Trim(), parts[1].Trim(), mod, parts[3].Trim()));
        }
        return rows;
    }

    /// <summary>The legacy values of one unique's Foulborn modifier (by the unique's name without a variant).</summary>
    public static IEnumerable<LegacyFoulbornValue> For(string unique, string modId, IReadOnlyList<LegacyFoulbornValue> rows) =>
        rows.Where(r => r.Mod.Id == modId && r.Unique.Equals(unique, StringComparison.OrdinalIgnoreCase));
}
