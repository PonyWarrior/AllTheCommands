using DualMod.AllTheCommands.Client.Ui;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class DropdownsTests
{
    [Theory]
    [InlineData(false, true, true)]   // a click on a closed combo opens it
    [InlineData(false, false, false)] // a click elsewhere leaves it closed
    [InlineData(true, true, false)]   // a click on the combo again closes it
    [InlineData(true, false, false)]  // picking an item or clicking outside closes it
    public void NextOpen(bool wasOpen, bool clickOnCombo, bool expected) =>
        Assert.Equal(expected, Dropdowns.NextOpen(wasOpen, clickOnCombo));
}
