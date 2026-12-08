#nullable enable
// /voidstones: the Atlas's four Voidstones into the inventory. Compiled by LocalExile's ModHost against the live Gateway,
// like AllTheCommandsLocalExileEntry.cs.
//
// Gateway APIs used (all public):
// - MapBossFights.Current.Stones: each Voidstone's Atlas slot and item Id (AtlasVoidstoneSlots).
// - Game.SocketedVoidstoneMask: the slots the account already has socketed.
// - Game.ItemsFor(player).Find + ItemCatalog.Create + Game.ItemsOf + InstanceItems.InventoryChange: the delivery /item uses.
// Only the items are given: socketing one on the Atlas (AtlasFeature.SocketVoidstone) sets its quest flag and the
// league flags, as with a Voidstone a pinnacle boss dropped.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using GameServer.Modding;

public static class VoidstonesGatewayCommand
{
    public const string Usage = "/voidstones (dev: puts the Atlas Voidstones not yet socketed into the inventory; socket them on the Atlas)";

    public static IDisposable Register(string owner) =>
        GameEvents.Command(owner, AllTheCommandsProtocol.VoidstonesCommand, Usage, (player, _) => GiveAsync(player));

    private static async Task GiveAsync(Player player)
    {
        int socketed = Game.SocketedVoidstoneMask(player);
        var types = Game.ItemsFor(player);
        var inventory = Game.ItemsOf(player);
        byte main = PlayerInventories.MainInventory;

        var held = inventory.Items(main).Select(i => types.ByHash(i.Item.TypeHash)?.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var added = new List<InventoryItem>();
        var names = new List<string>();
        var problems = new List<string>();
        foreach (var stone in MapBossFights.Current.Stones.OrderBy(s => s.Slot))
        {
            if (stone.Slot is >= 0 and < 4 && (socketed & (1 << stone.Slot)) != 0) continue;
            if (held.Contains(stone.ItemId)) continue;
            if (types.Find(stone.ItemId) is not { } type)
            {
                problems.Add($"no item {stone.ItemId}");
                continue;
            }
            if (inventory.FreeCell(main, type.Width, type.Height, Game.ShapeOf) is not { } cell)
            {
                problems.Add($"no room for {type.Name}");
                continue;
            }
            added.Add(inventory.Put(main, new InventoryItem(inventory.NewItemId(), cell.X, cell.Y, ItemCatalog.Create(type))));
            names.Add(type.Name);
        }

        if (added.Count > 0)
            await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(main),
                inventory.NextRevision(main), [], added), $"0x00bf inventory 1: /voidstones {added.Count}");

        string text = added.Count > 0
            ? $"Voidstones in your inventory: {string.Join(", ", names)}. Click one to socket it on the Atlas."
            : MapBossFights.Current.Stones.Count == 0 ? "The server has no Voidstones (AtlasVoidstoneSlots is missing)."
            : problems.Count == 0 ? "Every Voidstone is already socketed on the Atlas or in your inventory."
            : "No Voidstone was given.";
        if (problems.Count > 0) text += $" ({string.Join("; ", problems)})";
        await player.Commands!.Reply(text);
    }
}
