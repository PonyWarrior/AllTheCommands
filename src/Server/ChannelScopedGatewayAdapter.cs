using System.Collections;
using System.Reflection;
using LocalExile.Client.ServerBridge;
using LocalExile.Client.Sdk.Protocol;

namespace DualMod.AllTheCommands.Server;

/// <summary>
/// Wraps LECE's Gateway adapter so this mod stops swallowing other mods' ruleset traffic.
/// </summary>
/// <remarks>
/// LocalExile's <c>Client.OnRuleset</c> stops at the first subscriber that returns <c>true</c>, and LECE's
/// <see cref="LocalExileGatewayHost"/> returns <c>true</c> for every NMOD envelope it decodes, whatever its channel. Since
/// <c>all-the-commands</c> sorts early, mods that read the host ruleset (0xA0) themselves instead of through LECE's
/// <see cref="GatewayBridgeBus"/> (for example <c>expandedcurrencies</c>) never saw their own requests. Here an envelope is
/// reported as consumed only when it belongs to the bus: the <c>__host</c> system channel, or a channel named after a bus
/// participant. Anything else still reaches the bus first, then goes on to the next subscriber.
/// </remarks>
public sealed class ChannelScopedGatewayAdapter : ILocalExileGatewayAdapter
{
    private const string DefaultAdapterTypeName = "LocalExile.Client.ServerBridge.ReflectionGatewayAdapter";

    private readonly ILocalExileGatewayAdapter _inner;
    private readonly Func<IReadOnlyCollection<string>> _busOwners;

