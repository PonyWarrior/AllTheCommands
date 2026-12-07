using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// The right-hand panel of the GM Commands tab: the chosen command's name, usage and description, one editor per
/// parameter (text box or combo box), server suggestions for lookup parameters, and the Execute button with its
/// confirmation, busy and result states.
/// </summary>
public sealed class CommandDetailView : IDisposable
{
    public const int SlotCount = 5;
    private const int DescriptionLines = 3;
    private const int WarningLines = 5;
    // Widths of the labels in GmCommandsTab.ui, in .ui units: every text set at runtime is fitted to them (TextFit).
    private const float TextWidth = 920f;
    private const float ParamLabelWidth = 200f;
    private const float ParamHintWidth = 240f;
    public const float ParamInputWidth = 440f;
    private const float SuggestionsWidth = 454f;
    private const float SuggestionsHeight = 10 * Theme.RowHeight;
    private const float SuggestionsCaptionWidth = 460f;
    private const float SuggestionsSourceWidth = 462f;
    private const float ResultWidth = 660f;
    private static readonly int DescriptionWidth = TextFit.Chars(TextWidth, TextFit.Normal);
    private static readonly int WarningWidth = TextFit.Chars(ParamInputWidth, TextFit.Small);
    private const float ConfirmWindow = 4f;
    private const float LookupDelay = 0.3f;

    private readonly IClientContext _context;
    private readonly CommandClient _client;
    private readonly MainWindow _main;
    private readonly ILabel _category, _title, _usage, _paramsCaption, _result, _executeLabel, _suggestionsCaption;
    private readonly ILabel[] _description = new ILabel[DescriptionLines];
    private readonly ILabel[] _warning = new ILabel[WarningLines];
    private readonly ParamSlot[] _slots = new ParamSlot[SlotCount];
    private readonly IButton _execute;
    private readonly IUiControl _suggestionsPanel;
    private readonly ITextBox _suggestionsSearch;
    private readonly IUiControl _sourceHost;
    private readonly IComboBox _source;
    private readonly List<int> _sourceSlots = [];
    private bool _sourceSyncing;
    private string _searchSeen = string.Empty;
    private readonly ScrollingList _suggestions;
    private readonly List<IDisposable> _tooltips = [];
    private IDisposable? _resultTooltip;
    private readonly string?[] _hintText = new string?[SlotCount];

    private CommandEntry? _entry;
    private IReadOnlyList<ValueOption> _suggestionValues = [];
    private readonly HashSet<string> _picked = new(StringComparer.OrdinalIgnoreCase);
    private int _lookupSlot = -1;
    private float _lookupDelay = -1f;
    private float _confirmRemaining;
    private bool _armed;

    public CommandDetailView(IClientContext context, CommandClient client, MainWindow main, IUiControl root)
    {
        _context = context;
        _client = client;
        _main = main;

        _category = root.Require<ILabel>("detail_category");
        _title = root.Require<ILabel>("detail_title");
        _usage = root.Require<ILabel>("detail_usage");
        _paramsCaption = root.Require<ILabel>("params_caption");
        _result = root.Require<ILabel>("result_label");
        _execute = root.Require<IButton>("execute_button");
        _executeLabel = root.Require<ILabel>("execute_label");
        _suggestionsCaption = root.Require<ILabel>("suggestions_caption");
        _suggestionsPanel = root.Require<IUiControl>("suggestions_panel");
        _suggestionsSearch = root.Require<ITextBox>("suggestions_search");
        _suggestionsSearch.MaxLength = 64;
        _sourceHost = root.Require<IUiControl>("suggestions_source_host");
        _source = context.Game.Ui.CreateComboBox(_sourceHost, "suggestions_source");
        _source.SetPosition(0f, 0f);
        _source.SetSize(SuggestionsSourceWidth, 32f);
        _source.SelectionChanged += OnSourceChanged;
        for (int i = 0; i < DescriptionLines; i++)
            _description[i] = root.Require<ILabel>($"desc_line_{i}");
        for (int i = 0; i < WarningLines; i++)
            _warning[i] = root.Require<ILabel>($"warning_line_{i}");

        for (int i = 0; i < SlotCount; i++)
        {
            int index = i;
            IUiControl choiceHost = root.Require<IUiControl>($"param_choice_host_{i}");
            IComboBox combo = context.Game.Ui.CreateComboBox(choiceHost, $"param_choice_{i}");
            combo.SetPosition(0f, 0f);
            combo.SetSize(ParamInputWidth, 32f);
            _slots[i] = new ParamSlot(
                root.Require<IUiControl>($"param_row_{i}"),
                root.Require<ILabel>($"param_label_{i}"),
                root.Require<ILabel>($"param_hint_{i}"),
                root.Require<ITextBox>($"param_input_{i}"),
                choiceHost,
                combo);
            _slots[i].Input.MaxLength = 200; // set here: the 3.29 .ui parser rejects max_length on a TextBox
            // A hint cut to fit shows in full on hover.
            _tooltips.Add(context.Game.Tooltips.AttachTooltip(_slots[i].Hint, () => _hintText[index] is { Length: > 0 } hint
                ? TooltipContent.FromLines(_slots[index].Label.Text, [new TooltipLine(hint, Theme.TextMuted)], titleColor: Theme.Gold)
                : null));
            _slots[i].Input.Submitted += _ => OnExecuteClicked();
            combo.SelectionChanged += _ => Disarm();
        }

        IUiControl suggestionsHost = root.Require<IUiControl>("suggestions_host");
        _suggestions = new ScrollingList(context, suggestionsHost, "atc_suggest", SuggestionsWidth, SuggestionsHeight, small: true);
        _suggestions.RowSelected += OnSuggestionSelected;

        _execute.Clicked += OnExecuteClicked;
        _client.ValuesReceived += OnValuesReceived;
        _client.ExecuteCompleted += OnExecuteCompleted;

        ShowEntry(null);
    }

