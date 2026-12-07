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
        _probe = UiProbe.CreateIfEnabled(context);
        context.Game.Frame += OnFrame;
        context.Logger.Info("Loaded all-the-commands client module.");
    }

    public void Unload()
    {
        _unloading = true;
        if (_context is { } context)
            context.Game.Frame -= OnFrame;
        CloseWindow();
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
            // LECE puts a window under the UI root it captured last, and only re-captures it while a layout loads. The
            // first open after login could land under a stale root that is not drawn: the window was "open" but unseen,
            // so the next F8 closed it and only the third showed it. Loading our own layout fixes the root, so when the
            // root changed under us, open once more and the window goes under the live one.
            nint rootBefore = context.Game.Ui.GetRootControl()?.NativeHandle ?? 0;
            OpenMainWindow(context, client, foulborn);
            nint rootAfter = context.Game.Ui.GetRootControl()?.NativeHandle ?? 0;
            if (rootAfter != 0 && rootAfter != rootBefore)
            {
                context.Logger.Info("UI root changed while the window opened; reopening it under the new root.");
                CloseWindow();
                OpenMainWindow(context, client, foulborn);
            }
        }
        catch (Exception ex)
        {
            context.Logger.Error($"All The Commands window failed to open: {ex}");
            context.Game.Toasts.Show("All The Commands", "The window failed to open; see the client log.", ToastSeverity.Error);
            CloseWindow();
        }
    });

    private void OpenMainWindow(IClientContext context, CommandClient client, FoulbornClient foulborn)
    {
        var window = new MainWindow(context, TabFactories(context, client, foulborn));
        window.Closed += () =>
        {
            if (ReferenceEquals(_window, window)) _window = null;
        };
        _window = window;
    }

    private void OnFrame(float deltaSeconds)
    {
        if (_unloading) return;
        _probe?.OnFrame();
        _window?.OnFrame(deltaSeconds);
    }

    private void CloseWindow()
    {
        MainWindow? window = _window;
        _window = null;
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
