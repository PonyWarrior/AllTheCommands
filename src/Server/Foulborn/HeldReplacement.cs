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

    /// <summary>The held item was no longer on the cursor: the new item was made as an extra item.</summary>
    HeldGone,

    /// <summary>The new item is another base: the held item stays, the new item was made beside it.</summary>
    OtherBase,
}

/// <summary>
/// The order Generate follows when it replaces the held item: the new item goes into the inventory first, and the held
/// item is taken off the cursor only once that worked, so a full inventory, a failed send or an exception never costs the
/// player the item. A held item of another base is never taken (the edit could not carry it over).
/// </summary>
public static class HeldReplacement
{
    /// <param name="heldId">The held item being edited (FbSpec.ReplaceHeldId, free mode only), or null.</param>
    /// <param name="heldFound">The held item was on the cursor when the new item was built.</param>
    /// <param name="sameBase">The new item is on the held item's base (so it was built from the held item).</param>
    /// <param name="put">Puts the new item into the inventory; false when there is no room.</param>
    /// <param name="takeHeld">Takes the held item off the cursor; false when it is no longer there.</param>
    public static async Task<HeldSwap> PutThenTakeAsync(uint? heldId, bool heldFound, bool sameBase, Func<Task<bool>> put,
        Func<uint, Task<bool>> takeHeld)
    {
        ArgumentNullException.ThrowIfNull(put);
        ArgumentNullException.ThrowIfNull(takeHeld);
        if (!await put().ConfigureAwait(false)) return HeldSwap.NoRoom;
        if (heldId is not uint id) return HeldSwap.Made;
        if (!heldFound) return HeldSwap.HeldGone;
        if (!sameBase) return HeldSwap.OtherBase;
        return await takeHeld(id).ConfigureAwait(false) ? HeldSwap.Replaced : HeldSwap.HeldGone;
    }

    /// <summary>The player's message for a delivered item.</summary>
    public static string Message(HeldSwap swap, string name) => swap switch
    {
        HeldSwap.Replaced => $"{name} replaced the held item (it is in your inventory).",
        HeldSwap.HeldGone => $"The held item was no longer on the cursor: {name} was made as a new item.",
        HeldSwap.OtherBase => $"{name} is another base than the held item: the held item stays, {name} is in your inventory.",
        _ => $"{name} is in your inventory.",
    };
}
