namespace IslandEconomyRTS.Simulation.Core;

/// <summary>Fixed simulation timing constants (GDD §28.6). All time-based data is given in seconds and
/// converted to ticks via <see cref="SimTime"/>.</summary>
public static class SimConstants
{
    public const int TicksPerSecond = 20;
    public const double FixedDeltaSeconds = 1.0 / TicksPerSecond;
    public const int TicksPerMinute = TicksPerSecond * 60;

    /// <summary>Player id meaning "nobody / neutral".</summary>
    public const int NoPlayer = 0;

    /// <summary>Entity id meaning "none".</summary>
    public const int NoEntity = 0;

    /// <summary>DD-069: pirate crews own entities with negative ids -1 .. -<see cref="MaxPirateCrews"/>.</summary>
    public const int MaxPirateCrews = 4;

    /// <summary>DD-069: true for an owner id that belongs to a pirate crew (not a player, not neutral).</summary>
    public static bool IsPirate(int ownerId) => ownerId < 0 && ownerId >= -MaxPirateCrews;

    /// <summary>DD-083: native tribes own entities with ids <see cref="FirstNativeOwnerId"/> downwards (-10, -11, ...).</summary>
    public const int FirstNativeOwnerId = -10;

    /// <summary>DD-083: upper bound of tribes in one match (owner ids -10 .. -41).</summary>
    public const int MaxNativeTribes = 32;

    /// <summary>DD-083: owner id of the tribe with 0-based <paramref name="index"/>.</summary>
    public static int NativeOwnerId(int index) => FirstNativeOwnerId - index;

    /// <summary>DD-083: true for an owner id that belongs to a native tribe (not a player, not a pirate, not neutral).</summary>
    public static bool IsNative(int ownerId) => ownerId <= FirstNativeOwnerId && ownerId > FirstNativeOwnerId - MaxNativeTribes;
}

public static class SimTime
{
    /// <summary>Converts seconds to whole ticks (rounded, at least 1 for positive values).</summary>
    public static int SecondsToTicks(double seconds)
    {
        if (seconds <= 0) return 0;
        var ticks = (int)Math.Round(seconds * SimConstants.TicksPerSecond, MidpointRounding.AwayFromZero);
        return Math.Max(1, ticks);
    }

    public static double TicksToSeconds(long ticks) => ticks * SimConstants.FixedDeltaSeconds;

    /// <summary>True when an interval system is due on <paramref name="tick"/>. <paramref name="offset"/>
    /// spreads systems with equal intervals over different ticks.</summary>
    public static bool IsDue(long tick, int intervalTicks, int offset = 0)
    {
        if (intervalTicks <= 1) return true;
        return (tick + offset) % intervalTicks == 0;
    }
}
