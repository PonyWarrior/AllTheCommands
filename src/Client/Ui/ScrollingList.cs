using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>One line of a <see cref="ScrollingList"/>.</summary>
/// <param name="Text">What the row shows.</param>
/// <param name="Colour">The label colour (a <see cref="Theme"/> value).</param>
/// <param name="Selectable">Headers are not: clicking one does nothing.</param>
/// <param name="Tooltip">Shown while the row is hovered; null for none.</param>
public sealed record ListRow(string Text, string Colour, bool Selectable = true, Func<TooltipContent?>? Tooltip = null);

/// <summary>
/// A selectable, scrollable list of text rows. The rows sit straight in a native <c>ScrollableFrame</c>, one every
/// <see cref="Theme.RowHeight"/> units, so the scroll range is exactly the rows (a <c>ControlListBox</c> in between laid
/// rows out and clipped them its own way: the last rows of a long list were cut off). Each row is ListRow.ui loaded
/// into a Frame made in code: a Label made in code has no font and draws nothing. A row is a BasicButton, so a click
/// selects it, and the selected row shows its highlight. The list height should be a whole number of rows.
/// </summary>
public sealed class ScrollingList : IDisposable
{
    /// <summary>Room kept free on the right for the native vertical scrollbar, so rows never run under it (a row that
    /// did made the frame add a horizontal scrollbar).</summary>
    private const float ScrollbarRoom = 56f;

    private sealed record Row(IUiControl Frame, string WindowId, IUiControl? Highlight, IButton? Button);

    private readonly IClientContext _context;
    private readonly IScrollableFrame _scroll;
    private readonly string _idPrefix;
    private readonly float _width;
    private readonly float _height;
    private readonly float _rowWidth;

    /// <summary>How many characters one row shows before its text is cut (for wrapping long texts into rows).</summary>
    public int RowChars => TextFit.Chars(_rowWidth - 10f, _charWidth);
    private readonly string _rowUi;
    private readonly float _charWidth;
    private readonly List<IDisposable> _tooltips = [];
    private readonly List<Row> _rowControls = [];
    private IReadOnlyList<ListRow> _rows = [];
    private int _serial;
    private int _selected = -1;
    private float _lastOffset = -1f;
    /// <summary>The whole-row offset the list last settled on; the next move is measured from here.</summary>
    private float _settledOffset;
    private int _stableFrames;
    private bool _warned;

    /// <summary>Raised with the clicked row index (never a header).</summary>
    public event Action<int>? RowSelected;

    /// <param name="small">Rows in the small font (for long values such as suggestions).</param>
    public ScrollingList(IClientContext context, IUiControl host, string idPrefix, float width, float height, bool small = false)
    {
        _context = context;
        _idPrefix = idPrefix;
        _width = width;
        _height = height;
        _rowWidth = width - ScrollbarRoom;
        _rowUi = small ? AllTheCommandsProtocol.ListRowSmallUiPath : AllTheCommandsProtocol.ListRowUiPath;
        _charWidth = small ? TextFit.Small : TextFit.Normal;
        _scroll = context.Game.Ui.CreateScrollableFrame(host, $"{idPrefix}_scroll");
        _scroll.SetPosition(0f, 0f);
        _scroll.SetSize(width, height);
    }

    public int Count => _rows.Count;

    public void SetRows(IReadOnlyList<ListRow> rows, int selectIndex = -1)
    {
        ClearRows();
        _rows = rows;
        _selected = -1;

        IUiService ui = _context.Game.Ui;
        float labelWidth = _rowWidth - 10f;
        for (int i = 0; i < rows.Count; i++)
        {
            ListRow row = rows[i];
            int index = i;
            int serial = _serial++;
            IUiControl frame = ui.CreateFrame(_scroll.ContentContainer, $"{_idPrefix}_row_{serial}");
            // A Frame made in code is centred in its parent and its position is an offset from there (measured in
            // game: a 344x30 row in a 388x300 list sat 22 right and 135 down), so take the centring back out.
            frame.SetPosition(-(_width - _rowWidth) / 2f, i * Theme.RowHeight - (_height - Theme.RowHeight) / 2f);
            frame.SetSize(_rowWidth, Theme.RowHeight);

            string windowId = $"{_idPrefix}_rowwin_{serial}";
            IUiWindow window = ui.CreateWindowInto(frame, _rowUi, windowId);
            IButton? button = window.Find<IButton>("row_button");
            IUiControl? highlight = window.Find<IUiControl>("row_highlight");
            window.SetSize(_rowWidth, Theme.RowHeight); // the window is the row_root frame
            button?.SetSize(_rowWidth, Theme.RowHeight);
            if (button is null && !_warned)
            {
                _warned = true;
                _context.Logger.Warn($"{_rowUi} has no row_button; list rows cannot be clicked.");
            }
            highlight?.SetSize(_rowWidth, Theme.RowHeight - 2f);
            if (window.Find<ILabel>("row_label") is { } label)
            {
                label.SetSize(labelWidth, Theme.RowHeight);
                label.Text = TextFit.Fit(row.Text, labelWidth, _charWidth);
                label.ForegroundColor = row.Colour;
            }
            if (button is not null)
            {
                if (row.Selectable)
                    button.Clicked += () => OnRowClicked(index);
                if (row.Tooltip is { } tooltip)
                    _tooltips.Add(_context.Game.Tooltips.AttachTooltip(button, tooltip));
            }

            _rowControls.Add(new Row(frame, windowId, highlight, button));
        }

        // Bounds first, then the exact range: the rows and nothing else.
        _scroll.UpdateContentBounds();
        _scroll.SetMaxScrollOffset(Math.Max(0f, rows.Count * Theme.RowHeight - _height));
        _scroll.SetScrollOffset(0f);
        _lastOffset = -1f;
        _settledOffset = 0f;

        if (selectIndex >= 0 && selectIndex < rows.Count && rows[selectIndex].Selectable)
            Highlight(selectIndex);
    }

