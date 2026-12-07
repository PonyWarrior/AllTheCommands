using System.Text;
using System.Text.RegularExpressions;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>One row of the PoE Wiki's Foulborn table: on <see cref="Unique"/>, <see cref="Foulborn"/> replaces
/// <see cref="Original"/>.</summary>
/// <param name="Kind">current, mirage (not from the Genesis Tree) or legacy (no longer generated).</param>
public sealed record WikiFoulbornRow(string Kind, string Unique, string Original, string Foulborn);

/// <summary>A Foulborn modifier of a unique and the explicit slots (indexes in the unique's explicits) it may replace.</summary>
public sealed record FoulbornLink(FbModInfo Mutation, IReadOnlyList<int> Slots, WikiFoulbornRow Row);

/// <summary>
/// Which original modifier each Foulborn modifier replaces. The game files only say which MutatedUnique* modifiers a
/// unique's art has (MutatedUniqueCatalog groups them by ItemVisualIdentity, so uniques sharing art share them); the
/// pairing itself is the game server's and is known from the PoE Wiki's table, shipped in foulborn-wiki.tsv. A
/// modifier is matched to a row by its wording with every number taken out, so the table's ranges never have to agree
/// with the game data's.
/// </summary>
public static partial class FoulbornWiki
{
    const string ResourceName = "AllTheCommands.foulborn-wiki.tsv";
    static IReadOnlyList<WikiFoulbornRow>? _rows;

    /// <summary>The shipped table.</summary>
    public static IReadOnlyList<WikiFoulbornRow> Rows => _rows ??= Load();

    static IReadOnlyList<WikiFoulbornRow> Load()
    {
        using var stream = typeof(FoulbornWiki).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return [];
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>Rows of a tab-separated table: kind, unique, original, Foulborn; "#" lines are comments.</summary>
    public static IReadOnlyList<WikiFoulbornRow> Parse(string tsv)
    {
        var rows = new List<WikiFoulbornRow>();
        foreach (string raw in tsv.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#')) continue;
            string[] parts = line.Split('\t');
            if (parts.Length != 4) continue;
            rows.Add(new WikiFoulbornRow(parts[0].Trim(), parts[1].Trim(), parts[2].Trim(), parts[3].Trim()));
        }
        return rows;
    }

    // A range "(a-b)" with any signs, or one number; "3 to 5" stays "# to #" on both sides.
    [GeneratedRegex(@"[+\-]?\(\s*[+\-]?\d+(?:\.\d+)?\s*-\s*[+\-]?\d+(?:\.\d+)?\s*\)|[+\-]?\d+(?:\.\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\|?\s*radius:\s*[a-z ]+$", RegexOptions.CultureInvariant)]
    private static partial Regex RadiusRegex();

    [GeneratedRegex(@"[^a-z#|]+", RegexOptions.CultureInvariant)]
    private static partial Regex OtherRegex();

    /// <summary>A modifier's wording with numbers, ranges, signs, punctuation and a trailing "Radius: ..." line taken out,
    /// lower case: "+(20-40)% to Fire Resistance" and "+30% to Fire Resistance" both become "# to fire resistance".</summary>
    public static string Normalize(string text)
    {
        string lower = text.ToLowerInvariant().Replace('–', '-').Replace('−', '-');
        lower = RadiusRegex().Replace(lower, "");
        lower = NumberRegex().Replace(lower, "#");
        lower = OtherRegex().Replace(lower, " ");
        // The client picks "Charge"/"Charges" and "increased"/"reduced" by the value it shows, the table by its own.
        var words = lower.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Word);
        return string.Join(' ', words).Replace(" | ", "|").Trim('|', ' ');
    }

    static string Word(string word)
    {
        word = word switch { "reduced" => "increased", "less" => "more", _ => word };
        return word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;
    }

    static string Words(FbModInfo mod) => Normalize(string.Join(" | ", mod.Lines));

