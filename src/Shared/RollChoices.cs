namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// The rules for choosing a unique's affixes in the roll editor, shared by the window (checked before sending) and the
/// server (checked before building): a row changes only to one of its own options, and no affix is chosen twice.
/// </summary>
public static class RollChoices
{
    /// <summary>The first pool holding <paramref name="modId"/>, or null when the modifier is fixed.</summary>
    public static IReadOnlyList<string>? PoolOf(string modId, IEnumerable<IReadOnlyList<string>> pools) =>
        pools.FirstOrDefault(pool => pool.Contains(modId, StringComparer.Ordinal));

    /// <summary>
    /// The value a variant mod is pinned to: only when every variant using that mod gives the same value. A mod several
    /// variants share with different values (Thread of Hope's ring sizes 1-4) keeps its range, so the value is chosen.
    /// </summary>
    public static IReadOnlyDictionary<string, int> FixedValues(IEnumerable<(string ModId, int? Value)> variants) =>
        variants.GroupBy(v => v.ModId, StringComparer.Ordinal)
            .Where(g => g.All(v => v.Value is not null) && g.Select(v => v.Value).Distinct().Count() == 1)
            .ToDictionary(g => g.Key, g => g.First().Value!.Value, StringComparer.Ordinal);

    /// <summary>The affix of each row: the chosen one where there is one, else the rolled one.</summary>
    public static IReadOnlyList<string> Effective(IReadOnlyList<string> rolled, IReadOnlyList<string?>? chosen) =>
        [.. rolled.Select((id, i) => chosen is not null && i < chosen.Count && chosen[i] is { } pick ? pick : id)];

    /// <summary>Null when the choices are valid; otherwise what is wrong.</summary>
    /// <param name="rolled">The rolled affix of each row.</param>
    /// <param name="chosen">The chosen affix of each row (null: keep), or null for no choices.</param>
    /// <param name="options">The affixes each row can have, or null for a fixed row.</param>
    public static string? Validate(IReadOnlyList<string> rolled, IReadOnlyList<string?>? chosen,
        IReadOnlyList<IReadOnlyList<string>?> options)
    {
        if (chosen is null)
            return null;
        if (chosen.Count != rolled.Count)
            return "The modifiers changed; pick the unique again.";

        for (int i = 0; i < rolled.Count; i++)
        {
            if (chosen[i] is not { } pick || pick == rolled[i])
                continue;
            if (i >= options.Count || options[i] is not { } allowed || !allowed.Contains(pick, StringComparer.Ordinal))
                return $"{pick} is not an affix this row can have.";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < rolled.Count; i++)
        {
            if (i >= options.Count || options[i] is null)
                continue;
            string id = chosen[i] ?? rolled[i];
            if (!seen.Add(id))
                return $"{id} is chosen twice.";
        }
        return null;
    }
}
