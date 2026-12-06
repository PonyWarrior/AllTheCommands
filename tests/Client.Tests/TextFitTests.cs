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
    public void WidthBecomesCharacterCount() => Assert.Equal(17, TextFit.Chars(200f, TextFit.Small));
}
