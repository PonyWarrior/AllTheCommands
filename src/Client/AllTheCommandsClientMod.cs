using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client;

/// <summary>
/// Client half of <c>all-the-commands</c>: the HUD button and the F8 hotkey that toggle the window, the protocol
/// client, and the list of tabs. To add a tab, add its factory to <see cref="TabFactories"/>.
/// </summary>
public sealed class AllTheCommandsClientMod : IClientMod
{
    private IClientContext? _context;
    private CommandClient? _client;
    private FoulbornClient? _foulborn;
    private MainWindow? _window;
    private UiProbe? _probe;
    private bool _unloading;

    private IEnumerable<Func<MainWindow, ITabPage>> TabFactories(IClientContext context, CommandClient client, FoulbornClient foulborn) =>
    [
        main => new GmCommandsTab(context, client, main),
        main => new FoulbornCreatorTab(context, foulborn, main),
        // Tabs other client mods registered (contract AllTheCommands.ExternalTabs.v1), after our own, by mod id.
        .. ExternalTabs.Factories(),
    ];

    public void Load(IClientContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _unloading = false;
        _client = new CommandClient(context);
        context.TrackDisposable(_client);
        _foulborn = new FoulbornClient(context);
        context.TrackDisposable(_foulborn);

        context.TrackDisposable(context.Game.Screens.RegisterSlotButton(
            ScreenSlot.HudTopRight,
            AllTheCommandsProtocol.SlotButtonId,
            "Commands",
            ToggleWindow,
            new SlotAttachmentOptions(Order: 50, Width: 108f, Height: 26f, Tooltip: "All The Commands (F8)")));

        context.TrackDisposable(context.Game.Input.Keybinds.Register(
            AllTheCommandsProtocol.ToggleKeybindId,
            "Toggle All The Commands",
            // VK_F8. Not Insert: LECE 1.5.0's shared overlay toggles on Insert and swallows the key before mods see it.
            KeyChord.FromKey(0x77),
            () =>
            {
                if (!_unloading)
                    ToggleWindow();
            },
            // F8 types nothing, so it may fire while a text box has focus. It must: a search box that still had focus
            // when the window closed kept it while hidden, and with this false F8 could no longer open the window.
            allowWhenTextInputFocused: true,
            suppressGameInput: true));

        TextBoxText.Initialize(context);
        Dropdowns.Initialize(context);
        PanelTooltip.Initialize(context);
        _probe = UiProbe.CreateIfEnabled(context);
        ExternalTabs.PublishHost(ShowExternalStatus);
        context.Game.Frame += OnFrame;
        context.Logger.Info("Loaded all-the-commands client module.");
    }

    public void Unload()
    {
        _unloading = true;
        ExternalTabs.WithdrawHost();
        if (_context is { } context)
            context.Game.Frame -= OnFrame;
        CloseWindow();
        Dropdowns.Shutdown();
        PanelTooltip.Shutdown();
        _client = null;
        _foulborn = null;
        _context = null;
    }

    private void ToggleWindow() => OnGameThread(() =>
    {
        if (_unloading || _context is not { } context || _client is not { } client || _foulborn is not { } foulborn)
            return;

        if (_window is { IsOpen: true })
        {
            CloseWindow();
            return;
        }

        try
        {
            RefreshCapturedUiRoot(context);
            OpenMainWindow(context, client, foulborn);
        }
        catch (Exception ex)
        {
            context.Logger.Error($"All The Commands window failed to open: {ex}");
            context.Game.Toasts.Show("All The Commands", "The window failed to open; see the client log.", ToastSeverity.Error);
            CloseWindow();
        }
    });

    /// <summary>
    /// LECE puts a loaded window under the UI root it captured last, and captures the root again only while a layout
    /// loads, walking up from the new control. The game also loads layouts in detached trees, which leaves a root that
    /// is not drawn: the first open after login landed there, "open" but unseen, so the next F8 closed it and only the
    /// third showed it. Loading a tiny throwaway layout first makes LECE capture the live root, so the window that
    /// follows goes under it.
    /// </summary>
    private static void RefreshCapturedUiRoot(IClientContext context)
    {
        const string probeId = "atc_root_probe";
        try
        {
            context.Game.Ui.Load(AllTheCommandsProtocol.ListRowUiPath, probeId);
        }
        catch (Exception ex)
        {
            context.Logger.Warn($"Could not refresh the UI root before opening the window: {ex.Message}");
        }
        finally
        {
            context.Game.Ui.CloseWindow(probeId);
        }
    }

    private void OpenMainWindow(IClientContext context, CommandClient client, FoulbornClient foulborn)
    {
        var window = new MainWindow(context, TabFactories(context, client, foulborn));
        window.Closed += () =>
        {
            if (!ReferenceEquals(_window, window)) return;
            _window = null;
            Dropdowns.Reset();
        };
        _window = window;
    }

    /// <summary>The footer line, for tabs from other mods (the "host" entry of ExternalTabs.v1).</summary>
    private void ShowExternalStatus(string text) => OnGameThread(() =>
    {
        if (!_unloading)
            _window?.SetStatus(text);
    });

    private void OnFrame(float deltaSeconds)
    {
        if (_unloading) return;
        _probe?.OnFrame();
        Dropdowns.OnFrame();
        _window?.OnFrame(deltaSeconds);
    }

    private void CloseWindow()
    {
        MainWindow? window = _window;
        _window = null;
        Dropdowns.Reset();
        window?.Close();
        window?.Dispose();
    }

    private void OnGameThread(Action action)
    {
        if (_context is not { } context) return;
        if (context.Scheduler.IsOnGameThread) action();
        else context.Scheduler.RunOnGameThread(action);
    }
}
