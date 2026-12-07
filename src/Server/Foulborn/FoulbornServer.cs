using System.Collections.Concurrent;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// Server half of the Foulborn Creator tab: answers its class, base, unique, modifier and build requests. Lists are
/// filtered and paged here; the data and the item itself come from <see cref="IFoulbornHost"/> (the live Gateway).
/// One build per player at a time.
/// </summary>
public sealed class FoulbornServer : IDisposable
{
    private readonly ClientBridgeHost _bridge;
    private readonly IFoulbornHost _host;
    private readonly Action<string> _log;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly ConcurrentDictionary<string, byte> _building = new(StringComparer.Ordinal);

    public FoulbornServer(ClientBridgeHost bridge, IFoulbornHost host, Action<string>? log = null)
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
        _subscriptions.Add(_bridge.On<FbClassesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Classes(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbBasesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Bases(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbUniquesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Uniques(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbBaseDetailRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, BaseDetail(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbUniqueDetailRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, UniqueDetail(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbModsRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Mods(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbImportRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await ImportAsync(session.ConnectionId, request, ct), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbHeldItemRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, HeldItem(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbModLookupRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, ModLookup(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbBuildRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await BuildAsync(session.ConnectionId, request, ct), cancellationToken: ct)));
    }

    public FbClassesResponse Classes(string connectionId, FbClassesRequest request) =>
        Guard(() => _host.CatalogFor(connectionId, out string? error) is { } catalog
                ? new FbClassesResponse(request.RequestId, true, null, catalog.Classes)
                : new FbClassesResponse(request.RequestId, false, error ?? "The game data is not loaded.", []),
            ex => new FbClassesResponse(request.RequestId, false, ex.Message, []));

    public FbBasesResponse Bases(string connectionId, FbBasesRequest request) =>
        Guard(() =>
        {
            if (_host.CatalogFor(connectionId, out _) is not { } catalog) return new FbBasesResponse(request.RequestId, [], 0, 0);
            var matches = Ranked(catalog.Bases.Where(b => request.ClassId.Length == 0 || b.ClassId == request.ClassId),
                request.Query, b => b.Name, b => b.ClassName);
            var (page, offset) = Page(matches, request.Offset, request.Limit);
            return new FbBasesResponse(request.RequestId, page, matches.Count, offset);
        }, _ => new FbBasesResponse(request.RequestId, [], 0, 0));

    public FbUniquesResponse Uniques(string connectionId, FbUniquesRequest request) =>
        Guard(() =>
        {
            if (_host.CatalogFor(connectionId, out _) is not { } catalog) return new FbUniquesResponse(request.RequestId, [], 0, 0);
            var matches = Ranked(catalog.Uniques.Where(u => (request.ClassId.Length == 0 || u.ClassId == request.ClassId)
                    && u.Legacy == request.Legacy && (!request.FoulbornOnly || u.Mutations > 0)),
                request.Query, u => u.Name, u => u.BaseName);
            var (page, offset) = Page(matches, request.Offset, request.Limit);
            return new FbUniquesResponse(request.RequestId, page, matches.Count, offset);
        }, _ => new FbUniquesResponse(request.RequestId, [], 0, 0));

    public FbBaseDetailResponse BaseDetail(string connectionId, FbBaseDetailRequest request) =>
        Guard(() =>
        {
            if (_host.CatalogFor(connectionId, out string? error) is not { } catalog)
                return new FbBaseDetailResponse(request.RequestId, null, [], 0, 0, error);
            return catalog.BaseDetail(request.BaseId) is { } detail
                ? new FbBaseDetailResponse(request.RequestId, detail.Base, detail.Implicits, detail.MaxPrefixes, detail.MaxSuffixes, null)
                : new FbBaseDetailResponse(request.RequestId, null, [], 0, 0, $"No craftable base \"{request.BaseId}\".");
        }, ex => new FbBaseDetailResponse(request.RequestId, null, [], 0, 0, ex.Message));

    public FbUniqueDetailResponse UniqueDetail(string connectionId, FbUniqueDetailRequest request) =>
        Guard(() =>
        {
            if (_host.CatalogFor(connectionId, out string? error) is not { } catalog)
                return new FbUniqueDetailResponse(request.RequestId, null, null, 0, [], [], [], error);
            return (catalog.UniqueDetail(request.Name) ?? new FbUniqueDetailResponse(0, null, null, 0, [], [], [],
                $"The server cannot create \"{request.Name}\".")) with { RequestId = request.RequestId };
        }, ex => new FbUniqueDetailResponse(request.RequestId, null, null, 0, [], [], [], ex.Message));

    public FbModsResponse Mods(string connectionId, FbModsRequest request) =>
        Guard(() =>
        {
            if (_host.CatalogFor(connectionId, out string? error) is not { } catalog)
                return new FbModsResponse(request.RequestId, request.Pool, [], 0, 0, [], error);
            if (catalog.Pool(request.Pool, request.BaseId, request.Unique, Math.Clamp(request.ItemLevel, 1, 100), out error) is not { } pool)
                return new FbModsResponse(request.RequestId, request.Pool, [], 0, 0, [], error);
            var excludedIds = (request.ExcludeIds ?? []).ToHashSet(StringComparer.Ordinal);
            var excludedFamilies = (request.ExcludeFamilies ?? []).ToHashSet();
            var matches = FilterMods(pool.Where(m => !excludedIds.Contains(m.Id) && !m.Families.Any(excludedFamilies.Contains)),
                request.Query, request.Side, request.Tag);
            var (page, offset) = Page(matches, request.Offset, request.Limit);
            var tags = pool.SelectMany(m => m.Tags).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            return new FbModsResponse(request.RequestId, request.Pool, page, matches.Count, offset, tags, null);
        }, ex => new FbModsResponse(request.RequestId, request.Pool, [], 0, 0, [], ex.Message));

    /// <summary>Makes every item code (free mode) into the main inventory, in order; a code that fails is reported and
    /// the rest still go.</summary>
    public async Task<FbImportResponse> ImportAsync(string connectionId, FbImportRequest request, CancellationToken cancellationToken)
    {
        // Every code this request does not make (past the per-request cap, or left when the inventory fills or the
        // request fails) goes back as Remaining, so the client keeps it for the next Import: none is dropped silently.
        var all = (request.Codes ?? []).ToList();
        var codes = all.Take(FoulbornProtocol.MaxImportCodes).ToList();
        var problems = new List<string>();
        FbImportResponse Refused(string message, bool busy = false) =>
            new(request.RequestId, 0, all.Count, [message], all.Count > 0 ? all : null, busy);
        IFoulbornCatalog catalog;
        try
        {
            if (_host.CatalogFor(connectionId, out string? error) is not { } found) return Refused(error ?? "The game data is not loaded.");
            catalog = found;
        }
        catch (Exception ex) { _log($"Item code import failed: {ex}"); return Refused(ex.Message); }
        if (!_building.TryAdd(connectionId, 0)) return Refused("Another item is still being made.", busy: true);
        int made = 0;
        List<string>? remaining = null;
        int next = 0;
        try
        {
            for (int i = 0; i < codes.Count && remaining is null; i++)
            {
                next = i + 1;
                string label = $"Item {i + 1}";
                try
                {
                    if (codes[i].Length > FoulbornProtocol.MaxCodeLength)
                    {
                        problems.Add($"{label}: the code is longer than {FoulbornProtocol.MaxCodeLength} characters.");
                        continue;
                    }
                    if (FoulbornItemCode.Parse(codes[i], out string? parseError) is not { } code) { problems.Add($"{label}: {parseError}"); continue; }
                    label = $"Item {i + 1} ({code.Unique ?? code.BaseId ?? code.Gem ?? code.Item})";
                    if (code.IsSimple)
                    {
                        var made1 = await _host.SimpleAsync(connectionId, code, cancellationToken);
                        if (made1.Success && made1.Delivered) made++;
                        else if (made1.NoRoom) remaining = [.. codes.Skip(i)];
                        else problems.Add($"{label}: {made1.Message}");
                        continue;
                    }
                    var spec = code.ToSpec();
                    if (catalog.Context(spec, out string? contextError) is not { } context) { problems.Add($"{label}: {contextError}"); continue; }
                    if (FoulbornRules.CheckFree(spec, context, catalog.AnyMod, out var errors) is not { } plan)
                    {
                        problems.Add($"{label}: {string.Join(" ", errors)}");
                        continue;
                    }
                    var outcome = await _host.BuildAsync(connectionId, plan, deliver: true, cancellationToken);
                    if (outcome.Success && outcome.Delivered) made++;
                    // The inventory is full: this code and every one after it wait for room.
                    else if (outcome.NoRoom) remaining = [.. codes.Skip(i)];
                    else problems.Add($"{label}: {outcome.Message}");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log($"Item code import failed: {ex}");
                    problems.Add($"{label}: {ex.Message}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled midway (the connection closing): what was not reached is kept, not lost.
            remaining ??= [.. codes.Skip(Math.Max(0, next - 1))];
        }
        finally
        {
            _building.TryRemove(connectionId, out _);
        }
        if (all.Count > codes.Count)
        {
            remaining = [.. remaining ?? [], .. all.Skip(codes.Count)];
            problems.Add($"{all.Count - codes.Count} more code(s) wait for the next Import (at most {FoulbornProtocol.MaxImportCodes} at a time).");
        }
        return new FbImportResponse(request.RequestId, made, all.Count, problems, remaining);
    }

    /// <summary>The item on the cursor as a code, to edit it.</summary>
    public FbHeldItemResponse HeldItem(string connectionId, FbHeldItemRequest request) =>
        Guard(() => _host.Held(connectionId, out uint id, out string? error) is { } code
                ? new FbHeldItemResponse(request.RequestId, code.Write(), id, null)
                : new FbHeldItemResponse(request.RequestId, null, 0, error ?? "Nothing is held."),
            ex => new FbHeldItemResponse(request.RequestId, null, 0, ex.Message));

    /// <summary>Free mode: modifiers of the game data by id (a pasted item code names them).</summary>
    public FbModLookupResponse ModLookup(string connectionId, FbModLookupRequest request) =>
        Guard(() =>
        {
            if (_host.CatalogFor(connectionId, out string? error) is not { } catalog)
                return new FbModLookupResponse(request.RequestId, [], [], error ?? "The game data is not loaded.");
            var all = request.Ids ?? [];
            var ids = all.Take(FoulbornProtocol.MaxFreeSpecMods).ToList();
            var found = new List<FbModInfo>();
            // Ids past the cap are reported as missing, not left out silently.
            var missing = all.Skip(FoulbornProtocol.MaxFreeSpecMods).ToList();
            foreach (string id in ids)
            {
                if (catalog.AnyMod(id) is { } mod) found.Add(mod);
                else missing.Add(id);
            }
            return new FbModLookupResponse(request.RequestId, found, missing, null);
        }, ex => new FbModLookupResponse(request.RequestId, [], [], ex.Message));

    /// <summary>Checks the spec against the game data and the rules (<see cref="FoulbornRules"/>), then builds it.</summary>
    public async Task<FbBuildResponse> BuildAsync(string connectionId, FbBuildRequest request, CancellationToken cancellationToken)
    {
        FbBuildResponse Fail(string message, IReadOnlyList<string>? errors = null) =>
            new(request.RequestId, false, false, message, errors ?? [message], null);

        if (request.Spec is not { } spec) return Fail("No item was described.");
        if (_host.CatalogFor(connectionId, out string? error) is not { } catalog) return Fail(error ?? "The game data is not loaded.");
        RuleContext? context;
        try { context = catalog.Context(spec, out error); }
        catch (Exception ex) { _log($"Foulborn context failed: {ex}"); return Fail(ex.Message); }
        if (context is null) return Fail(error ?? "Unknown item.");
        FoulbornPlan? plan;
        IReadOnlyList<string> errors;
        // The free check reads the ALL mods catalog, built on first use over every modifier: a failure there answers
        // the request like any other instead of leaving it unanswered.
        try
        {
            plan = spec.Free
                ? FoulbornRules.CheckFree(spec, context, catalog.AnyMod, out errors)
                : FoulbornRules.Check(spec, context, out errors);
        }
        catch (Exception ex) { _log($"Foulborn check failed: {ex}"); return Fail(ex.Message); }
        if (plan is null)
            return Fail(errors.Count == 1 ? errors[0] : $"{errors.Count} problems: {errors[0]}", errors);

        if (!_building.TryAdd(connectionId, 0)) return Fail("Another item is still being made.");
        try
        {
            var outcome = await _host.BuildAsync(connectionId, plan, request.Deliver, cancellationToken);
            return new FbBuildResponse(request.RequestId, outcome.Success, outcome.Delivered, outcome.Message,
                outcome.Success ? [] : [outcome.Message], outcome.Preview);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log($"Foulborn build failed: {ex}");
            return Fail($"The item could not be made: {ex.Message}");
        }
        finally
        {
            _building.TryRemove(connectionId, out _);
        }
    }

    /// <summary>Modifiers whose id, name or wording contains the query, of one side ("prefix", "suffix") and tag.</summary>
    public static List<FbModInfo> FilterMods(IEnumerable<FbModInfo> pool, string? query, string? side, string? tag)
    {
        query = (query ?? string.Empty).Trim();
        int generation = side switch { "prefix" => 1, "suffix" => 2, _ => 0 };
        return [.. pool.Where(m =>
            (generation == 0 || m.Generation == generation)
            && (string.IsNullOrEmpty(tag) || m.Tags.Contains(tag, StringComparer.Ordinal))
            && (query.Length == 0
                || m.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
                || m.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || m.Source.Contains(query, StringComparison.OrdinalIgnoreCase)
                || m.Lines.Any(l => l.Contains(query, StringComparison.OrdinalIgnoreCase))))];
    }

    /// <summary>Best first: exact, prefix, contains in the name, then in the detail; alphabetical within each.</summary>
    public static List<T> Ranked<T>(IEnumerable<T> items, string? query, Func<T, string> name, Func<T, string> detail)
    {
        query = (query ?? string.Empty).Trim();
        return [.. items
            .Select(item => (Item: item, Rank: Rank(name(item), detail(item), query)))
            .Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank)
            .ThenBy(x => name(x.Item), StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Item)];
    }

    private static int Rank(string name, string detail, string query)
    {
        if (query.Length == 0) return 3;
        if (name.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (name.Contains(query, StringComparison.OrdinalIgnoreCase)) return 2;
        return detail.Contains(query, StringComparison.OrdinalIgnoreCase) ? 3 : -1;
    }

    public static (IReadOnlyList<T> Page, int Offset) Page<T>(IReadOnlyList<T> items, int offset, int limit)
    {
        limit = Math.Clamp(limit, 1, FoulbornProtocol.MaxPageSize);
        offset = Math.Clamp(offset, 0, Math.Max(0, items.Count - 1));
        return ([.. items.Skip(offset).Take(limit)], offset);
    }

    private T Guard<T>(Func<T> answer, Func<Exception, T> failed)
    {
        try { return answer(); }
        catch (Exception ex)
        {
            _log($"Foulborn request failed: {ex}");
            return failed(ex);
        }
    }

    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();
    }
}
