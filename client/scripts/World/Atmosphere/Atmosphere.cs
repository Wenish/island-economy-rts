using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;

namespace IslandEconomyRTS.Client.World;

/// <summary>Time of day and weather of the running match (DD-117), two separate systems laid over each other. The schedule follows the
/// game time (<see cref="AtmosphereSchedule"/>); the debug panel and <c>--atmosphere</c> can take over either of them for this
/// view only. Presentation only: sets the light, the environment and the shader globals <c>air_*</c> (project.godot).</summary>
public sealed partial class Atmosphere : Node3D
{
    public sealed record Preset(string Name, float Hour, Weather Weather);

    public static readonly (string Id, string Name, float Hour)[] Times =
        [("dawn", "Dawn", 6.3f), ("noon", "Noon", 12f), ("afternoon", "Afternoon", AtmosphereSchedule.AfternoonHour), ("golden", "Golden hour", 18.1f), ("sunset", "Sunset", 19.4f), ("night", "Night", 23f)];

    public static readonly Preset[] Presets =
    [
        new("Clear noon", 12f, Weather.Clear), new("Golden hour", 18.1f, Weather.Clear), new("Sunset", 19.4f, Weather.Clear),
        new("Clear night", 23f, Weather.Clear), new("Rainy night", 23f, Weather.Rain), new("Morning fog", 7f, Weather.Fog),
        new("Foggy sunset", 19.2f, Weather.Fog), new("Storm", 14.5f, Weather.Storm), new("Night storm", 23f, Weather.Storm),
    ];

    /// <summary>Weather changes take at least this long in real time, also at the highest game speed.</summary>
    private const float FadeSeconds = 12f;
    /// <summary>The ground stays wet for a while after the rain.</summary>
    private const float SoakSeconds = 10f, DrySeconds = 70f;
    /// <summary>The light turns in small steps, about one pixel of a long evening shadow up close: larger ones jump, and a shadow map that
    /// moves in every frame would crawl along the edges.</summary>
    private const float TurnStep = 0.05f;

    /// <summary>Wind and waves jump once when their clocks start over, so that comes late. Longer, and the rounding of floats makes them
    /// stutter. The same as <c>time_rollover_secs</c> in project.godot.</summary>
    private const double ClockSeconds = 4 * 3600;

    private SimDriver _driver = null!;
    private CameraRig _camera = null!;
    private float _rain, _fog, _storm, _wet;
    private double _windTime, _seaTime, _manualMinutes;
    private bool _snap = true;
    private LightMap _lights = null!;
    private readonly WeatherEffects _effects = new() { Name = "WeatherEffects" };
    public WeatherEffects Effects => _effects;

    /// <summary>What the world shows right now.</summary>
    public AirState Air { get; private set; } = DayPhases.At(AtmosphereSchedule.AfternoonHour);
    public float Hour { get; private set; } = AtmosphereSchedule.AfternoonHour;
    public Weather Weather { get; private set; }
    public float Strength { get; private set; }
    public float Wet => _wet;

    // ---------------------------------------------------------------- overrides (debug panel, pictures)

    /// <summary>The time of day is chosen by hand instead of following the match.</summary>
    public bool ManualTime { get; private set; }
    /// <summary>Speed of the chosen time: 0 stands still, 1 = a day in 40 minutes of real time.</summary>
    public float ManualSpeed { get; set; }
    public Weather? ManualWeather { get; private set; }
    public float ManualStrength { get; private set; } = 1f;

    public void SetTime(float hour)
    {
        ManualTime = true;
        _manualMinutes = AtmosphereSchedule.MinuteOf(Mathf.PosMod(hour, 24f)) - AtmosphereSchedule.MinuteOf(AtmosphereSchedule.StartHour);
    }

    public void SetWeather(Weather kind, float strength = 1f)
    {
        (ManualWeather, ManualStrength, _snap) = (kind, Mathf.Clamp(strength, 0f, 1f), true);
    }

    public void Show(Preset preset)
    {
        SetTime(preset.Hour);
        SetWeather(preset.Weather);
    }