    /// <summary>One line of native state (handles, rects, ranges) for the log, to debug how the list draws.</summary>
    public string Describe()
    {
        static string C(IUiControl? c) => c is null ? "null"
            : $"{c.ControlType}#{c.NativeHandle:X} vis={c.Visible} rect=({c.Rect.X:0},{c.Rect.Y:0},{c.Rect.Width:0}x{c.Rect.Height:0})";
        string first = _rowControls.Count > 0 ? C(_rowControls[0].Frame) : "none";
        string last = _rowControls.Count > 0 ? C(_rowControls[^1].Frame) : "none";
        return $"rows={_rows.Count} scroll=[{C(_scroll)}] first=[{first}] last=[{last}] offset={_scroll.ScrollOffset:0} maxScroll={_scroll.MaxScrollOffset:0}";
    }

    /// <summary>
    /// Call every frame. Once the scroll position has stopped moving it is snapped to a whole row, so no row is ever
    /// shown cut in half at the top or bottom edge.
    /// </summary>
    public void OnFrame()
    {
        // The game widens the range by its own margin after a layout pass; keep it to exactly the rows.
        float max = Math.Max(0f, _rows.Count * Theme.RowHeight - _height);
        if (Math.Abs(_scroll.MaxScrollOffset - max) > 0.5f)
            _scroll.SetMaxScrollOffset(max);

        float offset = _scroll.ScrollOffset;
        if (Math.Abs(offset - _lastOffset) > 0.01f)
        {
            _lastOffset = offset;
            _stableFrames = 0;
            return;
        }
        if (++_stableFrames != 3) return;

        float snapped = RowSnap.Settle(_settledOffset, offset, Theme.RowHeight, max);
        _settledOffset = snapped;
        if (Math.Abs(snapped - offset) > 0.5f)
        {
            _scroll.SetScrollOffset(snapped);
            _lastOffset = snapped;
        }
    }

    /// <summary>Scrolls so the row is visible.</summary>
    public void ScrollTo(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        float top = index * Theme.RowHeight;
        if (top < _scroll.ScrollOffset || top + Theme.RowHeight > _scroll.ScrollOffset + _height)
        {
            _scroll.SetScrollOffset(Math.Max(0f, MathF.Floor((top - _height / 3f) / Theme.RowHeight) * Theme.RowHeight));
            _settledOffset = _scroll.ScrollOffset;
        }
    }

    private void OnRowClicked(int index)
    {
        if (index < 0 || index >= _rows.Count || !_rows[index].Selectable) return;
        Highlight(index);
        RowSelected?.Invoke(index);
    }

    private void Highlight(int index)
    {
        if (_selected >= 0 && _selected < _rowControls.Count && _rowControls[_selected].Highlight is { } old)
            old.Visible = false;
        _selected = index;
        if (index >= 0 && index < _rowControls.Count && _rowControls[index].Highlight is { } now)
            now.Visible = true;
    }

    private void ClearRows()
    {
        foreach (IDisposable tooltip in _tooltips)
            tooltip.Dispose();
        _tooltips.Clear();
        foreach (Row row in _rowControls)
        {
            _context.Game.Ui.CloseWindow(row.WindowId);
            row.Frame.Destroy();
        }
        _rowControls.Clear();
    }

    public void Dispose()
    {
        RowSelected = null;
        ClearRows();
    }
}
