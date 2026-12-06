using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>One line of a <see cref="ScrollingList"/>.</summary>
/// <param name="Text">What the row shows.</param>
/// <param name="Colour">The label colour (a <see cref="Theme"/> value).</param>
/// <param name="Selectable">Headers are not: selecting one is undone.</param>
/// <param name="Tooltip">Shown while the row is hovered; null for none.</param>
public sealed record ListRow(string Text, string Colour, bool Selectable = true, Func<TooltipContent?>? Tooltip = null);

/// <summary>
/// A selectable, scrollable list of text rows: a native <c>ScrollableFrame</c> holding a <c>ControlListBox</c>. Each row
/// is a Frame made in code with ListRow.ui loaded into it: a Label made in code has no font and draws nothing, so the
/// row's Label has to come from a .ui. Rows are rebuilt as a whole; every row gets fresh ids so they stay unique.
/// </summary>
public sealed class ScrollingList : IDisposable
{
    private readonly IClientContext _context;
    private readonly IScrollableFrame _scroll;
    private readonly IListBox _list;
    private readonly string _idPrefix;
    private readonly float _width;
    private readonly float _height;
    private readonly string _rowUi;
    private readonly float _charWidth;
    private readonly List<IDisposable> _tooltips = [];
    private readonly List<string> _rowWindows = [];
    private IReadOnlyList<ListRow> _rows = [];
    private int _serial;
    private int _selected = -1;
    private bool _suppress;
    private float _lastOffset = -1f;
    private int _stableFrames;

    /// <summary>Raised with the selected row index (never a header).</summary>
    public event Action<int>? RowSelected;

    /// <param name="small">Rows in the small font (for long values such as suggestions).</param>
    public ScrollingList(IClientContext context, IUiControl host, string idPrefix, float width, float height, bool small = false)
    {
        _rowUi = small ? AllTheCommandsProtocol.ListRowSmallUiPath : AllTheCommandsProtocol.ListRowUiPath;
        _charWidth = small ? TextFit.Small : TextFit.Normal;
        _context = context;
        _idPrefix = idPrefix;
        _width = width;
        _height = height;
        _scroll = context.Game.Ui.CreateScrollableFrame(host, $"{idPrefix}_scroll");
        _scroll.SetPosition(0f, 0f);
        _scroll.SetSize(width, height);
        _list = context.Game.Ui.CreateListBox(_scroll.ContentContainer, $"{idPrefix}_list");
        _list.SetPosition(0f, 0f);
        _list.SetSize(width - 20f, height);
        _list.SelectionChanged += OnSelectionChanged;
    }

    public int Count => _rows.Count;

    public void SetRows(IReadOnlyList<ListRow> rows, int selectIndex = -1)
    {
        ClearTooltips();
        _suppress = true;
        try
        {
            CloseRowWindows();
            _list.ClearItems();
            _rows = rows;
            _selected = -1;
            IUiService ui = _context.Game.Ui;
            float rowWidth = _width - 20f;
            for (int i = 0; i < rows.Count; i++)
            {
                ListRow row = rows[i];
                int serial = _serial++;
                IUiControl frame = ui.CreateFrame(_scroll.ContentContainer, $"{_idPrefix}_row_{serial}");
                frame.SetPosition(0f, i * Theme.RowHeight);
                frame.SetSize(rowWidth, Theme.RowHeight);

                string windowId = $"{_idPrefix}_rowwin_{serial}";
                IUiWindow window = ui.CreateWindowInto(frame, _rowUi, windowId);
                _rowWindows.Add(windowId);
                if (window.Find<IUiControl>("row_root") is { } rowRoot)
                    rowRoot.SetSize(rowWidth, Theme.RowHeight);
                if (window.Find<ILabel>("row_label") is { } label)
                {
                    label.SetSize(rowWidth - 8f, Theme.RowHeight);
                    label.Text = TextFit.Fit(row.Text, rowWidth - 8f, _charWidth);
                    label.ForegroundColor = row.Colour;
                    if (row.Tooltip is { } tooltip)
                        _tooltips.Add(_context.Game.Tooltips.AttachTooltip(label, tooltip));
                }

                _list.InsertItem(i, frame, (ulong)i);
            }

            float content = rows.Count * Theme.RowHeight;
            // Sizes come from the constructor, never from Rect: a native rect that cannot be read comes back as 0
            // and would collapse the list to nothing.
            _list.SetSize(_width - 20f, Math.Max(_height, content));
            _scroll.SetMaxScrollOffset(Math.Max(0f, content - _height));
            _scroll.SetScrollOffset(0f);
            _scroll.UpdateContentBounds();

            if (selectIndex >= 0 && selectIndex < rows.Count && rows[selectIndex].Selectable)
            {
                _list.SelectedIndex = selectIndex;
                _selected = selectIndex;
            }
        }
        finally
        {
            _suppress = false;
        }
    }