    public void ShowEntry(CommandEntry? entry)
    {
        _entry = entry;
        _picked.Clear();
        Disarm();
        HideSuggestions();
        SetResult(string.Empty, Theme.TextMuted, []);

        if (entry is null)
        {
            _category.Text = string.Empty;
            _title.Text = "Choose a command";
            _usage.Text = string.Empty;
            SetDescription("Pick a command on the left. Hover one to read what it does.");
            _paramsCaption.Text = string.Empty;
            SetWarning(null);
            foreach (ParamSlot slot in _slots) slot.Row.Visible = false;
            _execute.Visible = false;
            return;
        }

        _category.Text = TextFit.Fit(entry.Category.ToUpperInvariant(), TextWidth, TextFit.SmallCaps);
        _title.Text = TextFit.Fit(entry.Title, TextWidth, 24f);
        _usage.Text = TextFit.Fit(entry.ShortUsage, TextWidth, TextFit.Small);
        SetDescription(entry.Description);
        SetWarning(entry.Warning);
        _paramsCaption.Text = entry.Params.Count == 0 ? "No parameters needed" : "Parameters";
        _execute.Visible = true;
        UpdateExecuteState();

        for (int i = 0; i < SlotCount; i++)
        {
            ParamSlot slot = _slots[i];
            if (i >= entry.Params.Count)
            {
                slot.Row.Visible = false;
                continue;
            }

            ParamSpec spec = entry.Params[i];
            slot.Row.Visible = true;
            slot.Label.Text = TextFit.Fit(spec.Label, ParamLabelWidth, TextFit.SmallCaps);
            _hintText[i] = spec.Hint;
            slot.Hint.Text = TextFit.Fit(spec.Hint, ParamHintWidth, TextFit.Small);

            bool isChoice = spec.Kind == ParamKind.Choice;
            slot.Input.Visible = !isChoice;
            slot.ChoiceHost.Visible = isChoice;
            if (isChoice)
            {
                slot.Combo.ClearItems();
                foreach (ChoiceOption option in spec.Choices)
                    slot.Combo.AddItem(option.Display);
                slot.Combo.SelectedIndex = spec.Choices.Count > 0 ? 0 : -1;
            }
            else
            {
                slot.SetTextSilently(spec.Default ?? string.Empty);
            }
        }

        if (entry.Params.Count > SlotCount)
            _context.Logger.Warn($"/{entry.Name} has {entry.Params.Count} parameters; only {SlotCount} are shown.");

        // With more than one lookup parameter (a cluster jewel's theme and notables) a switch picks whose list is shown.
        _sourceSyncing = true;
        try
        {
            _source.ClearItems();
            _sourceSlots.Clear();
            for (int i = 0; i < entry.Params.Count && i < SlotCount; i++)
            {
                if (entry.Params[i].LookupKind is null) continue;
                _sourceSlots.Add(i);
                _source.AddItem($"Search {entry.Params[i].Label}");
            }
        }
        finally { _sourceSyncing = false; }

        // A lookup parameter shows its catalog's first values straight away.
        int lookup = FirstLookupSlot(entry);
        if (lookup >= 0)
            BeginLookup(lookup, immediately: true);
    }

