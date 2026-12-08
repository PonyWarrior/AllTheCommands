using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class FoulbornRulesTests
{
    static FbModInfo Mod(string id, int generation, int family, params (string Stat, int Min, int Max)[] stats) =>
        new(id, id, generation, 1, [], [family], [.. stats.Select(s => new FbStatRange(s.Stat, s.Min, s.Max))], [id], "test", 0);

    static readonly FbModInfo Implicit = Mod("Impl", 3, 1, ("life", 10, 20));
    static readonly FbModInfo Original0 = Mod("Orig0", 3, 2, ("str", 30, 40));
    static readonly FbModInfo Original1 = Mod("Orig1", 3, 3, ("dex", 30, 40));
    static readonly FbModInfo Mutation = Mod("MutatedUniqueX", 3, 4, ("int", 5, 10));
    static readonly FbModInfo UniqueImpl = Mod("UniqueImplA", 3, 5, ("mana", 10, 20));
    static readonly FbModInfo Prefix1 = Mod("Pre1", 1, 10, ("p1", 1, 5));
    static readonly FbModInfo Prefix2 = Mod("Pre2", 1, 11, ("p2", 1, 5));
    static readonly FbModInfo Prefix3 = Mod("Pre3", 1, 12, ("p3", 1, 5));
    static readonly FbModInfo Prefix4 = Mod("Pre4", 1, 13, ("p4", 1, 5));
    static readonly FbModInfo PrefixSameFamily = Mod("Pre1b", 1, 10, ("p1b", 1, 5));
    static readonly FbModInfo Suffix1 = Mod("Suf1", 2, 20, ("s1", 1, 5));

    static readonly FbModInfo Vaal1 = Mod("Vaal1", FoulbornProtocol.CorruptedGeneration, 30, ("v1", 1, 5));
    static readonly FbModInfo Vaal2 = Mod("Vaal2", FoulbornProtocol.CorruptedGeneration, 31, ("v2", 1, 5));
    static readonly FbModInfo Vaal3 = Mod("Vaal3", FoulbornProtocol.CorruptedGeneration, 32, ("v3", 1, 5));
    static readonly FbModInfo Exarch1 = Mod("ExarchA1", FoulbornProtocol.ExarchGeneration, 40, ("e1", 1, 5));
    static readonly FbModInfo Exarch2 = Mod("ExarchB1", FoulbornProtocol.ExarchGeneration, 41, ("e2", 1, 5));
    static readonly FbModInfo Eater1 = Mod("EaterA1", FoulbornProtocol.EaterGeneration, 42, ("e3", 1, 5));

    static FbModInfo? Find(string id, params FbModInfo[] mods) => mods.FirstOrDefault(m => m.Id == id);

    static RuleContext UniqueContext() => new([Implicit], [Original0, Original1], [Mutation],
        id => id == UniqueImpl.Id ? UniqueImpl : null,
        id => new[] { Prefix1, Suffix1 }.FirstOrDefault(m => m.Id == id), 3, 3, true,
        CorruptedImplicit: id => Find(id, Vaal1, Vaal2, Vaal3));

    static RuleContext BaseContext() => new([Implicit], [], [],
        _ => null,
        id => new[] { Prefix1, Prefix2, Prefix3, Prefix4, PrefixSameFamily, Suffix1 }.FirstOrDefault(m => m.Id == id), 3, 3, false,
        CorruptedImplicit: id => Find(id, Vaal1, Vaal2, Vaal3),
        EldritchImplicit: id => Find(id, Exarch1, Exarch2, Eater1));

    static FbModChoice Added(string id, string role) => new(id, role, [3]);

    static FbSpec Unique(params FbModChoice[] extra) => new(FoulbornMode.Unique, "Test Unique", "", "unique", 86, 0, false,
        [new("Impl", FoulbornRole.OwnImplicit, [15], 0), .. extra]);

    static FbSpec Base(string rarity, params FbModChoice[] extra) => new(FoulbornMode.Base, "", "base", rarity, 86, 0, false,
        [new("Impl", FoulbornRole.OwnImplicit, [15], 0), .. extra]);

    static FbModChoice Orig0 => new("Orig0", FoulbornRole.Original, [35], 0);
    static FbModChoice Orig1 => new("Orig1", FoulbornRole.Original, [35], 1);
    static FbModChoice Affix(string id, bool fractured = false) => new(id, FoulbornRole.Affix, [3], -1, fractured);

    [Fact]
    public void Plain_unique_passes_and_is_not_foulborn()
    {
        var plan = FoulbornRules.Check(Unique(Orig0, Orig1), UniqueContext(), out var errors);
        Assert.Empty(errors);
        Assert.NotNull(plan);
        Assert.False(plan.Foulborn);
    }

    [Fact]
    public void Mutation_replacing_a_slot_makes_the_item_foulborn()
    {
        var plan = FoulbornRules.Check(Unique(new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [7], 0), Orig1), UniqueContext(), out var errors);
        Assert.Empty(errors);
        Assert.True(plan!.Foulborn);
        Assert.Equal(["MutatedUniqueX", "Orig1"], plan.Explicits.Select(m => m.Mod.Id));
    }

    [Fact]
    public void Missing_slot_and_double_filled_slot_are_rejected()
    {
        Assert.Null(FoulbornRules.Check(Unique(Orig0), UniqueContext(), out var missing));
        Assert.Contains(missing, e => e.Contains("Modifier 2"));
        Assert.Null(FoulbornRules.Check(Unique(Orig0, new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [7], 0), Orig1), UniqueContext(), out var twice));
        Assert.Contains(twice, e => e.Contains("filled twice"));
    }

    [Fact]
    public void Mutation_not_of_this_unique_is_rejected()
    {
        Assert.Null(FoulbornRules.Check(Unique(new FbModChoice("MutatedUniqueOther", FoulbornRole.Mutated, [7], 0), Orig1), UniqueContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("not a Foulborn modifier"));
    }

    [Fact]
    public void Values_outside_range_rejected_and_empowered_stretches_range()
    {
        Assert.Null(FoulbornRules.Check(Unique(new FbModChoice("Orig0", FoulbornRole.Original, [41], 0), Orig1), UniqueContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("outside 30 to 40"));
        var plan = FoulbornRules.Check(Unique(new FbModChoice("Orig0", FoulbornRole.Original, [80], 0, Empowered: true), Orig1), UniqueContext(), out errors);
        Assert.Empty(errors);
        Assert.NotNull(plan);
        Assert.Null(FoulbornRules.Check(Unique(new FbModChoice("Orig0", FoulbornRole.Original, [81], 0, Empowered: true), Orig1), UniqueContext(), out _));
    }

    [Fact]
    public void Only_one_empowered_modifier()
    {
        Assert.Null(FoulbornRules.Check(Unique(new FbModChoice("Orig0", FoulbornRole.Original, [35], 0, Empowered: true),
            new("Orig1", FoulbornRole.Original, [35], 1, Empowered: true)), UniqueContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("Only one modifier can be empowered"));
    }

    [Theory]
    [InlineData(-10, -20, 0)]
    [InlineData(10, 10, 20)]
    [InlineData(-5, -10, 10)]
    public void Bounds_stretch_away_from_zero(int min, int expectedLow, int expectedHigh)
    {
        int max = min < 0 && expectedHigh == 0 ? 0 : Math.Abs(min);
        var (low, high) = FoulbornRules.Bounds(new FbStatRange("s", min, max), empowered: true);
        Assert.Equal((expectedLow, expectedHigh), (low, high));
    }

    [Fact]
    public void Unique_extra_affix_must_be_single_and_fractured()
    {
        Assert.NotNull(FoulbornRules.Check(Unique(Orig0, Orig1, Affix("Pre1", fractured: true)), UniqueContext(), out _));
        Assert.Null(FoulbornRules.Check(Unique(Orig0, Orig1, Affix("Pre1")), UniqueContext(), out var unfractured));
        Assert.Contains(unfractured, e => e.Contains("must be fractured"));
        Assert.Null(FoulbornRules.Check(Unique(Orig0, Orig1, Affix("Pre1", true), Affix("Suf1", true)), UniqueContext(), out var two));
        Assert.Contains(two, e => e.Contains("one extra affix"));
    }

    [Fact]
    public void Unique_implicits_capped_at_three_and_unknown_rejected()
    {
        Assert.NotNull(FoulbornRules.Check(Unique(Orig0, Orig1, new FbModChoice("UniqueImplA", FoulbornRole.UniqueImplicit, [15])), UniqueContext(), out _));
        Assert.Null(FoulbornRules.Check(Unique(Orig0, Orig1, new FbModChoice("Nope", FoulbornRole.UniqueImplicit, [15])), UniqueContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("not a unique modifier"));
    }

    [Fact]
    public void Base_cannot_be_foulborn()
    {
        Assert.Null(FoulbornRules.Check(Base("rare", new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [7], 0)), BaseContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("only a unique"));
    }

    [Fact]
    public void Rare_side_limit_allows_one_more_only_when_side_fractured()
    {
        Assert.NotNull(FoulbornRules.Check(Base("rare", Affix("Pre1"), Affix("Pre2"), Affix("Pre3")), BaseContext(), out _));
        Assert.Null(FoulbornRules.Check(Base("rare", Affix("Pre1"), Affix("Pre2"), Affix("Pre3"), Affix("Pre4")), BaseContext(), out _));
        var plan = FoulbornRules.Check(Base("rare", Affix("Pre1", true), Affix("Pre2", true), Affix("Pre3", true), Affix("Pre4", true)), BaseContext(), out var errors);
        Assert.Empty(errors);
        Assert.Equal(4, plan!.FracturedCount);
    }

    [Fact]
    public void Magic_and_normal_limits()
    {
        Assert.NotNull(FoulbornRules.Check(Base("magic", Affix("Pre1"), Affix("Suf1")), BaseContext(), out _));
        Assert.Null(FoulbornRules.Check(Base("magic", Affix("Pre1"), Affix("Pre2")), BaseContext(), out _));
        Assert.Null(FoulbornRules.Check(Base("normal", Affix("Pre1")), BaseContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("normal item"));
    }

    [Fact]
    public void Same_family_affixes_rejected_once()
    {
        Assert.Null(FoulbornRules.Check(Base("rare", Affix("Pre1"), Affix("Pre1b")), BaseContext(), out var errors));
        Assert.Single(errors, e => e.Contains("same modifier family"));
    }

    [Fact]
    public void Quality_rules()
    {
        var spec = Base("rare") with { Quality = 10 };
        Assert.Null(FoulbornRules.Check(spec, BaseContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("no quality"));
        Assert.Null(FoulbornRules.Check(Unique(Orig0, Orig1) with { Quality = 21 }, UniqueContext(), out errors));
        Assert.Contains(errors, e => e.Contains("Quality must be"));
    }

    [Fact]
    public void Mutation_only_replaces_its_own_original()
    {
        var context = UniqueContext() with { MutationSlots = new Dictionary<string, IReadOnlyList<int>> { ["MutatedUniqueX"] = [1] } };
        Assert.Null(FoulbornRules.Check(Unique(new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [7], 0), Orig1), context, out var errors));
        Assert.Contains(errors, e => e.Contains("replaces only"));
        Assert.NotNull(FoulbornRules.Check(Unique(Orig0, new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [7], 1)), context, out _));
    }

    [Fact]
    public void Volatile_lets_unique_mods_go_past_their_roll()
    {
        var spec = Unique(new FbModChoice("Orig0", FoulbornRole.Original, [49], 0), Orig1) with { Volatile = true, Corrupted = true };
        Assert.NotNull(FoulbornRules.Check(spec, UniqueContext(), out var errors));
        Assert.Empty(errors);
        Assert.Null(FoulbornRules.Check(spec with { Volatile = false }, UniqueContext(), out _));
        Assert.Null(FoulbornRules.Check(Unique(new FbModChoice("Orig0", FoulbornRole.Original, [50], 0), Orig1) with { Volatile = true }, UniqueContext(), out _));
        Assert.Null(FoulbornRules.Check(Base("rare") with { Volatile = true }, BaseContext(), out var baseErrors));
        Assert.Contains(baseErrors, e => e.Contains("Volatile"));
    }

    [Theory]
    [InlineData(2, 4, 2, 5)]
    [InlineData(30, 40, 23, 49)]
    [InlineData(-20, -10, -24, -8)]
    public void Volatile_bounds(int min, int max, int low, int high) =>
        Assert.Equal((low, high), FoulbornBounds.Of(new FbStatRange("s", min, max), empowered: false, volatileScaled: true));

    [Fact]
    public void Unscalable_stat_keeps_its_range_under_volatile() =>
        Assert.Equal((2, 4), FoulbornBounds.Of(new FbStatRange("s", 2, 4, Scalable: false), empowered: false, volatileScaled: true));

    [Fact]
    public void Corruption_implicit_needs_a_corrupted_item()
    {
        var vaal = Added("Vaal1", FoulbornRole.CorruptedImplicit);
        Assert.Null(FoulbornRules.Check(Base("rare", vaal), BaseContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("Only a corrupted item"));

        var plan = FoulbornRules.Check(Base("rare", vaal) with { Corrupted = true }, BaseContext(), out errors);
        Assert.Empty(errors);
        Assert.Equal(["Impl", "Vaal1"], plan!.Implicits.Select(m => m.Mod.Id));
    }

    [Fact]
    public void Corrupted_unique_takes_a_corruption_implicit_after_its_own()
    {
        var spec = Unique(Orig0, Orig1, Added("Vaal1", FoulbornRole.CorruptedImplicit), new FbModChoice("UniqueImplA", FoulbornRole.UniqueImplicit, [15]))
            with { Corrupted = true };
        var plan = FoulbornRules.Check(spec, UniqueContext(), out var errors);
        Assert.Empty(errors);
        Assert.Equal(["Impl", "UniqueImplA", "Vaal1"], plan!.Implicits.Select(m => m.Mod.Id));
    }

    [Fact]
    public void At_most_two_corruption_implicits()
    {
        var spec = Base("rare", Added("Vaal1", FoulbornRole.CorruptedImplicit), Added("Vaal2", FoulbornRole.CorruptedImplicit),
            Added("Vaal3", FoulbornRole.CorruptedImplicit)) with { Corrupted = true };
        Assert.Null(FoulbornRules.Check(spec, BaseContext(), out var errors));
        Assert.Contains(errors, e => e.Contains($"At most {FoulbornProtocol.MaxCorruptedImplicits} corruption"));
    }

    [Fact]
    public void Unknown_corruption_implicit_is_rejected()
    {
        var spec = Base("rare", Added("Pre1", FoulbornRole.CorruptedImplicit)) with { Corrupted = true };
        Assert.Null(FoulbornRules.Check(spec, BaseContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("not a corruption implicit"));
    }

    [Fact]
    public void One_exarch_and_one_eater_implicit()
    {
        var plan = FoulbornRules.Check(Base("rare", Added("EaterA1", FoulbornRole.EldritchImplicit), Added("ExarchA1", FoulbornRole.EldritchImplicit)),
            BaseContext(), out var errors);
        Assert.Empty(errors);
        Assert.Equal(["Impl", "ExarchA1", "EaterA1"], plan!.Implicits.Select(m => m.Mod.Id));

        Assert.Null(FoulbornRules.Check(Base("rare", Added("ExarchA1", FoulbornRole.EldritchImplicit), Added("ExarchB1", FoulbornRole.EldritchImplicit)),
            BaseContext(), out errors));
        Assert.Contains(errors, e => e.Contains("one Searing Exarch"));
    }

    [Fact]
    public void Unique_gets_no_eldritch_implicit()
    {
        Assert.Null(FoulbornRules.Check(Unique(Orig0, Orig1, Added("ExarchA1", FoulbornRole.EldritchImplicit)), UniqueContext(), out var errors));
        Assert.Contains(errors, e => e.Contains("normal, magic and rare items only"));
    }

    [Fact]
    public void Legacy_value_of_a_mutation_is_checked_against_its_own_range()
    {
        // The same modifier listed as it is now (5-10) and with its legacy values (12-20).
        var legacy = Mutation with { Stats = [new FbStatRange("int", 12, 20)], Source = "legacy" };
        var context = UniqueContext() with { Mutations = [Mutation, legacy] };
        var plan = FoulbornRules.Check(Unique(new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [15], 0), Orig1), context, out var errors);
        Assert.Empty(errors);
        Assert.Same(legacy, plan!.Explicits.First().Mod);
        Assert.Same(Mutation, FoulbornRules.Check(Unique(new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [7], 0), Orig1),
            context, out _)!.Explicits.First().Mod);
        Assert.Null(FoulbornRules.Check(Unique(new FbModChoice("MutatedUniqueX", FoulbornRole.Mutated, [11], 0), Orig1), context, out var between));
        Assert.Contains(between, e => e.Contains("outside 5 to 10"));
    }
}
