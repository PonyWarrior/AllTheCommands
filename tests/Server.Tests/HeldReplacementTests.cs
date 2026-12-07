using DualMod.AllTheCommands.Server.Foulborn;
using Xunit;

namespace AllTheCommands.Server.Tests;

/// <summary>Generate on an edited held item: the new item goes in first, and the held item leaves the cursor only then.</summary>
public sealed class HeldReplacementTests
{
    sealed class Slots(bool room, bool heldStays = true)
    {
        public List<string> Steps { get; } = [];
        public Task<bool> Put()
        {
            Steps.Add(room ? "put" : "no room");
            return Task.FromResult(room);
        }
        public Task<bool> Take(uint id)
        {
            Steps.Add($"take {id}");
            return Task.FromResult(heldStays);
        }
    }

    [Fact]
    public async Task Same_base_puts_the_new_item_then_takes_the_held_one()
    {
        var slots = new Slots(room: true);
        var swap = await HeldReplacement.PutThenTakeAsync(7, heldFound: true, sameBase: true, slots.Put, slots.Take);
        Assert.Equal(HeldSwap.Replaced, swap);
        Assert.Equal(["put", "take 7"], slots.Steps);
    }

    [Fact]
    public async Task A_full_inventory_leaves_the_held_item_alone()
    {
        var slots = new Slots(room: false);
        var swap = await HeldReplacement.PutThenTakeAsync(7, heldFound: true, sameBase: true, slots.Put, slots.Take);
        Assert.Equal(HeldSwap.NoRoom, swap);
        Assert.Equal(["no room"], slots.Steps);
    }

    [Fact]
    public async Task Another_base_never_takes_the_held_item()
    {
        var slots = new Slots(room: true);
        var swap = await HeldReplacement.PutThenTakeAsync(7, heldFound: true, sameBase: false, slots.Put, slots.Take);
        Assert.Equal(HeldSwap.OtherBase, swap);
        Assert.Equal(["put"], slots.Steps);
    }

    [Fact]
    public async Task A_held_item_gone_before_Generate_leaves_the_new_item_as_an_extra()
    {
        var slots = new Slots(room: true);
        var swap = await HeldReplacement.PutThenTakeAsync(7, heldFound: false, sameBase: false, slots.Put, slots.Take);
        Assert.Equal(HeldSwap.HeldGone, swap);
        Assert.Equal(["put"], slots.Steps);
    }

    [Fact]
    public async Task A_held_item_gone_while_the_new_one_was_sent_is_reported_not_taken_twice()
    {
        var slots = new Slots(room: true, heldStays: false);
        var swap = await HeldReplacement.PutThenTakeAsync(7, heldFound: true, sameBase: true, slots.Put, slots.Take);
        Assert.Equal(HeldSwap.HeldGone, swap);
        Assert.Equal(["put", "take 7"], slots.Steps);
    }

    [Fact]
    public async Task A_failed_put_never_takes_the_held_item()
    {
        bool taken = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => HeldReplacement.PutThenTakeAsync(7, true, true,
            () => throw new InvalidOperationException("send failed"), _ => { taken = true; return Task.FromResult(true); }));
        Assert.False(taken);
    }

    [Fact]
    public async Task Without_a_held_item_it_only_makes_the_new_one()
    {
        var slots = new Slots(room: true);
        Assert.Equal(HeldSwap.Made, await HeldReplacement.PutThenTakeAsync(null, false, false, slots.Put, slots.Take));
        Assert.Equal(["put"], slots.Steps);
        Assert.Contains("replaced the held item", HeldReplacement.Message(HeldSwap.Replaced, "Doom Shelter"));
    }
}