    public void OnFrame(float deltaSeconds)
    {
        _suggestions.OnFrame();
        // TextChanged never fires for typed text on 3.29 (see TextBoxText), so the visible boxes are polled.
        if (_entry is { } shown)
        {
            for (int i = 0; i < shown.Params.Count && i < SlotCount; i++)
            {
                if (shown.Params[i].Kind == ParamKind.Choice) continue;
                string now = _slots[i].CurrentText();
                if (now == _slots[i].LastText) continue;
                _slots[i].LastText = now;
                OnInputChanged(i);
            }
        }
        if (_lookupSlot >= 0)
        {
            string search = TextBoxText.Read(_suggestionsSearch);
            if (search != _searchSeen)
            {
                _searchSeen = search;
                _lookupDelay = LookupDelay;
            }
        }
        if (_armed)
        {
            _confirmRemaining -= deltaSeconds;
            if (_confirmRemaining <= 0f) Disarm();
        }

        if (_lookupDelay >= 0f)
        {
            _lookupDelay -= deltaSeconds;
            if (_lookupDelay < 0f && _entry is { } entry && _lookupSlot >= 0 && _lookupSlot < entry.Params.Count
                && entry.Params[_lookupSlot].LookupKind is { } kind)
            {
                // The search box above the list wins; empty, the parameter's own text is the query.
                string search = _searchSeen.Trim();
                ParamSpec spec = entry.Params[_lookupSlot];
                string query = search.Length > 0 ? search : LookupQuery(spec, _slots[_lookupSlot].CurrentText()).Trim();
                if (query.Length == 0 && spec.ScopeFrom is int scope && scope >= 0 && scope < SlotCount)
                    query = _slots[scope].CurrentText().Trim();
                _client.RequestValues(kind, query);
            }
        }
    }

    private void OnInputChanged(int index)
    {
        Disarm();
        if (_entry is { } entry && index < entry.Params.Count && entry.Params[index].Kind == ParamKind.Lookup)
            BeginLookup(index, immediately: false);
    }

    /// <summary>Asks for this slot's suggestions after a short pause (the text is read when the request goes out).</summary>
    private void BeginLookup(int index, bool immediately)
    {
        if (_entry is not { } entry || entry.Params[index].LookupKind is null) return;
        if (index != _lookupSlot) ClearSearch();
        _lookupSlot = index;
        _lookupDelay = immediately ? 0f : LookupDelay;
        _suggestionsCaption.Text = TextFit.Fit($"Suggestions - {entry.Params[index].Label}", SuggestionsCaptionWidth, TextFit.SmallCaps);
        _suggestionsCaption.Visible = true;
        _suggestionsPanel.Visible = true;
        _suggestionsSearch.Visible = true;
        _sourceHost.Visible = _sourceSlots.Count > 1;
        int source = _sourceSlots.IndexOf(index);
        if (source >= 0 && _source.SelectedIndex != source)
        {
            _sourceSyncing = true;
            try { _source.SelectedIndex = source; }
            finally { _sourceSyncing = false; }
        }
    }

    private void OnSourceChanged(int index)
    {
        if (_sourceSyncing || index < 0 || index >= _sourceSlots.Count) return;
        BeginLookup(_sourceSlots[index], immediately: true);
    }

    private void ClearSearch()
    {
        TextBoxText.Write(_suggestionsSearch, string.Empty);
        _searchSeen = string.Empty;
    }

    private void OnValuesReceived(ValuesResponse response)
    {
        if (_entry is not { } entry || _lookupSlot < 0 || _lookupSlot >= entry.Params.Count
            || !string.Equals(entry.Params[_lookupSlot].LookupKind, response.Kind, StringComparison.OrdinalIgnoreCase))
            return;

        _suggestionValues = response.Values;
        var rows = response.Values
            .Select(v => new ListRow(
                SuggestionText(v, response.Kind),
                Theme.Text,
                Tooltip: () => TooltipContent.FromLines(v.Value,
                    v.Detail.Length > 0 ? [new TooltipLine(v.Detail, Theme.TextMuted)] : [],
                    titleColor: Theme.Gold)))
            .ToList();
        if (rows.Count == 0)
            rows.Add(new ListRow(response.Query.Length > 0 ? $"Nothing matches \"{response.Query}\"" : "No values", Theme.TextFaint, Selectable: false));
        _suggestions.SetRows(rows);
        _suggestionsCaption.Text = TextFit.Fit(response.TotalMatches > response.Values.Count
            ? $"Matches {response.Values.Count}/{response.TotalMatches}"
            : $"Matches {response.TotalMatches}", SuggestionsCaptionWidth, TextFit.SmallCaps);
    }

