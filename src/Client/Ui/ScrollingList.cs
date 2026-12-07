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
/// A list made with <c>wrap</c> shows a text too long for one row over as many rows as it needs (the lines after the
/// first indented); the lines of one entry are clicked and highlighted together, and indices stay the entries'.
/// </summary>
public sealed class ScrollingList : IDisposable
{
    /// <summary>Room kept free on the right for the native vertical scrollbar, so rows never run under it (a row that
    /// did made the frame add a horizontal scrollbar).</summary>
    private const float ScrollbarRoom = 56f;

    /// <summary>Rows one mouse-wheel notch scrolls (the Windows default for lists).</summary>
    private const int RowsPerNotch = 3;

    /// <summary>Where the list is on screen, in the 1600-high virtual UI space, with the pixel-to-UI scale.</summary>
    private sealed record HitArea(float X, float Y, float Width, float Height, float UiPerPixel);

    private sealed record Row(IUiControl Frame, string WindowId, IUiControl? Highlight, IButton? Button, int Entry);

    /// <summary>Indent of the lines after an entry's first, when wrapping.</summary>
    private const string Continuation = "   ";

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
    private readonly bool _wrap;
    /// <summary>The first visual row of each entry (all of them, wrapped or not).</summary>
    private readonly List<int> _firstLine = [];
    private readonly List<IDisposable> _tooltips = [];
    private readonly List<Row> _rowControls = [];
    /// <summary>Native handles of the list's own controls, to tell from the game's hover that no dropdown covers it.</summary>
    private readonly HashSet<nint> _owned = [];
    private IReadOnlyList<ListRow> _rows = [];
    private int _serial;
    private int _selected = -1;
    private float _lastOffset = -1f;
    /// <summary>Where the list last settled, in layout units (a whole number of rows); the next move is measured from here.</summary>
    private float _settledTop;
    /// <summary>Layout units the content moves per native scroll-offset unit; measured once the list has scrolled.</summary>
    private float _unitsPerOffset = 1f;
    private int _stableFrames;
    /// <summary>Wheel notches over this list not yet applied (positive scrolls down); written by the input handler.</summary>
    private int _pendingNotches;
    private readonly IDisposable? _wheelSubscription;
    /// <summary>Refreshed every frame; the input handler reads it to tell whether the cursor is over the list.</summary>
    private volatile HitArea? _hitArea;
    private bool _scaleKnown;
    private bool _probing;
    private bool _warned;

    /// <summary>Raised with the clicked row index (never a header).</summary>
    public event Action<int>? RowSelected;

    /// <param name="small">Rows in the small font (for long values such as suggestions).</param>
    /// <param name="scrollbarRoom">Width kept free on the right for the scrollbar; a list sized to never scroll can
    /// keep less.</param>
    /// <param name="wrap">Show a text too long for one row over several rows instead of cutting it.</param>
    public ScrollingList(IClientContext context, IUiControl host, string idPrefix, float width, float height, bool small = false,
        float scrollbarRoom = ScrollbarRoom, bool wrap = false)
    {
        _wrap = wrap;
        _context = context;
        _idPrefix = idPrefix;
        _width = width;
        _height = height;
        _rowWidth = width - scrollbarRoom;
        _rowUi = small ? AllTheCommandsProtocol.ListRowSmallUiPath : AllTheCommandsProtocol.ListRowUiPath;
        _charWidth = small ? TextFit.Small : TextFit.Normal;
        _scroll = context.Game.Ui.CreateScrollableFrame(host, $"{idPrefix}_scroll");
        _scroll.SetPosition(0f, 0f);
        _scroll.SetSize(width, height);

        // The game's own wheel step is a fraction of a row and animates toward a target of its own, which pulls back
        // any offset set while it runs (the list crawled, jumped, then slid back). Over the list, the wheel is ours:
        // the game never sees the notch, and the list moves whole rows in the frame after it.
        _wheelSubscription = context.Game.Input.OnMouse(OnMouse, allowWhenTextInputFocused: true);
    }

    private void OnMouse(MouseEventArgs e)
    {
        if (e.Kind != InputEventKind.Wheel || e.WheelDelta == 0 || _hitArea is not { } area) return;
        // An open combo dropdown may cover the list; the wheel is the dropdown's then, and the game routes it there.
        if (Dropdowns.IsOpen) return;
        float x = e.X * area.UiPerPixel;
        float y = e.Y * area.UiPerPixel;
        if (x < area.X || x >= area.X + area.Width || y < area.Y || y >= area.Y + area.Height) return;
        e.Handled = true;
        int notches = Math.Max(1, Math.Abs(e.WheelDelta) / 120);
        Interlocked.Add(ref _pendingNotches, e.WheelDelta > 0 ? -notches : notches);
    }

    public int Count => _rows.Count;

    /// <summary>Visual rows (an entry wrapped over several rows counts each).</summary>
    private int LineCount => _rowControls.Count;

    /// <summary>The lines an entry shows: one, or with <c>wrap</c> as many as its text needs.</summary>
    public static IReadOnlyList<string> Lines(string text, int rowChars, bool wrap)
    {
        if (!wrap || text.Length <= rowChars) return [text];
        var lines = TextFit.Wrap(text, Math.Max(4, rowChars - Continuation.Length));
        return lines.Count == 0 ? [text] : [lines[0], .. lines.Skip(1).Select(l => Continuation + l)];
    }

