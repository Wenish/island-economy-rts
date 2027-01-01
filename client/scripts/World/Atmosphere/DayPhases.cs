using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Everything the world shows of time and weather at one moment, ready for light, environment and shaders.</summary>
public struct AirState
{
    public DayKey Key;
    /// <summary>Rotation of the light in degrees (pitch, yaw).</summary>
    public float Pitch, Yaw;
    /// <summary>Bright side of the sky, in degrees like <see cref="Yaw"/>. Before dawn it wanders from the moon to the sunrise, while the light jumps.</summary>
    public float SkyYaw;
    /// <summary>Strength of the spell of rain alone, without the rain of a storm.</summary>
    public float RainSpell;
    public float Saturation, Wind, Sea, Rain, Fog, Storm, Cloud, Lamps;
    /// <summary>Shares of lit windows: people still awake, people already up (<see cref="AtmosphereSchedule.WindowsAt"/>).</summary>
    public Vector2 Windows;
}

/// <summary>Clear weather over the day: blends the keys of <see cref="AirStyle.Day"/>.</summary>
public static class DayPhases
{
    public static AirState At(float hour)
    {
        hour = Mathf.PosMod(hour, 24f);
        var keys = AirStyle.Day;
        var i = keys.Length - 1;
        while (i > 0 && keys[i].Hour > hour) i--;
        var a = keys[i];
        var b = keys[(i + 1) % keys.Length];
        var span = Mathf.PosMod(b.Hour - a.Hour, 24f);
        var t = Mathf.Clamp((hour - a.Hour) / span, 0f, 1f);
        t = t * t * (3f - 2f * t);
        var (yaw, height) = LightAt(hour);
        var dawn = Mathf.SmoothStep(2.5f, AirStyle.SunPath[0].Hour, hour);
        var sky = hour < AirStyle.SunPath[0].Hour ? Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(yaw), Mathf.DegToRad(AirStyle.SunPath[0].Yaw), dawn)) : yaw;
        // People go to bed: after midnight lanterns and doors give less light until the first ones get up.
        var late = Mathf.SmoothStep(23.5f, 26f, hour < 12f ? hour + 24f : hour) * (1f - Mathf.SmoothStep(28.5f, 29.5f, hour < 12f ? hour + 24f : hour));
        var key = Mix(a, b, t) with { Hour = hour };
        var (evening, morning) = AtmosphereSchedule.WindowsAt(hour);
        return new AirState { Windows = new Vector2(evening, morning), Lamps = key.Night * (1f - 0.42f * late), SkyYaw = sky, Key = key, Pitch = -height, Yaw = yaw, Saturation = 1f, Wind = 1f };
    }

    private static (float Yaw, float Height) LightAt(float hour)
    {
        var (sun, moon) = (AirStyle.SunPath, AirStyle.MoonPath);
        if (hour >= sun[0].Hour && hour <= sun[^1].Hour) return Along(sun, hour);
        return Along(moon, hour < sun[0].Hour ? hour + 24f : hour);
    }

    private static (float, float) Along((float Hour, float Yaw, float Height)[] path, float hour)
    {
        var i = 1;
        while (i < path.Length - 1 && path[i].Hour < hour) i++;
        var (a, b) = (path[i - 1], path[i]);
        var t = Mathf.Clamp((hour - a.Hour) / (b.Hour - a.Hour), 0f, 1f);
        return (Mathf.Lerp(a.Yaw, b.Yaw, t), Mathf.Lerp(a.Height, b.Height, t));
    }

    private static DayKey Mix(in DayKey a, in DayKey b, float t) => new(0, a.Light.Lerp(b.Light, t), Mathf.Lerp(a.Energy, b.Energy, t),
        a.Ambient.Lerp(b.Ambient, t), Mathf.Lerp(a.AmbientEnergy, b.AmbientEnergy, t), Mathf.Lerp(a.Shadow, b.Shadow, t),
        a.SkyNear.Lerp(b.SkyNear, t), a.SkyFar.Lerp(b.SkyFar, t), Mathf.Lerp(a.Sky, b.Sky, t),
        a.Glint.Lerp(b.Glint, t), Mathf.Lerp(a.GlintStrength, b.GlintStrength, t), a.Air.Lerp(b.Air, t), Mathf.Lerp(a.Night, b.Night, t));
}
