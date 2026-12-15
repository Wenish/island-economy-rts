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
