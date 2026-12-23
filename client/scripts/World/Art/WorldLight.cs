using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Diorama light: one warm sun with soft shadows, a cool sky fill and contact occlusion. No bloom, fog or depth
/// of field. Values: <see cref="ArtStyle"/>.</summary>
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
        var distance = cameraDistance + zoom * 0.45f + 6f;
        if (Mathf.Abs(_sun.DirectionalShadowMaxDistance - distance) > 0.5f) _sun.DirectionalShadowMaxDistance = distance;
    }
}
