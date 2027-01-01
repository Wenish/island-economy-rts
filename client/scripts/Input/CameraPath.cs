using System.Text.Json;
using System.Text.Json.Serialization;

namespace IslandEconomyRTS.Client.Input;

/// <summary>Where the camera of the photo mode stands and looks (DD-170). Angles in degrees, yaw like <c>CameraRig</c>, pitch above 0 looks
/// up. <paramref name="Lens"/> is the vertical field of view.</summary>
public readonly record struct CameraPose(float X, float Y, float Z, float Yaw, float Pitch, float Roll = 0f, float Lens = 40f);

/// <summary>One stop of a camera path.</summary>
/// <param name="Seconds">Time of the way from the stop before; of no meaning for the first one.</param>
/// <param name="Hour">Time of day that is reached here, null = not part of the path.</param>
/// <param name="Weather">Weather that begins here (a name of <c>Weather</c>), null = stays as it is.</param>
/// <param name="Sun">Turn of the sun in degrees.</param>
public sealed record CameraStop(CameraPose Pose, float Seconds = 6f, float? Hour = null, string? Weather = null, float Strength = 1f, float? Sun = null);

/// <summary>What a path shows at one moment. The weather belongs to the stop passed last.</summary>
public readonly record struct CameraMoment(CameraPose Pose, float? Hour, string? Weather, float Strength, float? Sun);

/// <summary>A smooth camera ride through several stops (DD-170): a curve through all places that starts and ends gently. This file does not use
/// Godot, the test project compiles it too.</summary>
public sealed class CameraPath
{
    public const int FileVersion = 1, MaxStops = 200;
    public const float MinSeconds = 0.5f, MaxSeconds = 600f, MinLens = 8f, MaxLens = 90f;

    private sealed record File(int Version, List<CameraStop> Stops);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public List<CameraStop> Stops { get; } = [];

    /// <summary>Length of the whole ride in seconds.</summary>
    public float Duration => Stops.Skip(1).Sum(s => s.Seconds);

    /// <summary>Second at which the stop is reached.</summary>
    public float TimeOf(int stop) => Stops.Skip(1).Take(stop).Sum(s => s.Seconds);

    public CameraMoment At(float seconds)
    {
        if (Stops.Count == 0) throw new InvalidOperationException("The path has no stops.");
        if (Stops.Count == 1 || seconds <= 0f) return Moment(0, 0, 0f, Stops[0].Pose);
        var i = 1;
        var start = 0f;
        while (i < Stops.Count - 1 && seconds >= start + Stops[i].Seconds) start += Stops[i++].Seconds;
        var t = Math.Clamp((seconds - start) / Stops[i].Seconds, 0f, 1f);
        var (a, b) = (Values(i - 1), Values(i));
        var (before, after) = (Slope(i - 1), Slope(i));
        var v = new float[a.Length];
        // Cubic curve through both stops with the speed each of them has in passing.
        var (t2, t3, d) = (t * t, t * t * t, Stops[i].Seconds);
        for (var n = 0; n < v.Length; n++)
            v[n] = (2 * t3 - 3 * t2 + 1) * a[n] + (t3 - 2 * t2 + t) * d * before[n] + (3 * t2 - 2 * t3) * b[n] + (t3 - t2) * d * after[n];
        return Moment(i - 1, i, t, new CameraPose(v[0], v[1], v[2], v[3], Math.Clamp(v[4], -89f, 89f), v[5], Math.Clamp(v[6], MinLens, MaxLens)));
    }

    private CameraMoment Moment(int from, int to, float t, CameraPose pose)
    {
        var (a, b) = (Stops[from], Stops[to]);
        // A day only runs forwards.
        float? hour = a.Hour is { } h0 && b.Hour is { } h1 ? (h0 + Forward(h1 - h0) * t) % 24f : t >= 1f ? b.Hour ?? a.Hour : a.Hour;
        float? sun = a.Sun is { } s0 && b.Sun is { } s1 ? s0 + Turn(s1 - s0) * t * t * (3 - 2 * t) : t >= 1f ? b.Sun ?? a.Sun : a.Sun;
        var last = t >= 1f ? to : from;
        while (last > 0 && Stops[last].Weather is null) last--;
        return new CameraMoment(pose, hour, Stops[last].Weather, Stops[last].Strength, sun);
    }

    private static float Forward(float hours) => (hours % 24f + 24f) % 24f;

    /// <summary>The same turn the short way round, -180 to 180.</summary>
    private static float Turn(float degrees) => degrees - 360f * MathF.Round(degrees / 360f);

    /// <summary>Pose as plain numbers. The yaw counts on from stop to stop, so the camera always turns the short way.</summary>
    private float[] Values(int stop)
    {
        var yaw = Stops[0].Pose.Yaw;
        for (var i = 1; i <= stop; i++) yaw += Turn(Stops[i].Pose.Yaw - Stops[i - 1].Pose.Yaw);
        var p = Stops[stop].Pose;
        return [p.X, p.Y, p.Z, yaw, p.Pitch, p.Roll, p.Lens];
    }

    /// <summary>Change per second while passing a stop; 0 at both ends, where the ride begins and stops.</summary>
    private float[] Slope(int stop)
    {
        var own = Values(stop);
        var slope = new float[own.Length];
        if (stop == 0 || stop == Stops.Count - 1) return slope;
        var (before, after) = (Values(stop - 1), Values(stop + 1));
        var (d0, d1) = (Stops[stop].Seconds, Stops[stop + 1].Seconds);
        for (var n = 0; n < slope.Length; n++)
        {
            var (s0, s1) = ((own[n] - before[n]) / d0, (after[n] - own[n]) / d1);
            // The shorter way counts more, so a quick piece after a slow one does not swing out.
            slope[n] = (s0 * d1 + s1 * d0) / (d0 + d1);
        }
        return slope;
    }

    public string ToJson() => JsonSerializer.Serialize(new File(FileVersion, Stops), Json);

    /// <summary>Reads a saved path; null with the reason if the text is no usable path.</summary>
    public static CameraPath? FromJson(string text, out string? problem)
    {
        File? file;
        try { file = JsonSerializer.Deserialize<File>(text, Json); }
        catch (JsonException e) { problem = e.Message; return null; }
        if (file is not { Version: FileVersion }) { problem = $"Version {file?.Version} is not supported."; return null; }
        if (file.Stops is not { Count: > 0 and <= MaxStops } stops) { problem = "The path has no stops or too many."; return null; }
        var path = new CameraPath();
        foreach (var s in stops)
        {
            if (s is null) { problem = "A stop is empty."; return null; }
            var p = s.Pose;
            if (new[] { p.X, p.Y, p.Z, p.Yaw, p.Pitch, p.Roll, p.Lens, s.Seconds, s.Hour ?? 0, s.Strength, s.Sun ?? 0 }.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 1e6f))
            {
                problem = "A stop has a value out of range.";
                return null;
            }
            path.Stops.Add(s with
            {
                Pose = p with { Pitch = Math.Clamp(p.Pitch, -89f, 89f), Lens = Math.Clamp(p.Lens, MinLens, MaxLens) },
                Seconds = Math.Clamp(s.Seconds, MinSeconds, MaxSeconds), Strength = Math.Clamp(s.Strength, 0f, 1f),
            });
        }
        problem = null;
        return path;
    }
}