    /// <summary>The table's rows for one unique (by its name without a variant).</summary>
    public static IReadOnlyList<WikiFoulbornRow> RowsFor(string unique, IReadOnlyList<WikiFoulbornRow> rows) =>
        [.. rows.Where(r => r.Unique.Equals(unique, StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// The unique's Foulborn modifiers that the table knows, each with the explicit slots it may replace. A modifier of
    /// the unique's art that no row of this unique names is left out (it belongs to another unique with that art).
    /// </summary>
    public static IReadOnlyList<FoulbornLink> Link(IReadOnlyList<WikiFoulbornRow> uniqueRows, IReadOnlyList<FbModInfo> explicits,
        IReadOnlyList<FbModInfo> mutations)
    {
        var links = new List<FoulbornLink>();
        var explicitWords = explicits.Select(Words).ToList();
        foreach (FbModInfo mutation in mutations)
        {
            string words = Words(mutation);
            var matching = Matching(uniqueRows, r => r.Foulborn, words);
            if (matching.Count == 0) continue;
            var slots = new SortedSet<int>();
            foreach (var row in matching)
            {
                string original = Normalize(row.Original);
                var exact = Enumerable.Range(0, explicitWords.Count).Where(i => Same(original, explicitWords[i])).ToList();
                if (exact.Count == 0)
                {
                    // The table's wording of the original is out of date: the closest of the unique's modifiers.
                    var best = Enumerable.Range(0, explicitWords.Count).Select(i => (i, Score: Overlap(original, explicitWords[i])))
                        .Where(x => x.Score >= SimilarEnough).OrderByDescending(x => x.Score).FirstOrDefault();
                    if (best.Score > 0) exact.Add(best.i);
                }
                foreach (int i in exact) slots.Add(i);
            }
            links.Add(new FoulbornLink(mutation, [.. slots], matching[0]));
        }
        return links;
    }

    /// <summary>
    /// The Foulborn modifiers to link for one unique: those of its own art, plus, for each table row none of them words,
    /// the first MutatedUnique* modifier of any art that does. Uniques that share a modifier (The Halcyon and The
    /// Pandemonius, The Red Dream and The Red Nightmare) keep it under one art in the game files only.
    /// </summary>
    public static IReadOnlyList<FbModInfo> Candidates(IReadOnlyList<WikiFoulbornRow> uniqueRows, IReadOnlyList<FbModInfo> own,
        IReadOnlyList<FbModInfo> all)
    {
        var result = new List<FbModInfo>(own);
        foreach (var row in uniqueRows)
        {
            string foulborn = Normalize(row.Foulborn);
            if (result.Any(m => Same(foulborn, Words(m)))) continue;
            if (all.FirstOrDefault(m => Same(foulborn, Words(m))) is { } found && result.All(m => m.Id != found.Id))
                result.Add(found);
        }
        return result;
    }

    /// <summary>How many of <paramref name="mutations"/> the table gives to the unique (no slots needed).</summary>
    public static int Count(IReadOnlyList<WikiFoulbornRow> uniqueRows, IReadOnlyList<FbModInfo> mutations) =>
        mutations.Count(m => Matching(uniqueRows, r => r.Foulborn, Words(m)).Count > 0);

    const double SimilarEnough = 0.85;

    /// <summary>The unique's rows whose text (<paramref name="text"/>) is worded as <paramref name="words"/>, or, when none
    /// is, the one row that comes closest (its wording out of date in the table: "All Damage can Ignite" for the game's
    /// "All Damage with Hits can Ignite").</summary>
    static List<WikiFoulbornRow> Matching(IReadOnlyList<WikiFoulbornRow> rows, Func<WikiFoulbornRow, string> text, string words)
    {
        var exact = rows.Where(r => Same(Normalize(text(r)), words)).ToList();
        if (exact.Count > 0) return exact;
        var best = rows.Select(r => (Row: r, Score: Overlap(Normalize(text(r)), words)))
            .Where(x => x.Score >= SimilarEnough).OrderByDescending(x => x.Score).FirstOrDefault();
        return best.Row is null ? [] : [best.Row];
    }

    /// <summary>Shared words over the shorter wording's words (1 when one wording's words are all in the other); 0 for a
    /// wording of fewer than three words.</summary>
    static double Overlap(string a, string b)
    {
        var x = Flat(a).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var y = Flat(b).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        int smaller = Math.Min(x.Count, y.Count);
        return smaller < 3 ? 0 : (double)x.Intersect(y).Count() / smaller;
    }

    /// <summary>A wording on one line: the client breaks long lines ("... in Radius\nalso grant ...") where the table does
    /// not.</summary>
    static string Flat(string words) => string.Join(' ', words.Replace('|', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Equal wordings; a wording of several lines also matches when one is the other's lines in another order
    /// or the table names fewer lines than the game data words (the table leaves some out).</summary>
    static bool Same(string table, string game)
    {
        if (table.Length == 0 || game.Length == 0) return false;
        if (table == game || Flat(table) == Flat(game)) return true;
        var tableLines = table.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var gameLines = game.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        return tableLines.Length > 0 && tableLines.All(gameLines.Contains);
    }
}
