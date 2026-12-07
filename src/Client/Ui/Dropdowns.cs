using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Knows whether a native combo box has its dropdown open. LECE does not say, and the dropdown draws over whatever lies
/// below the combo: a <see cref="ScrollingList"/> there took the wheel for itself, so the list behind the dropdown
/// scrolled instead of the dropdown. A left click on a tracked combo opens it; the next left click anywhere (an item,
/// the combo again, or outside) closes it, as do Escape and a change of selection. Should it close some other way, a
/// list that the game reports under the cursor clears the flag (<see cref="CloseIfHovering"/>): no dropdown covers it.
/// </summary>
public static class Dropdowns
{
    private sealed record Area(float X, float Y, float Width, float Height);

    private static readonly List<IComboBox> Tracked = [];
    private static volatile Area[] _areas = [];
    private static volatile float _uiPerPixel;
    private static volatile bool _open;
    private static IDisposable? _mouse, _key;
    private static IClientContext? _context;

    /// <summary><c>true</c> while a tracked combo has its dropdown open: the wheel belongs to it.</summary>
    public static bool IsOpen => _open;

    public static void Initialize(IClientContext context)
    {
        _context = context;
        _mouse = context.Game.Input.OnMouse(OnMouse, priority: 100, allowWhenTextInputFocused: true);
        _key = context.Game.Input.OnKey(OnKey, priority: 100, allowWhenTextInputFocused: true);
    }

    public static void Shutdown()
    {
        _mouse?.Dispose();
        _key?.Dispose();
        _mouse = _key = null;
        _context = null;
        Reset();
    }

    public static void Track(IComboBox combo)
    {
        Tracked.Add(combo);
        combo.SelectionChanged += _ => _open = false;
    }

    private static long _hoverFrame = -1, _frame;
    private static nint _hovered;

    /// <summary>
    /// Clears the open flag when the game says the cursor is over one of <paramref name="owned"/> (a list's own
    /// controls): an open dropdown there would be what the cursor is over instead. Reads the hover only while the flag
    /// is set, and once a frame. Game thread.
    /// </summary>
    public static void CloseIfHovering(IReadOnlySet<nint> owned)
    {
        if (!_open || _context is not { } context) return;
        if (_hoverFrame != _frame)
        {
            _hoverFrame = _frame;
            try { _hovered = context.Game.Hover.HoveredControl?.NativeHandle ?? 0; }
            catch (Exception) { _hovered = 0; }
        }
        if (_hovered != 0 && owned.Contains(_hovered)) _open = false;
    }

    /// <summary>Forgets every combo (their window closed).</summary>
    public static void Reset()
    {
        Tracked.Clear();
        _areas = [];
        _open = false;
    }

    /// <summary>Snapshots where the combos are, for the input handler; on the game thread, each frame.</summary>
    public static void OnFrame()
    {
        if (_context is not { } context) return;
        _frame++;
        CameraState camera = context.Game.Camera.GetState();
        _uiPerPixel = camera.ViewportHeight > 0f ? CameraState.VirtualUiHeight / camera.ViewportHeight : 0f;
        var areas = new List<Area>(Tracked.Count);
        foreach (IComboBox combo in Tracked)
        {
            try
            {
                if (!combo.Visible) continue;
                UiRect rect = combo.Rect;
                if (rect.Width > 0f && rect.Height > 0f) areas.Add(new Area(rect.X, rect.Y, rect.Width, rect.Height));
            }
            catch (Exception)
            {
                // A combo whose control is gone; it is dropped with the rest when its window closes.
            }
        }
        _areas = [.. areas];
        if (areas.Count == 0) _open = false;
    }

    private static void OnMouse(MouseEventArgs e)
    {
        if (e.Kind != InputEventKind.Down || e.Button != MouseButton.Left) return;
        float scale = _uiPerPixel;
        float x = e.X * scale, y = e.Y * scale;
        _open = NextOpen(_open, scale > 0f && _areas.Any(a => x >= a.X && x < a.X + a.Width && y >= a.Y && y < a.Y + a.Height));
    }

    private static void OnKey(KeyEventArgs e)
    {
        if (e.IsDown && e.VirtualKey == 0x1B) _open = false; // VK_ESCAPE
    }

    /// <summary>Whether a dropdown is open after a left click: an open one always closes (the click picks an item or
    /// dismisses it), a closed one opens when the click lands on a combo.</summary>
    public static bool NextOpen(bool wasOpen, bool clickOnCombo) => !wasOpen && clickOnCombo;
}
