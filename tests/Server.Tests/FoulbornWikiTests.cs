using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class FoulbornWikiTests
{
    static FbModInfo Mod(string id, params string[] lines) => new(id, "", 3, 1, [], [], [], lines, "", 0);

    [Fact]
    public void Shipped_table_is_embedded_and_complete()
    {
        Assert.Equal(363, FoulbornWiki.Rows.Count);
        var mageblood = Assert.Single(FoulbornWiki.RowsFor("Mageblood", FoulbornWiki.Rows));
        Assert.StartsWith("Rightmost", mageblood.Foulborn);
        Assert.Equal(3, FoulbornWiki.RowsFor("Headhunter", FoulbornWiki.Rows).Count);
        Assert.Contains(FoulbornWiki.Rows, r => r.Kind == "mirage");
        Assert.Contains(FoulbornWiki.Rows, r => r.Kind == "legacy");
    }

    [Theory]
    [InlineData("+(20-40)% to Fire Resistance", "+30% to Fire Resistance")]
    [InlineData("-(40-30) Chaos Damage taken", "-35 Chaos Damage taken")]
    [InlineData("Adds (20-24) to (38-46) Fire Damage to Spells", "Adds 22 to 40 Fire Damage to Spells")]
    [InlineData("75% increased Effect | Radius: Medium", "75% increased Effect")]
    [InlineData("Curse Skills have (-30-30)% reduced Skill Effect Duration", "Curse Skills have (-30--10)% reduced Skill Effect Duration")]
    public void Normalize_ignores_numbers(string a, string b) =>
        Assert.Equal(FoulbornWiki.Normalize(a), FoulbornWiki.Normalize(b));

    [Fact]
    public void Link_pairs_foulborn_mod_with_its_original_and_drops_strangers()
    {
        var rows = FoulbornWiki.RowsFor("Mageblood", FoulbornWiki.Rows);
        var explicits = new[]
        {
            Mod("Dex", "+(30-50) to Dexterity"),
            Mod("Leftmost", "Leftmost (2-4) Magic Utility Flasks constantly apply their Flask Effects to you"),
        };
        var mutations = new[]
        {
            Mod("MutatedUniqueBelt43Rightmost", "Rightmost (2-4) Magic Utility Flasks constantly apply their Flask Effects to you"),
            Mod("MutatedUniqueBelt43Other", "Something another unique with this art gets"),
        };
        var link = Assert.Single(FoulbornWiki.Link(rows, explicits, mutations));
        Assert.Equal("MutatedUniqueBelt43Rightmost", link.Mutation.Id);
        Assert.Equal([1], link.Slots);
        Assert.Equal(1, FoulbornWiki.Count(rows, mutations));
    }

    [Fact]
    public void One_original_may_have_several_foulborn_mods()
    {
        var rows = FoulbornWiki.RowsFor("Ancestral Vision", FoulbornWiki.Rows);
        var explicits = new[]
        {
            Mod("Dex", "+(5-10) to Dexterity"),
            Mod("Ailments", "Modifiers to Chance to Suppress Spell Damage also apply to Chance to Avoid Elemental Ailments at 50% of their Value"),
        };
        var mutations = new[]
        {
            Mod("A", "Modifiers to Chance to Suppress Spell Damage also apply to Chance to Defend with 200% of Armour at 50% of their Value"),
            Mod("B", "Prevent +4% of Suppressed Spell Damage"),
            Mod("C", "+7% chance to Suppress Spell Damage"),
        };
        var links = FoulbornWiki.Link(rows, explicits, mutations);
        Assert.Equal([1], links.Single(l => l.Mutation.Id == "A").Slots);
        Assert.Equal([1], links.Single(l => l.Mutation.Id == "B").Slots);
        Assert.Equal([0], links.Single(l => l.Mutation.Id == "C").Slots);
    }

    [Fact]
    public void Candidates_find_a_shared_foulborn_mod_under_another_art()
    {
        var rows = FoulbornWiki.RowsFor("The Pandemonius", FoulbornWiki.Rows);
        var own = new[] { Mod("MutatedUniqueAmuletPandemoniusChill", "Cannot be Chilled") };
        var all = new[]
        {
            own[0],
            Mod("MutatedUniqueAmuletHalcyonColdTaken", "10% of Physical Damage from Hits taken as Cold Damage"),
            Mod("MutatedUniqueSomethingElse", "Unrelated"),
        };
        var candidates = FoulbornWiki.Candidates(rows, own, all);
        Assert.Equal(["MutatedUniqueAmuletPandemoniusChill", "MutatedUniqueAmuletHalcyonColdTaken"], candidates.Select(m => m.Id));
        Assert.Equal(2, FoulbornWiki.Count(rows, candidates));
    }

    [Theory]
    [InlineData("Khatal's Weeping", "Life Flasks gain (1-3) Charges every 3 seconds")]
    [InlineData("Anathema", "Curse Skills have (-30-30)% increased Skill Effect Duration")]
    [InlineData("Berek's Respite", "Shocked Enemies you Kill Explode, dealing 5% of", "their Life as Lightning Damage which cannot Shock")]
    [InlineData("The Blue Dream", "Passives granting Lightning Resistance or all Elemental Resistances in Radius", "also grant increased Maximum Energy Shield at 75% of its value")]
    [InlineData("Dyadian Dawn", "All Damage with Hits can Ignite")]
    [InlineData("The Oppressor", "(10-15)% chance to Avoid Damage of each Type from Hits")]
    [InlineData("Ylfeban's Trickery", "Retaliation Skills have 200% Arcane Might")]
    public void Client_wording_matches_the_table(string unique, params string[] lines) =>
        Assert.Equal(1, FoulbornWiki.Count(FoulbornWiki.RowsFor(unique, FoulbornWiki.Rows), [Mod("M", lines)]));
}
