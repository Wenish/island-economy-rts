using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Diorama light: one warm sun with soft shadows, a cool sky fill and contact occlusion. No bloom or depth
/// of field. At night the same light is the moon, so there is only one shadow map (<see cref="Atmosphere"/>). Values: <see cref="ArtStyle"/>.</summary>
public static class WorldLight
{
    private static DirectionalLight3D? _sun;
    private static Godot.Environment? _environment;

    static WorldLight() => Core.GraphicsSettings.Changed += ApplyQuality;

    public static (WorldEnvironment Environment, DirectionalLight3D Sun) Create()
    {
        var env = _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = ArtStyle.WaterDeep,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = ArtStyle.AmbientColor,
            AmbientLightEnergy = ArtStyle.AmbientEnergy,
            // Linear keeps the palette as authored; the light sums to about 1 on sunlit faces.
            TonemapMode = Godot.Environment.ToneMapper.Linear,
            SsaoEnabled = true,
            SsaoRadius = ArtStyle.OcclusionRadius,
            SsaoIntensity = ArtStyle.OcclusionIntensity,
            SsaoPower = 1.4f,
            SsaoLightAffect = 0.12f,
        };
        _sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = ArtStyle.SunColor,
            LightEnergy = ArtStyle.SunEnergy,
            ShadowEnabled = true,
            // One orthogonal map fits an orthographic camera best; splits by depth would waste it.
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowFadeStart = 1f,
            ShadowBlur = 1.3f,
            ShadowNormalBias = 1.2f,
            ShadowBias = 0.04f,
            ShadowOpacity = 0.88f,
            RotationDegrees = ArtStyle.SunRotation,
        };
        FitShadows(26f, 30f);
        ApplyQuality();
        return (new WorldEnvironment { Environment = env }, _sun);
    }

    /// <summary>Direction from the world to the sun or moon. Without the steps of the lamp itself: the path of light on the sea glides.</summary>
    public static Vector3 ToLight { get; private set; } = Vector3.Up;

    /// <summary>Light and environment for this moment. The direction moves in steps of <paramref name="turnStep"/> degrees.</summary>
    public static void Show(in AirState air, float turnStep)
    {
        if (_environment is null || _sun is null || !GodotObject.IsInstanceValid(_sun)) return;
        var k = air.Key;
        var rotation = new Vector3(Mathf.Snapped(air.Pitch, turnStep), Mathf.Snapped(air.Yaw, turnStep), 0f);
        if (!_sun.RotationDegrees.IsEqualApprox(rotation)) _sun.RotationDegrees = rotation;
        ToLight = Basis.FromEuler(new Vector3(Mathf.DegToRad(air.Pitch), Mathf.DegToRad(air.Yaw), 0f)).Z;
        _sun.LightColor = k.Light;
        _sun.LightEnergy = k.Energy;
        _sun.ShadowOpacity = k.Shadow;
        _sun.Visible = k.Energy > 0.001f;
        _environment.AmbientLightColor = k.Ambient;
        _environment.AmbientLightEnergy = k.AmbientEnergy;
        var toned = Mathf.Abs(air.Saturation - 1f) > 0.004f;
        if (_environment.AdjustmentEnabled != toned) _environment.AdjustmentEnabled = toned;
        if (toned) _environment.AdjustmentSaturation = air.Saturation;
    }

    /// <summary>Soft glow around sun, lamps and lightning. Only the photo mode may ask for it (DD-170), 0 = off as everywhere else.</summary>
    public static void SetGlow(float strength)
    {
        if (_environment is null) return;
        _environment.GlowEnabled = strength > 0.01f;
        if (!_environment.GlowEnabled) return;
        _environment.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen;
        _environment.GlowIntensity = 0.55f * strength;
        _environment.GlowStrength = 1f;
        _environment.GlowBloom = 0.02f * strength;
        // Only what is brighter than sunlit plaster.
        _environment.GlowHdrThreshold = 0.92f;
        _environment.GlowHdrScale = 1.6f;
    }

    private static void ApplyQuality()
    {
        var o = Core.GraphicsSettings.Options;
        if (_environment is not null) _environment.SsaoEnabled = o.Occlusion != Core.GraphicsLevel.Off;
        if (_sun is not null && GodotObject.IsInstanceValid(_sun)) _sun.ShadowEnabled = o.Shadows != Core.GraphicsLevel.Off;
    }

    /// <summary>Shadows cover exactly the visible depth range of the camera.</summary>
    public static void FitShadows(float zoom, float cameraDistance)
    {
        if (_sun is null || !GodotObject.IsInstanceValid(_sun)) return;
        if (_sun.DirectionalShadowMode != DirectionalLight3D.ShadowMode.Orthogonal)
        {
            _sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal;
            (_sun.DirectionalShadowFadeStart, _sun.DirectionalShadowBlendSplits) = (1f, false);
        }
        var distance = cameraDistance + zoom * 0.45f + 6f;
        if (Mathf.Abs(_sun.DirectionalShadowMaxDistance - distance) > 0.5f) _sun.DirectionalShadowMaxDistance = distance;
    }

    /// <summary>Shadows for the photo camera (DD-170), which sees near and far things at once: four maps, sharp in front, until the haze takes over.</summary>
    public static void FitShadows(float height)
    {
        if (_sun is null || !GodotObject.IsInstanceValid(_sun)) return;
        if (_sun.DirectionalShadowMode != DirectionalLight3D.ShadowMode.Parallel4Splits)
        {
            _sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
            (_sun.DirectionalShadowFadeStart, _sun.DirectionalShadowBlendSplits) = (0.8f, true);
            (_sun.DirectionalShadowSplit1, _sun.DirectionalShadowSplit2, _sun.DirectionalShadowSplit3) = (0.08f, 0.22f, 0.5f);
        }
        // In steps: every change moves the edges of all shadows.
        var distance = Mathf.Ceil((110f + height * 2.2f) / 20f) * 20f;
        if (!Mathf.IsEqualApprox(_sun.DirectionalShadowMaxDistance, distance)) _sun.DirectionalShadowMaxDistance = distance;
    }
}
