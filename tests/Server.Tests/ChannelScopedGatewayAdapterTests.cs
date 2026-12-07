using System.Reflection;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk.Protocol;
using LocalExile.Client.ServerBridge;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class ChannelScopedGatewayAdapterTests
{
    private static readonly string[] Owners = [AllTheCommandsProtocol.ChannelName, "atlasexpansion"];

    private static byte[] Envelope(string channel, string type = "ActionRequest") =>
        MessageCodec.EncodeEnvelope(new ModEnvelope(channel, type, "{}"));

    [Theory]
    [InlineData("__host", "ClientHandshake")]
    [InlineData("all-the-commands", "CatalogRequest")]
    [InlineData("ATLASEXPANSION", "Anything")]
    public void Bus_channels_are_consumed(string channel, string type) =>
        Assert.True(ChannelScopedGatewayAdapter.IsBusEnvelope(Envelope(channel, type), Owners));

    [Theory]
    [InlineData("expandedcurrencies")]
    [InlineData("qol")]
    public void Foreign_channels_pass_through(string channel) =>
        Assert.False(ChannelScopedGatewayAdapter.IsBusEnvelope(Envelope(channel), Owners));

    [Fact]
    public void Garbage_is_not_consumed() =>
        Assert.False(ChannelScopedGatewayAdapter.IsBusEnvelope([1, 2, 3], Owners));

    [Fact]
    public async Task Ruleset_subscription_returns_true_only_for_bus_channels()
    {
        var inner = DispatchProxy.Create<ILocalExileGatewayAdapter, CapturingAdapter>();
        var adapter = new ChannelScopedGatewayAdapter(inner, () => Owners);
        int calls = 0;
        adapter.SubscribeRuleset("all-the-commands", 0xA0, (_, _, _) => { calls++; return Task.FromResult(true); });
        var hook = ((CapturingAdapter)(object)inner).Ruleset!;

        Assert.True(await hook(new object(), "c1", Envelope(AllTheCommandsProtocol.ChannelName)));
        Assert.False(await hook(new object(), "c1", Envelope("expandedcurrencies")));
        Assert.Equal(2, calls); // the bus still sees every envelope
    }

    [Fact]
    public async Task Unhandled_envelopes_stay_unhandled()
    {
        var inner = DispatchProxy.Create<ILocalExileGatewayAdapter, CapturingAdapter>();
        var adapter = new ChannelScopedGatewayAdapter(inner, () => Owners);
        adapter.SubscribeRuleset("all-the-commands", 0xA0, (_, _, _) => Task.FromResult(false));
        var hook = ((CapturingAdapter)(object)inner).Ruleset!;

        Assert.False(await hook(new object(), "c1", Envelope(AllTheCommandsProtocol.ChannelName)));
    }

    [Fact]
    public void Wraps_lece_default_adapter()
    {
        var adapter = ChannelScopedGatewayAdapter.TryWrapDefault(typeof(ChannelScopedGatewayAdapterTests).Assembly, out string? error);
        Assert.True(adapter is not null, error);
    }

    public class CapturingAdapter : DispatchProxy
    {
        public Func<object, string, ReadOnlyMemory<byte>, Task<bool>>? Ruleset { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(ILocalExileGatewayAdapter.SubscribeRuleset))
            {
                Ruleset = (Func<object, string, ReadOnlyMemory<byte>, Task<bool>>)args![2]!;
                return new Noop();
            }

            throw new NotSupportedException(targetMethod?.Name);
        }

        private sealed class Noop : IDisposable
        {
            public void Dispose() { }
        }
    }
}
