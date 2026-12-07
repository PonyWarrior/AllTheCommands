using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Sets label texts cut to fit (<see cref="TextFit"/>) and, while a text is cut, shows the whole of it as a tooltip when
/// the label is hovered. Each label gets one tooltip the first time it is set; it shows nothing while the label's text
/// fits.
/// </summary>
public sealed class CutTextTips(ITooltipService tooltips) : IDisposable
{
    private readonly Dictionary<ILabel, string> _full = new(ReferenceEqualityComparer.Instance);
    private readonly List<IDisposable> _subscriptions = [];
    private bool _disposed;

    /// <summary>Sets <paramref name="label"/>'s text cut to <paramref name="width"/>; the whole text is its tooltip while
    /// it is cut.</summary>
    public void Set(ILabel label, string? text, float width, float charWidth)
    {
        string whole = (text ?? string.Empty).ReplaceLineEndings(" ");
        string fitted = TextFit.Fit(whole, width, charWidth);
        label.Text = fitted;
        if (_disposed) return;
        if (!_full.ContainsKey(label))
            _subscriptions.Add(tooltips.AttachTooltip(label, () => Tooltip(label)));
        _full[label] = fitted == whole ? string.Empty : whole;
    }

    /// <summary>The tooltip of a cut text: its whole text wrapped into lines, or null while it fits.</summary>
    public TooltipContent? Tooltip(ILabel label) =>
        _full.TryGetValue(label, out string? whole) && whole.Length > 0
            ? TooltipContent.FromLines(string.Empty, TextFit.Wrap(whole, 60).Select(line => new TooltipLine(line, Theme.Text)))
            : null;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (IDisposable subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
        _full.Clear();
    }
}
