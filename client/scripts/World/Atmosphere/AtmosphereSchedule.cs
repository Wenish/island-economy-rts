namespace IslandEconomyRTS.Client.World;

public enum Weather { Clear, Rain, Fog, Storm }

/// <summary>One spell of weather in minutes of game time since the start of the match, with its full strength (0..1).</summary>
public readonly record struct WeatherSpell(Weather Kind, double From, double To, float Strength);

/// <summary>Time of day and weather of a match (DD-117). Both follow from the match seed and the simulation tick alone: all players
/// see the same, a loaded game continues where it was and nothing has to be saved or sent. Presentation only. This file does not use
/// Godot, the test project compiles it too.</summary>
public static class AtmosphereSchedule
{
    public const double TicksPerMinute = 20 * 60;

    /// <summary>Length of a day at normal speed.</summary>
    public const double DayMinutes = 40;

    /// <summary>The clear afternoon is the reference look, new matches begin in the morning light close to it.</summary>
    public const float AfternoonHour = 14.5f, StartHour = 10f;

    /// <summary>How the hours are spread over the day: minutes since 08:00 and the hour that is reached. Daylight takes the largest part.</summary>
    private static readonly (double Minute, double Hour)[] Clock = [(0, 8), (22, 17), (30, 20.5), (37, 29.5), (DayMinutes, 32)];

    /// <summary>The boats of the fishers stay in between these hours (DD-153).</summary>
    public const float NightHour = 20.5f, DawnHour = 5.5f;

    /// <summary>Weather comes and goes within this time.</summary>
    public const double FadeMinutes = 0.75;

    private const double MinGap = 2;

    private static readonly double StartMinute = MinuteOf(StartHour);
    private static readonly double NightMinute = MinuteOf(NightHour), DawnMinute = MinuteOf(DawnHour);

    public static double MinutesAt(double ticks) => ticks / TicksPerMinute;

    /// <summary>Hour of the day (0 to 24).</summary>
    public static float HourAt(double minutes)
    {
        var m = (minutes + StartMinute) % DayMinutes;
        if (m < 0) m += DayMinutes;
        for (var i = 1; i < Clock.Length; i++)
        {
            if (m > Clock[i].Minute) continue;
            var ((m0, h0), (m1, h1)) = (Clock[i - 1], Clock[i]);
            return (float)((h0 + (h1 - h0) * (m - m0) / (m1 - m0)) % 24);
        }
        return (float)Clock[0].Hour;
    }

    /// <summary>Minutes after 08:00 at which <paramref name="hour"/> is reached.</summary>
    public static double MinuteOf(double hour)
    {
        if (hour < Clock[0].Hour) hour += 24;
        for (var i = 1; i < Clock.Length; i++)
        {
            if (hour > Clock[i].Hour) continue;
            var ((m0, h0), (m1, h1)) = (Clock[i - 1], Clock[i]);
            return m0 + (m1 - m0) * (hour - h0) / (h1 - h0);
        }
        return 0;
    }

    public static bool IsNight(float hour) => hour is >= NightHour or < DawnHour;

    /// <summary>Whether it is night at any moment between two times (minutes since the start of the match).</summary>
    public static bool NightWithin(double from, double to)
    {
        var m = (from + StartMinute) % DayMinutes;
        if (m < 0) m += DayMinutes;
        if (m >= NightMinute && m < DawnMinute) return true;
        return m + (to - from) >= (m < NightMinute ? NightMinute : NightMinute + DayMinutes);
    }

    /// <summary>Whether a storm blows at any moment between two times, however weak it still is.</summary>
    public static bool StormWithin(ulong seed, double from, double to) => Within(Weather.Storm, seed, from, to);

    /// <summary>The same for rain without a storm.</summary>
    public static bool RainWithin(ulong seed, double from, double to) => Within(Weather.Rain, seed, from, to);

    private static bool Within(Weather kind, ulong seed, double from, double to)
    {
        var last = (long)Math.Floor((to + StartMinute) / DayMinutes);
        for (var d = Math.Max(0, (long)Math.Floor((from + StartMinute) / DayMinutes) - 1); d <= last; d++)
            foreach (var spell in SpellsOf(seed, d))
                if (spell.Kind == kind && spell.From < to && spell.To > from) return true;
        return false;
    }

