using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// One tab of the main window. A new tab is a class implementing this, added to the list the client mod hands to
/// <see cref="MainWindow"/>; the window itself does not change.
/// </summary>
public interface ITabPage : IDisposable
{
    /// <summary>The tab's caption.</summary>
    string Title { get; }

    /// <summary>Builds the page's controls inside the tab's content container (once per window open).</summary>
    void Build(IUiControl page);

    /// <summary>The tab became the active one.</summary>
    void OnShown();

    /// <summary>Once per game frame while the window is open (game thread).</summary>
    void OnFrame(float deltaSeconds);
}
