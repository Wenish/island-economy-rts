using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Colours of the painted sky at one hour in clear weather (DD-170).</summary>
/// <param name="Haze">Air in the distance; fog takes its colour.</param>
/// <param name="Glow">Light around the sun or moon.</param>
/// <param name="Lit">Side of the heaped clouds towards the light, then their body and their shaded base.</param>
public readonly record struct SkyKey(float Hour, Color Zenith, Color Middle, Color Horizon, Color Haze, Color Glow, float GlowStrength,
    Color Lit, Color Body, Color Shade, float Stars);

/// <summary>A closed deck of clouds by day or by night: light edges, body, dark hollows, and the strip of sky below it.</summary>
public readonly record struct DeckKey(Color Lit, Color Body, Color Shade, Color Horizon);

/// <summary>Everything the sky shows at one moment, ready for the shaders.</summary>
public struct SkyState
{
    public Color Zenith, Middle, Horizon, Haze, Glow, Lit, Body, Shade, DeckLit, DeckBody, DeckShade;
    /// <summary>Shares from 0 to 1: closed deck, heaped clouds, thin veils, stars, the sun or moon itself.</summary>
    public float Deck, Heaps, Veils, Stars, Disc, GlowStrength, Moon;
    /// <summary>How fast the distance fades into <see cref="Haze"/>, per tile.</summary>
    public float HazeDensity;
    /// <summary>Visible height of the sun or moon in degrees. Lower than the lamp: shadows of a sun on the horizon would cover the whole land.</summary>
    public float Height;
}

/// <summary>Painted sky of the photo mode (DD-170): the part of <see cref="AirStyle"/> that only a flat view shows. The hours are the same, so
/// light and sky always belong together.</summary>
public static class SkyStyle
{
    private static readonly Color MoonGlow = new(0.420f, 0.640f, 0.980f);

    public static readonly SkyKey[] Day =
    [
        new(0.0f, new(0.005f, 0.095f, 0.290f), new(0.010f, 0.200f, 0.470f), new(0.110f, 0.430f, 0.720f), new(0.080f, 0.330f, 0.600f), MoonGlow, 0.35f, new(0.200f, 0.420f, 0.740f), new(0.055f, 0.265f, 0.545f), new(0.020f, 0.175f, 0.410f), 1f),
        new(4.0f, new(0.010f, 0.110f, 0.310f), new(0.030f, 0.220f, 0.480f), new(0.200f, 0.450f, 0.700f), new(0.120f, 0.330f, 0.580f), MoonGlow, 0.30f, new(0.200f, 0.400f, 0.700f), new(0.070f, 0.260f, 0.520f), new(0.030f, 0.175f, 0.400f), 0.9f),
        new(5.2f, new(0.120f, 0.240f, 0.540f), new(0.400f, 0.420f, 0.680f), new(0.960f, 0.640f, 0.560f), new(0.700f, 0.520f, 0.620f), new(1.000f, 0.640f, 0.460f), 0.55f, new(0.900f, 0.560f, 0.600f), new(0.520f, 0.430f, 0.660f), new(0.260f, 0.290f, 0.560f), 0.25f),
        new(6.3f, new(0.240f, 0.450f, 0.780f), new(0.640f, 0.650f, 0.830f), new(1.000f, 0.800f, 0.640f), new(0.900f, 0.780f, 0.760f), new(1.000f, 0.840f, 0.600f), 0.80f, new(1.000f, 0.840f, 0.740f), new(0.890f, 0.720f, 0.760f), new(0.600f, 0.570f, 0.780f), 0f),
        new(8.0f, new(0.070f, 0.460f, 0.820f), new(0.290f, 0.680f, 0.920f), new(0.800f, 0.900f, 0.920f), new(0.740f, 0.860f, 0.910f), new(1.000f, 0.940f, 0.780f), 0.50f, new(1.000f, 0.960f, 0.880f), new(0.840f, 0.870f, 0.930f), new(0.600f, 0.720f, 0.900f), 0f),
        new(12.0f, new(0.005f, 0.420f, 0.820f), new(0.090f, 0.600f, 0.930f), new(0.600f, 0.890f, 0.980f), new(0.560f, 0.820f, 0.940f), new(1.000f, 0.980f, 0.900f), 0.30f, new(0.990f, 0.980f, 0.940f), new(0.790f, 0.870f, 0.950f), new(0.540f, 0.730f, 0.930f), 0f),
        new(15.8f, new(0.020f, 0.430f, 0.820f), new(0.130f, 0.610f, 0.920f), new(0.680f, 0.890f, 0.950f), new(0.620f, 0.830f, 0.930f), new(1.000f, 0.960f, 0.820f), 0.35f, new(1.000f, 0.970f, 0.900f), new(0.820f, 0.860f, 0.930f), new(0.560f, 0.710f, 0.910f), 0f),
        new(18.1f, new(0.090f, 0.440f, 0.820f), new(0.480f, 0.640f, 0.820f), new(1.000f, 0.840f, 0.540f), new(0.930f, 0.800f, 0.680f), new(1.000f, 0.850f, 0.480f), 0.85f, new(1.000f, 0.890f, 0.660f), new(0.950f, 0.750f, 0.630f), new(0.660f, 0.590f, 0.760f), 0f),
        new(19.4f, new(0.240f, 0.250f, 0.590f), new(0.660f, 0.400f, 0.610f), new(1.000f, 0.600f, 0.320f), new(0.840f, 0.540f, 0.580f), new(1.000f, 0.720f, 0.240f), 1.00f, new(1.000f, 0.640f, 0.460f), new(0.860f, 0.460f, 0.580f), new(0.460f, 0.330f, 0.630f), 0.08f),
        new(20.4f, new(0.060f, 0.130f, 0.390f), new(0.260f, 0.250f, 0.560f), new(0.780f, 0.420f, 0.500f), new(0.420f, 0.330f, 0.560f), new(0.960f, 0.480f, 0.420f), 0.50f, new(0.620f, 0.380f, 0.620f), new(0.300f, 0.270f, 0.570f), new(0.140f, 0.180f, 0.440f), 0.55f),
        new(21.6f, new(0.005f, 0.100f, 0.300f), new(0.015f, 0.210f, 0.480f), new(0.120f, 0.440f, 0.730f), new(0.090f, 0.340f, 0.610f), MoonGlow, 0.35f, new(0.200f, 0.420f, 0.740f), new(0.055f, 0.265f, 0.545f), new(0.020f, 0.175f, 0.410f), 1f),
    ];