    /// <summary>Whether fishing boats stay at the landing (DD-153). <paramref name="night"/> and <paramref name="storm"/> come from the schedule
    /// of the match. The settings of the player do not count, so everybody sees the same; only time and weather chosen by hand do.</summary>
    public bool KeepsBoatsIn(bool night, bool storm) =>
        (ManualTime ? AtmosphereSchedule.IsNight(Hour) : night) || (ManualWeather is { } kind ? kind == Weather.Storm && ManualStrength > 0f : storm);

    /// <summary>What the residents in the streets go by (DD-165): the clock of the match, whatever the settings of the player say. Only time and
    /// weather chosen by hand take over.</summary>
    public StreetMood StreetMood(StreetMood match) => new(
        ManualTime ? Math.Round(Hour * 2) / 2 : match.Hour, ManualWeather is { } kind ? kind is Weather.Rain or Weather.Storm && ManualStrength > 0f : match.Wet);

    /// <summary>One lightning right now, in any weather.</summary>
    public void Strike() => _strike = true;
    private bool _strike;

    /// <summary>Back to the schedule of the match and the settings of the player.</summary>
    public void Automatic()
    {
        (ManualTime, ManualWeather, ManualSpeed, _snap) = (false, null, 0f, true);
    }

    /// <summary>"sunset", "sunset,fog", "19.2,rain,0.6"; "auto" follows the match even in automated runs.</summary>
    public static bool TryParse(string text, out float hour, out Weather weather, out float strength)
    {
        (hour, weather, strength) = (AtmosphereSchedule.AfternoonHour, Weather.Clear, 1f);
        var ok = true;
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select((value, i) => (value, i)))
        {
            var time = Array.FindIndex(Times, t => t.Id.Equals(part.value, StringComparison.OrdinalIgnoreCase));
            var number = float.TryParse(part.value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n);
            if (time >= 0) hour = Times[time].Hour;
            else if (number && part.i == 0) hour = n;
            else if (number) strength = n;
            else if (Enum.TryParse<Weather>(part.value, true, out var w)) weather = w;
            else if (part.value != "strike") ok = false;
        }
        return ok;
    }

    // ---------------------------------------------------------------- per frame

    public void Initialize(SimDriver driver, CameraRig camera)
    {
        (_driver, _camera) = (driver, camera);
        AirNoise.Publish();
        _lights = new LightMap(driver);
        AddChild(_effects);
        Set("air_lamp_colour", Linear(AirStyle.Lamp));
        if (LaunchOptions.Atmosphere is { } wanted && wanted != "auto")
        {
            if (!TryParse(wanted, out var hour, out var weather, out var strength)) GD.PushWarning($"ATMOSPHERE: unknown value in '{wanted}'");
            SetTime(hour);
            SetWeather(weather, strength);
            _effects.Hold = wanted.EndsWith(",strike", StringComparison.Ordinal);
        }
        else if (LaunchOptions.Atmosphere is null && (LaunchOptions.Automated || LaunchOptions.ArtLab is not null))
        {
            // Pictures and measurements stay comparable.
            SetTime(AtmosphereSchedule.AfternoonHour);
            SetWeather(Weather.Clear);
        }
        ProcessPriority = 100; // after the camera
        Step(0f);
    }

    public override void _Process(double delta) { var t = FrameProfile.Now(); Step((float)delta); FrameProfile.Add("Atmosphere", t); }

    private void Step(float delta)
    {
        if (_driver?.Sim is not { } sim) return;
        if (ManualTime) _manualMinutes += delta / 60.0 * ManualSpeed;
        var alpha = sim.IsPaused ? 0 : _driver.InterpolationAlpha;
        var minutes = AtmosphereSchedule.MinutesAt(Math.Max(0, sim.CurrentTick - 1 + alpha));
        Hour = ManualTime ? AtmosphereSchedule.HourAt(_manualMinutes) : AppSettings.DayNightCycle ? AtmosphereSchedule.HourAt(minutes) : AtmosphereSchedule.AfternoonHour;
        (Weather, Strength) = ManualWeather is { } kind ? (kind, kind == Weather.Clear ? 0f : ManualStrength)
            : AppSettings.WeatherEffects ? AtmosphereSchedule.WeatherAt(sim.State.Match.Seed, minutes) : (Weather.Clear, 0f);

        var step = _snap ? 1f : delta / FadeSeconds;
        _rain = Mathf.MoveToward(_rain, Weather == Weather.Rain ? Strength : 0f, step);
        _fog = Mathf.MoveToward(_fog, Weather == Weather.Fog ? Strength : 0f, step);
        _storm = Mathf.MoveToward(_storm, Weather == Weather.Storm ? Strength : 0f, step);
        var soaked = Mathf.Min(1f, Mathf.Max(_rain, _storm) * 1.4f);
        _wet = _snap ? soaked : Mathf.MoveToward(_wet, soaked, delta / (soaked > _wet ? SoakSeconds : DrySeconds));
        _snap = false;

        var air = WeatherLook.Over(DayPhases.At(Hour), _rain, _fog, _storm);
        _effects.Show(air, delta, _strike, _camera.Focus, _camera.YawRadians, _camera.Zoom);
        _strike = false;
        if (_effects.Flash is var flash and > 0f)
        {
            var k = air.Key;
            air.Key = k with { Ambient = k.Ambient.Lerp(AirStyle.FlashFill, flash), AmbientEnergy = k.AmbientEnergy + 0.45f * flash };
        }
        Air = air;
        if (!LaunchOptions.Freeze)
        {
            _windTime = (_windTime + delta * Mathf.Lerp(1f, air.Wind, 0.45f)) % ClockSeconds;
            _seaTime = (_seaTime + delta * (1f + air.Sea * 1.1f)) % ClockSeconds;
        }
        WorldLight.Show(air, TurnStep);
        Publish(air);
        _lights.Update(delta, air.Lamps > 0.01f);
    }

    private void Publish(in AirState air)
    {
        var k = air.Key;
        var toLight = WorldLight.ToLight;
        Set("air_night", k.Night);
        Materials.Dark = k.Night;
        Set("air_lamps", air.Lamps);
        Set("air_windows", air.Windows);
        Set("air_wet", _wet);
        Set("air_flash", _effects.Flash);
        Set("air_rain", air.Rain);
        Set("air_sea", air.Sea);
        Set("air_wind", air.Wind);
        Set("air_wind_time", (float)_windTime);
        Set("air_sea_time", (float)_seaTime);
        Set("air_tint", Linear(k.Air));
        Set("air_sky_near", Linear(k.SkyNear));
        Set("air_sky_far", Linear(k.SkyFar));
        Set("air_sky", k.Sky);
        var glint = Linear(k.Glint);
        Set("air_glint", new Vector4(glint.X, glint.Y, glint.Z, k.GlintStrength));
        Set("air_to_light", toLight);
        var sky = Mathf.DegToRad(air.SkyYaw);
        Set("air_sky_dir", new Vector2(Mathf.Sin(sky), Mathf.Cos(sky)));
        var focus = _camera.Focus;
        Set("air_view", new Vector4(focus.X, focus.Z, _camera.YawRadians, _camera.Zoom));
    }

    private static Vector3 Linear(Color c)
    {
        var l = c.SrgbToLinear();
        return new Vector3(l.R, l.G, l.B);
    }

    private static readonly Dictionary<string, (StringName Name, Variant Last)> Sent = new(StringComparer.Ordinal);

    /// <summary>Only changes go to the renderer.</summary>
    private static void Set(string name, Variant value)
    {
        if (Sent.TryGetValue(name, out var sent) && sent.Last.Equals(value)) return;
        sent.Name ??= name;
        Sent[name] = (sent.Name, value);
        RenderingServer.GlobalShaderParameterSet(sent.Name, value);
    }

    public override void _ExitTree()
    {
        // Menus and previews show things in the reference light.
        (_rain, _fog, _storm, _wet) = (0, 0, 0, 0);
        Publish(DayPhases.At(AtmosphereSchedule.AfternoonHour));
        RegionLook.Clear();
    }
}
