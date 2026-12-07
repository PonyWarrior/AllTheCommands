using DualMod.AllTheCommands.Client.Ui;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class TextFitTests
{
    [Fact]
    public void ShortTextIsKept() => Assert.Equal("type to search", TextFit.Fit("type to search", 20));

    [Fact]
    public void LongTextIsCutWithEllipsis()
    {
        string fitted = TextFit.Fit("[passives] [sockets] [theme] [mods]", 17);
        Assert.Equal(17, fitted.Length);
        Assert.EndsWith("...", fitted);
    }

    [Fact]
    public void LineBreaksBecomeSpaces() => Assert.Equal("a b", TextFit.Fit("a\nb", 10));

    [Fact]
    public void EmptyStaysEmpty() => Assert.Equal(string.Empty, TextFit.Fit(null, 10));

    [Fact]
    public void WidthBecomesCharacterCount() => Assert.Equal(16, TextFit.Chars(200f, TextFit.Small));

    [Fact]
    public void Wrap_breaks_at_spaces_and_cuts_long_words()
    {
        Assert.Equal(["Adds 10 to 20", "Physical Damage"], TextFit.Wrap("Adds 10 to 20 Physical Damage", 15));
        Assert.Equal(["abcdef", "ghij"], TextFit.Wrap("abcdefghij", 6));
        Assert.Empty(TextFit.Wrap("  ", 10));
    }

    [Fact]
    public void Wrapped_list_entry_keeps_every_word_and_indents_continuations()
    {
        string text = "32% increased Life Reservation Efficiency of Skills";
        Assert.Equal([text], ScrollingList.Lines(text, 20, wrap: false));
        var lines = ScrollingList.Lines(text, 20, wrap: true);
        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(l.Length <= 20));
        Assert.All(lines.Skip(1), l => Assert.StartsWith("   ", l));
        Assert.Equal(text, string.Join(" ", lines.Select(l => l.Trim())));
        Assert.Equal(["short"], ScrollingList.Lines("short", 20, wrap: true));
    }

    [Fact]
    public void WrapKeepsToMaxLinesEndingInEllipsis()
    {
        IReadOnlyList<string> lines = TextFit.Wrap(new string('x', 50), 10, 3);
        Assert.Equal(3, lines.Count);
        Assert.Equal("xxxxxxxxxx", lines[0]);
        Assert.Equal("xxxxxxx...", lines[2]);
        Assert.Equal(["abcd", "efgh"], TextFit.Wrap("abcdefgh", 4, 2));
    }
}
