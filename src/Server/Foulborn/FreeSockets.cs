namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// How many sockets a free-mode item may be given. The hard limit is what the base can hold at all (its class's
/// setting, CurrencyEffects.SocketCapacity: 4 for gloves, 3 for a wand), never below the sockets the game itself gave the
/// made item (a unique's fixed sockets, Darkness Enthroned's two abyssal ones), and never above 6. Unlike the currency
/// limit it does not depend on the item level, so a Tabula Rasa or a 6-socket item found below level 50 still imports.
/// Editing a held item whose sockets do not change is never refused.
/// </summary>
public static class FreeSockets
{
    /// <summary>The most sockets any item has (SocketLayout.MaximumSockets).</summary>
    public const int Most = 6;

    /// <summary>Null when <paramref name="wanted"/> sockets are allowed, else why not.</summary>
    /// <param name="wantedLayout">The sockets asked for, as an item code writes them ("RGB B").</param>
    /// <param name="capacity">The base's capacity (its class's setting; 0 for a base without sockets).</param>
    /// <param name="madeCount">The sockets the game gave the made item.</param>
    /// <param name="heldLayout">Editing the held item (same base): its sockets; null otherwise.</param>
    public static string? Check(int wanted, string wantedLayout, int capacity, int madeCount, string? heldLayout)
    {
        if (heldLayout is not null && string.Equals(heldLayout, wantedLayout, StringComparison.OrdinalIgnoreCase)) return null;
        int max = Math.Min(Most, Math.Max(capacity, madeCount));
        if (wanted <= max) return null;
        return max == 0 ? $"This item cannot have sockets (the code asks for {wanted})."
            : $"This base holds at most {max} sockets (the code asks for {wanted}).";
    }
}
