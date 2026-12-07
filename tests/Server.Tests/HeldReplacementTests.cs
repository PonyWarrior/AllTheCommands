using DualMod.AllTheCommands.Server.Foulborn;
using Xunit;

namespace AllTheCommands.Server.Tests;

/// <summary>Generate on an edited held item: the new item goes in first, the held item leaves the cursor only then, and
/// an item built from a held item that is gone is stripped of what it took over (no duplicated gems).</summary>
public sealed class HeldReplacementTests
{
    sealed class Slots(bool room = true, bool heldThere = true, bool takeWorks = true)
    {
        public List<string> Steps { get; } = [];
        public bool HeldThere(uint id)
        {
            Steps.Add($"check {id}");
            return heldThere;
        }
        public bool Put(bool strip)
        {
            Steps.Add(room ? (strip ? "put stripped" : "put") : "no room");
            return room;
        }
        public bool Take(uint id)
        {
            Steps.Add($"take {id}");
            return takeWorks;
        }
        public void Strip() => Steps.Add("strip");

        public HeldSwap Run(uint? heldId, bool heldFound = true, bool builtFromHeld = true) =>
            HeldReplacement.PutThenTake(heldId, heldFound, builtFromHeld, HeldThere, Put, Take, Strip);
    }

    [Fact]
    public void Same_base_puts_the_new_item_then_takes_the_held_one()
    {
        var slots = new Slots();
        Assert.Equal(HeldSwap.Replaced, slots.Run(7));
        Assert.Equal(["check 7", "put", "take 7"], slots.Steps);
    }

    [Fact]
    public void A_full_inventory_leaves_the_held_item_alone()
    {
        var slots = new Slots(room: false);
        Assert.Equal(HeldSwap.NoRoom, slots.Run(7));
        Assert.Equal(["check 7", "no room"], slots.Steps);
    }

    [Fact]
    public void Another_base_never_takes_the_held_item()
    {
        var slots = new Slots();
        Assert.Equal(HeldSwap.OtherBase, slots.Run(7, builtFromHeld: false));
        Assert.Equal(["put"], slots.Steps);
    }

    [Fact]
    public void A_held_item_gone_before_the_build_leaves_the_new_item_as_an_extra()
    {
        var slots = new Slots();
        Assert.Equal(HeldSwap.HeldGone, slots.Run(7, heldFound: false, builtFromHeld: false));
        Assert.Equal(["put"], slots.Steps);
    }

    [Fact]
    public void A_held_item_dropped_after_the_build_gets_a_stripped_new_item()
    {
        var slots = new Slots(heldThere: false);
        Assert.Equal(HeldSwap.HeldGone, slots.Run(7));
        Assert.Equal(["check 7", "put stripped"], slots.Steps);
    }

    [Fact]
    public void A_held_item_gone_at_the_take_strips_the_new_item_instead_of_duplicating_its_gems()
    {
        var slots = new Slots(takeWorks: false);
        Assert.Equal(HeldSwap.HeldGone, slots.Run(7));
        Assert.Equal(["check 7", "put", "take 7", "strip"], slots.Steps);
    }

    [Fact]
    public void A_failed_put_never_takes_the_held_item()
    {
        bool taken = false;
        Assert.Throws<InvalidOperationException>(() => HeldReplacement.PutThenTake(7, true, true, _ => true,
            _ => throw new InvalidOperationException("put failed"), _ => taken = true, () => { }));
        Assert.False(taken);
    }

    [Fact]
    public void Without_a_held_item_it_only_makes_the_new_one()
    {
        var slots = new Slots();
        Assert.Equal(HeldSwap.Made, slots.Run(null, false, false));
        Assert.Equal(["put"], slots.Steps);
        Assert.Contains("replaced the held item", HeldReplacement.Message(HeldSwap.Replaced, "Doom Shelter"));
    }
}
