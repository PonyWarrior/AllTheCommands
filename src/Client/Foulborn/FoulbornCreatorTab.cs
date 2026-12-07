using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The Foulborn Creator tab: pick a unique (or a base), browse the modifiers that item can really have, set their
/// values, see the item the server would make, and generate it into the inventory. The tab only composes a spec
/// (<see cref="FoulbornDraft"/>); the server checks it against LocalExile's data and rules and builds the item with the
/// game's own code (see FoulbornGatewayHost.cs), so the preview and the generated item are the same item.
/// </summary>
public sealed class FoulbornCreatorTab : ITabPage
{
    private const float PreviewDelay = 0.35f;

    private readonly IClientContext _context;
    private readonly FoulbornClient _client;
    private readonly MainWindow _main;
    private readonly FoulbornDraft _draft = new();
    private readonly Random _random = new();

    private IUiWindow? _layout;
    private SourceSelector? _source;
    private AffixBrowser? _browser;
    private SelectedAffixEditor? _editor;
    private ItemPreviewPanel? _preview;
    private PresetBar? _presets;
    private CutTextTips? _tips;
    private ILabel? _uniqueModeCaption, _baseModeCaption, _freeCaption;
    private bool _classesRequested;
    private float _previewIn = -1f;
    private FoulbornItemCode? _pendingCode;
    private uint? _pendingHeldId;
    private List<string> _waiting = [];
    private readonly PastedCommands _commands = new();
    // A paste with slash commands is only run on a second Import click (they can be destructive GM commands): the
    // paste waiting for it, and how long the confirmation stays open.
    private const float ConfirmWindow = 20f;
    private string? _armedText;
    private float _armedFor;
    private bool _shown;

    public FoulbornCreatorTab(IClientContext context, FoulbornClient client, MainWindow main)
    {
        _context = context;
        _client = client;
        _main = main;
    }

    public string Title => "Item Creator";

    public void Build(IUiControl page)
    {
        _layout = LoadLayout(page);
        if (_layout is null)
        {
            _main.SetStatus("The Item Creator layout failed to load (see logs/nativemods-shim.log).", Theme.Error);
            return;
        }

        _tips = new CutTextTips(_context.Game.Tooltips);
        UiBits.Tips = _tips;

        _uniqueModeCaption = UiBits.CaptionOf(_layout, "mode_unique_button");
        _baseModeCaption = UiBits.CaptionOf(_layout, "mode_base_button");
        if (_layout.Find<IButton>("mode_unique_button") is { } unique) unique.Clicked += () => SwitchMode(FoulbornMode.Unique);
        if (_layout.Find<IButton>("mode_base_button") is { } baseButton) baseButton.Clicked += () => SwitchMode(FoulbornMode.Base);
        _freeCaption = UiBits.CaptionOf(_layout, "free_button");
        if (_layout.Find<IButton>("free_button") is { } free) free.Clicked += ToggleFree;

        _source = new SourceSelector(_context, _client, _layout);
        _source.UniquePicked += u => { _client.RequestUniqueDetail(u.Name); Say($"Loading {u.Name}...", Theme.TextMuted); };
        _source.BasePicked += b => { _client.RequestBaseDetail(b.Id, _draft.ItemLevel); Say($"Loading {b.Name}...", Theme.TextMuted); };

        _browser = new AffixBrowser(_context, _client, _layout);
        _browser.AddRequested += AddModifier;

        _editor = new SelectedAffixEditor(_context, _layout);
        _editor.Changed += DraftChanged;
        _editor.Status += Say;

        _preview = new ItemPreviewPanel(_context, _layout);
        _preview.GenerateClicked += Generate;
        _preview.RefreshClicked += () => RequestPreview(now: true);
        _preview.ResetClicked += () => SwitchMode(_draft.Mode, force: true);
        _preview.CorruptToggled += ToggleCorrupted;
        _preview.VolatileToggled += ToggleVolatile;
        _preview.VestigialToggled += ToggleVestigial;
        _preview.ImportClicked += ImportCode;
        _preview.ExportClicked += ExportCode;
        _preview.HeldClicked += () => { _client.RequestHeld(); Say("Reading the item on your cursor...", Theme.TextMuted); };
        _preview.FoulbornToggled += CycleFoulborn;
        _preview.PropertiesApplied += ApplyProperties;
        _preview.RarityChanged += ChangeRarity;

        _presets = new PresetBar(_context, _layout, new PresetStore(PresetStore.DefaultPath))
        {
            Capture = name => _draft.HasItem ? _draft.ToPreset(name) : null,
        };
        _presets.Loaded += LoadPreset;
        _presets.Status += Say;

        _client.ClassesReceived += OnClasses;
        _client.UniqueDetailReceived += OnUniqueDetail;
        _client.BaseDetailReceived += OnBaseDetail;
        _client.ModLookupReceived += OnModLookup;
        _client.ImportCompleted += OnImportCompleted;
        _client.HeldReceived += OnHeld;
        _client.PreviewReceived += OnPreview;
        _client.GenerateCompleted += OnGenerated;

        SwitchMode(FoulbornMode.Unique, force: true);
    }

