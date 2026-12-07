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
    public void Effective_mixes_chosen_and_rolled() =>
        Assert.Equal(["b", "x"], RollChoices.Effective(["a", "x"], ["b", null]));
}
