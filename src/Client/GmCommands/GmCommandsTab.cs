using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// The GM Commands tab: search box, category filter, the command list grouped by category and the
/// <see cref="CommandDetailView"/>. The commands are whatever the server's GM Commands mod registers.
/// </summary>
public sealed class GmCommandsTab : ITabPage
{
    private const string AllCategories = "All categories";
    private const float SearchDelay = 0.15f;

    private readonly IClientContext _context;
    private readonly CommandClient _client;
    private readonly MainWindow _main;

    private IUiWindow? _layout;
    private ITextBox? _search;
    private IComboBox? _category;
    private ILabel? _count;
    private ScrollingList? _list;
    private CommandDetailView? _detail;

    private IReadOnlyList<CommandEntry> _entries = [];
    private List<CommandEntry?> _rowEntries = [];
    private List<string> _categories = [AllCategories];
    private CommandEntry? _selected;
    private float _searchDelay = -1f;
    private string _searchSeen = string.Empty;
    private bool _catalogRequested;
    private bool _listDescribed;

    public GmCommandsTab(IClientContext context, CommandClient client, MainWindow main)
    {
        _context = context;
        _client = client;
        _main = main;
    }

    public string Title => "GM Commands";

    /// <summary>
    /// Loads the tab layout into <paramref name="page"/>. The page a TabContainer hands out is created at runtime, so
    /// when the game will not load a layout straight into it, the layout goes into a plain Frame made inside the page.
    /// </summary>
    private IUiWindow? LoadLayout(IUiControl page)
    {
        IUiService ui = _context.Game.Ui;
        string path = AllTheCommandsProtocol.GmTabUiPath;

        IUiWindow direct = ui.CreateWindowInto(page, path, "atc_gm_tab");
        if (direct.NativeHandle != nint.Zero)
            return direct;
        _context.Logger.Warn($"Loading {path} into the tab page failed; retrying inside a plain frame.");

        IUiControl host = ui.CreateFrame(page, "atc_gm_tab_host");
        host.SetPosition(0f, 0f);
        host.SetSize(1144f, 700f);
        IUiWindow hosted = ui.CreateWindowInto(host, path, "atc_gm_tab_hosted");
        if (hosted.NativeHandle != nint.Zero)
        {
            _context.Logger.Info($"Loaded {path} inside a plain frame in the tab page.");
            return hosted;
        }

        // A failed load can leave a half-built window behind: hide it rather than leave debris on the page.
        host.Visible = false;
        _context.Logger.Error($"The game could not load {path}; see nativemods-shim.log.");
        return null;
    }

    public void Build(IUiControl page)
    {
        _layout = LoadLayout(page);
        if (_layout is null)
        {
            // The game refused the layout (LECE logs the native exception in nativemods-shim.log): say so instead of
            // showing an empty page.
            _main.SetStatus("The GM Commands layout failed to load (see logs/nativemods-shim.log).", Theme.Error);
            return;
        }

        _search = _layout.Require<ITextBox>("search_box");
        _search.MaxLength = 64;
        _search.Submitted += _ => { _searchDelay = -1f; Refilter(); };

        if (_layout.Find<IButton>("clear_search_button") is { } clear)
            clear.Clicked += ClearSearch;

        _count = _layout.Find<ILabel>("result_count_label");

        IUiControl categoryHost = _layout.Require<IUiControl>("category_host");
        _category = _context.Game.Ui.CreateComboBox(categoryHost, "atc_category_combo");
        _category.SetPosition(0f, 0f);
        _category.SetSize(300f, 34f);
        _category.AddItem(AllCategories);
        _category.SelectedIndex = 0;
        _category.SelectionChanged += _ => Refilter();

        IUiControl listHost = _layout.Require<IUiControl>("list_host");
        _list = new ScrollingList(_context, listHost, "atc_cmd", 388f, 18 * Theme.RowHeight);
        _list.RowSelected += OnRowSelected;

        _detail = new CommandDetailView(_context, _client, _main, _layout.Require<IUiControl>("detail_panel"));

        _client.CatalogReceived += OnCatalog;
        if (_client.Catalog is { } catalog)
            OnCatalog(catalog);
        else
            ShowMessageRow("Loading commands from the server...");
    }

    public void OnShown()
    {
        // Ask again whenever the tab shows while the server has not answered or GM Commands was missing:
        // the mod may have been enabled since.
        if (!_catalogRequested || _client.Catalog is not { Available: true })
        {
            _catalogRequested = true;
            _client.RequestCatalog();
        }
    }

    public void OnFrame(float deltaSeconds)
    {
        _client.OnFrame(deltaSeconds);
        _detail?.OnFrame(deltaSeconds);
        _list?.OnFrame();
        // The search box's TextChanged never fires on 3.29 (see TextBoxText), so its text is polled.
        if (_search is not null)
        {
            string now = TextBoxText.Read(_search);
            if (now != _searchSeen)
            {
                _searchSeen = now;
                _searchDelay = SearchDelay;
            }
        }
        if (_searchDelay >= 0f)
        {
            _searchDelay -= deltaSeconds;
            if (_searchDelay < 0f) Refilter();
        }
    }

