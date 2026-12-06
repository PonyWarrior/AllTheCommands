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
        if (_done || ++_frames < 180) return;
        IUiControl? root = _context.Game.Ui.GetRootControl();
        if (root is null) return;
        _done = true;

        IUiService ui = _context.Game.Ui;
        int failed = 0;
        foreach (string name in _names)
        {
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