    private IUiWindow? LoadLayout(IUiControl page)
    {
        IUiService ui = _context.Game.Ui;
        string path = AllTheCommandsProtocol.FoulbornTabUiPath;
        IUiWindow direct = ui.CreateWindowInto(page, path, "atc_fb_tab");
        if (direct.NativeHandle != nint.Zero) return direct;
        _context.Logger.Warn($"Loading {path} into the tab page failed; retrying inside a plain frame.");
        IUiControl host = ui.CreateFrame(page, "atc_fb_tab_host");
        host.SetPosition(0f, 0f);
        host.SetSize(1424f, 820f);
        IUiWindow hosted = ui.CreateWindowInto(host, path, "atc_fb_tab_hosted");
        if (hosted.NativeHandle != nint.Zero) return hosted;
        host.Visible = false;
        _context.Logger.Error($"The game could not load {path}; see nativemods-shim.log.");
        return null;
    }

    public void OnShown()
    {
        _shown = true;
        if (!_classesRequested)
        {
            _classesRequested = true;
            _client.RequestClasses();
        }
        _main.SetStatus("Pick a unique or a base, add mods, then Generate.", Theme.TextMuted);
    }

    public void OnFrame(float deltaSeconds)
    {
        _client.OnFrame(deltaSeconds);
        _source?.OnFrame(deltaSeconds);
        _browser?.OnFrame(deltaSeconds);
        _editor?.OnFrame(deltaSeconds);
        _preview?.OnFrame(deltaSeconds);
        _presets?.OnFrame(deltaSeconds);
        if (_armedText is not null && (_armedFor -= deltaSeconds) <= 0f)
        {
            Disarm();
            Say("Import not confirmed: nothing was made and no command was run.", Theme.TextMuted);
        }
        // Commands pasted with item codes (/set_level, /gem, /add_passive...) go to the server one at a time.
        if (_commands.Next(deltaSeconds, out int dropped) is { } command)
        {
            _context.Game.Chat.SendLine(command);
            if (_commands.Count == 0) Say("Pasted commands sent.", Theme.Success);
        }
        if (dropped > 0)
        {
            string text = $"{dropped} pasted command(s) dropped: their items were not all made within {PastedCommands.HoldLimit / 60f:0} minutes. Paste them again.";
            Say(text, Theme.Warning);
            _context.Game.Toasts.Show("Item Creator", text, ToastSeverity.Warning);
        }
        if (_previewIn >= 0f)
        {
            _previewIn -= deltaSeconds;
            if (_previewIn < 0f) RequestPreview(now: true);
        }
    }

    // ---- flow ----

    private void SwitchMode(string mode, bool force = false)
    {
        if (!force && mode == _draft.Mode) return;
        _draft.Reset(mode);
        if (_uniqueModeCaption is not null) _uniqueModeCaption.ForegroundColor = mode == FoulbornMode.Unique ? Theme.Gold : Theme.TextMuted;
        if (_baseModeCaption is not null) _baseModeCaption.ForegroundColor = mode == FoulbornMode.Base ? Theme.Gold : Theme.TextMuted;
        _source?.SetMode(mode);
        ItemChanged(newItem: true);
        _preview?.Clear(mode == FoulbornMode.Unique
            ? "Choose a unique: its Foulborn modifiers, unique implicits and one fractured affix can be added."
            : "Choose a base: give it affixes from its own pool and unique implicits.");
    }

