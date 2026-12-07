namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>Where a list settles once the native scroll stops moving, so no row is ever shown cut in half.</summary>
public static class RowSnap
{
    /// <summary>
    /// The whole-row position to settle on after the content moved from <paramref name="start"/> to
    /// <paramref name="top"/> (both in layout units). Any move goes at least one row in its own direction: one wheel
    /// notch scrolls less than half a row natively, and rounding to the nearest row pulled it straight back.
    /// </summary>
    /// <param name="wheelRows">Rows the mouse wheel asked for in the direction of the move (notches times rows per
    /// notch), or 0 when the move came from elsewhere (the scrollbar); it replaces the distance the game scrolled.</param>
    /// <param name="tolerance">A smaller difference is not a move: the game keeps the offset as a whole number, so a
    /// position read back can be off by up to one offset unit from the one that was set.</param>
    public static float Settle(float start, float top, float rowHeight, float max, int wheelRows = 0, float tolerance = 0.5f)
    {
        max = Math.Max(0f, max);
        float delta = top - start;
        if (Math.Abs(delta) < tolerance)
            return Math.Clamp(start, 0f, max);

        float rows = wheelRows > 0 ? wheelRows : Math.Max(1f, MathF.Round(Math.Abs(delta) / rowHeight));
        float target = start + MathF.Sign(delta) * rows * rowHeight;
        if (target >= max) return max;
        return Math.Clamp(MathF.Round(target / rowHeight) * rowHeight, 0f, max);
    }
}
