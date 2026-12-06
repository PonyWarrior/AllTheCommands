using DualMod.AllTheCommands.Shared;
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

    private (string Id, ITextBox Box)[]? _typing;
    private string[] _typingLast = [];
    private int _typingFrames;

    public void OnFrame()
    {
        if (_typing is { } typing && ++_typingFrames % 30 == 0)
        {
            for (int i = 0; i < typing.Length; i++)
            {
                string now = typing[i].Box.Text;
                if (now == _typingLast[i]) continue;
                _typingLast[i] = now;
                _context.Logger.Info($"[probe] typing {typing[i].Id} read='{now}'");
            }
        }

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
            if (name == "textbox")
            {
                // The tab layout with its search box and a parameter box: vtables, then a write and read-back each.
                IUiControl tbHost = ui.CreateFrame(root, "atc_probe_tb_host");
                tbHost.Visible = false;
                IUiWindow tab = ui.CreateWindowInto(tbHost, AllTheCommandsProtocol.GmTabUiPath, "atc_probe_tab");
                foreach (string id in new[] { "search_box", "param_input_0", "param_input_1" })
                {
                    ITextBox? box = tab.Find<ITextBox>(id);
                    if (box is null) { _context.Logger.Info($"[probe] textbox {id}: not found"); continue; }
                    string before = box.Text;
                    box.Text = "probe42";
                    string after = box.Text;
                    _context.Logger.Info($"[probe] textbox {id}: type={box.ControlType} handle=#{box.NativeHandle:X} vt=0x{box.VtableAddress:X} before='{before}' after='{after}'");
                }
                IUiControl? row = tab.Find<IUiControl>("param_row_0");
                _context.Logger.Info($"[probe] textbox param_row_0: type={row?.ControlType} handle=#{row?.NativeHandle ?? 0:X} vt=0x{row?.VtableAddress ?? 0:X}");
                tbHost.Destroy();
                continue;
            }

            if (name == "typing")
            {
                // The tab layout on screen: param_input_0 gets an empty set_text (what ShowEntry does), param_input_1 and
                // the search box are never written. Their reads are logged whenever one changes, while someone types.
                IUiControl typingHost = ui.CreateFrame(root, "atc_probe_typing_host");
                typingHost.SetSize(1100f, 600f);
                IUiWindow tab = ui.CreateWindowInto(typingHost, AllTheCommandsProtocol.GmTabUiPath, "atc_probe_typing");
                foreach (string rowId in new[] { "param_row_0", "param_row_1" })
                    if (tab.Find<IUiControl>(rowId) is { } r) r.Visible = true;
                var boxes = new[] { "search_box", "param_input_0", "param_input_1" }
                    .Select(id => (Id: id, Box: tab.Find<ITextBox>(id)))
                    .Where(b => b.Box is not null)
                    .Select(b => (b.Id, Box: b.Box!))
                    .ToArray();
                if (boxes.FirstOrDefault(b => b.Id == "param_input_0").Box is { } setBox) setBox.Text = string.Empty;
                foreach (var b in boxes)
                {
                    string id = b.Id;
                    b.Box.TextChanged += t => _context.Logger.Info($"[probe] typing {id} changed='{t}'");
                }
                _typing = boxes;
                _typingLast = new string[boxes.Length];
                _context.Logger.Info($"[probe] typing ready: {string.Join(", ", boxes.Select(b => $"{b.Id}=#{b.Box.NativeHandle:X}"))}");
                continue;
            }

            if (name == "list")
            {
                // A real ScrollingList on the root with a few rows, plus a plain label beside it; their native state is
                // logged now and again some frames later (layout may only settle on a later frame).
                IUiControl frame = ui.CreateFrame(root, "atc_probe_list_host");
                frame.SetPosition(100f, 100f);
                frame.SetSize(800f, 300f);
                var list = new ScrollingList(_context, frame, "atc_probe", 388f, 300f);
                list.SetRows([new ListRow("Header", Theme.Accent, Selectable: false), .. Enumerable.Range(1, 39).Select(n => new ListRow($"Row {n}", Theme.Text))], selectIndex: 3);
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
