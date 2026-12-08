using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class ServerModTests
{
    private sealed class NullSink : IGatewayPacketSink
    {
        public Task SendPacketAsync(string connectionId, ushort opcode, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendChatReplyAsync(string connectionId, string text, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeHost : ICommandHost
    {
        public List<string> Ran { get; } = [];
        public string[] Replies { get; set; } = ["Added Mageblood"];
        public bool Loaded { get; set; } = true;
        public bool AtlasLoaded { get; set; } = true;
        public bool OwnLoaded { get; set; } = true;
        public TaskCompletionSource? Gate { get; set; }

        public (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId, string ownerModId) => ownerModId switch
        {
            AllTheCommandsProtocol.GmCommandsModId when Loaded =>
                ([new CommandInfo("item", "/item <name>", ["item"]), new CommandInfo("heal", "/heal", [])], null),
            AllTheCommandsProtocol.AtlasModId when AtlasLoaded =>
                ([new CommandInfo("atlas_complete", "/atlas_complete <map | all>", []), new CommandInfo("atlas_reset", "/atlas_reset", []),
                  new CommandInfo("atlas_unlock", "/atlas_unlock", []), new CommandInfo("atlas_scry", "/atlas_scry", [])], null),
            AllTheCommandsProtocol.OwnModId when OwnLoaded =>
                ([new CommandInfo("voidstones", "/voidstones", []), new CommandInfo("atlas_all", "/atlas_all", [])], null),
            _ => (null, "not loaded"),
        };

        public async Task<CommandRunResult> RunAsync(string connectionId, string commandLine, CancellationToken cancellationToken)
        {
            Ran.Add(commandLine);
            if (Gate is { } gate) await gate.Task;
            return new CommandRunResult(true, Replies);
        }

        public IEnumerable<ValueOption>? GetValues(string kind) => kind == "item"
            ? [new("Iron Ring", "Metadata/Items/Rings/Ring1"), new("Ring of Iron", "x"), new("Mageblood", "unique"), new("Gold Ring", "iron-ish")]
            : null;
    }

    private static (AllTheCommandsServerMod Mod, FakeHost Host) Create()
    {
        var host = new FakeHost();
        return (new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), host), host);
    }

    [Fact]
    public async Task Runs_a_gm_command_as_a_chat_line()
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "item", "Mageblood max"), default);
        Assert.True(r.Success);
        Assert.Equal("Added Mageblood", r.Message);
        Assert.Equal(["/item Mageblood max"], host.Ran);
    }

    [Theory]
    [InlineData("reload", "", "/reload is not a GM Commands command.")]
    [InlineData("item", "a\nb", "The arguments cannot span several lines.")]
    [InlineData("", "", "No command was chosen.")]
    [InlineData("item x", "", "No command was chosen.")]
    public async Task Refuses_what_is_not_a_plain_gm_command(string command, string args, string message)
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, command, args), default);
        Assert.False(r.Success);
        Assert.Equal(message, r.Message);
        Assert.Empty(host.Ran);
    }

    [Fact]
    public async Task Usage_reply_is_a_failure()
    {
        var (mod, host) = Create();
        host.Replies = ["Usage: /item <name> (which item?)"];
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "item", "zzz"), default);
        Assert.False(r.Success);
    }

    [Fact]
    public async Task One_command_per_connection_at_a_time()
    {
        var (mod, host) = Create();
        host.Gate = new TaskCompletionSource();
        Task<ExecuteResponse> first = mod.ExecuteAsync("c1", new ExecuteRequest(1, "heal", ""), default);
        ExecuteResponse second = await mod.ExecuteAsync("c1", new ExecuteRequest(2, "heal", ""), default);
        ExecuteResponse other = await Task.Run(async () =>
        {
            var t = mod.ExecuteAsync("c2", new ExecuteRequest(3, "heal", ""), default);
            host.Gate.SetResult();
            return await t;
        });
        Assert.False(second.Success);
        Assert.Equal("Another command is still running.", second.Message);
        Assert.True((await first).Success);
        Assert.True(other.Success);
    }

    [Fact]
    public void Catalog_reports_a_missing_mod()
    {
        var (mod, host) = Create();
        host.Loaded = false;
        CatalogResponse r = mod.BuildCatalog("c1", 7);
        Assert.False(r.Available);
        Assert.Equal(7, r.RequestId);
        Assert.Empty(r.Commands);
    }

    [Fact]
    public void Catalog_adds_the_atlas_modules_dev_commands()
    {
        var (mod, _) = Create();
        CatalogResponse r = mod.BuildCatalog("c1", 1);
        Assert.True(r.Available);
        Assert.Equal(["item", "heal", "atlas_complete", "atlas_reset", "atlas_unlock", "voidstones", "atlas_all"], r.Commands.Select(c => c.Name));
    }

    [Fact]
    public void Catalog_without_the_atlas_module_still_has_the_gm_commands()
    {
        var (mod, host) = Create();
        host.AtlasLoaded = false;
        host.OwnLoaded = false;
        CatalogResponse r = mod.BuildCatalog("c1", 1);
        Assert.True(r.Available);
        Assert.Equal(["item", "heal"], r.Commands.Select(c => c.Name));
    }

    [Fact]
    public async Task Runs_atlas_complete_all()
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "atlas_complete", "all"), default);
        Assert.True(r.Success);
        Assert.Equal(["/atlas_complete all"], host.Ran);
    }

    [Fact]
    public async Task Runs_voidstones()
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "voidstones", ""), default);
        Assert.True(r.Success);
        Assert.Equal(["/voidstones"], host.Ran);
    }

    [Fact]
    public async Task Refuses_an_atlas_command_the_window_does_not_offer()
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "atlas_scry", ""), default);
        Assert.False(r.Success);
        Assert.Empty(host.Ran);
    }

    [Fact]
    public void Values_rank_exact_then_prefix_then_contains_then_detail()
    {
        var (mod, _) = Create();
        ValuesResponse r = mod.BuildValues(new ValuesRequest(1, "item", "iron", 10));
        Assert.Equal(["Iron Ring", "Ring of Iron", "Gold Ring"], r.Values.Select(v => v.Value));
        Assert.Equal(3, r.TotalMatches);
        Assert.Empty(mod.BuildValues(new ValuesRequest(2, "nope", "", 10)).Values);
    }
}