    /// <summary>One line of native state (handles, rects, item count) for the log, to debug a list that shows nothing.</summary>
    public string Describe()
    {
        static string C(IUiControl? c) => c is null ? "null"
            : $"{c.ControlType}#{c.NativeHandle:X} vis={c.Visible} rect=({c.Rect.X:0},{c.Rect.Y:0},{c.Rect.Width:0}x{c.Rect.Height:0}) parent=#{c.Parent?.NativeHandle ?? 0:X}";
        IReadOnlyList<IUiControl> items = _list.Items;
        string first = items.Count > 0 ? C(items[0]) + $" text='{items[0].Text}'" : "none";
        return $"rows={_rows.Count} items={_list.ItemCount} scroll=[{C(_scroll)}] content=[{C(_scroll.ContentContainer)}] list=[{C(_list)}] first=[{first}] maxScroll={_scroll.MaxScrollOffset:0}";
    }

    /// <summary>
    /// Call every frame. Once the scroll position has stopped moving it is snapped to a whole row, so no row is ever
    /// shown cut in half at the top or bottom edge (the list's height is a whole number of rows too).
    /// </summary>
    public void OnFrame()
    {
        float offset = _scroll.ScrollOffset;
        if (Math.Abs(offset - _lastOffset) > 0.01f)
        {
            _lastOffset = offset;
            _stableFrames = 0;
            return;
        }
        if (++_stableFrames != 3) return;

        float snapped = Math.Clamp(MathF.Round(offset / Theme.RowHeight) * Theme.RowHeight, 0f, _scroll.MaxScrollOffset);
        if (Math.Abs(snapped - offset) > 0.5f)
            _scroll.SetScrollOffset(snapped);
    }

    /// <summary>Scrolls so the row is visible.</summary>
    public void ScrollTo(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        float top = index * Theme.RowHeight;
        if (top < _scroll.ScrollOffset || top + Theme.RowHeight > _scroll.ScrollOffset + _height)
            _scroll.SetScrollOffset(Math.Max(0f, MathF.Floor((top - _height / 3f) / Theme.RowHeight) * Theme.RowHeight));
    }

    private void OnSelectionChanged(int index)
    {
        if (_suppress || index < 0 || index >= _rows.Count) return;
        if (!_rows[index].Selectable)
        {
            // A header: keep the previous choice.
            _suppress = true;
            try
            {
                if (_selected >= 0) _list.SelectedIndex = _selected;
                else _list.ClearSelection();
            }
            finally
            {
                _suppress = false;
            }
            return;
        }
        _selected = index;
        RowSelected?.Invoke(index);
    }

    private void CloseRowWindows()
    {
        foreach (string id in _rowWindows)
            _context.Game.Ui.CloseWindow(id);
        _rowWindows.Clear();
    }

    private void ClearTooltips()
    {
        foreach (IDisposable tooltip in _tooltips)
            tooltip.Dispose();
        _tooltips.Clear();
    }

    public void Dispose()
    {
        _list.SelectionChanged -= OnSelectionChanged;
        RowSelected = null;
        ClearTooltips();
        CloseRowWindows();
    }
}
