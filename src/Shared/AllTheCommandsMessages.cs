namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// Shared constants and typed RPC messages for <c>all-the-commands</c>.
/// </summary>
public static class AllTheCommandsProtocol
{
    public const string ModId = "all-the-commands";
    public const string ChannelName = "all-the-commands";
    public const string PanelUiPath = "Metadata/UI/Mods/all-the-commands/Panel.ui";
    public const string PanelWindowId = "all_the_commands_panel";
    public const string SlotButtonId = "all-the-commands.panel";
    public const string ToggleKeybindId = "all-the-commands.toggle_panel";
}

public sealed record AllTheCommandsPingRequest(string Note);

public sealed record AllTheCommandsPingResponse(string Reply, int RequestCount);
