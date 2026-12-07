using GameServer.Core.Protocol.Instance;
using Xunit;

namespace AllTheCommands.EditCheck;

/// <summary>Editing a held item (FoulbornGameCatalog.Edit) against LocalExile's own Item: what a code carries is
/// replaced, everything else is kept, and nothing is lost or duplicated.</summary>
public sealed class EditTests
{
    static readonly string[] Components = ["Base", "Mods", "Sockets", "Quality", "Armour"];

    static Item Held() => new Item(42, Components, 7)
    {
        ItemLevel = 84, Quality = 20, Rarity = ItemRarity.Rare, NameWords = [1, 2], DefenceBaseRoll = 30,
        AlternateQualityType = 3, StackSize = 1, Intangibility = 5, ScryingAreaHash = 99, GemFlags = 4,
        SkinTransferSource = new Item(77, ["Base"], 1), OriginalItem = new Item(78, ["Base"], 1),
        Sockets = [new ItemSocket(SocketColour.Red, new Item(500, ["Base"], 1)), new ItemSocket(SocketColour.Blue)], Links = [2],
        Mods = [new ItemMod(ModSection.Explicit, 10, [5]), new ItemMod(ModSection.Scourge, 11, [1]), new ItemMod(ModSection.Hidden, 12, [1])],
    };

    static Item Made(ItemRarity rarity = ItemRarity.Rare, params ItemSocket[] sockets) => new Item(42, Components, 9)
    {
        ItemLevel = 86, Quality = 28, Rarity = rarity, NameWords = [8, 9], Mirrored = true, FracturedCount = 1,
        Sockets = sockets.Length > 0 ? sockets : [new ItemSocket(SocketColour.Red), new ItemSocket(SocketColour.Blue)], Links = [2],
        Mods = [new ItemMod(ModSection.Enchant, 20, [1]), new ItemMod(ModSection.Explicit, 21, [7])],
    };

    [Fact]
    public void Keeps_every_uncarried_field_and_replaces_the_carried_ones()
    {
        var kept = new List<string>();
        var item = FoulbornGameCatalog.Edit(Held(), Made(), kept, out var error)!;
        Assert.Null(error);
        // Carried by the code: from the new item.
        Assert.Equal(86, item.ItemLevel);
        Assert.Equal(28, item.Quality);
        Assert.True(item.Mirrored);
        Assert.Equal(1, item.FracturedCount);
        Assert.Equal(9, item.VisualIdentity);
        // Not carried: from the held item.
        Assert.Equal(30, item.DefenceBaseRoll);
        Assert.Equal((byte?)3, item.AlternateQualityType);
        Assert.Equal(5, item.Intangibility);
        Assert.Equal((ushort?)99, item.ScryingAreaHash);
        Assert.Equal(4, item.GemFlags);
        Assert.Equal(77u, item.SkinTransferSource!.TypeHash);
        Assert.Equal(78u, item.OriginalItem!.TypeHash);
        Assert.Equal([1u, 2u], item.NameWords);
        // Mods: the new item's, then the held scourge and hidden ones.
        Assert.Equal([(ModSection.Enchant, (ushort)20), (ModSection.Explicit, (ushort)21), (ModSection.Scourge, (ushort)11), (ModSection.Hidden, (ushort)12)],
            item.Mods.Select(m => (m.Section, m.Hash)));
        // Same sockets: the held ones, gem included.
        Assert.Equal(500u, item.Sockets[0].Gem!.TypeHash);
        Assert.Contains("rare name", kept);
        Assert.Contains("1 socketed gem(s)", kept);
    }

    [Fact]
    public void Changed_sockets_with_gems_are_refused_not_dropped()
    {
        var made = Made(ItemRarity.Rare, new ItemSocket(SocketColour.Green), new ItemSocket(SocketColour.Blue));
        Assert.Null(FoulbornGameCatalog.Edit(Held(), made, [], out var error));
        Assert.Contains("gem", error);
        var noGems = Held() with { Sockets = [new ItemSocket(SocketColour.Red), new ItemSocket(SocketColour.Blue)] };
        var item = FoulbornGameCatalog.Edit(noGems, made, [], out error)!;
        Assert.Equal(SocketColour.Green, item.Sockets[0].Colour);
    }

    [Fact]
    public void A_unique_keeps_its_own_name_and_hidden_mods()
    {
        var made = Made(ItemRarity.Unique) with { Mods = [new ItemMod(ModSection.Explicit, 21, [7])] };
        var item = FoulbornGameCatalog.Edit(Held(), made, [], out _)!;
        Assert.Equal([8u, 9u], item.NameWords);
        Assert.DoesNotContain(item.Mods, m => m.Section == ModSection.Hidden);
        Assert.Contains(item.Mods, m => m.Section == ModSection.Scourge);
    }

    [Fact]
    public void Another_base_is_refused()
    {
        Assert.Null(FoulbornGameCatalog.Edit(Held(), Made() with { TypeHash = 43 }, [], out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void An_item_left_beside_the_held_one_loses_its_gems_and_skin_not_its_sockets()
    {
        var item = FoulbornGameCatalog.WithoutTakenOver(Held());
        Assert.Equal(2, item.Sockets.Count);
        Assert.All(item.Sockets, s => Assert.Null(s.Gem));
        Assert.Null(item.SkinTransferSource);
        Assert.Equal(30, item.DefenceBaseRoll);
    }
}
