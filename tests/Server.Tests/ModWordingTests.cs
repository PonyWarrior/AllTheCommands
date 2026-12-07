using DualMod.AllTheCommands.Server.Foulborn;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class ModWordingTests
{
    static readonly StatDescription Life = new(["base_maximum_life"],
        [new StatVariant(["#"], "{0:+d} to maximum Life", [])]);

    static readonly StatDescription Damage = new(["min_damage", "max_damage"],
        [new StatVariant(["#", "#"], "Adds {0} to {1} Physical Damage", [])]);

    static readonly StatDescription Speed = new(["speed"],
        [new StatVariant(["1|#"], "{0}% increased Speed", []),
         new StatVariant(["#|-1"], "{0}% reduced Speed", [("negate", 1)])]);

    static readonly StatDescription Regen = new(["regen_per_minute"],
        [new StatVariant(["#"], "Regenerate {0} Life per second", [("per_minute_to_per_second", 1)])]);

    static StatDescription? Describe(string stat) => stat switch
    {
        "base_maximum_life" => Life,
        "min_damage" or "max_damage" => Damage,
        "speed" => Speed,
        "regen_per_minute" => Regen,
        _ => null,
    };

    [Fact]
    public void Single_value_with_plus() =>
        Assert.Equal(["+50 to maximum Life"], ModWording.Lines(["base_maximum_life"], [50], Describe));

    [Fact]
    public void Two_stat_description_used_once() =>
        Assert.Equal(["Adds 5 to 10 Physical Damage"], ModWording.Lines(["min_damage", "max_damage"], [5, 10], Describe));

    [Fact]
    public void Negative_value_picks_reduced_variant_and_negates() =>
        Assert.Equal(["10% reduced Speed"], ModWording.Lines(["speed"], [-10], Describe));

    [Fact]
    public void Zero_value_and_unknown_stat_show_nothing()
    {
        Assert.Empty(ModWording.Lines(["base_maximum_life"], [0], Describe));
        Assert.Empty(ModWording.Lines(["unknown"], [5], Describe));
    }

    [Fact]
    public void Handler_divides() =>
        Assert.Equal(["Regenerate 2 Life per second"], ModWording.Lines(["regen_per_minute"], [120], Describe));

    [Fact]
    public void Range_shows_min_max() =>
        Assert.Equal(["+(40-60) to maximum Life"], ModWording.RangeLines([("base_maximum_life", 40, 60)], Describe));

    [Theory]
    [InlineData("#", 5, true)]
    [InlineData("5", 5, true)]
    [InlineData("5", 4, false)]
    [InlineData("1|#", 0, false)]
    [InlineData("#|-1", -3, true)]
    [InlineData("1|5", 6, false)]
    [InlineData("!0", 0, false)]
    [InlineData("!0", 2, true)]
    public void Conditions(string condition, int value, bool expected) =>
        Assert.Equal(expected, ModWording.Meets(condition, value));
}
