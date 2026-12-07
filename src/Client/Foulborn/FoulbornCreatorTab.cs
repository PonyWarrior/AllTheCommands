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
            Say(detail.Error ?? "That unique could not be loaded.", Theme.Error);
            return;
        }
        _draft.StartUnique(detail, _random);
        ItemChanged(newItem: true);
        Say(detail.Mutations.Count > 0
            ? $"{detail.Unique.Name}: select one of its modifiers, then pick a Foulborn modifier to replace it."
            : $"{detail.Unique.Name} has no Foulborn version; it can still get unique implicits and a fractured affix.", Theme.Text);
    }

    private void OnBaseDetail(FbBaseDetailResponse detail)
    {
        if (_draft.Mode != FoulbornMode.Base) return;
        if (detail.Base is null)
        {
            Say(detail.Error ?? "That base could not be loaded.", Theme.Error);
            return;
        }
        _draft.StartBase(detail, _random, _draft.ItemLevel);
        ItemChanged(newItem: true);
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
