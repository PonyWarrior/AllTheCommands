using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client;

/// <summary>
/// Client half of <c>all-the-commands</c> implementing <see cref="IClientMod"/>.
/// </summary>
public sealed class AllTheCommandsClientMod : IClientMod
{
    private IClientContext? _context;
    private IUiWindow? _panel;
    private bool _unloading;

    public void Load(IClientContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _unloading = false;

        context.TrackDisposable(context.Game.Screens.RegisterSlotButton(
            ScreenSlot.HudTopRight,
            AllTheCommandsProtocol.SlotButtonId,
            "All The Commands",
            TogglePanel,
            new SlotAttachmentOptions(Order: 50, Width: 108f, Height: 26f, Tooltip: "Open All The Commands panel (Alt+P).")));

        context.TrackDisposable(context.Game.Input.Keybinds.Register(
            AllTheCommandsProtocol.ToggleKeybindId,
            "Toggle All The Commands Panel",
            KeyChord.FromKey('P', KeyModifiers.Alt),
            () =>
            {
                if (!_unloading && _context is { Game.Input.IsTextInputFocused: false })
                {
                    TogglePanel();
                }
            },
            allowWhenTextInputFocused: false,
            suppressGameInput: true));

        context.TrackDisposable(context.Net.On<AllTheCommandsPingResponse>(response =>
            DispatchOnGameThread(() =>
            {
                if (_unloading || _context is not { } ctx)
                {
                    return;
                }

                if (_panel is { IsOpen: true } win && win.Find<ILabel>("status_label") is { } label)
                {
                    label.Text = $"{response.Reply} (#{response.RequestCount})";
                }

                ctx.Game.Toasts.Show("All The Commands", response.Reply, ToastSeverity.Success);
            })));

        context.Logger.Info("Loaded all-the-commands client module.");
    }

    public void Unload()
    {
        _unloading = true;
        ClosePanel();
        _context = null;
    }

    public void TogglePanel()
    {
        DispatchOnGameThread(() =>
        {
            if (_unloading || _context is not { } ctx)
            {
                return;
            }

            if (_panel is { IsOpen: true })
            {
                ClosePanel();
                return;
            }

            IUiWindow window = ctx.Game.Ui.Load(AllTheCommandsProtocol.PanelUiPath, AllTheCommandsProtocol.PanelWindowId);
            _panel = window;
            window.Closed += () =>
            {
                if (ReferenceEquals(_panel, window))
                {
                    _panel = null;
                }
            };

            if (window.Find<IButton>("close_button") is { } closeBtn)
            {
                closeBtn.Clicked += ClosePanel;
            }

            if (window.Find<IButton>("ping_button") is { } pingBtn)
            {
                pingBtn.Clicked += () => ctx.Net.Send(new AllTheCommandsPingRequest("hello from client"));
            }
        });
    }

    private void ClosePanel()
    {
        IUiWindow? win = _panel;
        _panel = null;
        if (win is { IsOpen: true })
        {
            win.Close();
        }
    }

    private void DispatchOnGameThread(Action action)
    {
        if (_context is not { } ctx)
        {
            return;
        }

        if (ctx.Scheduler.IsOnGameThread)
        {
            action();
        }
        else
        {
            ctx.Scheduler.RunOnGameThread(action);
        }
    }
}
