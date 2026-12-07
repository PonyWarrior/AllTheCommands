using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class RollChoicesTests
{
    [Fact]
    public void PoolOf_finds_the_pool_holding_the_mod() =>
        Assert.Equal(["a", "b"], RollChoices.PoolOf("b", [["x"], ["a", "b"]]));

    [Fact]
    public void PoolOf_is_null_for_a_fixed_mod() => Assert.Null(RollChoices.PoolOf("z", [["a"]]));

    [Fact]
    public void Null_or_same_choice_keeps_the_rolled_mod() =>
        Assert.Null(RollChoices.Validate(["a", "fixed"], [null, "fixed"], [["a", "b"], null]));

    [Fact]
    public void Choice_outside_its_rows_options_is_refused() =>
        Assert.NotNull(RollChoices.Validate(["a"], ["c"], [["a", "b"]]));

    [Fact]
    public void Changing_a_fixed_row_is_refused() =>
        Assert.NotNull(RollChoices.Validate(["fixed"], ["other"], [null]));

    [Fact]
    public void Same_affix_twice_is_refused() =>
        Assert.Contains("twice", RollChoices.Validate(["a", "b"], ["b", null], [["a", "b"], ["a", "b"]]));

    [Fact]
    public void Count_mismatch_is_refused() =>
        Assert.NotNull(RollChoices.Validate(["a", "b"], ["a"], [["a", "b"], ["a", "b"]]));

    [Fact]
    public void No_choices_is_valid() => Assert.Null(RollChoices.Validate(["a"], null, [["a", "b"]]));

    [Fact]
    public void A_mod_shared_by_variants_with_different_values_keeps_its_range()
    {
        // Thread of Hope: Small..Very Large share one mod with ring values 1-4; Massive has its own mod at 5.
        var fixedValues = RollChoices.FixedValues([("ring1", 1), ("ring1", 2), ("ring1", 3), ("ring1", 4), ("ring2", 5)]);
        Assert.False(fixedValues.ContainsKey("ring1"));
        Assert.Equal(5, fixedValues["ring2"]);
    }

    [Fact]
    public void A_variant_without_a_value_fixes_nothing() =>
        Assert.Empty(RollChoices.FixedValues([("life", null), ("mana", null)]));

    [Fact]
    public void Effective_mixes_chosen_and_rolled() =>
        Assert.Equal(["b", "x"], RollChoices.Effective(["a", "x"], ["b", null]));
}