    private void OnSuggestionSelected(int index)
    {
        if (_lookupSlot < 0 || index < 0 || index >= _suggestionValues.Count) return;
        string picked = _suggestionValues[index].Value;
        if (_entry is { } entry && _lookupSlot < entry.Params.Count && entry.Params[_lookupSlot].Multiple)
        {
            // Replace the word being typed (the search), keep the values picked before it.
            List<string> words = [.. _slots[_lookupSlot].CurrentText().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
            // A query typed in the parameter itself is its last word: the pick replaces it.
            if (_searchSeen.Trim().Length == 0 && words.Count > 0 && !_picked.Contains(words[^1])) words.RemoveAt(words.Count - 1);
            if (!words.Contains(picked, StringComparer.OrdinalIgnoreCase)) words.Add(picked);
            _picked.Add(picked);
            picked = string.Join(' ', words) + " ";
        }
        _slots[_lookupSlot].SetTextSilently(picked);
        Disarm();
    }

    private void HideSuggestions()
    {
        _lookupSlot = -1;
        _lookupDelay = -1f;
        _suggestionValues = [];
        _suggestionsCaption.Visible = false;
        _suggestionsPanel.Visible = false;
        _suggestionsSearch.Visible = false;
        _sourceHost.Visible = false;
        ClearSearch();
    }

    private void OnExecuteClicked()
    {
        if (_entry is not { } entry || _client.IsExecuting) return;

        var values = new List<string>(entry.Params.Count);
        for (int i = 0; i < entry.Params.Count && i < SlotCount; i++)
        {
            ParamSpec spec = entry.Params[i];
            if (spec.Kind == ParamKind.Choice)
            {
                int selected = _slots[i].Combo.SelectedIndex;
                values.Add(selected >= 0 && selected < spec.Choices.Count ? spec.Choices[selected].Token : string.Empty);
            }
            else
            {
                values.Add(_slots[i].CurrentText());
            }
        }

        var (arguments, error) = CommandLineBuilder.Build(entry, values);
        if (error is not null || arguments is null)
        {
            Disarm();
            SetResult(error ?? "The parameters are not valid.", Theme.Warning, []);
            return;
        }

        string line = CommandLineBuilder.ChatLine(entry, arguments);
        if (entry.Destructive && !_armed)
        {
            _armed = true;
            _confirmRemaining = ConfirmWindow;
            _executeLabel.Text = "Click to confirm";
            _executeLabel.ForegroundColor = Theme.Warning;
            SetResult(entry.Warning is null
                ? $"{line} changes things that cannot be undone. Click again to run it."
                : "Read the note on the left, then click again to run it.", Theme.Warning, []);
            return;
        }

        Disarm();
        if (!_client.Execute(entry.Name, arguments))
        {
            SetResult("Another command is still running.", Theme.Warning, []);
            return;
        }

        SetResult($"Running {line}", Theme.TextMuted, []);
        _main.SetStatus($"Running {line}");
        UpdateExecuteState();
    }

    private void OnExecuteCompleted(ExecuteResponse response)
    {
        UpdateExecuteState();
        string colour = response.Success ? Theme.Success : Theme.Error;
        SetResult(response.Message, colour, response.Replies);
        _main.SetStatus($"/{response.Command}: {(response.Success ? "done" : "failed")}", colour);
        _context.Game.Toasts.Show(
            $"/{response.Command}",
            response.Message,
            response.Success ? ToastSeverity.Success : ToastSeverity.Error);
    }

    private void UpdateExecuteState()
    {
        bool busy = _client.IsExecuting;
        _execute.Enabled = !busy;
        if (!_armed)
        {
            _executeLabel.Text = busy ? "Running..." : "Execute";
            _executeLabel.ForegroundColor = busy ? Theme.TextMuted : "rgb(236, 214, 170)";
        }
    }

    private void Disarm()
    {
        if (!_armed) return;
        _armed = false;
        _confirmRemaining = 0f;
        UpdateExecuteState();
    }

    /// <summary>What a suggestion row shows: a readable name rather than a long metadata path (the row's tooltip
    /// carries both, and picking the row still inserts the exact value).</summary>
    /// <summary>What a lookup searches for: the whole text, or for a <see cref="ParamSpec.Multiple"/> one the word
    /// being typed (nothing when the text ends with a space, so the list shows everything again).</summary>
    private static string LookupQuery(ParamSpec spec, string text)
    {
        if (!spec.Multiple) return text;
        if (text.Length == 0 || text.EndsWith(' ')) return string.Empty;
        int space = text.LastIndexOf(' ');
        return space < 0 ? text : text[(space + 1)..];
    }

    private static string SuggestionText(ValueOption option, string kind)
    {
        // Cluster themes and notables are sent as tokens (fire_damage, AfflictionNotable...): the row shows the name.
        // A theme's detail is "Fire Damage (large, medium)", a timeless jewel's "Lethal Pride (Karui, seed ...)": the row
        // shows the name, the tooltip the rest too.
        if (option.Detail.Length > 0 && (kind == AllTheCommandsProtocol.ClusterThemeKind || kind == AllTheCommandsProtocol.TimelessKind))
            return option.Detail.IndexOf(" (", StringComparison.Ordinal) is int paren and > 0 ? option.Detail[..paren] : option.Detail;
        if (option.Detail.Length > 0 && kind == AllTheCommandsProtocol.ClusterNotableKind)
            return option.Detail;
        if (!option.Value.Contains('/')) return option.Value;
        if (option.Detail.Length > 0) return option.Detail;
        return option.Value[(option.Value.LastIndexOf('/') + 1)..];
    }

    private void SetDescription(string text)
    {
        IReadOnlyList<string> lines = UsageText.Wrap(text, DescriptionWidth, DescriptionLines);
        for (int i = 0; i < DescriptionLines; i++)
            _description[i].Text = i < lines.Count ? lines[i] : string.Empty;
    }

    private void SetWarning(string? text)
    {
        IReadOnlyList<string> lines = text is null ? [] : UsageText.Wrap(text, WarningWidth, WarningLines);
        for (int i = 0; i < WarningLines; i++)
            _warning[i].Text = i < lines.Count ? lines[i] : string.Empty;
    }

    private void SetResult(string message, string colour, IReadOnlyList<string> replies)
    {
        IReadOnlyList<string> shown = UsageText.Wrap(message, TextFit.Chars(ResultWidth, TextFit.Small), 1);
        _result.Text = shown.Count > 0 ? shown[0] : string.Empty;
        _result.ForegroundColor = colour;

        _resultTooltip?.Dispose();
        _resultTooltip = null;
        if (replies.Count > 1 || message.Length > 60)
        {
            IReadOnlyList<string> lines = replies.Count > 0 ? replies : [message];
            _resultTooltip = _context.Game.Tooltips.AttachTooltip(_result, () => TooltipContent.FromLines(
                "Server reply",
                [.. lines.Take(16).Select(l => new TooltipLine(l, Theme.Text))],
                titleColor: Theme.Gold));
        }
    }

    private static int FirstLookupSlot(CommandEntry entry)
    {
        for (int i = 0; i < entry.Params.Count && i < SlotCount; i++)
            if (entry.Params[i].Kind == ParamKind.Lookup) return i;
        return -1;
    }

    public void Dispose()
    {
        _client.ValuesReceived -= OnValuesReceived;
        _client.ExecuteCompleted -= OnExecuteCompleted;
        _execute.Clicked -= OnExecuteClicked;
        _source.SelectionChanged -= OnSourceChanged;
        _suggestions.Dispose();
        _resultTooltip?.Dispose();
        foreach (IDisposable tooltip in _tooltips) tooltip.Dispose();
        _tooltips.Clear();
    }

    private sealed class ParamSlot(IUiControl row, ILabel label, ILabel hint, ITextBox input, IUiControl choiceHost, IComboBox combo)
    {
        public IUiControl Row { get; } = row;
        public ILabel Label { get; } = label;
        public ILabel Hint { get; } = hint;
        public ITextBox Input { get; } = input;
        public IUiControl ChoiceHost { get; } = choiceHost;
        public IComboBox Combo { get; } = combo;
        /// <summary>The text seen on the last frame; a difference means the player typed.</summary>
        public string LastText { get; set; } = string.Empty;

        public void SetTextSilently(string text)
        {
            TextBoxText.Write(Input, text);
            LastText = text;
        }

        public string CurrentText() => TextBoxText.Read(Input);
    }
}
