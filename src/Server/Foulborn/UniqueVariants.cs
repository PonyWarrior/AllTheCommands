namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// Which unique an item is, of those on its base that share its name word: the variant ("Name (A)" / "Name (B)") whose
/// own modifiers the item has most of, and whose art it has. A unique whose modifiers were mostly replaced in free mode
/// scores below zero but is still named: any candidate that shares the name word beats none.
/// </summary>
public static class UniqueVariants
{
    /// <summary>Twice each own modifier the item has, minus each it lacks, plus one for the same art.</summary>
    public static int Score(IEnumerable<ushort> ownMods, IReadOnlySet<ushort> itemMods, bool sameArt)
    {
        ArgumentNullException.ThrowIfNull(ownMods);
        ArgumentNullException.ThrowIfNull(itemMods);
        int score = 0;
        foreach (ushort hash in ownMods) score += itemMods.Contains(hash) ? 2 : -1;
        return score + (sameArt ? 1 : 0);
    }

    /// <summary>The best scored candidate (the first on a tie), or null when there is none.</summary>
    public static string? Pick(IEnumerable<(string Name, int Score)> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        string? best = null;
        int bestScore = int.MinValue;
        foreach (var (name, score) in candidates)
            if (best is null || score > bestScore) (best, bestScore) = (name, score);
        return best;
    }
}
