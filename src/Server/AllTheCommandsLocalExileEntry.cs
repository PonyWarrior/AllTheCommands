#nullable enable
// LocalExile Gateway IMod entry point for 'all-the-commands'. LocalExile's ModHost compiles this file at load time against
// the live Gateway (GameServer.Modding, GameServer.Gateway, game.dll), so it is the only file that touches Gateway types.
//
// Gateway APIs used (all public, no LocalExile changes):
// - GameEvents.CommandsBuilding.Subscribers(player): each mod's chat-command builder with its owner id, to list only the
//   GM Commands mod's commands (name, usage, argument kinds) exactly as it registers them.
// - Program.Commands(player) + GameEvents.RunCommandsBuilding + ChatCommands.RunAsync: the same path a typed chat
//   command takes (Modules/Core/Game/Player/Messages.cs), with Reply wrapped so the window also gets the replies.
// - Program.GameLogicOrNull.CompletionValues(kind): the catalogs the commands look their arguments up in.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using GameServer.Modding;
using LocalExile.Client.Sdk.Extend;
using LocalExile.Client.ServerBridge;

public sealed class AllTheCommandsLocalExileEntry : IMod, IDisposable
{
    private LocalExileGatewayHost? _gatewayHost;
    private AllTheCommandsServerMod? _serverMod;
    private FoulbornServer? _foulborn;
    private IDisposable? _voidstones;
    private IDisposable? _atlasAll;

    public void Load(IModContext mod)
    {
        // LECE's host claims every 0xA0 envelope, which hides other mods' channels from them (expandedcurrencies and
        // others that read Client.OnRuleset themselves). The wrapper only claims the bus's own channels.
        ChannelScopedGatewayAdapter? adapter = ChannelScopedGatewayAdapter.TryWrapDefault(typeof(GameEvents).Assembly, out string? adapterError);
        if (adapter is null)
            mod.Log($"[all-the-commands] could not scope the ruleset hook, other mods' 0xA0 channels may be blocked: {adapterError}");

        _gatewayHost = LocalExileGatewayHost.Create(mod, builder =>
        {
            builder
                .WithBridgeOptions(new ClientBridgeOptions
                {
                    ServerVersion = "LocalExile-3.29.3c",
                    HostRulesetId = IRulesetRegistry.DefaultHostChannelRulesetId,
                    DefaultChannel = AllTheCommandsProtocol.ChannelName,
                })
                .WithBus(
                    attach: true,
                    onDispatchError: (owner, ex) => mod.Log($"[all-the-commands] bus '{owner}' failed: {ex.Message}"));
            if (adapter is not null)
                builder.WithAdapter(adapter);
        });

        _serverMod = new AllTheCommandsServerMod(_gatewayHost.Bridge, new GatewayCommandHost(_gatewayHost), mod.Log);
        _serverMod.Attach();

        // This mod's own chat command, listed in the window next to GM Commands' (VoidstonesGatewayCommand.cs).
        _voidstones = VoidstonesGatewayCommand.Register(mod.Manifest.Id);
        _atlasAll = AtlasAllGatewayCommand.Register(mod.Manifest.Id);

        // The Foulborn Creator tab (FoulbornGatewayHost.cs): the item data and the item itself come from the live Gateway.
        LocalExileGatewayHost host = _gatewayHost;
        _foulborn = new FoulbornServer(_gatewayHost.Bridge, new FoulbornGatewayHost(
            connectionId => host.TryGetPlayer(connectionId, out object? obj) && obj is Player p && !p.Closed ? p : null,
            mod.Log), mod.Log);
        _foulborn.Attach();

        // The unique roll editor (UniqueRollsGatewayHost.cs), on the GM Commands channel.
        _serverMod.AttachRolls(new UniqueRollsGatewayHost(
            connectionId => host.TryGetPlayer(connectionId, out object? obj) && obj is Player p && !p.Closed ? p : null,
            mod.Log));
        mod.Log("Loaded 'all-the-commands' (GM Commands window bridge, Item Creator).");
    }

    public void Dispose()
    {
        _atlasAll?.Dispose();
        _atlasAll = null;
        _voidstones?.Dispose();
        _voidstones = null;
        _foulborn?.Dispose();
        _foulborn = null;
        _serverMod?.Dispose();
        _serverMod = null;
        _gatewayHost?.Dispose();
        _gatewayHost = null;
    }

