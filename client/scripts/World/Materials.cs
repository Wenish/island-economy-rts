using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>Shared materials (created once, reused by all meshes and MultiMeshes).</summary>
public static class Materials
{
    private static readonly Dictionary<string, StandardMaterial3D> Accent = new(StringComparer.Ordinal);
    private static StandardMaterial3D? _vertexLit, _overlay, _overlayNoDepth, _ghostValid, _ghostInvalid, _scaffold;

    /// <summary>Lit material using vertex colours (terrain, buildings, trees).</summary>
    public static StandardMaterial3D VertexLit => _vertexLit ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        Roughness = 0.9f,
    };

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
    public static StandardMaterial3D ForPlayerColor(string hex)
    {
        if (Accent.TryGetValue(hex, out var m)) return m;
        m = new StandardMaterial3D { AlbedoColor = Palette.FromHex(hex), Roughness = 0.8f };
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