    private void OnCatalog(CatalogResponse response)
    {
        if (!response.Available)
        {
            _entries = [];
            ShowMessageRow("GM Commands is not available.");
            _detail?.ShowEntry(null);
            _main.SetStatus(response.Error ?? "GM Commands is not loaded on the server.", Theme.Error);
            return;
        }

        _entries = CommandCatalog.Build(response.Commands);
        _categories = [AllCategories, .. _entries.Select(e => e.Category).Distinct().OrderBy(CommandCatalog.CategoryIndex)];
        if (_category is { } combo)
        {
            string? previous = combo.SelectedText;
            combo.ClearItems();
            foreach (string category in _categories)
                combo.AddItem(category);
            int keep = previous is null ? 0 : _categories.IndexOf(previous);
            combo.SelectedIndex = keep < 0 ? 0 : keep;
        }

        _main.SetStatus($"{_entries.Count} commands from GM Commands", Theme.TextMuted);
        Refilter();
    }

    private void Refilter()
    {
        if (_list is null) return;
        string query = _search is null ? string.Empty : TextBoxText.Read(_search).Trim();
        string category = _category is { SelectedIndex: >= 0 } combo && combo.SelectedIndex < _categories.Count
            ? _categories[combo.SelectedIndex]
            : AllCategories;

        List<CommandEntry> visible = [.. _entries.Where(e =>
            (category == AllCategories || e.Category == category) && e.Matches(query))];

        var rows = new List<ListRow>();
        _rowEntries = [];
        string? lastCategory = null;
        bool grouped = category == AllCategories;
        int selectRow = -1;
        foreach (CommandEntry entry in visible)
        {
            if (grouped && entry.Category != lastCategory)
            {
                lastCategory = entry.Category;
                rows.Add(new ListRow(entry.Category.ToUpperInvariant(), Theme.Accent, Selectable: false));
                _rowEntries.Add(null);
            }

            CommandEntry captured = entry;
            if (ReferenceEquals(entry, _selected) || (entry.Name == _selected?.Name))
                selectRow = rows.Count;
            rows.Add(new ListRow((grouped ? "   " : string.Empty) + entry.Title, entry.Destructive ? Theme.Warning : Theme.Text,
                Tooltip: () => Tooltip(captured)));
            _rowEntries.Add(entry);
        }

        if (rows.Count == 0)
        {
            rows.Add(new ListRow(query.Length > 0 ? $"No command matches \"{query}\"" : "No commands", Theme.TextFaint, Selectable: false));
            _rowEntries.Add(null);
        }

        _list.SetRows(rows, selectRow);
        if (!_listDescribed) { _listDescribed = true; _context.Logger.Info($"[list] {_list.Describe()}"); }
        if (selectRow >= 0) _list.ScrollTo(selectRow);
        if (_count is not null)
            _count.Text = visible.Count == _entries.Count
                ? $"{_entries.Count} commands"
                : $"{visible.Count} of {_entries.Count} commands";
    }

    private static TooltipContent Tooltip(CommandEntry entry)
    {
        var lines = new List<TooltipLine>();
        foreach (string line in UsageText.Wrap(entry.Description, 56, 4))
            lines.Add(new TooltipLine(line, Theme.Text));
        lines.Add(new TooltipLine(entry.ShortUsage, Theme.TextMuted));
        if (entry.Destructive)
            lines.Add(new TooltipLine("Asks for confirmation before it runs.", Theme.Warning));
        if (entry.Warning is { } warning)
            foreach (string line in UsageText.Wrap(warning, 56, 4))
                lines.Add(new TooltipLine(line, Theme.Warning));
        return TooltipContent.FromLines(entry.Title, lines, titleColor: Theme.Gold);
    }

    private void OnRowSelected(int index)
    {
        if (index < 0 || index >= _rowEntries.Count || _rowEntries[index] is not { } entry) return;
        _selected = entry;
        _detail?.ShowEntry(entry);
    }

    private void ClearSearch()
    {
        if (_search is not null) TextBoxText.Write(_search, string.Empty);
        _searchSeen = string.Empty;
        if (_category is not null) _category.SelectedIndex = 0;
        _searchDelay = -1f;
        Refilter();
    }

    private void ShowMessageRow(string text)
    {
        _rowEntries = [null];
        _list?.SetRows([new ListRow(text, Theme.TextFaint, Selectable: false)]);
        if (_count is not null) _count.Text = string.Empty;
    }

    public void Dispose()
    {
        _client.CatalogReceived -= OnCatalog;
        _detail?.Dispose();
        _list?.Dispose();
        _detail = null;
        _list = null;
        _layout = null;
    }
}