    private sealed class GatewayCommandHost(LocalExileGatewayHost gatewayHost) : ICommandHost
    {
        private static readonly TimeSpan ValuesLifetime = TimeSpan.FromMinutes(2);
        private readonly ConcurrentDictionary<string, (DateTime Built, IReadOnlyList<ValueOption> Values)> _values =
            new(StringComparer.OrdinalIgnoreCase);

        private Player? PlayerOf(string connectionId) =>
            gatewayHost.TryGetPlayer(connectionId, out object? obj) && obj is Player p && !p.Closed ? p : null;

        public (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId, string ownerModId)
        {
            if (PlayerOf(connectionId) is not { } player)
                return (null, "The character is not in game.");

            // A table holding only this owner's commands: builders only capture the player in their handlers, none runs.
            var table = new ChatCommands { Send = (_, _) => Task.CompletedTask, Reply = _ => Task.CompletedTask };
            bool found = false;
            foreach (var (owner, build) in GameEvents.CommandsBuilding.Subscribers(player))
            {
                if (!owner.Equals(ownerModId, StringComparison.OrdinalIgnoreCase))
                    continue;
                found = true;
                table = build(table, player);
            }

            if (!found)
                return (null, $"The '{ownerModId}' mod is not loaded (Mods/Binaries/{ownerModId}).");

            return ([.. table.Usages
                .Where(c => !c.Name.Equals("commands", StringComparison.OrdinalIgnoreCase))
                .Select(c => new CommandInfo(c.Name, c.Usage, c.Arguments ?? []))], null);
        }

        public async Task<CommandRunResult> RunAsync(string connectionId, string commandLine, CancellationToken cancellationToken)
        {
            if (PlayerOf(connectionId) is not { } player)
                throw new InvalidOperationException("The character is not in game.");

            // The table a typed command gets, its replies still going to chat, and also collected for the window.
            ChatCommands typed = Program.Commands(player);
            var replies = new List<string>();
            var capturing = GameEvents.RunCommandsBuilding(player, new ChatCommands
            {
                Send = typed.Send,
                Reply = async text =>
                {
                    lock (replies)
                        replies.AddRange(text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0));
                    await typed.Reply(text);
                },
            });

            player.Commands = capturing;
            bool handled;
            try
            {
                handled = await capturing.RunAsync(commandLine);
            }
            finally
            {
                // What the next typed command would build anyway: no handler of this run stays reachable.
                if (!player.Closed)
                    player.Commands = Program.Commands(player);
            }

            lock (replies)
                return new CommandRunResult(handled, [.. replies]);
        }

        public IEnumerable<ValueOption>? GetValues(string kind)
        {
            DateTime now = DateTime.UtcNow;
            if (_values.TryGetValue(kind, out var cached) && now - cached.Built < ValuesLifetime)
                return cached.Values;

            if ((ModValues(kind) ?? Program.GameLogicOrNull?.CompletionValues(kind)) is not { } values)
                return null;

            IReadOnlyList<ValueOption> list = [.. values.Select(v => new ValueOption(v.Value, v.Detail ?? string.Empty))];
            _values[kind] = (now, list);
            return list;
        }

