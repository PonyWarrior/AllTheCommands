using System.Globalization;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The right column. The preview is never drawn from the window's own state: it is the item the server built from the
/// spec with the game's own code (a build that is not given), worded from the game's stat descriptions, so it shows
/// what Generate will give. While the server refuses the spec, its reasons show instead. Below it: item level, quality,
/// rarity (bases), corruption, and Generate.
/// </summary>
public sealed class ItemPreviewPanel : IDisposable
{
    private const float ListWidth = 512f;
    private static readonly string[] Rarities = ["Rare", "Magic", "Normal"];

    private readonly IClientContext _context;
    private readonly ScrollingList _list;
    private readonly ILabel? _name, _base, _props, _flags, _status, _corruptCaption, _generateCaption;
    private readonly PolledTextBox _itemLevel, _quality;
    private readonly IComboBox _rarity;
    private readonly IUiControl? _rarityHost;
    private readonly List<IDisposable> _tooltips = [];
    private FbItemPreview? _preview;

    public event Action? GenerateClicked;
    public event Action? RefreshClicked;
    public event Action? ResetClicked;
    public event Action? CorruptToggled;
    /// <summary>The player applied an item level and quality (already parsed).</summary>
    public event Action<int, int>? PropertiesApplied;
    public event Action<string>? RarityChanged;

    public ItemPreviewPanel(IClientContext context, IUiWindow layout)
    {
        _context = context;
        _name = layout.Find<ILabel>("preview_name");
        _base = layout.Find<ILabel>("preview_base");
        _props = layout.Find<ILabel>("preview_props");
        _flags = layout.Find<ILabel>("preview_flags");
        _status = layout.Find<ILabel>("preview_status");
        _corruptCaption = UiBits.CaptionOf(layout, "corrupt_button");
        _generateCaption = UiBits.CaptionOf(layout, "generate_button");
        _rarityHost = layout.Find<IUiControl>("rarity_host");

        _itemLevel = new PolledTextBox(layout.Require<ITextBox>("ilvl_box"), 3, delay: 0.8f);
        _quality = new PolledTextBox(layout.Require<ITextBox>("quality_box"), 2, delay: 0.8f);
        _itemLevel.Settled += _ => ApplyProperties();
        _quality.Settled += _ => ApplyProperties();
        _rarity = UiBits.Combo(context.Game.Ui, layout.Require<IUiControl>("rarity_host"), "atc_fb_rarity_combo", 110f, 30f, Rarities);
        _rarity.SelectionChanged += _ => RarityChanged?.Invoke((_rarity.SelectedText ?? "Rare").ToLowerInvariant());

        void On(string id, Action action)
        {
            if (layout.Find<IButton>(id) is { } button) button.Clicked += action;
        }
        On("generate_button", () => GenerateClicked?.Invoke());
        On("preview_refresh_button", () => RefreshClicked?.Invoke());
        On("reset_button", () => ResetClicked?.Invoke());
        On("corrupt_button", () => CorruptToggled?.Invoke());
        On("apply_props_button", ApplyProperties);

        // The whole item as one native tooltip, in the game's unique/rare frame, over the name plate.
        if (layout.Find<IUiControl>("preview_header") is { } header)
            _tooltips.Add(context.Game.Tooltips.AttachTooltip(header, () => _preview is null ? null : WholeTooltip(_preview)));

        _list = new ScrollingList(context, layout.Require<IUiControl>("preview_list_host"), "atc_fb_prev", ListWidth, 14 * Theme.RowHeight, small: true);
        Clear("Choose a unique or a base to begin.");
    }

    /// <summary>Shows the draft's level, quality, rarity and corruption in their controls.</summary>
    public void ShowDraft(FoulbornDraft draft)
    {
        _itemLevel.Write(draft.ItemLevel.ToString(CultureInfo.InvariantCulture));
        _quality.Write(draft.Quality.ToString(CultureInfo.InvariantCulture));
        if (_rarityHost is not null) _rarityHost.Visible = draft.Mode == FoulbornMode.Base;
        int rarity = Array.FindIndex(Rarities, r => r.Equals(draft.Rarity, StringComparison.OrdinalIgnoreCase));
        if (rarity >= 0 && _rarity.SelectedIndex != rarity) _rarity.SelectedIndex = rarity;
        if (_corruptCaption is not null) _corruptCaption.Text = draft.Corrupted ? "Corrupted: yes" : "Corrupted: no";
    }

    public void SetGenerating(bool busy)
    {
        if (_generateCaption is not null) _generateCaption.Text = busy ? "GENERATING..." : "GENERATE ITEM";
    }

    public void Status(string text, string colour) => UiBits.Set(_status, text, 500f, TextFit.Small, colour);

