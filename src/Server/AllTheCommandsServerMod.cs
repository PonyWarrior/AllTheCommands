using System.Collections.Concurrent;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;

namespace DualMod.AllTheCommands.Server;

/// <summary>
/// Server half of <c>all-the-commands</c>: answers catalog, completion and execute requests over <see cref="ClientBridgeHost"/>.
/// Commands run through the player's real chat commands (<see cref="ICommandHost.RunAsync"/>); this class only checks
/// that the requested command is one the window offers (the GM Commands mod's, and a few of the Atlas module's) and that
/// one command per player runs at a time.
/// </summary>
public sealed class AllTheCommandsServerMod : IDisposable
{
    private readonly ClientBridgeHost _bridge;
    private readonly ICommandHost _host;
    private readonly Action<string> _log;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly ConcurrentDictionary<string, byte> _running = new(StringComparer.Ordinal);

    public AllTheCommandsServerMod(ClientBridgeHost bridge, ICommandHost host, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        ArgumentNullException.ThrowIfNull(host);
        _bridge = bridge;
        _host = host;
        _log = log ?? (_ => { });
    }

    public void Attach()
    {
        string channel = AllTheCommandsProtocol.ChannelName;
        _subscriptions.Add(_bridge.On<CatalogRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, BuildCatalog(session.ConnectionId, request.RequestId), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<ValuesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, BuildValues(request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<ExecuteRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await ExecuteAsync(session.ConnectionId, request, ct), cancellationToken: ct)));
    }

    /// <summary>Answers the unique roll editor's requests with <paramref name="rolls"/>.</summary>
    public void AttachRolls(IUniqueRollsHost rolls)
    {
        ArgumentNullException.ThrowIfNull(rolls);
        string channel = AllTheCommandsProtocol.ChannelName;
        _subscriptions.Add(_bridge.On<RollsRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, DescribeRolls(rolls, session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<RollsBuildRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await BuildRollsAsync(rolls, session.ConnectionId, request, ct), cancellationToken: ct)));
    }

    private RollsResponse DescribeRolls(IUniqueRollsHost rolls, string connectionId, RollsRequest request)
    {
        try { return rolls.Describe(connectionId, request); }
        catch (Exception ex)
        {
            _log($"[all-the-commands] rolls of '{request.Unique}' failed: {ex.Message}");
            return new RollsResponse(request.RequestId, request.Unique, false, "The server could not read that unique.", []);
        }
    }

    private async Task<RollsBuildResponse> BuildRollsAsync(IUniqueRollsHost rolls, string connectionId, RollsBuildRequest request, CancellationToken ct)
    {
        // One item build per player at a time, as with commands.
        if (!_running.TryAdd(connectionId, 0))
            return new RollsBuildResponse(request.RequestId, request.Unique, false, "Another command is still running.");
        try { return await rolls.BuildAsync(connectionId, request, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log($"[all-the-commands] making '{request.Unique}' failed: {ex.Message}");
            return new RollsBuildResponse(request.RequestId, request.Unique, false, "The server could not make that unique.");
        }
        finally { _running.TryRemove(connectionId, out _); }
    }

    public CatalogResponse BuildCatalog(string connectionId, int requestId)
    {
        var (commands, error) = OfferedCommands(connectionId);
        return commands is null
            ? new CatalogResponse(requestId, false, error ?? "GM Commands is not loaded.", [])
            : new CatalogResponse(requestId, true, null, commands);
    }

    public ValuesResponse BuildValues(ValuesRequest request)
    {
        int limit = Math.Clamp(request.Limit, 1, AllTheCommandsProtocol.MaxValuesPerRequest);
        string query = (request.Query ?? string.Empty).Trim();
        if (_host.GetValues(request.Kind) is not { } all)
            return new ValuesResponse(request.RequestId, request.Kind, query, [], 0);

        // Best first: exact, then prefix, then contains (value or detail); alphabetical inside each rank.
        var ranked = all
            .Select(v => (Value: v, Rank: Rank(v, query)))
            .Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.Value.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ValuesResponse(request.RequestId, request.Kind, query,
            [.. ranked.Take(limit).Select(x => x.Value)], ranked.Count);
    }

    private static int Rank(ValueOption option, string query)
    {
        if (query.Length == 0) return 3;
        if (option.Value.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (option.Value.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (option.Value.Contains(query, StringComparison.OrdinalIgnoreCase)) return 2;
        return option.Detail.Contains(query, StringComparison.OrdinalIgnoreCase) ? 3 : -1;
    }

    public async Task<ExecuteResponse> ExecuteAsync(string connectionId, ExecuteRequest request, CancellationToken cancellationToken)
    {
        string name = (request.Command ?? string.Empty).Trim().TrimStart('/');
        string arguments = (request.Arguments ?? string.Empty).Trim();

        ExecuteResponse Fail(string message) => new(request.RequestId, name, false, message, []);

        if (name.Length == 0 || name.Any(char.IsWhiteSpace))
            return Fail("No command was chosen.");
        if (arguments.Length > AllTheCommandsProtocol.MaxArgumentsLength)
            return Fail($"The arguments are longer than {AllTheCommandsProtocol.MaxArgumentsLength} characters.");
        if (arguments.Any(c => c is '\r' or '\n'))
            return Fail("The arguments cannot span several lines.");

        // Only the commands the window offers: it never becomes a way to run anything else.
        var (commands, error) = OfferedCommands(connectionId);
        if (commands is null)
            return Fail(error ?? "GM Commands is not loaded.");
        if (!commands.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return Fail($"/{name} is not a GM Commands command.");

        if (!_running.TryAdd(connectionId, 0))
            return Fail("Another command is still running.");
        try
        {
            string line = arguments.Length == 0 ? $"/{name}" : $"/{name} {arguments}";
            CommandRunResult result = await _host.RunAsync(connectionId, line, cancellationToken);
            if (!result.Handled)
                return new ExecuteResponse(request.RequestId, name, false, $"/{name} was not recognised.", result.Replies);

            bool usageError = result.Replies.Any(IsFailureReply);
            string message = result.Replies.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r))?.Trim()
                ?? $"/{name} ran.";
            return new ExecuteResponse(request.RequestId, name, !usageError, message, result.Replies);
        }
        catch (InvalidOperationException ex)
        {
            return Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log($"/{name} failed: {ex}");
            return Fail($"/{name} failed: {ex.Message}");
        }
        finally
        {
            _running.TryRemove(connectionId, out _);
        }
    }

    /// <summary>The GM Commands mod's commands, then the Atlas module's dev commands (<see cref="AllTheCommandsProtocol.AtlasCommands"/>)
    /// and this mod's own (<c>/voidstones</c>) where they are registered; null with an error when GM Commands is not loaded.</summary>
    private (IReadOnlyList<CommandInfo>? Commands, string? Error) OfferedCommands(string connectionId)
    {
        var (commands, error) = _host.GetCommands(connectionId, AllTheCommandsProtocol.GmCommandsModId);
        if (commands is null)
            return (null, error);

        var names = commands.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (atlas, _) = _host.GetCommands(connectionId, AllTheCommandsProtocol.AtlasModId);
        var (own, _) = _host.GetCommands(connectionId, AllTheCommandsProtocol.OwnModId);
        return ([.. commands,
            .. (atlas ?? []).Where(c => AllTheCommandsProtocol.AtlasCommands.Contains(c.Name, StringComparer.OrdinalIgnoreCase) && names.Add(c.Name)),
            .. (own ?? []).Where(c => names.Add(c.Name))], null);
    }

    /// <summary>The replies ChatCommands and GameEvents.Command use when a command did not do its work.</summary>
    public static bool IsFailureReply(string reply) =>
        reply.StartsWith("Usage: ", StringComparison.Ordinal)
        || reply.StartsWith("Unknown command ", StringComparison.Ordinal)
        || (reply.StartsWith('/') && (reply.Contains(" failed (", StringComparison.Ordinal)
            || reply.Contains("was built for another LocalExile version", StringComparison.Ordinal)));

    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();
    }
}
