using System.Globalization;
using System.Text;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>A modifier of a legacy unique: a game mod id and, per stat in the mod's order, the legacy roll range (a
/// stat without one rolls the mod's own range).</summary>
public sealed record LegacyMod(string Id, IReadOnlyList<(int Min, int Max)> Ranges);

/// <summary>How a unique was in an older version of the game.</summary>
/// <param name="Version">Path of Building's name for the version ("Pre 3.19.0"), with the variant when the unique has
/// several ("Purity of Fire: Fire Pre 3.29.0").</param>
/// <param name="Base">The base type's name.</param>
/// <param name="EntryName">The name the Creator's unique list shows: "Unique (version)", with the base too when the
/// unique has the same version on several bases ("Doryani's Delusion (... Pre 3.29.0, Titan Greaves)").</param>
public sealed record LegacyUnique(string Unique, string Version, string Base, IReadOnlyList<LegacyMod> Implicits,
    IReadOnlyList<LegacyMod> Explicits, string EntryName);

/// <summary>
/// The legacy versions of uniques, shipped in legacy-uniques.tsv. tools/gen_legacy_uniques.py writes that table from
/// Path of Building's export data, which names every modifier by its game mod id; a version this game already has (its
/// mods and ranges are the current ones) is left out at load time by <see cref="SameAs"/>.
/// </summary>
public static class LegacyUniques
{
    const string ResourceName = "AllTheCommands.legacy-uniques.tsv";
    static IReadOnlyList<LegacyUnique>? _rows;

    /// <summary>The shipped table.</summary>
    public static IReadOnlyList<LegacyUnique> Rows => _rows ??= Load();

    static IReadOnlyList<LegacyUnique> Load()
    {
        using var stream = typeof(LegacyUniques).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return [];
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>Rows of a tab-separated table: unique, version, base, implicits, explicits; "#" lines are comments. A
    /// version whose base and modifiers repeat an earlier version of the same unique is dropped.</summary>
    public static IReadOnlyList<LegacyUnique> Parse(string tsv)
    {
        var rows = new List<LegacyUnique>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string raw in tsv.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#')) continue;
            string[] parts = line.Split('\t');
            if (parts.Length != 5) continue;
            if (!seen.Add($"{parts[0]}\t{parts[2]}\t{parts[3]}\t{parts[4]}")) continue;
            if (Mods(parts[3]) is not { } implicits || Mods(parts[4]) is not { } explicits) continue;
            string unique = parts[0].Trim(), version = parts[1].Trim();
            rows.Add(new LegacyUnique(unique, version, parts[2].Trim(), implicits, explicits, $"{unique} ({version})"));
        }
        var shared = rows.GroupBy(r => r.EntryName, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. rows.Select(r => shared.Contains(r.EntryName) ? r with { EntryName = $"{r.Unique} ({r.Version}, {r.Base})" } : r)];
    }

    /// <summary>"Id | Id[min,max][min,max]", or null when a modifier is malformed.</summary>
    public static List<LegacyMod>? Mods(string column)
    {
        var mods = new List<LegacyMod>();
        foreach (string text in column.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            int open = text.IndexOf('[');
            string id = open < 0 ? text : text[..open];
            if (id.Length == 0) return null;
            var ranges = new List<(int, int)>();
            for (int at = open; at >= 0 && at < text.Length; )
            {
                int close = text.IndexOf(']', at);
                if (text[at] != '[' || close < 0) return null;
                string[] pair = text[(at + 1)..close].Split(',');
                if (pair.Length != 2 || !int.TryParse(pair[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int min)
                    || !int.TryParse(pair[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int max))
                    return null;
                ranges.Add((min, max));
                at = close + 1;
            }
            mods.Add(new LegacyMod(id, ranges));
        }
        return mods;
    }

    /// <summary>The legacy version has exactly the unique's current modifiers (in any order) and every legacy range is
    /// the current one (<paramref name="currentRange"/>: the unique's range of a mod's stat).</summary>
    public static bool SameAs(LegacyUnique legacy, IReadOnlyList<string> implicitIds, IReadOnlyList<string> explicitIds,
        Func<string, int, (int Min, int Max)> currentRange)
    {
        static bool SameIds(IEnumerable<string> a, IEnumerable<string> b) =>
            a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        if (!SameIds(legacy.Implicits.Select(m => m.Id), implicitIds) || !SameIds(legacy.Explicits.Select(m => m.Id), explicitIds))
            return false;
        return legacy.Implicits.Concat(legacy.Explicits)
            .All(m => m.Ranges.Select((r, stat) => currentRange(m.Id, stat) == r).All(x => x));
    }
}
