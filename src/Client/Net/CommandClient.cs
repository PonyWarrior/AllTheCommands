using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;

namespace DualMod.AllTheCommands.Client.Net;

/// <summary>
/// The client side of the protocol: sends catalog, completion and execute requests, matches the answers to them and
/// raises them on the game thread. One execute request at a time; one without an answer in <see cref="ExecuteTimeout"/>
/// seconds is reported as timed out so the window never stays locked.
/// </summary>
public sealed class CommandClient : IDisposable
{
    public const float ExecuteTimeout = 15f;

    private readonly IClientContext _context;
    private readonly List<IDisposable> _subscriptions = [];
    private int _nextId;
    private int _catalogId = -1;
    private int _valuesId = -1;
    private int _executeId = -1;
    private string? _executeCommand;
    private float _executeElapsed;

    public CommandClient(IClientContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _subscriptions.Add(context.Net.On<CatalogResponse>(r => OnGameThread(() => HandleCatalog(r))));
        _subscriptions.Add(context.Net.On<ValuesResponse>(r => OnGameThread(() => HandleValues(r))));
        _subscriptions.Add(context.Net.On<ExecuteResponse>(r => OnGameThread(() => HandleExecute(r))));
    }

    /// <summary>The last catalog the server sent, or null before the first.</summary>
    public CatalogResponse? Catalog { get; private set; }

    public bool IsExecuting => _executeId >= 0;

    public event Action<CatalogResponse>? CatalogReceived;
    public event Action<ValuesResponse>? ValuesReceived;
    public event Action<ExecuteResponse>? ExecuteCompleted;

    public void RequestCatalog()
    {
        _catalogId = ++_nextId;
        _context.Net.Send(new CatalogRequest(_catalogId));
    }

    /// <summary>Asks for completion values; an answer to an older request is dropped.</summary>
    public void RequestValues(string kind, string query)
    {
        _valuesId = ++_nextId;
        _context.Net.Send(new ValuesRequest(_valuesId, kind, query, AllTheCommandsProtocol.MaxValuesPerRequest));
    }

    /// <summary>Runs a command on the server; false (and nothing sent) while another one is running.</summary>
    public bool Execute(string command, string arguments)
    {
        if (IsExecuting) return false;
        _executeId = ++_nextId;
        _executeCommand = command;
        _executeElapsed = 0f;
        _context.Net.Send(new ExecuteRequest(_executeId, command, arguments));
        return true;
    }

    /// <summary>Advances the execute timeout (game thread, once per frame).</summary>
    public void OnFrame(float deltaSeconds)
    {
        if (!IsExecuting) return;
        _executeElapsed += deltaSeconds;
        if (_executeElapsed < ExecuteTimeout) return;

        var timedOut = new ExecuteResponse(_executeId, _executeCommand ?? string.Empty, false,
            "No answer from the server. Is the all-the-commands server mod loaded?", []);
        _executeId = -1;
        _executeCommand = null;
        ExecuteCompleted?.Invoke(timedOut);
    }

    private void HandleCatalog(CatalogResponse response)
    {
        if (response.RequestId != _catalogId && Catalog is not null) return;
        Catalog = response;
        CatalogReceived?.Invoke(response);
    }

    private void HandleValues(ValuesResponse response)
    {
        if (response.RequestId != _valuesId) return;
        ValuesReceived?.Invoke(response);
    }

    private void HandleExecute(ExecuteResponse response)
    {
        if (response.RequestId != _executeId) return;
        _executeId = -1;
        _executeCommand = null;
        ExecuteCompleted?.Invoke(response);
    }

    private void OnGameThread(Action action)
    {
        if (_context.Scheduler.IsOnGameThread) action();
        else _context.Scheduler.RunOnGameThread(action);
    }

    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();
        CatalogReceived = null;
        ValuesReceived = null;
        ExecuteCompleted = null;
    }
}
