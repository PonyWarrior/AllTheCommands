using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class FoulbornDraftTests
{
    static FbModInfo Mod(string id, int generation, int family, int min = 10, int max = 20) =>
        new(id, id, generation, 1, [], [family], [new FbStatRange(id + "_stat", min, max)], [id], "test", 0);

    static readonly FbUniqueInfo UniqueInfo = new("Test Unique", "base", "Base", "Ring", "Rings", 1);
    static readonly FbBaseInfo BaseInfo = new("base", "Base", "Ring", "Rings", 1, 1, 1, false, []);

    static FoulbornDraft UniqueDraft()
    {
        var draft = new FoulbornDraft();
        draft.StartUnique(new FbUniqueDetailResponse(1, UniqueInfo, BaseInfo, 80, [Mod("Impl", 3, 1)],
            [Mod("Orig0", 3, 2), Mod("Orig1", 3, 3)], [Mod("MutX", 3, 4)], null), new Random(1));
        return draft;
    }

    static FoulbornDraft RareDraft()
    {
        var draft = new FoulbornDraft();
        draft.StartBase(new FbBaseDetailResponse(1, BaseInfo, [Mod("Impl", 3, 1)], 3, 3, null), new Random(1), 86);
        return draft;
    }

    [Fact]
    public void Start_unique_fills_slots_with_values_in_range()
    {
        var draft = UniqueDraft();
        Assert.Equal(3, draft.Mods.Count);
        Assert.All(draft.Mods, m => Assert.InRange(m.Values[0], 10, 20));
        Assert.False(draft.IsFoulborn);
    }

    [Fact]
    public void Mutation_needs_selected_slot_and_remove_restores_original()
    {
        var draft = UniqueDraft();
        var mutation = Mod("MutX", 3, 4);
        Assert.NotNull(draft.CanAdd(mutation, FoulbornPool.Mutated, null));
        var slot = draft.Mods.First(m => m.Info.Id == "Orig0");
        Assert.Null(draft.CanAdd(mutation, FoulbornPool.Mutated, slot));
        draft.Add(mutation, FoulbornPool.Mutated, slot, new Random(1));
        Assert.True(draft.IsFoulborn);
        Assert.Equal(0, slot.Slot);
        Assert.True(draft.Remove(slot, new Random(1)));
        Assert.Equal("Orig0", slot.Info.Id);
        Assert.False(draft.IsFoulborn);
    }

    [Fact]
    public void Fixed_slots_cannot_be_removed() =>
        Assert.False(UniqueDraft() is var d && d.Remove(d.Mods[0], new Random(1)));

    [Fact]
    public void Unique_extra_affix_is_fractured_and_single()
    {
        var draft = UniqueDraft();
        var added = draft.Add(Mod("Pre1", 1, 10), FoulbornPool.Affix, null, new Random(1));
        Assert.True(added.Fractured);
        Assert.NotNull(draft.CanAdd(Mod("Suf1", 2, 20), FoulbornPool.Affix, null));
    }

    [Fact]
    public void Unique_implicits_capped()
    {
        var draft = UniqueDraft();
        for (int i = 0; i < FoulbornProtocol.MaxUniqueImplicits; i++)
            draft.Add(Mod("UI" + i, 3, 30 + i), FoulbornPool.UniqueImplicit, null, new Random(1));
        Assert.NotNull(draft.CanAdd(Mod("UI9", 3, 99), FoulbornPool.UniqueImplicit, null));
    }

    [Fact]
    public void Same_family_and_duplicates_blocked()
    {
        var draft = RareDraft();
        draft.Add(Mod("Pre1", 1, 10), FoulbornPool.Affix, null, new Random(1));
        Assert.NotNull(draft.CanAdd(Mod("Pre1", 1, 10), FoulbornPool.Affix, null));
        Assert.NotNull(draft.CanAdd(Mod("Pre1b", 1, 10), FoulbornPool.Affix, null));
    }

    [Fact]
    public void Rare_fourth_prefix_fractures_the_side_and_fifth_is_refused()
    {
        var draft = RareDraft();
        for (int i = 0; i < 4; i++)
            draft.Add(Mod("Pre" + i, 1, 10 + i), FoulbornPool.Affix, null, new Random(1));
        Assert.All(draft.Mods.Where(m => m.Role == FoulbornRole.Affix), m => Assert.True(m.Fractured));
        Assert.NotNull(draft.CanAdd(Mod("Pre9", 1, 99), FoulbornPool.Affix, null));
    }

    [Fact]
    public void Magic_allows_one_per_side()
    {
        var draft = RareDraft();
        draft.Rarity = "magic";
        draft.Add(Mod("Pre1", 1, 10), FoulbornPool.Affix, null, new Random(1));
        Assert.NotNull(draft.CanAdd(Mod("Pre2", 1, 11), FoulbornPool.Affix, null));
        Assert.Null(draft.CanAdd(Mod("Suf1", 2, 20), FoulbornPool.Affix, null));
    }

    [Fact]
    public void Empowered_is_exclusive_and_clamps_when_turned_off()
    {
        var draft = UniqueDraft();
        var a = draft.Mods[1];
        var b = draft.Mods[2];
        draft.SetEmpowered(a, true);
        Assert.Equal((10, 40), draft.Bounds(a, 0));
        a.Values[0] = 40;
        draft.SetEmpowered(b, true);
        Assert.False(a.Empowered);
        Assert.Equal(20, a.Values[0]);
    }

    [Fact]
    public void Parse_values_checks_count_number_and_bounds()
    {
        var draft = UniqueDraft();
        var mod = draft.Mods[1];
        Assert.Equal([15], draft.ParseValues(mod, "15", out _)!);
        Assert.Null(draft.ParseValues(mod, "15 16", out var count));
        Assert.NotNull(count);
        Assert.Null(draft.ParseValues(mod, "x", out _));
        Assert.Null(draft.ParseValues(mod, "21", out _));
    }

    [Fact]
    public void Roll_min_max()
    {
        var info = Mod("M", 1, 1, 3, 9);
        Assert.Equal([3], FoulbornDraft.Roll(info, FoulbornDraft.RollKind.Min, new Random(1)));
        Assert.Equal([9], FoulbornDraft.Roll(info, FoulbornDraft.RollKind.Max, new Random(1)));
    }

    [Fact]
    public void Preset_round_trips_spec()
    {
        var draft = UniqueDraft();
        draft.Add(Mod("MutX", 3, 4), FoulbornPool.Mutated, draft.Mods[1], new Random(1));
        var preset = draft.ToPreset("p");
        var copy = new FoulbornDraft();
        copy.Load(preset);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(draft.ToSpec()), System.Text.Json.JsonSerializer.Serialize(copy.ToSpec()));
        Assert.True(copy.Remove(copy.Mods[1], new Random(1)));
        Assert.Equal("Orig0", copy.Mods[1].Info.Id);
    }

    static FoulbornDraft LinkedDraft()
    {
        var draft = new FoulbornDraft();
        draft.StartUnique(new FbUniqueDetailResponse(1, UniqueInfo, BaseInfo, 80, [Mod("Impl", 3, 1)],
            [Mod("Orig0", 3, 2), Mod("Orig1", 3, 3, 2, 4)], [Mod("MutX", 3, 4), Mod("MutY", 3, 5)], null,
            [[1], []]), new Random(1));
        return draft;
    }

    [Fact]
    public void Foulborn_mod_goes_into_the_slot_of_its_original_without_a_selection()
    {
        var draft = LinkedDraft();
        Assert.Null(draft.CanAdd(Mod("MutX", 3, 4), FoulbornPool.Mutated, draft.Mods[1]));
        var target = draft.Add(Mod("MutX", 3, 4), FoulbornPool.Mutated, draft.Mods[1], new Random(1));
        Assert.Equal(1, target.Slot);
        Assert.Equal("Orig1", target.Original!.Id);
        Assert.Equal("Orig0", draft.Mods[1].Info.Id);
    }

    [Fact]
    public void Foulborn_mod_without_its_original_is_refused() =>
        Assert.NotNull(LinkedDraft().CanAdd(Mod("MutY", 3, 5), FoulbornPool.Mutated, null));

    [Fact]
    public void Volatile_scales_unique_mods_and_clamps_when_taken_back()
    {
        var draft = LinkedDraft();
        var flasks = draft.Mods[2];
        draft.SetVolatile(true);
        Assert.True(draft.Corrupted);
        Assert.Equal((2, 5), draft.Bounds(flasks, 0));
        Assert.Equal((10, 20), draft.Bounds(draft.Mods[0], 0));
        flasks.Values[0] = 5;
        Assert.True(draft.ToSpec().Volatile);
        draft.SetVolatile(false);
        Assert.Equal(4, flasks.Values[0]);
    }

    [Fact]
    public void Base_item_cannot_be_volatile()
    {
        var draft = RareDraft();
        draft.SetVolatile(true);
        Assert.False(draft.Volatile);
    }

    [Fact]
    public void Corruption_implicit_needs_corruption_and_goes_with_it()
    {
        var draft = RareDraft();
        var vaal = Mod("Vaal1", FoulbornProtocol.CorruptedGeneration, 30);
        Assert.NotNull(draft.CanAdd(vaal, FoulbornPool.Corrupted, null));
        draft.Corrupted = true;
        Assert.Null(draft.CanAdd(vaal, FoulbornPool.Corrupted, null));
        var added = draft.Add(vaal, FoulbornPool.Corrupted, null, new Random(1));
        Assert.Equal(FoulbornRole.CorruptedImplicit, added.Role);
        Assert.True(added.Added && added.IsImplicit);
        draft.Add(Mod("Vaal2", FoulbornProtocol.CorruptedGeneration, 31), FoulbornPool.Corrupted, null, new Random(1));
        Assert.NotNull(draft.CanAdd(Mod("Vaal3", FoulbornProtocol.CorruptedGeneration, 32), FoulbornPool.Corrupted, null));
        Assert.Equal(2, draft.RemoveCorruptedImplicits());
        Assert.DoesNotContain(draft.Mods, m => m.Role == FoulbornRole.CorruptedImplicit);
    }

    [Fact]
    public void One_eldritch_implicit_per_influence_on_a_base_only()
    {
        var draft = RareDraft();
        var exarch = Mod("ExarchA1", FoulbornProtocol.ExarchGeneration, 40);
        draft.Add(exarch, FoulbornPool.Eldritch, null, new Random(1));
        Assert.NotNull(draft.CanAdd(Mod("ExarchB1", FoulbornProtocol.ExarchGeneration, 41), FoulbornPool.Eldritch, null));
        Assert.Null(draft.CanAdd(Mod("EaterA1", FoulbornProtocol.EaterGeneration, 42), FoulbornPool.Eldritch, null));
        Assert.NotNull(UniqueDraft().CanAdd(exarch, FoulbornPool.Eldritch, null));
    }

    [Fact]
    public void Essence_mod_is_an_affix_within_the_limits()
    {
        var draft = RareDraft();
        draft.Rarity = "magic";
        var added = draft.Add(Mod("EssPre", 1, 50), FoulbornPool.Essence, null, new Random(1));
        Assert.Equal(FoulbornRole.Affix, added.Role);
        Assert.NotNull(draft.CanAdd(Mod("Pre2", 1, 51), FoulbornPool.Affix, null));
        Assert.Equal(FoulbornRole.Affix, draft.ToSpec().Mods.Single(m => m.Id == "EssPre").Role);
    }
}