        /// <summary>
        /// Kinds the Gateway's CompletionValues does not know, built here from its public catalogs for the GM commands
        /// that take them: Impossible Escape's keystones (ImpossibleEscapeCatalogue, matched by name), cluster jewel
        /// themes (ClusterJewels.Themes; /cluster_jewel takes the name with underscores) and cluster notables (the
        /// AfflictionNotable* Mods, by Id).
        /// </summary>
        private static IEnumerable<(string Value, string Detail)>? ModValues(string kind) => kind switch
        {
            AllTheCommandsProtocol.KeystoneKind => ImpossibleEscapeCatalogue.All
                .Select(k => k.Name).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Select(n => (n, "keystone")),
            AllTheCommandsProtocol.ClusterThemeKind => ClusterJewels.Themes
                .Where(t => !t.Retired && t.Name.Length > 0)
                .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.Key.Replace(' ', '_').ToLowerInvariant(),
                    $"{g.Key} ({string.Join(", ", g.Select(t => t.Size).Distinct().Order().Select(SizeName))})")),
            AllTheCommandsProtocol.ClusterNotableKind => ClusterNotables(),
            // /unique_jewel and /radius_jewel take the whole name, spaces and all, as their only argument.
            AllTheCommandsProtocol.UniqueJewelKind => UniqueJewelCatalogue.Global.Concat(UniqueJewelCatalogue.Special)
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Select(e => (e.Name, e.Corrupted ? $"{e.Base}, corrupted" : e.Base))
                .Concat(OtherUniqueJewels()),
            AllTheCommandsProtocol.RadiusJewelKind => RadiusJewelCatalogue.All
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Select(e => (e.Name, e.Base)),
            AllTheCommandsProtocol.TimelessKind => TimelessJewelCatalog.All
                .Select(e => (TimelessToken(e), $"{e.Name} ({e.Faction}, seed {e.DisplayedMinSeed}-{e.DisplayedMaxSeed})")),
            AllTheCommandsProtocol.TimelessConquerorKind => TimelessJewelCatalog.All
                .SelectMany(e => e.Conquerors.Select(c => (c.Name, $"{e.Name} ({TimelessToken(e)})"))),
            _ => null,
        };

        /// <summary>
        /// The cluster notables: AfflictionNotable* Mods, sent by Id. Their Mods.dat name is just "Notable", so the
        /// shown name is the passive the mod grants: its stat (local_affliction_notable_prodigious_defence) matched to a
        /// PassiveSkills name by letters alone, or the stat's words when no passive matches.
        /// </summary>
        private static IEnumerable<(string Value, string Detail)> ClusterNotables()
        {
            var passiveNames = new Dictionary<string, string>(StringComparer.Ordinal);
            if (GameServer.Core.ClientTables.TableOrNull("PassiveSkills") is { } passives)
                foreach (var row in passives)
                    if (row.Text("Name") is { Length: > 0 } name)
                        passiveNames.TryAdd(Letters(name), name);

            foreach (var mod in Program.Items.Mods.All
                .Where(m => m.Id.StartsWith("AfflictionNotable", StringComparison.Ordinal))
                .GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                const string Prefix = "local_affliction_notable_";
                string stat = mod.Stats.Select(s => s.Name).FirstOrDefault(n => n.StartsWith(Prefix, StringComparison.Ordinal)) ?? "";
                string words = stat.Length > Prefix.Length ? stat[Prefix.Length..] : mod.Id["AfflictionNotable".Length..];
                string name = passiveNames.GetValueOrDefault(Letters(words))
                    ?? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words.Replace('_', ' '));
                yield return (mod.Id, name);
            }
        }

        /// <summary>
        /// Unique jewels the Gateway's UniqueJewelCatalogue leaves out but UniqueCatalog makes: the encounter jewels
        /// (Sublime Vision, Watcher's Eye, ...) and the radius ones (The Light of Meaning, ...). Picking one loads its
        /// rolls, and the window builds it through UniqueCatalog (UniqueRollsGatewayHost), as it does a radius jewel.
        /// Cluster, timeless and Impossible Escape jewels have their own commands and stay out.
        /// </summary>
        private static IEnumerable<(string Value, string Detail)> OtherUniqueJewels()
        {
            var listed = new HashSet<string>(UniqueJewelCatalogue.Names, StringComparer.OrdinalIgnoreCase);
            foreach (var definition in GameDataCatalog.Uniques)
            {
                string id = definition.BaseTypeId;
                if (!id.StartsWith("Metadata/Items/Jewels/", StringComparison.Ordinal)
                    || id.Contains("PassiveTreeExpansion", StringComparison.Ordinal)
                    || id.Contains("JewelTimeless", StringComparison.Ordinal)
                    || definition.Name.Equals("Impossible Escape", StringComparison.OrdinalIgnoreCase)
                    || !listed.Add(definition.Name))
                    continue;
                string baseName = Program.Items.ById(id)?.Name ?? id[(id.LastIndexOf('/') + 1)..];
                yield return (definition.Name, definition.Corrupted ? $"{baseName}, corrupted" : baseName);
            }
        }

        private static string Letters(string text) => new([.. text.Where(char.IsLetter).Select(char.ToLowerInvariant)]);

        /// <summary>A timeless jewel's argument: the first word of its name ("Lethal"), which /timeless finds by
        /// containment; the whole name when another jewel shares that word.</summary>
        private static string TimelessToken(TimelessJewelCatalog.Entry entry)
        {
            string first = entry.Name.Split(' ')[0];
            return TimelessJewelCatalog.All.Count(e => e.Name.Contains(first, StringComparison.OrdinalIgnoreCase)) == 1
                ? first
                : entry.Name.Replace(' ', '_');
        }

        private static string SizeName(int size) => size switch { 0 => "small", 1 => "medium", _ => "large" };
    }
}