    /// <summary>Share of windows with light from people who are still awake: most in the evening, hardly any deep in the night.
    /// Hours after midnight count on from 24.</summary>
    private static readonly (float Hour, float Share)[] Awake =
        [(16.5f, 0f), (18.1f, 0.10f), (19.4f, 0.45f), (20.8f, 0.70f), (22f, 0.60f), (23.5f, 0.40f), (25f, 0.20f), (26.5f, 0.10f), (28.5f, 0.06f), (31.5f, 0f)];

    /// <summary>The same for people who are already up. Most of them only rise by daylight.</summary>
    private static readonly (float Hour, float Share)[] Risen = [(27.8f, 0f), (29.3f, 0.21f), (30.3f, 0.25f), (31.5f, 0f)];

    /// <summary>Shares (0..1) of lit windows at this hour (DD-148). The two groups are independent of each other: the first windows of
    /// the morning are not the last ones of the evening.</summary>
    public static (float Evening, float Morning) WindowsAt(float hour)
    {
        if (hour < 12f) hour += 24f;
        return (Along(Awake, hour), Along(Risen, hour));
    }

    private static float Along((float Hour, float Share)[] path, float hour)
    {
        if (hour <= path[0].Hour) return path[0].Share;
        for (var i = 1; i < path.Length; i++)
        {
            if (hour > path[i].Hour) continue;
            var ((h0, s0), (h1, s1)) = (path[i - 1], path[i]);
            return s0 + (s1 - s0) * (hour - h0) / (h1 - h0);
        }
        return path[^1].Share;
    }

    /// <summary>Weather at this moment with its current strength, clear between the spells.</summary>
    public static (Weather Kind, float Strength) WeatherAt(ulong seed, double minutes)
    {
        var day = (long)Math.Floor((minutes + StartMinute) / DayMinutes);
        // Fog that begins before dawn reaches into the next day.
        for (var d = Math.Max(0, day - 1); d <= day; d++)
            foreach (var spell in SpellsOf(seed, d))
            {
                if (minutes <= spell.From || minutes >= spell.To) continue;
                var fade = Math.Min(1, Math.Min(minutes - spell.From, spell.To - minutes) / FadeMinutes);
                return (spell.Kind, spell.Strength * (float)(fade * fade * (3 - 2 * fade)));
            }
        return (Weather.Clear, 0);
    }

    /// <summary>At most two spells a day: one between morning and midnight, and often fog around dawn. The first morning stays clear.</summary>
    public static IReadOnlyList<WeatherSpell> SpellsOf(ulong seed, long day)
    {
        var spells = new List<WeatherSpell>(2);
        double Roll(int n) => (Mix(seed ^ Mix((ulong)day * 64 + (ulong)n + 1)) >> 11) / (double)(1UL << 53);
        var dawn = day * DayMinutes - StartMinute; // 08:00 of this day
        var kind = Roll(0) switch { < 0.30 => Weather.Storm, < 0.90 => Weather.Rain, < 0.97 => Weather.Fog, _ => Weather.Clear };
        var end = double.NegativeInfinity;
        if (kind != Weather.Clear)
        {
            var length = kind == Weather.Rain ? 3 + 2 * Roll(1) : 4.5 + 2 * Roll(1);
            // Fog belongs to the evening, rain and storms come at any time.
            var (first, last) = kind == Weather.Fog ? (20.0, 27.0) : (day == 0 ? 14.0 : 5.0, 31.0);
            var from = dawn + first + (last - first) * Roll(2);
            end = from + length;
            spells.Add(new WeatherSpell(kind, from, end, (float)(0.7 + 0.3 * Roll(3))));
        }
        var fog = dawn + 35.5 + Roll(4);
        if (Roll(5) < 0.45 && fog - end >= MinGap) spells.Add(new WeatherSpell(Weather.Fog, fog, fog + 4 + 2 * Roll(6), (float)(0.7 + 0.3 * Roll(7))));
        return spells;
    }

    /// <summary>SplitMix64: the same numbers on every platform.</summary>
    private static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
