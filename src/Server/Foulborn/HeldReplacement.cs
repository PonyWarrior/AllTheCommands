namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>What Generate did with the item held on the cursor (Edit, free mode).</summary>
public enum HeldSwap
{
    /// <summary>No held item was being edited: the new item is in the inventory.</summary>
    Made,

    /// <summary>The new item is in the inventory and the held item is gone from the cursor.</summary>
    Replaced,

    /// <summary>The inventory had no room: nothing changed, the held item stays on the cursor.</summary>
    NoRoom,

    /// <summary>The held item was no longer on the cursor: the new item was made as an extra item, without what it would
    /// have taken over from the held item (its socketed gems...), so nothing is duplicated.</summary>
    HeldGone,

    /// <summary>The new item is another base: the held item stays, the new item was made beside it.</summary>
    OtherBase,
}

/// <summary>
/// The order Generate follows when it replaces the held item: the new item goes into the inventory first, and the held
/// item is taken off the cursor only once that worked, so a full inventory never costs the player the item. Every step
/// only changes the server's inventory (nothing is sent in between), and the caller sends the result afterwards, so the
/// player cannot move the held item halfway. An item built from the held one (its gems, its transferred skin) is never
/// left beside it: when the held item is gone, by the time of the put or of the take, the new item is stripped of what it
/// took over. A held item of another base is never taken (the edit could not carry it over).
/// </summary>
public static class HeldReplacement
{
    /// <param name="heldId">The held item being edited (FbSpec.ReplaceHeldId, free mode only), or null.</param>
    /// <param name="heldFound">The held item was on the cursor when the new item was built.</param>
    /// <param name="builtFromHeld">The held item was on the cursor when the new item was built, on the same base, so the
    /// new item was built from it.</param>
    /// <param name="heldThere">Whether the held item is still on the cursor.</param>
    /// <param name="put">Puts the new item into the inventory (stripped of what it took over from the held item when the
    /// argument is true); false when there is no room.</param>
    /// <param name="take">Takes the held item off the cursor; false when it is no longer there.</param>
    /// <param name="stripPut">Strips the item <paramref name="put"/> just put of what it took over from the held item.</param>
    public static HeldSwap PutThenTake(uint? heldId, bool heldFound, bool builtFromHeld, Func<uint, bool> heldThere,
        Func<bool, bool> put, Func<uint, bool> take, Action stripPut)
    {
        ArgumentNullException.ThrowIfNull(heldThere);
        ArgumentNullException.ThrowIfNull(put);
        ArgumentNullException.ThrowIfNull(take);
        ArgumentNullException.ThrowIfNull(stripPut);
        if (heldId is not uint id) return put(false) ? HeldSwap.Made : HeldSwap.NoRoom;
        if (!heldFound) return put(false) ? HeldSwap.HeldGone : HeldSwap.NoRoom;
        if (!builtFromHeld) return put(false) ? HeldSwap.OtherBase : HeldSwap.NoRoom;
        // Gone since the build: the new item must not keep the held item's gems beside it.
        if (!heldThere(id)) return put(true) ? HeldSwap.HeldGone : HeldSwap.NoRoom;
        if (!put(false)) return HeldSwap.NoRoom;
        if (take(id)) return HeldSwap.Replaced;
        stripPut();
        return HeldSwap.HeldGone;
    }

    /// <summary>The player's message for a delivered item.</summary>
    public static string Message(HeldSwap swap, string name) => swap switch
    {
        HeldSwap.Replaced => $"{name} replaced the held item (it is in your inventory).",
        HeldSwap.HeldGone => $"The held item was no longer on the cursor: {name} was made as a new item (without its socketed gems).",
        HeldSwap.OtherBase => $"{name} is another base than the held item: the held item stays, {name} is in your inventory.",
        _ => $"{name} is in your inventory.",
    };
}
