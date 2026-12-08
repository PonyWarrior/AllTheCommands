using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// A tab another mod registered through <see cref="ExternalTabs"/>. Every call into that mod is guarded: a failure is
/// logged, the page shows "This tab failed: …", and the window and its other tabs keep working.
/// </summary>
public sealed class ExternalTabPage(
    string modId,
    (string Title, Action<IUiControl> Build, Action Shown, Action<float> Frame, Action Closed) tab,
    Action<string> warn,
    Action<IUiControl, string> showError) : ITabPage
{
    private bool _failed;
    private bool _disposed;

    public string Title => tab.Title;

    public void Build(IUiControl page)
    {
        try { tab.Build(page); }
        catch (Exception ex)
        {
            Fail("build", ex);
            try { showError(page, $"This tab failed: {ex.Message}"); }
            catch (Exception inner) { warn($"Tab from '{modId}' could not show its error: {inner.Message}"); }
        }
    }

    public void OnShown() => Guard("show", tab.Shown);

    public void OnFrame(float deltaSeconds)
    {
        if (_failed) return;
        try { tab.Frame(deltaSeconds); }
        catch (Exception ex) { Fail("frame", ex); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { tab.Closed(); }
        catch (Exception ex) { warn($"Tab from '{modId}' failed on close: {ex.Message}"); }
    }

    private void Guard(string what, Action action)
    {
        if (_failed) return;
        try { action(); }
        catch (Exception ex) { Fail(what, ex); }
    }

    private void Fail(string what, Exception ex)
    {
        _failed = true;
        warn($"Tab from '{modId}' failed on {what}: {ex.Message}");
    }
}