    public ChannelScopedGatewayAdapter(ILocalExileGatewayAdapter inner, Func<IReadOnlyCollection<string>>? busOwners = null)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _busOwners = busOwners ?? (() => [.. GatewayBridgeBus.GetParticipantOwners()]);
    }

    /// <summary>
    /// Wraps LECE's own reflection adapter bound to <paramref name="gatewayAssembly"/>. That type is internal to LECE, so
    /// this returns null (and the caller keeps LECE's default behaviour) if a LECE version no longer has it.
    /// </summary>
    public static ChannelScopedGatewayAdapter? TryWrapDefault(Assembly gatewayAssembly, out string? error)
    {
        ArgumentNullException.ThrowIfNull(gatewayAssembly);
        try
        {
            Type? type = typeof(LocalExileGatewayHost).Assembly.GetType(DefaultAdapterTypeName, throwOnError: false);
            if (type is null || !typeof(ILocalExileGatewayAdapter).IsAssignableFrom(type))
            {
                error = $"{DefaultAdapterTypeName} not found in {typeof(LocalExileGatewayHost).Assembly.GetName()}";
                return null;
            }

            var inner = (ILocalExileGatewayAdapter)Activator.CreateInstance(
                type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, binder: null,
                args: [gatewayAssembly], culture: null)!;
            error = null;
            return new ChannelScopedGatewayAdapter(inner);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Whether a handled envelope should stop LocalExile from offering it to the next ruleset subscriber.</summary>
    public static bool IsBusEnvelope(ReadOnlySpan<byte> envelopeBytes, IReadOnlyCollection<string> busOwners)
    {
        ModEnvelope envelope;
        try
        {
            envelope = MessageCodec.DecodeEnvelope(envelopeBytes);
        }
        catch (Exception)
        {
            return false;
        }

        if (string.Equals(envelope.Channel, MessageCodec.SystemChannel, StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (string owner in busOwners)
        {
            if (string.Equals(envelope.Channel, owner, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public IDisposable SubscribeRuleset(string ownerId, byte rulesetId, Func<object, string, ReadOnlyMemory<byte>, Task<bool>> onInnerPayload)
    {
        ArgumentNullException.ThrowIfNull(onInnerPayload);
        return _inner.SubscribeRuleset(ownerId, rulesetId, async (player, connId, payload) =>
            await onInnerPayload(player, connId, payload).ConfigureAwait(false) &&
            IsBusEnvelope(payload.Span, _busOwners()));
    }

    public IDisposable SubscribePacket(string ownerId, ushort opcode, Func<object, byte[], Task<bool>> onPacket)
    {
        ArgumentNullException.ThrowIfNull(onPacket);
        return _inner.SubscribePacket(ownerId, opcode, async (player, bytes) =>
        {
            if (!await onPacket(player, bytes).ConfigureAwait(false))
                return false;
            // The raw packet is [u16 opcode][u8 rulesetId][CompactUInt length][envelope].
            return bytes.Length <= 2 ||
                   !MessageCodec.TryDecodeRulesetBody(bytes.AsMemory(2), out _, out ReadOnlyMemory<byte> inner) ||
                   IsBusEnvelope(inner.Span, _busOwners());
        });
    }

    // Everything else is passed through unchanged.
    public string? TryGetOwnerId(object modContext) => _inner.TryGetOwnerId(modContext);
    public Action<string>? TryGetLogger(object modContext) => _inner.TryGetLogger(modContext);
    public string GetConnectionId(object player) => _inner.GetConnectionId(player);
    public string GetCharacterName(object player) => _inner.GetCharacterName(player);
    public bool IsPlayerClosed(object player) => _inner.IsPlayerClosed(player);
    public bool SupportsCoreClientChannel => _inner.SupportsCoreClientChannel;
    public object? TryGetClientChannel(object player) => _inner.TryGetClientChannel(player);

    public Task SendPacketAsync(object player, ushort opcode, ReadOnlyMemory<byte> payload, string? log, CancellationToken cancellationToken) =>
        _inner.SendPacketAsync(player, opcode, payload, log, cancellationToken);

    public Task SendChatReplyAsync(object player, string text, CancellationToken cancellationToken) =>
        _inner.SendChatReplyAsync(player, text, cancellationToken);

    public IDisposable SubscribeClientCommand(string ownerId, Func<object, string, string, Task<bool>> onCommand) =>
        _inner.SubscribeClientCommand(ownerId, onCommand);

    public IDisposable SubscribeCommand(string ownerId, string commandName, string usage, Func<object, string[], Task> onCommand) =>
        _inner.SubscribeCommand(ownerId, commandName, usage, onCommand);

    public IDisposable SubscribePlayerEntered(string ownerId, Func<object, Task> onEntered) =>
        _inner.SubscribePlayerEntered(ownerId, onEntered);

    public IDisposable SubscribePlayerLeaving(string ownerId, Func<object, string, Task> onLeaving) =>
        _inner.SubscribePlayerLeaving(ownerId, onLeaving);

    public IDisposable? SubscribeClientReady(string ownerId, Func<object, Task> onReady) =>
        _inner.SubscribeClientReady(ownerId, onReady);

    public IDisposable? SubscribeClientMessage(string ownerId, Func<GatewayClientMessageContext, Task<bool>> onMessage) =>
        _inner.SubscribeClientMessage(ownerId, onMessage);

    public IDisposable? SubscribeCosmeticChanged(string ownerId, Func<GatewayCosmeticChangeContext, Task> onCosmeticChanged) =>
        _inner.SubscribeCosmeticChanged(ownerId, onCosmeticChanged);

    public IDisposable? SubscribeCharacterCreated(string ownerId, Func<GatewayCharacterCreatedContext, Task> onCharacterCreated) =>
        _inner.SubscribeCharacterCreated(ownerId, onCharacterCreated);

    public GatewayVendorQuoteResult? TryQuoteVendor(object player, IEnumerable offeredItems) =>
        _inner.TryQuoteVendor(player, offeredItems);

    public bool SupportsCatalogRegistration => _inner.SupportsCatalogRegistration;

    public IDisposable? TryRegisterCustomBaseItem(string ownerId, GatewayCustomBaseItemRegistration registration) =>
        _inner.TryRegisterCustomBaseItem(ownerId, registration);

    public IDisposable? TryRegisterCustomUnique(string ownerId, GatewayCustomUniqueRegistration registration) =>
        _inner.TryRegisterCustomUnique(ownerId, registration);

    public IDisposable? TryRegisterDropPoolEntry(string ownerId, GatewayDropPoolEntryRegistration registration) =>
        _inner.TryRegisterDropPoolEntry(ownerId, registration);
}
