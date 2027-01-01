using IslandEconomyRTS.Client.Input;

namespace IslandEconomyRTS.Tests;

/// <summary>Camera paths of the photo mode (DD-170).</summary>
public class CameraPathTests
{
    private static CameraPath Ride(params CameraStop[] stops)
    {
        var path = new CameraPath();
        path.Stops.AddRange(stops);
        return path;
    }

    private static CameraStop Stop(float x, float seconds = 4f, float yaw = 0f, float? hour = null, string? weather = null) =>
        new(new CameraPose(x, 5f, 0f, yaw, -10f), seconds, hour, weather);

    [Fact]
    public void Reaches_every_stop_on_time_and_stays_at_the_end()
    {
        var path = Ride(Stop(0), Stop(10, 4), Stop(30, 6));
        Assert.Equal(10f, path.Duration);
        Assert.Equal(4f, path.TimeOf(1));
        foreach (var (time, x) in new[] { (-1f, 0f), (0f, 0f), (4f, 10f), (10f, 30f), (99f, 30f) }) Assert.Equal(x, path.At(time).Pose.X, 3);
    }

    [Fact]
    public void Starts_and_ends_gently_and_never_jumps()
    {
        var path = Ride(Stop(0), Stop(10, 4, 80), Stop(12, 1, 20), Stop(40, 8, -30));
        const float step = 1f / 60f;
        var (before, speed) = (path.At(0).Pose, 0f);
        for (var t = step; t <= path.Duration; t += step)
        {
            var now = path.At(t).Pose;
            var v = (now.X - before.X) / step;
            Assert.True(MathF.Abs(v - speed) < 0.6f, $"speed jumps from {speed} to {v} at {t}");
            (before, speed) = (now, v);
        }
        Assert.True(MathF.Abs(speed) < 0.2f);
        Assert.True((path.At(step).Pose.X - path.At(0).Pose.X) / step < 0.2f);
    }

    [Fact]
    public void Turns_the_short_way_round()
    {
        var path = Ride(Stop(0, yaw: 350), Stop(0, 2, 10));
        Assert.Equal(360f, path.At(1).Pose.Yaw, 2);
    }

    [Fact]
    public void Day_runs_forwards_over_midnight_and_weather_begins_at_its_stop()
    {
        var path = Ride(Stop(0, hour: 23), Stop(1, 4, hour: 1, weather: "Storm"), Stop(2, 4, hour: 1));
        Assert.Equal(0f, path.At(2).Hour!.Value, 3);
        Assert.Null(path.At(2).Weather);
        Assert.Equal("Storm", path.At(5).Weather);
        Assert.Equal("Storm", path.At(8).Weather);
        Assert.Equal(1f, path.At(6).Hour!.Value, 3);
    }

    [Fact]
    public void Survives_saving_and_loading()
    {
        var path = Ride(Stop(1, hour: 18.5f), Stop(2, 3, 45, weather: "Fog") with { Strength = 0.5f, Sun = -40f });
        var back = CameraPath.FromJson(path.ToJson(), out var problem);
        Assert.Null(problem);
        Assert.Equal(path.Stops, back!.Stops);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"Version\":99,\"Stops\":[{}]}")]
    [InlineData("{\"Version\":1,\"Stops\":[]}")]
    [InlineData("{\"Version\":1,\"Stops\":[null]}")]
    [InlineData("{\"Version\":1,\"Stops\":[{\"Pose\":{\"X\":1e30},\"Seconds\":1}]}")]
    public void Refuses_broken_files(string text)
    {
        Assert.Null(CameraPath.FromJson(text, out var problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public void Brings_odd_values_back_into_range()
    {
        var path = CameraPath.FromJson("{\"Version\":1,\"Stops\":[{\"Pose\":{\"Pitch\":-500,\"Lens\":1000},\"Seconds\":0}]}", out _)!;
        Assert.Equal((-89f, CameraPath.MaxLens, CameraPath.MinSeconds), (path.Stops[0].Pose.Pitch, path.Stops[0].Pose.Lens, path.Stops[0].Seconds));
    }
}
