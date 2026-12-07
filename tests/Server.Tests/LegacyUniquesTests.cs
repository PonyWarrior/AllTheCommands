using DualMod.AllTheCommands.Server.Foulborn;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class LegacyUniquesTests
{
    const string Table =
        "# comment\n" +
        "The Anvil\tPre 2.6.0\tAmber Amulet\tStrengthImplicitAmulet1\tAdditionalBlockUnique__2[8,8] | ReducedAttackSpeedUniqueAmulet16\n" +
        "Bad row\twith too few columns\n" +
        "Doryani's Delusion\tPurity of Fire: Fire Pre 3.29.0\tTitan Greaves\t\tAddedFireDamageUnique__3 | ReflectUnique[200,200][-250,250]\r\n";

    [Fact]
    public void Parse_reads_mods_ranges_and_empty_implicits()
    {
        var rows = LegacyUniques.Parse(Table);
        Assert.Equal(2, rows.Count);

        var anvil = rows[0];
        Assert.Equal("The Anvil", anvil.Unique);
        Assert.Equal("The Anvil (Pre 2.6.0)", anvil.EntryName);
        Assert.Equal("Amber Amulet", anvil.Base);
        Assert.Equal("StrengthImplicitAmulet1", Assert.Single(anvil.Implicits).Id);
        Assert.Equal(new LegacyMod("AdditionalBlockUnique__2", [(8, 8)]), anvil.Explicits[0], LegacyModComparer.Instance);
        Assert.Empty(anvil.Explicits[1].Ranges);

        var doryani = rows[1];
        Assert.Empty(doryani.Implicits);
        Assert.Equal([(200, 200), (-250, 250)], doryani.Explicits[1].Ranges);
    }

    [Fact]
    public void Shipped_table_is_embedded()
    {
        Assert.True(LegacyUniques.Rows.Count > 1000);
        Assert.Contains(LegacyUniques.Rows, r => r.EntryName == "The Anvil (Pre 2.6.0)");
        // A 3.29 game's own version of a unique is never legacy (PoB's "Pre 3.30.0" is how the unique is in 3.29).
        Assert.DoesNotContain(LegacyUniques.Rows, r => r.Version.Contains("Pre 3.30", StringComparison.Ordinal));
        Assert.Equal(LegacyUniques.Rows.Count, LegacyUniques.Rows.Select(r => r.EntryName).Distinct().Count());
    }

    [Fact]
    public void Same_version_on_two_bases_names_the_base()
    {
        var rows = LegacyUniques.Parse(
            "D\tPre 1.0.0\tTitan Greaves\t\tModA\n" +
            "D\tPre 1.0.0\tTitan Gauntlets\t\tModB\n" +
            "D\tPre 2.0.0\tTitan Greaves\t\tModC\n");
        Assert.Equal(["D (Pre 1.0.0, Titan Greaves)", "D (Pre 1.0.0, Titan Gauntlets)", "D (Pre 2.0.0)"], rows.Select(r => r.EntryName));
    }

    [Fact]
    public void Same_content_twice_keeps_the_first_version_only()
    {
        var rows = LegacyUniques.Parse(
            "A\tPre 1.0.0\tRing\t\tModA[1,2]\n" +
            "A\tPre 2.0.0\tRing\t\tModA[1,2]\n" +
            "A\tPre 3.0.0\tRing\t\tModA[1,3]\n");
        Assert.Equal(["Pre 1.0.0", "Pre 3.0.0"], rows.Select(r => r.Version));
    }

    static (int Min, int Max) Own(string id, int stat) => (10, 20);

    [Fact]
    public void SameAs_current_when_mods_and_ranges_match()
    {
        var legacy = LegacyUniques.Parse("A\tPre 1.0.0\tRing\tImp\tModB | ModA[10,20]\n")[0];
        Assert.True(LegacyUniques.SameAs(legacy, ["Imp"], ["ModA", "ModB"], Own));
    }

    [Theory]
    [InlineData("A\tPre 1.0.0\tRing\tImp\tModA[10,25] | ModB\n")]   // older range
    [InlineData("A\tPre 1.0.0\tRing\tImp\tModA | ModC\n")]          // older modifier
    [InlineData("A\tPre 1.0.0\tRing\tImp\tModA\n")]                 // a modifier fewer
    [InlineData("A\tPre 1.0.0\tRing\tOther\tModA | ModB\n")]        // other implicit
    public void SameAs_differs(string row)
    {
        var legacy = LegacyUniques.Parse(row)[0];
        Assert.False(LegacyUniques.SameAs(legacy, ["Imp"], ["ModA", "ModB"], Own));
    }

    sealed class LegacyModComparer : IEqualityComparer<LegacyMod>
    {
        public static readonly LegacyModComparer Instance = new();
        public bool Equals(LegacyMod? x, LegacyMod? y) => x is not null && y is not null && x.Id == y.Id && x.Ranges.SequenceEqual(y.Ranges);
        public int GetHashCode(LegacyMod obj) => obj.Id.GetHashCode(StringComparison.Ordinal);
    }
}
