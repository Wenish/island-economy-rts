using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Tests;

/// <summary>DD-117: time of day and weather follow from seed and tick.</summary>
public class AtmosphereScheduleTests
{
    private const double Day = AtmosphereSchedule.DayMinutes;

    [Fact]
    public void TicksPerMinuteMatchTheSimulation() => Assert.Equal(SimConstants.TicksPerSecond * 60, AtmosphereSchedule.TicksPerMinute);

    [Fact]
    public void MatchStartsInTheMorningAndTheDayRepeats()
    {
        Assert.Equal(AtmosphereSchedule.StartHour, AtmosphereSchedule.HourAt(0), 3);
        Assert.Equal(AtmosphereSchedule.HourAt(7.3), AtmosphereSchedule.HourAt(7.3 + 5 * Day), 3);
    }

    [Fact]
    public void DaylightTakesTheLargestPartOfTheDay()
    {
        double day = 0, evening = 0, night = 0, morning = 0;
        const double step = 0.01;
        for (var m = 0.0; m < Day; m += step)
        {
            var h = AtmosphereSchedule.HourAt(m);
            if (h is >= 8 and < 17) day += step;
            else if (h is >= 17 and < 20.5f) evening += step;
            else if (h is >= 5.5f and < 8) morning += step;
            else night += step;
        }
        Assert.Equal(22, day, 0);
        Assert.Equal(8, evening, 0);
        Assert.Equal(7, night, 0);
        Assert.Equal(3, morning, 0);
    }

    [Theory]
    [InlineData(5.6), InlineData(12), InlineData(14.5), InlineData(19.4), InlineData(23), InlineData(3)]
    public void MinuteOfIsTheInverseOfHourAt(double hour)
    {
        var sinceStart = AtmosphereSchedule.MinuteOf(hour) - AtmosphereSchedule.MinuteOf(AtmosphereSchedule.StartHour);
        Assert.Equal(hour, AtmosphereSchedule.HourAt(sinceStart), 3);
    }

    [Fact]
    public void WeatherIsClearMostOfTheTimeAndEveryKindComes()
    {
        var seen = new Dictionary<Weather, int>();
        var total = 0;
        for (ulong seed = 1; seed <= 60; seed++)
        for (var m = 0.0; m < 10 * Day; m += 0.25, total++)
        {
            var (kind, strength) = AtmosphereSchedule.WeatherAt(seed, m);
            Assert.InRange(strength, 0f, 1f);
            seen[kind] = seen.GetValueOrDefault(kind) + 1;
        }
        Assert.InRange(seen[Weather.Clear] / (double)total, 0.78, 0.90);
        Assert.True(seen[Weather.Rain] > seen[Weather.Storm], "storms are rarer than rain");
        Assert.True(seen[Weather.Storm] > 0 && seen[Weather.Fog] > 0);
    }

    [Fact]
    public void TheFirstMorningIsClearAndSpellsKeepADistance()
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var spells = Enumerable.Range(0, 12).SelectMany(d => AtmosphereSchedule.SpellsOf(seed, d)).ToList();
            if (spells.Count > 0) Assert.True(spells[0].From > 8, $"seed {seed}: weather after {spells[0].From} min");
            for (var i = 1; i < spells.Count; i++)
                Assert.True(spells[i].From - spells[i - 1].To >= 1, $"seed {seed}: {spells[i - 1]} then {spells[i]}");
        }
    }

    /// <summary>DD-148: share of lit windows, both groups together.</summary>
    private static float Lit(double hour)
    {
        var (evening, morning) = AtmosphereSchedule.WindowsAt((float)(hour % 24));
        Assert.InRange(evening, 0f, 1f);
        Assert.InRange(morning, 0f, 1f);
        return 1f - (1f - evening) * (1f - morning);
    }

    [Fact]
    public void WindowsAreDarkByDayAndNeverAllLit()
    {
        for (var h = 8.0; h <= 16.5; h += 0.1) Assert.Equal(0f, Lit(h));
        for (var h = 0.0; h < 24; h += 0.05) Assert.InRange(Lit(h), 0f, 0.75f);
    }

    [Fact]
    public void WindowsGoDarkThroughTheNightAndAFewLightUpBeforeDawn()
    {
        for (var h = 21.0; h < 27; h += 0.1) Assert.True(Lit(h + 0.1) < Lit(h), $"more windows are lit at {h + 0.1:0.0} than before");
        var (evening, deep, dawn) = (Lit(21), Lit(27), Lit(29.5));
        Assert.InRange(deep, 0.03f, 0.15f);
        Assert.True(dawn > deep * 1.8f, $"dawn {dawn} hardly differs from the deep night {deep}");
        Assert.True(dawn < evening * 0.5f, $"dawn {dawn} comes close to the evening {evening}");
    }

    [Fact]
    public void WindowsChangeSlowly()
    {
        var before = AtmosphereSchedule.WindowsAt(AtmosphereSchedule.HourAt(0));
        for (var tick = 1; tick < Day * AtmosphereSchedule.TicksPerMinute; tick++)
        {
            var now = AtmosphereSchedule.WindowsAt(AtmosphereSchedule.HourAt(AtmosphereSchedule.MinutesAt(tick)));
            Assert.InRange(Math.Abs(now.Evening - before.Evening), 0, 0.001);
            Assert.InRange(Math.Abs(now.Morning - before.Morning), 0, 0.001);
            before = now;
        }
    }

    [Fact]
    public void NothingJumpsFromTickToTick()
    {
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var (hour, strength) = (AtmosphereSchedule.HourAt(0), 0f);
            for (var tick = 1; tick < 3 * Day * AtmosphereSchedule.TicksPerMinute; tick++)
            {
                var m = AtmosphereSchedule.MinutesAt(tick);
                var h = AtmosphereSchedule.HourAt(m);
                var s = AtmosphereSchedule.WeatherAt(seed, m).Strength;
                Assert.InRange((h - hour + 24) % 24, 0, 0.01);
                Assert.InRange(Math.Abs(s - strength), 0, 0.01);
                (hour, strength) = (h, s);
            }
        }
    }
}