    private void OnClasses(FbClassesResponse response)
    {
        if (!response.Available) Say(response.Error ?? "The Item Creator is not available on this server.", Theme.Error);
    }

    private void OnUniqueDetail(FbUniqueDetailResponse detail)
    {
        if (_draft.Mode != FoulbornMode.Unique) return;
        if (detail.Unique is null || detail.Error is not null)
        {
            _pendingCode = null;
            Say(detail.Error ?? "That unique could not be loaded.", Theme.Error);
            return;
        }
        _draft.StartUnique(detail, _random);
        ItemChanged(newItem: true);
        if (ContinueImport()) return;
        Say(detail.Mutations.Count > 0
            ? $"{detail.Unique.Name}: select one of its modifiers, then pick a Foulborn modifier to replace it."
            : $"{detail.Unique.Name} has no Foulborn version; it can still get unique implicits and a fractured affix.", Theme.Text);
    }

    private void OnBaseDetail(FbBaseDetailResponse detail)
    {
        if (_draft.Mode != FoulbornMode.Base) return;
        if (detail.Base is null)
        {
            _pendingCode = null;
            Say(detail.Error ?? "That base could not be loaded.", Theme.Error);
            return;
        }
        _draft.StartBase(detail, _random, _draft.ItemLevel);
        ItemChanged(newItem: true);
        if (ContinueImport()) return;
        Say($"{detail.Base.Name}: up to {detail.MaxPrefixes} prefixes and {detail.MaxSuffixes} suffixes as a rare.", Theme.Text);
    }

    private void AddModifier(FbModInfo info, string pool)
    {
        DraftMod? selected = _editor?.Selected;
        if (_draft.CanAdd(info, pool, selected) is { } refused)
        {
            Say(refused, Theme.Warning);
            return;
        }
        DraftMod added = _draft.Add(info, pool, selected, _random);
        _editor?.ShowRows(added);
        Say(pool == FoulbornPool.Mutated ? "Mutated: the item is now Foulborn." : $"Added {(info.Lines.Count > 0 ? info.Lines[0] : info.Id)}.", Theme.Text);
        DraftChanged();
    }

    private void ApplyProperties(int itemLevel, int quality)
    {
        if (itemLevel == _draft.ItemLevel && quality == _draft.Quality) return;
        _draft.ItemLevel = itemLevel;
        _draft.Quality = quality;
        DraftChanged();
    }

    /// <summary>Corrupted or not; taking corruption away also takes the Volatile Vaal Orb away.</summary>
    private void ToggleCorrupted()
    {
        if (_draft.Corrupted)
        {
            _draft.SetVolatile(false);
            if (_draft.RemoveCorruptedImplicits() > 0) Say("Not corrupted: its corruption implicits were taken off.", Theme.TextMuted);
        }
        _draft.Corrupted = !_draft.Corrupted;
        DraftChanged();
    }

    /// <summary>A unique corrupted by a Volatile Vaal Orb (it is then corrupted too): its own and Foulborn modifiers may be
    /// 0.78 to 1.22 times their roll.</summary>
    private void ToggleVolatile()
    {
        if (_draft.Mode != FoulbornMode.Unique) return;
        _draft.SetVolatile(!_draft.Volatile);
        Say(_draft.Volatile
            ? "Volatile Vaal Orb: the unique's own and Foulborn modifiers may be 0.78-1.22 times their roll."
            : "Volatile Vaal Orb taken off: values are back in their ranges.", Theme.TextMuted);
        DraftChanged();
    }

