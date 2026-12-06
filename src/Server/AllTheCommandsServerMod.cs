using System.Threading;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;

namespace DualMod.AllTheCommands.Server;

/// <summary>
/// Server half of <c>all-the-commands</c> handling typed RPC requests over <see cref="ClientBridgeHost"/>.
/// </summary>
public sealed class AllTheCommandsServerMod : IDisposable
{
    private readonly ClientBridgeHost _bridge;
    private IDisposable? _subscription;
    private int _count;

    public AllTheCommandsServerMod(ClientBridgeHost bridge)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        _bridge = bridge;
    }

    public void Attach()
    {
        _subscription = _bridge.On<AllTheCommandsPingRequest>(AllTheCommandsProtocol.ChannelName, async (session, request) =>
        {
            int next = Interlocked.Increment(ref _count);
            await session.SendAsync(AllTheCommandsProtocol.ChannelName, new AllTheCommandsPingResponse($"Server received: {request.Note}", next));
        });
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;
    }
}
