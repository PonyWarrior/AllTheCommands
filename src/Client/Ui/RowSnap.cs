namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>Where a list settles once the native scroll stops moving, so no row is ever shown cut in half.</summary>
public static class RowSnap
{
    /// <summary>
    /// The whole-row offset to settle on after the scroll moved from <paramref name="start"/> to <paramref name="offset"/>.
    /// Any move goes at least one row in its own direction: one wheel notch scrolls less than half a row, and rounding
    /// to the nearest row pulled it straight back, so the list jumped backwards and barely moved.
    /// </summary>
    public static float Settle(float start, float offset, float rowHeight, float max)
    {
        max = Math.Max(0f, max);
        float delta = offset - start;
        if (Math.Abs(delta) < 0.5f)
            return Math.Clamp(start, 0f, max);

        float rows = Math.Max(1f, MathF.Round(Math.Abs(delta) / rowHeight));
        float target = start + MathF.Sign(delta) * rows * rowHeight;
        if (target >= max) return max;
        return Math.Clamp(MathF.Round(target / rowHeight) * rowHeight, 0f, max);
    }
}
