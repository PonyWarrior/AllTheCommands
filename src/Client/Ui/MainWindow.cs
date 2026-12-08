using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// The All The Commands window: loads the chrome (Panel.ui), creates the tab container inside <c>tabs_host</c>, builds
/// one <see cref="ITabPage"/> per tab and owns the footer status line. Lives from one open to the next close.
/// </summary>
public sealed class MainWindow : IDisposable
{
    private readonly IClientContext _context;
    private readonly IUiWindow _window;
    private readonly List<ITabPage> _pages = [];
    private readonly ITabContainer? _tabs;
    private readonly ILabel? _status;
    private readonly CutTextTips _statusTips;
    private bool _disposed;

    public event Action? Closed;

    public MainWindow(IClientContext context, IEnumerable<Func<MainWindow, ITabPage>> pageFactories)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(pageFactories);
        _context = context;

        _window = context.Game.Ui.Load(AllTheCommandsProtocol.PanelUiPath, AllTheCommandsProtocol.PanelWindowId);
        _window.Closed += OnWindowClosed;
        _status = _window.Find<ILabel>("status_label");
        PanelTooltip.Bind(_window);
        _statusTips = new CutTextTips();

        if (_window.Find<IButton>("close_button") is { } close)
            close.Clicked += Close;

        IUiControl tabsHost = _window.Require<IUiControl>("tabs_host");
        _tabs = context.Game.Ui.CreateTabContainer(tabsHost, "atc_tabs");
        _tabs.SetPosition(6f, 6f);
        _tabs.SetSize(tabsHost.Rect.Width - 12f, tabsHost.Rect.Height - 12f);

        foreach (Func<MainWindow, ITabPage> factory in pageFactories)
        {
            ITabPage page = factory(this);
            _pages.Add(page);
            IUiControl content = _tabs.AddTab(page.Title);
            page.Build(content);
        }

        _tabs.ActiveTabChanged += OnActiveTabChanged;
        if (_pages.Count > 0)
        {
            _tabs.SelectTab(0);
            _pages[0].OnShown();
        }
    }

    public IClientContext Context => _context;

    public bool IsOpen => !_disposed && _window.IsOpen;

    /// <summary>Shows a line in the footer.</summary>
    public void SetStatus(string text, string? colour = null)
    {
        if (_disposed || _status is null) return;
        _statusTips.Set(_status, text, 700f, TextFit.Small); // status_label in Panel.ui is 700 wide
        _status.ForegroundColor = colour ?? Theme.TextMuted;
    }

    public void OnFrame(float deltaSeconds)
    {
        if (!IsOpen) return;
        foreach (ITabPage page in _pages)
            page.OnFrame(deltaSeconds);
        PanelTooltip.OnFrame();
    }

    public void Close()
    {
        if (_disposed) return;
        if (_window.IsOpen)
            _window.Close();
        else
            OnWindowClosed();
    }

    private void OnActiveTabChanged(int index)
    {
        if (index >= 0 && index < _pages.Count)
            _pages[index].OnShown();
    }

    private void OnWindowClosed()
    {
        if (_disposed) return;
        Dispose();
        Closed?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _window.Closed -= OnWindowClosed;
        if (_tabs is not null)
            _tabs.ActiveTabChanged -= OnActiveTabChanged;
        foreach (ITabPage page in _pages)
        {
            try { page.Dispose(); }
            catch (Exception ex) { _context.Logger.Warn($"Tab '{page.Title}' failed to dispose: {ex.Message}"); }
        }
        _pages.Clear();
        _statusTips.Dispose();
        PanelTooltip.Unbind();
        if (_window.IsOpen)
            _window.Close();
        _window.Dispose();
    }
}
