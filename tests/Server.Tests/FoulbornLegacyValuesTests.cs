using DualMod.AllTheCommands.Server.Foulborn;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class FoulbornLegacyValuesTests
{
    [Fact]
    public void Shipped_table_is_embedded()
    {
        Assert.Equal(12, FoulbornLegacyValues.Rows.Count);
        var choir = Assert.Single(FoulbornLegacyValues.For("Choir of the Storm",
            "MutatedUniqueAmulet42ManaIncreasedPerOvercappedLightningResistUniqueAmulet42", FoulbornLegacyValues.Rows));
        Assert.Equal("3.28.0", choir.Version);
        Assert.Equal([(2, 2)], choir.Mod.Ranges);
        Assert.Equal(2, FoulbornLegacyValues.For("ghostwrithe",
            "MutatedUniqueBodyInt21MaximumEnergyShieldIsEqualToPercentOfMaximumLife", FoulbornLegacyValues.Rows).Count());
        Assert.All(FoulbornLegacyValues.Rows, r => Assert.StartsWith("MutatedUnique", r.Mod.Id));
    }

    [Fact]
    public void Parse_skips_comments_malformed_rows_and_rows_without_a_range()
    {
        var rows = FoulbornLegacyValues.Parse("# comment\n3.28.0\tA\tMutatedUniqueA[1,2][3,4]\tText\r\n" +
            "3.28.0\tB\tMutatedUniqueB\tNo range\n3.28.0\tC\tMutatedUniqueC[1,x]\tBad\n3.28.0\tD\tonly three\n");
        var row = Assert.Single(rows);
        Assert.Equal("A", row.Unique);
        Assert.Equal([(1, 2), (3, 4)], row.Mod.Ranges);
        Assert.Equal("Text", row.Wording);
    }
}