    /// <summary>Visible height of the sun and of the moon over the horizon, in degrees.</summary>
    public static readonly (float Hour, float Height)[]
        Sun = [(5.2f, -4f), (6.3f, 4f), (8f, 15f), (10f, 34f), (12f, 54f), (14.5f, 50f), (15.8f, 38f), (17f, 21f), (18.1f, 10f), (19.4f, 1.4f), (20.4f, -6f)],
        Moon = [(20.4f, 7f), (22f, 15f), (25f, 20f), (29.2f, 9f)];

    public static readonly DeckKey
        RainDay = new(new(0.700f, 0.770f, 0.800f), new(0.450f, 0.560f, 0.630f), new(0.310f, 0.430f, 0.520f), new(0.660f, 0.740f, 0.780f)),
        RainNight = new(new(0.180f, 0.370f, 0.500f), new(0.100f, 0.260f, 0.370f), new(0.065f, 0.190f, 0.285f), new(0.290f, 0.510f, 0.650f)),
        StormDay = new(new(0.520f, 0.690f, 0.740f), new(0.200f, 0.400f, 0.510f), new(0.095f, 0.265f, 0.370f), new(0.640f, 0.690f, 0.650f)),
        StormNight = new(new(0.300f, 0.350f, 0.680f), new(0.120f, 0.185f, 0.400f), new(0.060f, 0.100f, 0.260f), new(0.250f, 0.350f, 0.660f));

    /// <summary>Share of the distance that disappears with every tile: clear, rain, fog, storm.</summary>
    public const float ClearHaze = 0.0009f, RainHaze = 0.0045f, FogHaze = 0.0062f, StormHaze = 0.0032f;

    /// <summary>Fog by day is cool and bright; towards the evening it takes the colour of the hour.</summary>
    private static readonly Color DayFog = new(0.660f, 0.815f, 0.880f);

