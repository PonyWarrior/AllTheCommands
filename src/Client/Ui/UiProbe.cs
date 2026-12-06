using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Debug aid, active only when the ATC_UI_PROBE environment variable is set: once the game's UI root exists (the login
/// screen is enough), loads every Metadata/UI/Mods/all-the-commands/probe/*.ui into a hidden frame and logs which ones
/// the game's .ui parser accepts, so a broken layout fragment can be found without anyone opening the window.
/// </summary>
internal sealed class UiProbe
{
    private const string ProbeDir = "Metadata/UI/Mods/all-the-commands/probe/";

    private readonly IClientContext _context;
    private readonly string[] _names;
    private int _frames;
    private bool _done;
    private (ScrollingList List, ILabel Plain, IUiControl Frame)? _pending;
    private int _pendingFrames;

    private UiProbe(IClientContext context, string[] names)
    {
        _context = context;
        _names = names;
    }

    public static UiProbe? CreateIfEnabled(IClientContext context)
    {
        string? list = Environment.GetEnvironmentVariable("ATC_UI_PROBE");
        if (string.IsNullOrWhiteSpace(list)) return null;
        return new UiProbe(context, list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    public void OnFrame()
    {
        if (_pending is { } q && ++_pendingFrames == 30)
            _context.Logger.Info($"[probe] list later: {q.List.Describe()}");
        // The probe list stays on screen for a while so it can be looked at, then goes away.
        if (_pending is { } p && _pendingFrames == 6000)
        {
            p.List.Dispose();
            p.Frame.Destroy();
            _pending = null;
            _context.Logger.Info("[probe] list done");
        }
        if (_done || ++_frames < 180) return;
        IUiControl? root = _context.Game.Ui.GetRootControl();
        if (root is null) return;
        _done = true;

        IUiService ui = _context.Game.Ui;
        int failed = 0;
        foreach (string name in _names)
        {
            if (name == "list")
            {
                // A real ScrollingList on the root with a few rows, plus a plain label beside it; their native state is
                // logged now and again some frames later (layout may only settle on a later frame).
                IUiControl frame = ui.CreateFrame(root, "atc_probe_list_host");
                frame.SetPosition(100f, 100f);
                frame.SetSize(800f, 300f);
                var list = new ScrollingList(_context, frame, "atc_probe", 388f, 300f);
                list.SetRows([new ListRow("Header", Theme.Accent, Selectable: false), new ListRow("Row one", Theme.Text), new ListRow("Row two", Theme.Gold), new ListRow("Row three", Theme.Text)]);
                ILabel plain = ui.CreateLabel(frame, "Plain label", "atc_probe_plain");
                plain.SetPosition(400f, 0f);
                plain.SetSize(300f, 30f);
                _context.Logger.Info($"[probe] list now: {list.Describe()} plain=({plain.Rect.Width:0}x{plain.Rect.Height:0})");
                _pending = (list, plain, frame);
                continue;
            }

            // One hidden host per probe, so a probe never meets a sibling (or the debris of a failed load) of another.
            IUiControl host = ui.CreateFrame(root, "atc_probe_host_" + name);
            host.Visible = false;
            IUiWindow window = ui.CreateWindowInto(host, ProbeDir + name + ".ui", "atc_probe_" + name);
            bool ok = window.NativeHandle != nint.Zero;
            if (!ok) failed++;
            _context.Logger.Info($"[probe] {(ok ? "OK  " : "FAIL")} {name}");
            host.Destroy();
        }
        _context.Logger.Info($"[probe] done: {_names.Length - failed} ok, {failed} failed");
    }
}
