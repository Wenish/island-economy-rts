using Godot;
using IslandEconomyRTS.Simulation.Content;

namespace IslandEconomyRTS.Client.World;

/// <summary>Light and colours of one moment of the day in clear weather (DD-117).</summary>
/// <param name="Light">Sun or moon.</param>
/// <param name="Ambient">Fill from the sky, the colour of the shadows.</param>
/// <param name="SkyNear">Sky towards the sun or moon as the sea shows it.</param>
/// <param name="SkyFar">Sky on the other side.</param>
/// <param name="Sky">How much of the sea is sky instead of water colour (0..1).</param>
/// <param name="Glint">Strokes of light on the sea below the sun or moon.</param>
/// <param name="Air">Tint of everything unlit in the air and on the water: smoke, gulls, wakes.</param>
/// <param name="Night">0 day, 1 night: windows and lanterns.</param>
public readonly record struct DayKey(float Hour, Color Light, float Energy, Color Ambient, float AmbientEnergy, float Shadow,
    Color SkyNear, Color SkyFar, float Sky, Color Glint, float GlintStrength, Color Air, float Night);

/// <summary>What full rain, fog or storm makes of the time of day (DD-117).</summary>
/// <param name="Light">Share of the sun or moon that gets through.</param>
/// <param name="Shadow">Share of the shadow strength that is left.</param>
/// <param name="Cloud">Colour of the overcast sky by day; it darkens with the time of day.</param>
/// <param name="Cover">How far the colours of light and sky turn into <paramref name="Cloud"/>.</param>
/// <param name="Ambient">Factor on the fill light.</param>
/// <param name="Sky">Added share of sky on the sea.</param>
/// <param name="Glint">Factor on the light strokes.</param>
/// <param name="Wind">Strength of the wind, 1 = the usual breeze.</param>
/// <param name="Sea">Roughness of the sea, 0 = calm.</param>
/// <param name="Lamps">Windows are lit even by day (0..1).</param>
public readonly record struct WeatherKey(float Light, float Shadow, Color Cloud, float Cover, float Ambient, float Sky, float Glint,
    float Saturation, float Wind, float Sea, float Lamps, float Fog);

/// <summary>Colours of the times of day and the weather (DD-117), the atmosphere part of <see cref="ArtStyle"/>. A class of its own, because
/// the order in which static fields of a class split over several files get their values is not defined.</summary>
public static class AirStyle
{
    // ---------------------------------------------------------------- times of day
    private static readonly Color MoonLight = new(0.560f, 0.690f, 1.000f), NightFill = new(0.300f, 0.420f, 0.800f);
    private static readonly Color NightSkyNear = new(0.185f, 0.300f, 0.580f), NightSkyFar = new(0.040f, 0.090f, 0.250f);
    private static readonly Color MoonGlint = new(0.830f, 0.900f, 1.000f), NightAir = new(0.330f, 0.420f, 0.640f);
    private static readonly Color DaySkyNear = new(0.700f, 0.840f, 0.930f), DaySkyFar = new(0.450f, 0.650f, 0.850f);
    private static readonly Color SunGlint = new(1.000f, 0.950f, 0.820f);

