using System.Collections.Concurrent;
using System.Diagnostics;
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

    /// <summary>Rows one mouse-wheel notch scrolls (the Windows default for lists).</summary>
    private const int RowsPerNotch = 3;

    /// <summary>A wheel notch counts for a move that started at most this long after it.</summary>
    private static readonly long WheelLeadTicks = Stopwatch.Frequency / 4;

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
    /// <summary>Where the list last settled, in layout units (a whole number of rows); the next move is measured from here.</summary>
    private float _settledTop;
    /// <summary>Layout units the content moves per native scroll-offset unit; measured once the list has scrolled.</summary>
    private float _unitsPerOffset = 1f;
    private int _stableFrames;
    /// <summary>Mouse-wheel notches with when they came (positive scrolls down), from the input thread.</summary>
    private readonly ConcurrentQueue<(long Time, int Notches)> _wheel = new();
    private readonly IDisposable? _wheelSubscription;
    /// <summary>When the current move began (a little before the first frame it showed), or 0 while settled.</summary>
    private long _moveStart;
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

        // The game scrolls under half a row per notch and, spun fast, the notches pile up before the list settles,
        // so the distance alone cannot say how far to go. Count the notches; the list that moved uses them.
        _wheelSubscription = context.Game.Input.OnMouse(e =>
        {
            if (e.Kind == InputEventKind.Wheel && e.WheelDelta != 0)
                _wheel.Enqueue((Stopwatch.GetTimestamp(), -Math.Sign(e.WheelDelta) * Math.Max(1, Math.Abs(e.WheelDelta) / 120)));
        }, allowWhenTextInputFocused: true);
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
        _scroll.SetMaxScrollOffset(Math.Max(0f, rows.Count * Theme.RowHeight - _height) / _unitsPerOffset);
        _scroll.SetScrollOffset(0f);
        _lastOffset = -1f;
        _settledTop = 0f;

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
    /// <remarks>
    /// The native scroll offset is not in the layout units the rows are placed in: one offset unit moves the content
    /// by a screen-dependent factor (1.3144 on a 1440p window). Positions are therefore measured where the first row
    /// actually is, snapped in layout units, and converted back with the measured factor.
    /// </remarks>
    public void OnFrame()
    {
        // The game widens the range by its own margin after a layout pass; keep it to exactly the rows.
        float maxTop = Math.Max(0f, _rows.Count * Theme.RowHeight - _height);
        float maxOffset = maxTop / _unitsPerOffset;
        if (Math.Abs(_scroll.MaxScrollOffset - maxOffset) > 0.5f)
            _scroll.SetMaxScrollOffset(maxOffset);

        long now = Stopwatch.GetTimestamp();
        float offset = _scroll.ScrollOffset;
        if (Math.Abs(offset - _lastOffset) > 0.01f)
        {
            if (_moveStart == 0 && _lastOffset >= 0f)
                _moveStart = now - WheelLeadTicks;
            _lastOffset = offset;
            _stableFrames = 0;
            return;
        }
        if (++_stableFrames != 3)
        {
            // Notches that moved nothing here (another list, the game world) must not count for a later move.
            if (_stableFrames > 3)
                DropWheelBefore(now - WheelLeadTicks);
            return;
        }

        float top = ContentTop(offset);
        if (offset > 1f && top > 1f)
            _unitsPerOffset = top / offset;

        int notches = TakeWheelNotchesSince(_moveStart);
        _moveStart = 0;
        float moved = top - _settledTop;
        int wheelRows = notches != 0 && Math.Sign(notches) == Math.Sign(moved) ? Math.Abs(notches) * RowsPerNotch : 0;

        float snapped = RowSnap.Settle(_settledTop, top, Theme.RowHeight, maxTop, wheelRows);
        _settledTop = snapped;
        float snappedOffset = snapped / _unitsPerOffset;
        if (Math.Abs(snappedOffset - offset) > 0.01f)
        {
            _scroll.SetScrollOffset(snappedOffset);
            _lastOffset = _scroll.ScrollOffset;
        }
    }

    private int TakeWheelNotchesSince(long since)
    {
        int notches = 0;
        while (_wheel.TryDequeue(out (long Time, int Notches) entry))
        {
            if (since != 0 && entry.Time >= since)
                notches += entry.Notches;
        }
        return notches;
    }

    private void DropWheelBefore(long before)
    {
        while (_wheel.TryPeek(out (long Time, int Notches) entry) && entry.Time < before)
            _wheel.TryDequeue(out _);
    }

    /// <summary>How far the content is scrolled, in layout units: where the first row sits above the list's top.</summary>
    private float ContentTop(float offset) =>
        _rowControls.Count > 0 ? _scroll.Rect.Y - _rowControls[0].Frame.Rect.Y : offset * _unitsPerOffset;

    /// <summary>Scrolls so the row is visible.</summary>
    public void ScrollTo(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        float top = index * Theme.RowHeight;
        if (top < _settledTop || top + Theme.RowHeight > _settledTop + _height)
        {
            _settledTop = Math.Max(0f, MathF.Floor((top - _height / 3f) / Theme.RowHeight) * Theme.RowHeight);
            _scroll.SetScrollOffset(_settledTop / _unitsPerOffset);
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
        _wheelSubscription?.Dispose();
        ClearRows();
    }
}
