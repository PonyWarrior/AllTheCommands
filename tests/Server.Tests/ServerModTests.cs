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
        public bool InGame { get; set; } = true;
        public TaskCompletionSource? Gate { get; set; }

        // The Gateway's own, the modules' (Atlas) and the mods' (gm-commands, this mod), with one name registered twice.
        public (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId) => InGame
            ? ([new CommandInfo("reload", "/reload", []), new CommandInfo("item", "/item <name>", ["item"]), new CommandInfo("heal", "/heal", []),
                new CommandInfo("atlas_complete", "/atlas_complete <map | all>", []), new CommandInfo("atlas_scry", "/atlas_scry", []),
                new CommandInfo("voidstones", "/voidstones", []), new CommandInfo("HEAL", "/HEAL (again)", [])], null)
            : (null, "The character is not in game.");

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
    [InlineData("commands", "", "/commands is not a chat command.")]
    [InlineData("item", "a\nb", "The arguments cannot span several lines.")]
    [InlineData("", "", "No command was chosen.")]
    [InlineData("item x", "", "No command was chosen.")]
    public async Task Refuses_what_is_not_a_plain_chat_command(string command, string args, string message)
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
    public void Catalog_reports_a_character_not_in_game()
    {
        var (mod, host) = Create();
        host.InGame = false;
        CatalogResponse r = mod.BuildCatalog("c1", 7);
        Assert.False(r.Available);
        Assert.Equal(7, r.RequestId);
        Assert.Equal("The character is not in game.", r.Error);
        Assert.Empty(r.Commands);
    }

    [Fact]
    public void Catalog_offers_every_chat_command_once()
    {
        var (mod, _) = Create();
        CatalogResponse r = mod.BuildCatalog("c1", 1);
        Assert.True(r.Available);
        Assert.Equal(["reload", "item", "heal", "atlas_complete", "atlas_scry", "voidstones"], r.Commands.Select(c => c.Name));
        Assert.Equal("/heal", r.Commands.Single(c => c.Name == "heal").Usage);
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

    [Theory]
    [InlineData("atlas_scry", "/atlas_scry")]
    [InlineData("reload", "/reload")]
    public async Task Runs_module_and_gateway_commands(string command, string line)
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, command, ""), default);
        Assert.True(r.Success);
        Assert.Equal([line], host.Ran);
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