    /// <summary>The day in clear weather. 14:30 is the reference look of DD-088 and must keep its values.</summary>
    public static readonly DayKey[] Day =
    [
        new(0.0f, MoonLight, 0.60f, NightFill, 0.62f, 0.80f, NightSkyNear, NightSkyFar, 0.60f, MoonGlint, 0.50f, NightAir, 1f),
        new(4.4f, MoonLight, 0.50f, NightFill, 0.62f, 0.75f, NightSkyNear, NightSkyFar, 0.60f, MoonGlint, 0.38f, NightAir, 1f),
        new(5.2f, MoonLight, 0.00f, new(0.470f, 0.500f, 0.800f), 0.62f, 0.60f, new(0.720f, 0.500f, 0.620f), new(0.170f, 0.230f, 0.480f), 0.55f, MoonGlint, 0f, new(0.500f, 0.510f, 0.700f), 0.95f),
        new(6.3f, new(1.000f, 0.680f, 0.520f), 1.15f, new(0.700f, 0.650f, 0.880f), 0.60f, 0.80f, new(1.000f, 0.720f, 0.600f), new(0.520f, 0.560f, 0.800f), 0.48f, new(1.000f, 0.820f, 0.660f), 0.58f, new(0.960f, 0.840f, 0.840f), 0.35f),
        new(8.0f, new(1.000f, 0.860f, 0.690f), 1.22f, new(0.700f, 0.750f, 0.920f), 0.58f, 0.86f, new(0.950f, 0.860f, 0.780f), DaySkyFar, 0.12f, SunGlint, 0.22f, new(1.000f, 0.970f, 0.940f), 0f),
        new(10.0f, new(1.000f, 0.930f, 0.810f), 1.18f, ArtStyle.AmbientColor, ArtStyle.AmbientEnergy, 0.88f, DaySkyNear, DaySkyFar, 0f, SunGlint, 0f, Colors.White, 0f),
        new(12.0f, new(1.000f, 0.955f, 0.865f), 1.20f, new(0.690f, 0.770f, 0.915f), 0.57f, 0.88f, DaySkyNear, DaySkyFar, 0f, SunGlint, 0f, Colors.White, 0f),
        new(14.5f, ArtStyle.SunColor, ArtStyle.SunEnergy, ArtStyle.AmbientColor, ArtStyle.AmbientEnergy, 0.88f, DaySkyNear, DaySkyFar, 0f, SunGlint, 0f, Colors.White, 0f),
        new(15.8f, ArtStyle.SunColor, ArtStyle.SunEnergy, ArtStyle.AmbientColor, ArtStyle.AmbientEnergy, 0.88f, DaySkyNear, DaySkyFar, 0f, SunGlint, 0f, Colors.White, 0f),
        new(17.0f, new(1.000f, 0.850f, 0.610f), 1.40f, new(0.710f, 0.710f, 0.860f), 0.56f, 0.88f, new(1.000f, 0.840f, 0.600f), new(0.420f, 0.560f, 0.740f), 0.20f, new(1.000f, 0.880f, 0.620f), 0.34f, new(1.000f, 0.950f, 0.860f), 0f),
        new(18.1f, new(1.000f, 0.740f, 0.400f), 2.00f, new(0.720f, 0.640f, 0.800f), 0.60f, 0.86f, new(1.000f, 0.690f, 0.330f), new(0.200f, 0.370f, 0.600f), 0.34f, new(1.000f, 0.840f, 0.480f), 0.70f, new(1.000f, 0.860f, 0.700f), 0.10f),
        new(19.4f, new(1.000f, 0.540f, 0.350f), 2.05f, new(0.740f, 0.520f, 0.820f), 0.68f, 0.80f, new(1.000f, 0.500f, 0.360f), new(0.300f, 0.230f, 0.540f), 0.56f, new(1.000f, 0.720f, 0.460f), 0.68f, new(0.960f, 0.700f, 0.720f), 0.50f),
        new(20.4f, new(0.950f, 0.400f, 0.420f), 0.00f, new(0.520f, 0.420f, 0.800f), 0.66f, 0.60f, new(0.760f, 0.330f, 0.480f), new(0.160f, 0.150f, 0.400f), 0.62f, MoonGlint, 0f, new(0.560f, 0.460f, 0.680f), 0.95f),
        new(21.6f, MoonLight, 0.60f, NightFill, 0.62f, 0.80f, NightSkyNear, NightSkyFar, 0.60f, MoonGlint, 0.50f, NightAir, 1f),
    ];

    /// <summary>Where the light comes from: yaw as in <see cref="ArtStyle.SunRotation"/> and height above the horizon, in degrees. The evening sun
    /// stands ahead of the default view, so shadows get long and the sea catches the light. The moon takes over while the sun gives no light.</summary>
    public static readonly (float Hour, float Yaw, float Height)[]
        SunPath = [(5.2f, 95f, 10f), (6.3f, 80f, 17f), (8f, 48f, 34f), (10f, 18f, 47f), (12f, 4f, 54f), (14.5f, -8f, 50f), (15.8f, -20f, 45f), (17f, -50f, 37f), (18.1f, -92f, 28f), (19.4f, -112f, 19f), (20.4f, -122f, 12f)],
        MoonPath = [(20.4f, -122f, 40f), (24f, -128f, 48f), (29.2f, -138f, 42f)];

    // ---------------------------------------------------------------- lamps
    /// <summary>Lamps, windows and the light they throw. Candle orange, never white.</summary>
    public static readonly Color Lamp = new(1.000f, 0.680f, 0.330f);

    /// <summary>How brightly a building lights its surroundings at night (0..1).</summary>
    public static float LampLight(BuildingDefinition def) => def.Category switch
    {
        _ when def.IsSettlementCore || def.TrainsUnits => 0.85f,
        BuildingCategory.Residence => 0.80f,
        BuildingCategory.Public => 0.90f,
        BuildingCategory.Maritime or BuildingCategory.Storage => 0.60f,
        // Mines and workshops with a fire, farms only have a lantern at the door. Walls stay dark.
        BuildingCategory.Production => def.Harvest is null ? 0.60f : 0.35f,
        BuildingCategory.Military => def.Footprint.Width * def.Footprint.Height > 1 ? 0.60f : 0f,
        _ => 0f,
    };

    // ---------------------------------------------------------------- weather
    public static readonly Color Bolt = new(0.830f, 0.890f, 1.000f);
    /// <summary>Lightning lights the whole land for a moment, the shadows fade in it.</summary>
    public static readonly Color FlashFill = new(0.700f, 0.780f, 1.000f);

    public static readonly WeatherKey
        Rain = new(0.42f, 0.55f, new(0.560f, 0.620f, 0.700f), 0.72f, 1.10f, 0.34f, 0.00f, 0.84f, 1.5f, 0.30f, 0.40f, 0.12f),
        Fog = new(0.55f, 0.50f, new(0.760f, 0.800f, 0.870f), 0.60f, 1.14f, 0.30f, 0.40f, 0.86f, 0.6f, 0.00f, 0.35f, 1.00f),
        Storm = new(0.34f, 0.45f, new(0.250f, 0.350f, 0.480f), 0.86f, 1.05f, 0.24f, 0.00f, 0.84f, 3.2f, 1.00f, 0.85f, 0.08f);
}
