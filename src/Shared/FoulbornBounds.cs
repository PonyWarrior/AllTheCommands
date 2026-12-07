namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// The values one stat of a modifier may take in the Foulborn Creator, the same on the client (editing) and the server
/// (checking):
/// - its range (the unique's own roll where it has one);
/// - a Volatile Vaal Orb (3.28, PoE Wiki "Volatile Vaal Orb"): each of a corrupted unique's explicit modifiers is
///   rerolled and multiplied by 0.78 to 1.22, rounded to the nearest whole number; a stat that cannot scale keeps its
///   range. Leftmost 4 flasks becomes 5 on Mageblood this way;
/// - Exciting Items' empowered modifier: up to <see cref="FoulbornProtocol.MaxEmpowerPercent"/>% past the end of the
///   range farther from 0.
/// </summary>
public static class FoulbornBounds
{
    public const double VolatileLow = 0.78;
    public const double VolatileHigh = 1.22;

    public static (int Low, int High) Of(FbStatRange stat, bool empowered, bool volatileScaled)
    {
        int low = Math.Min(stat.Min, stat.Max), high = Math.Max(stat.Min, stat.Max);
        if (volatileScaled && stat.Scalable)
        {
            int[] ends =
            [
                Round(low * VolatileLow), Round(low * VolatileHigh),
                Round(high * VolatileLow), Round(high * VolatileHigh),
            ];
            (low, high) = (ends.Min(), ends.Max());
        }
        if (!empowered) return (low, high);
        double factor = 1 + FoulbornProtocol.MaxEmpowerPercent / 100.0;
        return (low < 0 ? Round(low * factor) : low, high > 0 ? Round(high * factor) : high);
    }

    static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