    /// <summary>Free mode on or off. On: any modifier from the whole game data, as many as wanted, any value, and the
    /// item's Vestigial and Foulborn flags by hand; the server only checks that everything exists. Off: the rules again
    /// (the server says what the item breaks).</summary>
    private void ToggleFree()
    {
        _draft.Free = !_draft.Free;
        if (!_draft.Free)
        {
            _draft.Vestigial = false;
            _draft.ForceFoulborn = null;
            // The rules make a base normal, magic or rare only.
            if (string.Equals(_draft.Rarity, "unique", StringComparison.OrdinalIgnoreCase)) _draft.Rarity = "rare";
        }
        ShowFree();
        _browser?.SetDraft(_draft, newItem: true);
        Say(_draft.Free
            ? "Free mode: ALL mods pools, no limits on count, values, families or rarity; Vestigial and Foulborn by hand."
            : "Free mode off: the item follows the game's rules again.", _draft.Free ? Theme.Warning : Theme.TextMuted);
        DraftChanged();
    }

    private void ShowFree()
    {
        if (_freeCaption is null) return;
        _freeCaption.Text = _draft.Free ? "Free: ON" : "Free: off";
        _freeCaption.ForegroundColor = _draft.Free ? Theme.Warning : Theme.TextMuted;
    }

    // ---- item codes ----