    /// <summary>The item exactly as the server built it.</summary>
    public void Show(FbItemPreview preview)
    {
        _preview = preview;
        string rarityColour = FoulbornColours.ForRarity(preview.Rarity);
        UiBits.Set(_name, Title(preview), 500f, TextFit.Normal * 1.3f, rarityColour);
        UiBits.Set(_base, preview.BaseName, 500f, TextFit.Normal, rarityColour);
        string quality = preview.Quality > 0 ? $" | Quality +{preview.Quality}%" : "";
        UiBits.Set(_props, $"Item Level {preview.ItemLevel}{quality}", 500f, TextFit.Small, FoulbornColours.Property);
        var flags = new List<string>();
        if (preview.Foulborn) flags.Add("Foulborn");
        if (preview.Fractured > 0) flags.Add($"{preview.Fractured} fractured");
        if (preview.Corrupted) flags.Add("Corrupted");
        UiBits.Set(_flags, string.Join("  -  ", flags), 500f, TextFit.SmallCaps,
            preview.Corrupted && !preview.Foulborn ? FoulbornColours.Corrupted : FoulbornColours.Mutated);

        var rows = new List<ListRow>();
        foreach (FbPreviewLine line in preview.Implicits)
            rows.Add(Row(line));
        if (preview.Implicits.Count > 0 && preview.Explicits.Count > 0)
            rows.Add(new ListRow("--------------------------------------------", Theme.TextFaint, Selectable: false));
        foreach (FbPreviewLine line in preview.Explicits)
            rows.Add(Row(line));
        if (preview.Corrupted)
            rows.Add(new ListRow("Corrupted", FoulbornColours.Corrupted, Selectable: false));
        if (rows.Count == 0) rows.Add(new ListRow("No modifiers", Theme.TextFaint, Selectable: false));
        _list.SetRows(rows);
    }

    /// <summary>Why the server will not build the spec, one reason per row.</summary>
    public void ShowErrors(IReadOnlyList<string> errors)
    {
        _preview = null;
        UiBits.Set(_flags, "This item cannot be made as it is", 500f, TextFit.SmallCaps, Theme.Error);
        _list.SetRows([.. errors.Select(e => new ListRow(e, Theme.Error, Selectable: false,
            Tooltip: () => TooltipContent.FromLines("Not allowed", [new TooltipLine(e, Theme.Text)])))]);
    }

    public void Clear(string message)
    {
        _preview = null;
        UiBits.Set(_name, "", 500f, TextFit.Normal);
        UiBits.Set(_base, "", 500f, TextFit.Normal);
        UiBits.Set(_props, "", 500f, TextFit.Small);
        UiBits.Set(_flags, "", 500f, TextFit.Small);
        _list.SetRows([new ListRow(message, Theme.TextFaint, Selectable: false)]);
    }

    public void OnFrame(float deltaSeconds)
    {
        _itemLevel.OnFrame(deltaSeconds);
        _quality.OnFrame(deltaSeconds);
        _list.OnFrame();
    }

    private void ApplyProperties()
    {
        if (!int.TryParse(_itemLevel.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level is < 1 or > 100)
        {
            Status("Item level is a whole number from 1 to 100.", Theme.Error);
            return;
        }
        if (!int.TryParse(_quality.Text.Length == 0 ? "0" : _quality.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int quality)
            || quality is < 0 or > FoulbornProtocol.MaxQuality)
        {
            Status($"Quality is a whole number from 0 to {FoulbornProtocol.MaxQuality}.", Theme.Error);
            return;
        }
        PropertiesApplied?.Invoke(level, quality);
    }

    private static string Title(FbItemPreview preview) =>
        preview.Foulborn && preview.Rarity == "unique" ? $"Foulborn {preview.Name}" : preview.Name;

    private static ListRow Row(FbPreviewLine line) =>
        new(line.Text, FoulbornColours.ForKind(line.Kind), Selectable: false,
            Tooltip: () => TooltipContent.FromLines(KindName(line.Kind), [new TooltipLine(line.Text, FoulbornColours.ForKind(line.Kind))]));

    private static string KindName(string kind) => kind switch
    {
        "mutated" => "Foulborn (mutated) modifier",
        "fractured" => "Fractured modifier",
        "empowered" => "Empowered modifier",
        "unique_implicit" => "Unique implicit",
        "implicit" => "Implicit modifier",
        "enchant" => "Enchantment",
        _ => "Modifier",
    };

    /// <summary>The whole item as a native item tooltip (title in the rarity's colour, sections as the game splits them).</summary>
    private static TooltipContent WholeTooltip(FbItemPreview p)
    {
        var sections = new List<TooltipSection>
        {
            new([new TooltipLine(p.BaseName, FoulbornColours.ForRarity(p.Rarity), Centered: true),
                 new TooltipLine($"Item Level: {p.ItemLevel}{(p.Quality > 0 ? $"   Quality: +{p.Quality}%" : "")}", FoulbornColours.Property, Centered: true)],
                PrependSeparator: false),
        };
        if (p.Implicits.Count > 0)
            sections.Add(new TooltipSection([.. p.Implicits.Select(l => new TooltipLine(l.Text, FoulbornColours.ForKind(l.Kind), Centered: true))]));
        if (p.Explicits.Count > 0)
            sections.Add(new TooltipSection([.. p.Explicits.Select(l => new TooltipLine(l.Text, FoulbornColours.ForKind(l.Kind), Centered: true))]));
        var tail = new List<TooltipLine>();
        if (p.Foulborn) tail.Add(new TooltipLine("Foulborn", FoulbornColours.Mutated, Centered: true));
        if (p.Corrupted) tail.Add(new TooltipLine("Corrupted", FoulbornColours.Corrupted, Centered: true));
        if (tail.Count > 0) sections.Add(new TooltipSection(tail));
        ItemRarity rarity = p.Rarity switch { "unique" => ItemRarity.Unique, "rare" => ItemRarity.Rare, "magic" => ItemRarity.Magic, _ => ItemRarity.Normal };
        return new TooltipContent(Title(p), sections, FoulbornColours.ForRarity(p.Rarity), rarity);
    }

    public void Dispose()
    {
        foreach (IDisposable tooltip in _tooltips) tooltip.Dispose();
        _tooltips.Clear();
        GenerateClicked = null;
        RefreshClicked = null;
        ResetClicked = null;
        CorruptToggled = null;
        PropertiesApplied = null;
        RarityChanged = null;
        _list.Dispose();
    }
}
