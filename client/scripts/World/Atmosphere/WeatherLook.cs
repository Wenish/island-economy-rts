using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Lays the weather over a time of day (<see cref="WeatherKey"/>). Clouds take their brightness and part of their hue from
/// the sky, so rain at sunset stays violet and rain at night stays blue.</summary>
public static class WeatherLook
{
    public static AirState Over(AirState air, float rain, float fog, float storm)
    {
        air.RainSpell = rain;
        (air.Rain, air.Fog, air.Storm, air.Cloud) = (Mathf.Max(rain * 0.7f, storm), 0f, storm, Mathf.Max(rain * 0.45f, storm));
        Lay(ref air, AirStyle.Rain, rain);
        Lay(ref air, AirStyle.Fog, fog);
        Lay(ref air, AirStyle.Storm, storm);
        return air;
    }

    private static void Lay(ref AirState air, in WeatherKey w, float amount)
    {
        if (amount <= 0f) return;
        var k = air.Key;
        // Bright by day, dim at night, with a hint of the colour of the hour.
        var day = 1f - k.Night;
        var cloud = w.Cloud.Lerp(k.SkyNear, 0.30f * k.Sky + 0.10f);
        cloud *= Mathf.Lerp(0.40f, 1f, day);
        var cover = w.Cover * amount;
        var bright = k.Light.Lerp(Colors.White, 0.5f).Lerp(w.Cloud, 0.6f);
        air.Key = k with
        {
            Light = k.Light.Lerp(bright, cover * 0.7f),
            Energy = k.Energy * Mathf.Lerp(1f, w.Light, amount),
            Ambient = k.Ambient.Lerp(k.Ambient.Lerp(w.Cloud, 0.7f), cover * day),
            AmbientEnergy = k.AmbientEnergy * Mathf.Lerp(1f, w.Ambient, amount),
            Shadow = k.Shadow * Mathf.Lerp(1f, w.Shadow, amount),
            SkyNear = k.SkyNear.Lerp(cloud.Lightened(0.08f), cover),
            SkyFar = k.SkyFar.Lerp(cloud.Darkened(0.12f), cover),
            Sky = Mathf.Min(k.Sky + w.Sky * amount, 0.80f),
            GlintStrength = k.GlintStrength * Mathf.Lerp(1f, w.Glint, amount),
            Air = k.Air.Lerp(k.Air * w.Cloud.Lightened(0.35f), cover),
        };
        air.Saturation *= Mathf.Lerp(1f, w.Saturation, amount);
        air.Wind *= Mathf.Lerp(1f, w.Wind, amount);
        air.Sea = Mathf.Max(air.Sea, w.Sea * amount);
        air.Fog = Mathf.Max(air.Fog, w.Fog * amount);
        air.Lamps = Mathf.Max(air.Lamps, w.Lamps * amount);
        // By day people light a lamp in dark weather, at night they sleep through it.
        air.Windows.X = Mathf.Max(air.Windows.X, w.Lamps * amount * day);
    }
}