    public void SetRows(IReadOnlyList<ListRow> rows, int selectIndex = -1)
    {
        ClearRows();
        _rows = rows;
        _selected = -1;

        IUiService ui = _context.Game.Ui;
        float labelWidth = _rowWidth - 10f;
        _firstLine.Clear();
        var lines = new List<(ListRow Row, string Text, int Entry)>();
        for (int e = 0; e < rows.Count; e++)
        {
            _firstLine.Add(lines.Count);
            foreach (string text in Lines(rows[e].Text, RowChars, _wrap))
                lines.Add((rows[e], text, e));
        }
        for (int i = 0; i < lines.Count; i++)
        {
            (ListRow row, string text, int index) = lines[i];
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
                label.Text = TextFit.Fit(text, labelWidth, _charWidth);
                label.ForegroundColor = row.Colour;
            }
            if (button is not null)
            {
                if (row.Selectable)
                    button.Clicked += () => OnRowClicked(index);
                if (row.Tooltip is { } tooltip)
                    _tooltips.Add(_context.Game.Tooltips.AttachTooltip(button, tooltip));
            }

            _rowControls.Add(new Row(frame, windowId, highlight, button, index));
            Own(frame);
            Own(window);
            Own(button);
            Own(highlight);
            Own(window.Find<ILabel>("row_label"));
        }

        // Bounds first, then the exact range: the rows and nothing else.
        _scroll.UpdateContentBounds();
        _scroll.SetMaxScrollOffset(Math.Max(0f, lines.Count * Theme.RowHeight - _height) / _unitsPerOffset);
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
        float maxTop = Math.Max(0f, LineCount * Theme.RowHeight - _height);
        float maxOffset = maxTop / _unitsPerOffset;
        if (Math.Abs(_scroll.MaxScrollOffset - maxOffset) > 0.5f)
            _scroll.SetMaxScrollOffset(maxOffset);

        UpdateHitArea();
        Dropdowns.CloseIfHovering(_owned);

        int notches = Interlocked.Exchange(ref _pendingNotches, 0);
        if (notches != 0)
        {
            float target = RowSnap.Settle(_settledTop, _settledTop + Math.Sign(notches), Theme.RowHeight, maxTop,
                Math.Abs(notches) * RowsPerNotch);
            MoveTo(target, _scroll.ScrollOffset);
            return;
        }

        float offset = _scroll.ScrollOffset;
        if (Math.Abs(offset - _lastOffset) > 0.01f)
        {
            _lastOffset = offset;
            _stableFrames = 0;
        }
        else
        {
            _stableFrames++;
        }

        if (_stableFrames != 3) return;

        // Standing still for three frames, so the row rects have caught up with the offset.
        float top = ContentTop(offset);
        if (offset > 0.5f && top > 0.5f)
        {
            _unitsPerOffset = top / offset;
            _scaleKnown = true;
        }
        if (_probing)
        {
            _probing = false;
            MoveTo(_settledTop, offset);
            return;
        }
        if (!_scaleKnown && maxTop > 0f && offset <= 0.5f)
        {
            // The offset-to-layout factor can only be read with the list scrolled; nudge it a couple of units (under
            // a pixel or two), read it once that shows, and put it back.
            _probing = true;
            _scroll.SetScrollOffset(2f);
            _lastOffset = _scroll.ScrollOffset;
            _stableFrames = 0;
            return;
        }

        // A move that was not the wheel (the scrollbar): settle on the nearest row, at least one in its direction.
        MoveTo(RowSnap.Settle(_settledTop, top, Theme.RowHeight, maxTop, tolerance: _unitsPerOffset + 0.5f), offset);
    }

    private void MoveTo(float top, float currentOffset)
    {
        _settledTop = top;
        // The game keeps the offset as a whole number; round rather than let it cut the fraction off.
        float target = MathF.Round(top / _unitsPerOffset);
        if (Math.Abs(target - currentOffset) > 0.01f)
        {
            _scroll.SetScrollOffset(target);
            _lastOffset = _scroll.ScrollOffset;
        }
        _stableFrames = 0;
    }

    private void UpdateHitArea()
    {
        CameraState camera = _context.Game.Camera.GetState();
        UiRect rect = _scroll.Rect;
        _hitArea = camera.ViewportHeight > 0f && _scroll.Visible && rect.Width > 0f && rect.Height > 0f
            ? new HitArea(rect.X, rect.Y, rect.Width, rect.Height, CameraState.VirtualUiHeight / camera.ViewportHeight)
            : null;
    }

    /// <summary>How far the content is scrolled, in layout units: where the first row sits above the list's top.</summary>
    private float ContentTop(float offset) =>
        _rowControls.Count > 0 ? _scroll.Rect.Y - _rowControls[0].Frame.Rect.Y : offset * _unitsPerOffset;

    /// <summary>Scrolls so the row is visible.</summary>
    public void ScrollTo(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        float top = _firstLine[index] * Theme.RowHeight;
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

    /// <summary>Highlights every line of the entry (and no other).</summary>
    private void Highlight(int index)
    {
        _selected = index;
        foreach (Row row in _rowControls)
            if (row.Highlight is { } highlight)
                highlight.Visible = row.Entry == index;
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
        _owned.Clear();
        Own(_scroll);
        Own(_scroll.ContentContainer);
    }

    private void Own(IUiControl? control)
    {
        if (control is not null && control.NativeHandle != 0) _owned.Add(control.NativeHandle);
    }

    public void Dispose()
    {
        RowSelected = null;
        _wheelSubscription?.Dispose();
        ClearRows();
    }
}
