using DualMod.AllTheCommands.Client.Ui;
using LocalExile.Client.Sdk.Engine;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class PanelTooltipTests
{
    [Fact]
    public void Long_lines_wrap_to_fit_the_frame()
    {
        string text = string.Join(' ', Enumerable.Repeat("Summoned Skeleton Warriors are Permanent", 4));
        var layout = PanelTooltip.Layout(TooltipContent.FromLines("T", [new TooltipLine(text, Theme.Text)]));
        Assert.True(layout.Count > 1);
        Assert.All(layout, line => Assert.True(line.Text.Length <= PanelTooltip.LineChars));
    }

    [Fact]
    public void Sections_after_the_first_get_a_gap_and_colours_carry_over()
    {
        var content = new TooltipContent("T",
        [
            new TooltipSection([new TooltipLine("a", Theme.Gold)]),
            new TooltipSection([new TooltipLine("b", RgbaColor: 0x10203040u)]),
        ]);
        var layout = PanelTooltip.Layout(content);
        Assert.Equal(2, layout.Count);
        Assert.False(layout[0].GapBefore);
        Assert.True(layout[1].GapBefore);
        Assert.Equal(Theme.Gold, layout[0].Colour);
        Assert.Equal("rgb(16, 32, 48)", layout[1].Colour);
    }

    [Fact]
    public void Literal_backslash_n_is_not_drawn()
    {
        var layout = PanelTooltip.Layout(TooltipContent.FromLines("T", [new TooltipLine(@"Follow you\nSummon", null)]));
        Assert.Equal("Follow you Summon", Assert.Single(layout).Text);
    }

    [Fact]
    public void Lines_stop_at_what_the_frame_has()
    {
        var lines = Enumerable.Range(0, 40).Select(i => new TooltipLine($"line {i}", null));
        var layout = PanelTooltip.Layout(TooltipContent.FromLines("T", lines));
        Assert.Equal(PanelTooltip.MaxLines, layout.Count);
        Assert.EndsWith("...", layout[^1].Text);
    }
}
