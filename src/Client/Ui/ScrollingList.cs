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
/// A selectable, scrollable list of text rows: a native <c>ScrollableFrame</c> holding a <c>ControlListBox</c> of
/// <c>Label</c>s, the composition LECE's Idols &amp; Gear Vault example uses. Rows are rebuilt as a whole; every row gets a
/// fresh id so sibling ids stay unique across rebuilds.
/// </summary>
public sealed class ScrollingList : IDisposable
{
    private readonly IClientContext _context;
    private readonly IScrollableFrame _scroll;
    private readonly IListBox _list;
    private readonly string _idPrefix;
    private readonly float _width;
    private readonly float _height;
    private readonly List<IDisposable> _tooltips = [];
    private IReadOnlyList<ListRow> _rows = [];
    private int _serial;
    private int _selected = -1;
    private bool _suppress;

    /// <summary>Raised with the selected row index (never a header).</summary>
    public event Action<int>? RowSelected;

    public ScrollingList(IClientContext context, IUiControl host, string idPrefix, float width, float height)
    {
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
            _list.ClearItems();
            _rows = rows;
            _selected = -1;
            for (int i = 0; i < rows.Count; i++)
            {
                ListRow row = rows[i];
                ILabel label = _context.Game.Ui.CreateLabel(_scroll.ContentContainer, row.Text, $"{_idPrefix}_row_{_serial++}");
                label.SetPosition(4f, i * Theme.RowHeight);
                label.SetSize(_width - 28f, Theme.RowHeight);
                label.ForegroundColor = row.Colour;
                if (row.Tooltip is { } tooltip)
                    _tooltips.Add(_context.Game.Tooltips.AttachTooltip(label, tooltip));
                _list.InsertItem(i, label, (ulong)i);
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

    /// <summary>Scrolls so the row is visible.</summary>
    public void ScrollTo(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        float top = index * Theme.RowHeight;
        if (top < _scroll.ScrollOffset || top + Theme.RowHeight > _scroll.ScrollOffset + _height)
            _scroll.SetScrollOffset(Math.Max(0f, top - _height / 3f));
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
    }
}