    /// <summary>Import: the clipboard's item code (<see cref="FoulbornItemCode"/>) becomes the item. Its unique or base is
    /// loaded first, then its modifiers are looked up by id, then everything is put on the draft (free mode).</summary>
    private void ImportCode()
    {
        // One import at a time: a second one before the answer would lose the first answer's waiting items.
        if (_importSentAt is long sent && Environment.TickCount64 - sent < ImportAnswerMs)
        {
            Say("The last Import is still being made: wait for its answer.", Theme.Warning);
            return;
        }
        // Items left over from a full inventory come first: Import again once there is room.
        if (_waiting.Count > 0)
        {
            var next = _waiting;
            _waiting = [];
            SendImport(next);
            Say($"Making the {next.Count} item(s) that were waiting for room...", Theme.TextMuted);
            return;
        }
        string text;
        try { text = _context.Game.Clipboard.GetText() ?? string.Empty; }
        catch (Exception ex)
        {
            _context.Logger.Warn($"[import] clipboard read failed: {ex.Message}");
            text = string.Empty;
        }
        _context.Logger.Info($"[import] clipboard: {text.Length} chars, starts \"{Preview(text)}\"");
        // Nothing usable on the clipboard: the import file (a converter can write the codes straight there).
        string source = "clipboard";
        if (FoulbornItemCode.Lines(text).Count == 0 && FoulbornItemCode.Commands(text).Count == 0 && File.Exists(ImportFile))
        {
            try
            {
                text = File.ReadAllText(ImportFile);
                source = ImportFile;
                _context.Logger.Info($"[import] read {text.Length} chars from {ImportFile}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Say($"{ImportFile} could not be read: {ex.Message}", Theme.Error);
                return;
            }
        }
        // Several codes (a whole character, e.g. converted from Path of Building) are made straight into the inventory, and
        // the pasted slash commands (/set_level, /gem, /add_passive...) are run in order. One code goes on the item to edit.
        var codes = FoulbornItemCode.Lines(text);
        var commands = FoulbornItemCode.Commands(text);
        bool confirmed = _armedText is not null && _armedText == text;
        Disarm();
        if (codes.Count > 1 || commands.Count > 0)
        {
            // The commands are listed first and run only on a second click (the GM Commands tab asks the same for its
            // destructive ones); the items wait with them, so the paste goes as a whole or not at all.
            if (commands.Count > 0 && !confirmed)
            {
                Arm(text);
                foreach (string command in commands) _context.Logger.Info($"[import] command to confirm: {command}");
                string listed = string.Join("  ", commands.Take(4)) + (commands.Count > 4 ? $"  (+{commands.Count - 4} more, see the client log)" : "");
                Say($"This paste runs {commands.Count} chat command(s): {listed}. Press Confirm within {ConfirmWindow:0} s to run them"
                    + (codes.Count > 0 ? $" and make {codes.Count} item(s)." : "."), Theme.Warning);
                return;
            }
            if (codes.Count > 0) SendImport(codes);
            // With items, the commands wait for them (OnImportCompleted releases them once no item waits, PastedCommands
            // drops them after its hold limit); a paste of commands alone does not release commands still waiting.
            _commands.Add(commands, waitForItems: codes.Count > 0);
            Say($"Importing {codes.Count} item(s) into your inventory and running {commands.Count} command(s)...", Theme.TextMuted);
            return;
        }
        // One code: the line that holds it (comments or headers copied around it do not matter).
        if (FoulbornItemCode.Parse(codes.Count == 1 ? codes[0] : text, out string? error) is not { } code)
        {
            Say(text.Length == 0
                ? $"The clipboard is empty (copy the text itself, not the file) and there is no {ImportFile}."
                : $"{error} ({source}: {text.Length} characters, \"{Preview(text)}\")", Theme.Error);
            return;
        }
        if (code.IsSimple)
        {
            // A gem or a plain item has nothing to edit: it goes straight into the inventory.
            SendImport([codes.Count == 1 ? codes[0] : text]);
            Say($"Making {code.Gem ?? code.Item}...", Theme.TextMuted);
            return;
        }
        _pendingHeldId = null;
        StartImport(code);
    }

    private void Arm(string text)
    {
        _armedText = text;
        _armedFor = ConfirmWindow;
        _preview?.SetImportArmed(true);
    }

    private void Disarm()
    {
        if (_armedText is null) return;
        _armedText = null;
        _armedFor = 0f;
        _preview?.SetImportArmed(false);
    }

    /// <summary>Where Import reads codes from when the clipboard holds none (next to the presets).</summary>
    public static string ImportFile => Path.Combine(Path.GetDirectoryName(PresetStore.DefaultPath)!, "import.txt");

    private static string Preview(string text)
    {
        string flat = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return flat.Length > 40 ? flat[..40] + "..." : flat;
    }

    /// <summary>One code onto the draft: its unique or base is loaded, then its modifiers.</summary>
    private void StartImport(FoulbornItemCode code)
    {
        _pendingCode = code;
        _draft.Free = true;
        ShowFree();
        SwitchMode(code.Unique is not null ? FoulbornMode.Unique : FoulbornMode.Base, force: true);
        if (code.Unique is not null) _client.RequestUniqueDetail(code.Unique);
        else _client.RequestBaseDetail(code.BaseId ?? "", code.ItemLevel);
        Say($"Importing {code.Unique ?? code.BaseId} with {code.Mods.Count} modifiers...", Theme.TextMuted);
    }

    // An answer that never comes (the connection dropped) does not block Import for good.
    private const long ImportAnswerMs = 60_000;
    private long? _importSentAt;

    private void SendImport(IReadOnlyList<string> codes)
    {
        _importSentAt = Environment.TickCount64;
        _client.RequestImport(codes);
    }

    private void OnImportCompleted(FbImportResponse response, bool latest)
    {
        // A late answer (to an Import sent before the last one, past its timeout) still brings back its waiting codes.
        if (latest) _importSentAt = null;
        _waiting.AddRange(response.Remaining ?? []);
        // Every pasted item is in: the pasted commands go now. While items still wait, so do the commands.
        if (_waiting.Count == 0 && _importSentAt is null) _commands.ItemsDone();
        string waiting = _waiting.Count == 0 ? ""
            : response.Busy
                ? $" The server was still making another item (a preview or Generate): {_waiting.Count} item(s) wait. Press Import again in a moment."
                : $" Inventory full: {_waiting.Count} item(s) wait. Make room (stash) and press Import again.";
        if (_commands.Held)
            waiting += $" {_commands.Count} pasted command(s) wait for these items (dropped if not made within {PastedCommands.HoldLimit / 60f:0} minutes).";
        string text = $"{response.Made} item(s) made.{waiting}"
            + (response.Problems.Count > 0 ? $" {response.Problems[0]}" + (response.Problems.Count > 1 ? $" (+{response.Problems.Count - 1} more, see the client log)" : "") : "");
        foreach (string problem in response.Problems) _context.Logger.Warn($"[import] {problem}");
        bool clean = response.Problems.Count == 0 && _waiting.Count == 0;
        Say(text, clean ? Theme.Success : Theme.Warning);
        _context.Game.Toasts.Show("Item Creator", text, clean ? ToastSeverity.Success : ToastSeverity.Warning);
    }

    /// <summary>Edit: the held item becomes the draft; Generate then replaces it on the cursor.</summary>
    private void OnHeld(FbHeldItemResponse response)
    {
        if (response.Code is null || FoulbornItemCode.Parse(response.Code, out _) is not { } code)
        {
            Say(response.Error ?? "Nothing is held.", Theme.Warning);
            return;
        }
        _pendingHeldId = response.ItemId;
        StartImport(code);
    }

    private void FinishImport()
    {
        _draft.ReplaceHeldId = _pendingHeldId;
        _pendingHeldId = null;
    }

    /// <summary>The import's item is loaded: ask for its modifiers. False when no import is waiting.</summary>
    private bool ContinueImport()
    {
        if (_pendingCode is not { } code) return false;
        if (code.Mods.Count == 0)
        {
            _pendingCode = null;
            _draft.ApplyCode(code, []);
            FinishImport();
            ShowFree();
            ItemChanged(newItem: true);
            Say("Imported an item without modifiers.", Theme.Success);
            return true;
        }
        _client.RequestModLookup([.. code.Mods.Select(m => m.Id).Distinct(StringComparer.Ordinal)]);
        return true;
    }

    private void OnModLookup(FbModLookupResponse response)
    {
        if (_pendingCode is not { } code) return;
        _pendingCode = null;
        if (response.Error is { } error)
        {
            Say(error, Theme.Error);
            return;
        }
        // Editing the held item: a modifier the Creator cannot set would be deleted from it by Generate. The item is
        // loaded as a new one instead, and Generate leaves the held item alone.
        bool editRefused = _pendingHeldId is not null && response.Missing.Count > 0;
        if (editRefused) _pendingHeldId = null;
        _draft.ApplyCode(code, response.Mods);
        FinishImport();
        ShowFree();
        ItemChanged(newItem: true);
        if (editRefused)
        {
            Say($"The held item has modifier(s) the Creator cannot set ({string.Join(", ", response.Missing)}): it cannot be edited "
                + "without losing them. Loaded as a new item instead; Generate will not replace the held item.", Theme.Warning);
            return;
        }
        string missing = response.Missing.Count == 0 ? "" : $" Unknown modifier(s) left out: {string.Join(", ", response.Missing)}.";
        string what = _draft.ReplaceHeldId is null ? "Imported" : "Editing the held item:";
        string after = _draft.ReplaceHeldId is null ? "" : " Generate replaces it.";
        Say($"{what} {_draft.Mods.Count} modifiers (free mode).{after}{missing}", response.Missing.Count == 0 ? Theme.Success : Theme.Warning);
    }

    /// <summary>Export: the item as a code on the clipboard (paste it back with Import, or keep it anywhere).</summary>
    private void ExportCode()
    {
        if (!_draft.HasItem)
        {
            Say("Choose an item first.", Theme.Warning);
            return;
        }
        string code = _draft.ToCode().Write();
        try
        {
            _context.Game.Clipboard.SetText(code);
            Say($"Item code copied to the clipboard ({code.Length} characters).", Theme.Success);
        }
        catch (Exception ex)
        {
            Say("The clipboard could not be written: " + ex.Message, Theme.Error);
        }
    }

    private void ToggleVestigial()
    {
        if (!_draft.Free) return;
        _draft.Vestigial = !_draft.Vestigial;
        DraftChanged();
    }

    /// <summary>Foulborn: auto (with a mutated modifier) -> yes -> no -> auto.</summary>
    private void CycleFoulborn()
    {
        if (!_draft.Free) return;
        _draft.ForceFoulborn = _draft.ForceFoulborn switch { null => true, true => false, false => null };
        DraftChanged();
    }

    private void ChangeRarity(string rarity)
    {
        if (_draft.Mode != FoulbornMode.Base || rarity == _draft.Rarity) return;
        _draft.Rarity = rarity;
        if (rarity != "rare" && !_draft.Free)
            foreach (var mod in _draft.Mods.Where(m => m.Fractured)) mod.Fractured = false;
        DraftChanged();
    }

    private void LoadPreset(FoulbornPreset preset)
    {
        _draft.Load(preset);
        if (_uniqueModeCaption is not null) _uniqueModeCaption.ForegroundColor = _draft.Mode == FoulbornMode.Unique ? Theme.Gold : Theme.TextMuted;
        if (_baseModeCaption is not null) _baseModeCaption.ForegroundColor = _draft.Mode == FoulbornMode.Base ? Theme.Gold : Theme.TextMuted;
        _source?.SetMode(_draft.Mode);
        ShowFree();
        ItemChanged(newItem: true);
        Say($"Loaded preset \"{preset.Name}\"; the server checks it again for the preview.", Theme.Text);
    }

    /// <summary>A new item (or mode): every part starts over from the draft.</summary>
    private void ItemChanged(bool newItem)
    {
        _source?.ShowSelection(_draft);
        _browser?.SetDraft(_draft, newItem);
        _editor?.SetDraft(_draft);
        _preview?.ShowDraft(_draft);
        if (_draft.HasItem) RequestPreview(now: true);
    }

    /// <summary>The draft changed: the lists follow and a preview is asked for once the edits settle.</summary>
    private void DraftChanged()
    {
        _editor?.ShowRows(_editor.Selected);
        _browser?.Refresh();
        _preview?.ShowDraft(_draft);
        if (_draft.HasItem) _previewIn = PreviewDelay;
    }

    private void RequestPreview(bool now)
    {
        if (!_draft.HasItem) return;
        if (!now) { _previewIn = PreviewDelay; return; }
        _previewIn = -1f;
        _client.RequestPreview(_draft.ToSpec());
        _preview?.Status("Checking with the server...", Theme.TextMuted);
    }

    private void OnPreview(FbBuildResponse response)
    {
        if (_preview is null || !_draft.HasItem) return;
        if (response.Success && response.Preview is { } preview)
        {
            _preview.Show(preview);
            _preview.Status(preview.Foulborn ? "Valid Foulborn item. This is what Generate gives." : "Valid item. This is what Generate gives.", Theme.Success);
        }
        else
        {
            _preview.ShowErrors(response.Errors.Count > 0 ? response.Errors : [response.Message]);
            _preview.Status(response.Message, Theme.Error);
        }
    }

    private void Generate()
    {
        if (!_draft.HasItem)
        {
            Say("Choose a unique or a base first.", Theme.Warning);
            return;
        }
        if (!_client.Generate(_draft.ToSpec()))
        {
            Say("The last item is still being made.", Theme.Warning);
            return;
        }
        _preview?.SetGenerating(true);
        Say("Generating...", Theme.TextMuted);
    }

    private void OnGenerated(FbBuildResponse response)
    {
        _preview?.SetGenerating(false);
        if (response.Preview is { } preview) _preview?.Show(preview);
        if (response.Success && response.Delivered)
        {
            // The held item is replaced (or gone): a later Generate makes a new item instead of replacing again.
            _draft.ReplaceHeldId = null;
            Say(response.Message, Theme.Success);
            _context.Game.Toasts.Show("Item Creator", response.Message, ToastSeverity.Success);
        }
        else
        {
            string reason = response.Errors.Count > 1 ? $"{response.Message}" : response.Message;
            Say(reason, Theme.Error);
            if (response.Errors.Count > 0 && response.Preview is null) _preview?.ShowErrors(response.Errors);
            _context.Game.Toasts.Show("Item Creator", reason, ToastSeverity.Error);
        }
    }

    private void Say(string text, string colour)
    {
        if (_shown) _main.SetStatus(text, colour);
        _preview?.Status(text, colour);
    }

    public void Dispose()
    {
        _client.ClassesReceived -= OnClasses;
        _client.UniqueDetailReceived -= OnUniqueDetail;
        _client.BaseDetailReceived -= OnBaseDetail;
        _client.ModLookupReceived -= OnModLookup;
        _client.ImportCompleted -= OnImportCompleted;
        _client.HeldReceived -= OnHeld;
        _client.PreviewReceived -= OnPreview;
        _client.GenerateCompleted -= OnGenerated;
        _source?.Dispose();
        _browser?.Dispose();
        _editor?.Dispose();
        _preview?.Dispose();
        _source = null;
        _browser = null;
        _editor = null;
        _preview = null;
        _presets = null;
        if (ReferenceEquals(UiBits.Tips, _tips)) UiBits.Tips = null;
        _tips?.Dispose();
        _tips = null;
        _layout = null;
    }
}