    public static SkyState At(float hour, in AirState air)
    {
        hour = Mathf.PosMod(hour, 24f);
        var i = Day.Length - 1;
        while (i > 0 && Day[i].Hour > hour) i--;
        var (a, b) = (Day[i], Day[(i + 1) % Day.Length]);
        var t = Mathf.Clamp((hour - a.Hour) / Mathf.PosMod(b.Hour - a.Hour, 24f), 0f, 1f);
        t = t * t * (3f - 2f * t);
        var sun = hour >= Sun[0].Hour && hour <= Sun[^1].Hour;
        var s = new SkyState
        {
            Zenith = a.Zenith.Lerp(b.Zenith, t), Middle = a.Middle.Lerp(b.Middle, t), Horizon = a.Horizon.Lerp(b.Horizon, t), Haze = a.Haze.Lerp(b.Haze, t),
            Glow = a.Glow.Lerp(b.Glow, t), GlowStrength = Mathf.Lerp(a.GlowStrength, b.GlowStrength, t),
            Lit = a.Lit.Lerp(b.Lit, t), Body = a.Body.Lerp(b.Body, t), Shade = a.Shade.Lerp(b.Shade, t), Stars = Mathf.Lerp(a.Stars, b.Stars, t),
            Heaps = 1f, Veils = 1f, Disc = 1f, Moon = sun ? 0f : 1f, HazeDensity = ClearHaze,
            Height = Along(sun ? Sun : Moon, sun || hour > Sun[0].Hour ? hour : hour + 24f),
        };
        // The moon comes up and goes down softly.
        if (!sun) s.Disc = Mathf.SmoothStep(20.4f, 21.4f, hour < 12f ? hour + 24f : hour) * (1f - Mathf.SmoothStep(28.2f, 29.1f, hour < 12f ? hour + 24f : hour));
        var night = air.Key.Night;
        Cover(ref s, Mix(RainDay, RainNight, night), air.RainSpell, 0.90f, RainHaze);
        if (air.Fog > 0f) s.Haze = s.Haze.Lerp(DayFog, 0.85f * air.Fog * Mathf.SmoothStep(6.0f, 7.0f, hour) * (1f - Mathf.SmoothStep(16.5f, 18.8f, hour)));
        Mist(ref s, air.Fog * (1f - air.RainSpell) * (1f - air.Storm));
        Cover(ref s, Mix(StormDay, StormNight, night), air.Storm, 1f, StormHaze);
        return s;
    }

    private static void Cover(ref SkyState s, in DeckKey deck, float amount, float closed, float haze)
    {
        if (amount <= 0f) return;
        // A hint of the hour stays in the clouds.
        var hint = s.Haze.Lightened(0.35f) * 1.15f;
        Color Tinted(Color c) => c.Lerp(c * hint, 0.30f);
        var horizon = Tinted(deck.Horizon);
        (s.DeckLit, s.DeckBody, s.DeckShade) = s.Deck <= 0f ? (Tinted(deck.Lit), Tinted(deck.Body), Tinted(deck.Shade))
            : (s.DeckLit.Lerp(Tinted(deck.Lit), amount), s.DeckBody.Lerp(Tinted(deck.Body), amount), s.DeckShade.Lerp(Tinted(deck.Shade), amount));
        s.Zenith = s.Zenith.Lerp(deck.Body, amount);
        s.Middle = s.Middle.Lerp(deck.Body.Lerp(horizon, 0.35f), amount);
        s.Horizon = s.Horizon.Lerp(horizon, amount);
        s.Haze = s.Haze.Lerp(deck.Body.Lerp(horizon, 0.60f), amount);
        s.Deck = Mathf.Max(s.Deck * (1f - amount), closed * amount);
        s.Heaps *= 1f - amount;
        s.Veils *= 1f - amount;
        s.Stars *= 1f - amount;
        s.Disc *= 1f - amount;
        s.GlowStrength *= 1f - 0.85f * amount;
        s.HazeDensity = Mathf.Lerp(s.HazeDensity, haze, amount);
    }

    private static void Mist(ref SkyState s, float amount)
    {
        if (amount <= 0f) return;
        s.Zenith = s.Zenith.Lerp(s.Haze.Lerp(s.Zenith, 0.35f) * 0.88f, 0.85f * amount);
        s.Middle = s.Middle.Lerp(s.Haze, 0.92f * amount);
        s.Horizon = s.Horizon.Lerp(s.Haze.Lightened(0.06f), amount);
        s.Heaps *= 1f - amount;
        s.Veils *= 1f - 0.9f * amount;
        s.Stars *= 1f - 0.85f * amount;
        s.Disc *= 1f - 0.25f * amount;
        s.HazeDensity = Mathf.Lerp(s.HazeDensity, FogHaze, amount);
    }

    private static DeckKey Mix(in DeckKey a, in DeckKey b, float t) => new(a.Lit.Lerp(b.Lit, t), a.Body.Lerp(b.Body, t), a.Shade.Lerp(b.Shade, t), a.Horizon.Lerp(b.Horizon, t));

    private static float Along((float Hour, float Height)[] path, float hour)
    {
        if (hour <= path[0].Hour) return path[0].Height;
        for (var i = 1; i < path.Length; i++)
        {
            if (hour > path[i].Hour) continue;
            var (a, b) = (path[i - 1], path[i]);
            return Mathf.Lerp(a.Height, b.Height, (hour - a.Hour) / (b.Hour - a.Hour));
        }
        return path[^1].Height;
    }
}
