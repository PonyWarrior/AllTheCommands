#nullable enable
// The unique roll editor's Gateway side for 'all-the-commands'. Like AllTheCommandsLocalExileEntry.cs and
// FoulbornGatewayHost.cs, LocalExile's ModHost compiles this file at load time against the live Gateway.
// - FoulbornGameCatalog.UniqueDetail (FoulbornGatewayHost.cs): a unique's implicits and explicits with their own roll
//   ranges and the client's wording, the same view the Foulborn Creator shows;
// - UniqueCatalog.Find + Create + RollsOf: the unique made with its name word, art and sockets, from the same seed per
//   name as UniqueDetail, so its modifiers are the ones listed;
// - Game.ItemsOf + PlayerInventories + InstanceItems.InventoryChange + Program.Send: the delivery /item uses.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;

public sealed class UniqueRollsGatewayHost(Func<string, Player?> playerOf, Action<string> log) : IUniqueRollsHost
{
    public RollsResponse Describe(string connectionId, RollsRequest request)
    {
        if (playerOf(connectionId) is not { } player)
            return new RollsResponse(request.RequestId, request.Unique, false, "The character is not in game.", []);
        var catalog = FoulbornGameCatalog.For(Game.ItemsFor(player), Game.UniquesFor(player), Game.RollsFor(player), Game.EssencesFor(player));
        if (catalog.UniqueDetail(request.Unique) is not { } detail)
            return new RollsResponse(request.RequestId, request.Unique, false, $"The server has no rolls for \"{request.Unique}\".", []);

        var mods = detail.Implicits.Select(m => Mod(m, "implicit")).Concat(detail.Explicits.Select(m => Mod(m, "explicit"))).ToList();
        return new RollsResponse(request.RequestId, request.Unique, true, null, mods);
    }

    static RollMod Mod(FbModInfo info, string section) =>
        new(info.Id, section, info.Lines, [.. info.Stats.Select(s => new RollValue(s.Stat, s.Min, s.Max, s.Max))]);

    public async Task<RollsBuildResponse> BuildAsync(string connectionId, RollsBuildRequest request, CancellationToken cancellationToken)
    {
        RollsBuildResponse Fail(string message) => new(request.RequestId, request.Unique, false, message);
        if (playerOf(connectionId) is not { } player)
            return Fail("The character is not in game.");

        var items = Game.ItemsFor(player);
        var uniques = Game.UniquesFor(player);
        if (uniques.Find(request.Unique) is not { } definition
            || uniques.Create(definition, new Random(Seed(request.Unique))) is not { } item
            || items.ByHash(item.TypeHash) is not { } type)
            return Fail($"The server cannot make \"{request.Unique}\".");

        // The implicits, then the explicits, each as UniqueDetail lists them (a modifier missing from the data is not
        // listed there either); request.Values holds one list per listed modifier.
        var rolls = uniques.RollsOf(item);
        var listed = item.Mods.Where(m => m.Section == ModSection.Implicit)
            .Concat(item.Mods.Where(m => m.Section == ModSection.Explicit))
            .Where(m => items.Mods.ByHash(m.Hash) is not null)
            .ToList();
        if (request.Values.Count != listed.Count)
            return Fail("The modifiers changed; pick the unique again.");

        var chosen = new Dictionary<ItemMod, ItemMod>(ReferenceEqualityComparer.Instance);
        for (int k = 0; k < listed.Count; k++)
        {
            ItemMod original = listed[k];
            ModCatalog.Mod mod = items.Mods.ByHash(original.Hash)!;
            IReadOnlyList<int> wanted = request.Values[k];
            var values = original.Values.ToArray();
            for (int i = 0; i < values.Length && i < wanted.Count; i++)
            {
                var (min, max) = rolls?.Invoke(mod, original.Section, i) ?? mod.RangeAt(i);
                values[i] = Math.Clamp(wanted[i], Math.Min(min, max), Math.Max(min, max));
            }
            chosen[original] = original with { Values = values };
        }
        item = item with { Mods = [.. item.Mods.Select(m => chosen.TryGetValue(m, out var c) ? c : m)] };

        cancellationToken.ThrowIfCancellationRequested();
        var inventory = Game.ItemsOf(player);
        if (inventory.FreeCell(PlayerInventories.MainInventory, type.Width, type.Height, Game.ShapeOf) is not { } cell)
            return Fail($"No room in the inventory for a {type.Width}x{type.Height} item.");
        var added = inventory.Put(PlayerInventories.MainInventory, new InventoryItem(inventory.NewItemId(), cell.X, cell.Y, item));
        await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(PlayerInventories.MainInventory),
            inventory.NextRevision(PlayerInventories.MainInventory), [], [added]), $"0x00bf inventory 1: rolls {request.Unique}");
        log($"Unique rolls: {request.Unique} for {player.Character.Name}");
        return new RollsBuildResponse(request.RequestId, request.Unique, true, $"{request.Unique} is in your inventory.");
    }

    // The same seed per name as the Foulborn Creator's CreateUnique (FoulbornGatewayHost.cs), so a unique that rolls which
    // modifiers it has, as Watcher's Eye does, gets the ones UniqueDetail listed.
    static int Seed(string text)
    {
        unchecked
        {
            int hash = (int)2166136261;
            foreach (char c in text.ToLowerInvariant()) hash = (hash ^ c) * 16777619;
            return hash & 0x7fffffff;
        }
    }
}
