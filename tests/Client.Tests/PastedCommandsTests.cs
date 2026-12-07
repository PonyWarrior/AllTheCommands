using DualMod.AllTheCommands.Client.Foulborn;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class PastedCommandsTests
{
    [Fact]
    public void Commands_without_items_go_one_at_a_time()
    {
        var commands = new PastedCommands();
        commands.Add(["/a", "/b"], waitForItems: false);
        Assert.Equal("/a", commands.Next(0f, out _));
        Assert.Null(commands.Next(0.1f, out _));
        Assert.Equal("/b", commands.Next(PastedCommands.Gap, out _));
    }

    [Fact]
    public void Commands_wait_for_their_items_and_go_once_they_are_made()
    {
        var commands = new PastedCommands();
        commands.Add(["/set_level 90"], waitForItems: true);
        Assert.Null(commands.Next(10f, out int dropped));
        Assert.Equal(0, dropped);
        // A later paste of commands alone does not release them.
        commands.Add(["/gem Smite"], waitForItems: false);
        Assert.True(commands.Held);
        commands.ItemsDone();
        Assert.Equal("/set_level 90", commands.Next(0f, out _));
    }

    [Fact]
    public void Commands_whose_items_never_come_are_dropped_not_run_later()
    {
        var commands = new PastedCommands();
        commands.Add(["/a", "/b"], waitForItems: true);
        Assert.Null(commands.Next(PastedCommands.HoldLimit - 1f, out int dropped));
        Assert.Equal(0, dropped);
        Assert.Null(commands.Next(2f, out dropped));
        Assert.Equal(2, dropped);
        commands.ItemsDone();
        Assert.Null(commands.Next(1f, out _));
        Assert.Equal(0, commands.Count);
    }
}
