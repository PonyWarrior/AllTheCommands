#nullable enable
// LocalExile Gateway IMod entry point for dual-side mod 'all-the-commands'.

using System;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Modding;
using LocalExile.Client.Sdk.Extend;
using LocalExile.Client.ServerBridge;

public sealed class AllTheCommandsLocalExileEntry : IMod, IDisposable
{
    private LocalExileGatewayHost? _gatewayHost;
    private AllTheCommandsServerMod? _serverMod;

    public void Load(IModContext mod)
    {
        _gatewayHost = LocalExileGatewayHost.Create(mod, builder => builder
            .WithBridgeOptions(new ClientBridgeOptions
            {
                ServerVersion = "LocalExile-3.29.3c",
                HostRulesetId = IRulesetRegistry.DefaultHostChannelRulesetId,
                DefaultChannel = AllTheCommandsProtocol.ChannelName,
            })
            .WithBus(
                attach: true,
                onDispatchError: (owner, ex) => mod.Log($"[all-the-commands] bus '{owner}' failed: {ex.Message}")));

        _serverMod = new AllTheCommandsServerMod(_gatewayHost.Bridge);
        _serverMod.Attach();
        mod.Log("Loaded dual-side mod 'all-the-commands' via LocalExileGatewayHost.");
    }

    public void Dispose()
    {
        _serverMod?.Dispose();
        _serverMod = null;
        _gatewayHost?.Dispose();
        _gatewayHost = null;
    }
}
