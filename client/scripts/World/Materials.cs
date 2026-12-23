using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>Shared materials (created once, reused by all meshes and MultiMeshes). World objects use
/// <see cref="Painted"/>; colours and values come from <see cref="ArtStyle"/>.</summary>
public static class Materials
{
    private static readonly Dictionary<string, ShaderMaterial> Accent = new(StringComparer.Ordinal);
    private static ShaderMaterial? _painted, _accentDefault;
    private static StandardMaterial3D? _overlay, _overlayNoDepth, _ghostValid, _ghostInvalid, _scaffold;

    /// <summary>Hand-painted material of every world object built with <see cref="MeshKit"/>.</summary>
    public static ShaderMaterial Painted => _painted ??= ArtStyle.NewMaterial("painted");

    private static ShaderMaterial? _wake, _smoke;

    /// <summary>Foam trail of a moving ship; the instance parameter "strength" (0..1) follows its speed.</summary>
    public static ShaderMaterial Wake => _wake ??= ArtStyle.NewMaterial("wake");

    /// <summary>Rising puffs; instance custom data = phase, size, darkness.</summary>
    public static ShaderMaterial Smoke => _smoke ??= ArtStyle.NewMaterial("smoke");

    /// <summary>Accent surface without an owner (white cloth).</summary>
    public static ShaderMaterial AccentDefault => _accentDefault ??= ArtStyle.NewMaterial("painted");

    /// <summary>Unshaded transparent vertex-colour material for grid, tiles and borders.</summary>
    public static StandardMaterial3D Overlay => _overlay ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        RenderPriority = 2,
    };

    /// <summary>Like <see cref="Overlay"/> but drawn on top of everything (range rings, cursor marks).</summary>
    public static StandardMaterial3D OverlayOnTop => _overlayNoDepth ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        NoDepthTest = true,
        RenderPriority = 3,
    };

    public static StandardMaterial3D GhostValid => _ghostValid ??= Ghost(Palette.GhostValid);
    public static StandardMaterial3D GhostInvalid => _ghostInvalid ??= Ghost(Palette.GhostInvalid);

    /// <summary>Buildings under construction: pale and slightly transparent.</summary>
    public static StandardMaterial3D Scaffold => _scaffold ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        AlbedoColor = new Color(1.0f, 0.93f, 0.8f, 0.7f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        Roughness = 1f,
    };

    /// <summary>Player-coloured accent (flags, sails, awnings).</summary>
    public static ShaderMaterial ForPlayerColor(string hex)
    {
        if (Accent.TryGetValue(hex, out var m)) return m;
        m = ArtStyle.NewMaterial("painted");
        m.SetShaderParameter("tint", Palette.FromHex(hex));
        Accent[hex] = m;
        return m;
    }

    private static StandardMaterial3D Ghost(Color c) => new()
    {
        AlbedoColor = c,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
        Roughness = 1f,
        RenderPriority = 1,
    };
}
