using DualMod.AllTheCommands.Client.GmCommands;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class AffixTextTests
{
    [Fact]
    public void Shared_opening_words_are_the_prefix()
    {
        string prefix = AffixText.CommonPrefix([
            "Passive Skills in Radius also grant +5 to maximum Life",
            "Passive Skills in Radius also grant +5 to maximum Mana",
            "Passive Skills in Radius also grant 6% increased Cold Damage",
        ]);
        Assert.Equal("Passive Skills in Radius also grant", prefix);
    }

    [Fact]
    public void The_prefix_stops_at_a_whole_word() =>
        Assert.Equal("Aura grants", AffixText.CommonPrefix(["Aura grants Life", "Aura grants Lightning"]));

    [Fact]
    public void Different_options_have_no_prefix() =>
        Assert.Equal("", AffixText.CommonPrefix(["Regenerate 15% Life", "Always Sap while affected"]));

    [Fact]
    public void One_option_has_no_prefix() => Assert.Equal("", AffixText.CommonPrefix(["Only one option here"]));

    [Fact]
    public void Short_drops_the_prefix() =>
        Assert.Equal("+5 to maximum Life",
            AffixText.Short("Passive Skills in Radius also grant +5 to maximum Life", "Passive Skills in Radius also grant"));

    [Fact]
    public void Short_keeps_text_without_the_prefix() =>
        Assert.Equal("Regenerate 15% Life", AffixText.Short("Regenerate 15% Life", ""));

    [Fact]
    public void Long_affixes_wrap_onto_indented_lines_that_belong_to_them()
    {
        var (lines, owners) = AffixText.WrapAll(["80% increased Effect of Arcane Surge on you", "Short one"], 20);
        Assert.Equal(["80% increased Effect", "  of Arcane Surge on", "  you", "Short one"], lines);
        Assert.Equal([0, 0, 0, 1], owners);
    }

    [Fact]
    public void No_line_is_longer_than_the_width()
    {
        var (lines, _) = AffixText.WrapAll(["Always inflict Brittle while affected by Hatred and more words"], 18);
        Assert.All(lines, line => Assert.True(line.Length <= 18, line));
    }

    [Fact]
    public void Text_identical_to_the_prefix_is_kept_whole() =>
        Assert.Equal("Aura grants", AffixText.Short("Aura grants", "Aura grants"));
}
