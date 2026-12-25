using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Build;

/// <summary>Visuals of the build tool: tinted footprint tiles (one ImmediateMesh), pooled ghost buildings and
/// a range ring. Rebuilt only when the preview changes, not every frame.</summary>
public sealed partial class PreviewRenderer : Node3D
{
    private const float Lift = 0.045f;
    private const float Inset = 0.05f;

    private TerrainHeights _heights = null!;
    private MeshInstance3D _tiles = null!, _ring = null!, _coverage = null!;
    private ImmediateMesh _tileMesh = null!, _ringMesh = null!;
    private readonly List<MeshInstance3D> _ghosts = new();
    /// <summary>DD-099: houses the building being placed would serve.</summary>
    public ReachMarks Reach { get; private set; } = null!;
    private int _ghostCount;
    private bool _tilesOpen;

    public void Initialize(TerrainHeights heights)
    {
        _heights = heights;
        _tileMesh = new ImmediateMesh();
        _ringMesh = new ImmediateMesh();
        _tiles = new MeshInstance3D { Name = "PreviewTiles", Mesh = _tileMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _ring = new MeshInstance3D { Name = "RangeRing", Mesh = _ringMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _coverage = new MeshInstance3D
        {
            Name = "CoverageOverlay",
            MaterialOverride = Materials.Overlay,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_coverage);
        AddChild(_tiles);
        AddChild(_ring);
        Reach = new ReachMarks { Name = "ReachMarks" };
        AddChild(Reach);
        Reach.Initialize(heights);
    }

    public void Begin()
    {
        _tileMesh.ClearSurfaces();
        _ringMesh.ClearSurfaces();
        _coverage.Mesh = null;
        _coverage.Visible = false;
        Reach.Clear();
        _tilesOpen = false;
        _ghostCount = 0;
    }

    public void Coverage(ArrayMesh? mesh)
    {
        _coverage.Mesh = mesh;
        _coverage.Visible = mesh != null;
    }

    public void Tile(TilePos p, Color color)
    {
        if (!_heights.Map.InBounds(p)) return;
        if (!_tilesOpen)
        {
            _tileMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Materials.Overlay);
            _tilesOpen = true;
        }
        float x0 = p.X + Inset, x1 = p.X + 1 - Inset, z0 = p.Y + Inset, z1 = p.Y + 1 - Inset;
        var a = new Vector3(x0, _heights.Corner(p.X, p.Y) + Lift, z0);
        var b = new Vector3(x1, _heights.Corner(p.X + 1, p.Y) + Lift, z0);
        var c = new Vector3(x1, _heights.Corner(p.X + 1, p.Y + 1) + Lift, z1);
        var d = new Vector3(x0, _heights.Corner(p.X, p.Y + 1) + Lift, z1);
        _tileMesh.SurfaceSetColor(color); _tileMesh.SurfaceAddVertex(a);
        _tileMesh.SurfaceSetColor(color); _tileMesh.SurfaceAddVertex(b);
        // Split the same diagonal as the terrain so the highlight follows steep mountain faces.
        var even = ((p.X + p.Y) & 1) == 0;
        _tileMesh.SurfaceSetColor(color); _tileMesh.SurfaceAddVertex(even ? c : d);
        _tileMesh.SurfaceSetColor(color); _tileMesh.SurfaceAddVertex(even ? a : b);
        _tileMesh.SurfaceSetColor(color); _tileMesh.SurfaceAddVertex(c);
        _tileMesh.SurfaceSetColor(color); _tileMesh.SurfaceAddVertex(d);
    }

    /// <summary>DD-130: a suggested area that stands out on every ground: dark tiles with a brass rim.</summary>
    public void SuggestArea(TilePos origin, int w, int h)
    {
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = origin.Offset(x, y);
            Quad(p, 0, 0, 1, 1, SuggestGround, 0);
            if (y == 0) Quad(p, 0, 0, 1, Rim, Suggested, RimLift);
            if (y == h - 1) Quad(p, 0, 1 - Rim, 1, 1, Suggested, RimLift);
            if (x == 0) Quad(p, 0, 0, Rim, 1, Suggested, RimLift);
            if (x == w - 1) Quad(p, 1 - Rim, 0, 1, 1, Suggested, RimLift);
        }
    }

    /// <summary>DD-130: one tile of a suggested road, a brass stone on dark ground.</summary>
    public void SuggestRoad(TilePos p)
    {
        Quad(p, 0, 0, 1, 1, SuggestGround, 0);
        Quad(p, 0.2f, 0.2f, 0.8f, 0.8f, Suggested, RimLift);
    }

    private const float Rim = 0.12f, RimLift = 0.02f;

    /// <summary>Part of a tile (0..1 on both axes) laid on the ground.</summary>
    private void Quad(TilePos p, float x0, float z0, float x1, float z1, Color color, float lift)
    {
        if (!_heights.Map.InBounds(p)) return;
        if (!_tilesOpen)
        {
            _tileMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Materials.Overlay);
            _tilesOpen = true;
        }
        float nw = _heights.Corner(p.X, p.Y), ne = _heights.Corner(p.X + 1, p.Y), sw = _heights.Corner(p.X, p.Y + 1), se = _heights.Corner(p.X + 1, p.Y + 1);
        Vector3 At(float x, float z) => new(p.X + x, Mathf.Lerp(Mathf.Lerp(nw, ne, x), Mathf.Lerp(sw, se, x), z) + Lift + lift, p.Y + z);
        Span<Vector3> corners = [At(x0, z0), At(x1, z0), At(x1, z1), At(x0, z0), At(x1, z1), At(x0, z1)];
        foreach (var corner in corners)
        {
            _tileMesh.SurfaceSetColor(color);
            _tileMesh.SurfaceAddVertex(corner);
        }
    }

    public void Ghost(Mesh mesh, Transform3D transform, bool valid, bool inRock = false) =>
        Ghost(mesh, transform, inRock ? Materials.GhostInRock(valid) : valid ? Materials.GhostValid : Materials.GhostInvalid);

    public void Ghost(Mesh mesh, Transform3D transform, Material material)
    {
        if (_ghostCount == _ghosts.Count)
        {
            var g = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(g);
            _ghosts.Add(g);
        }
        var ghost = _ghosts[_ghostCount++];
        ghost.Mesh = mesh;
        ghost.Transform = transform;
        ghost.MaterialOverride = material;
        ghost.Visible = true;
    }

    /// <summary>Circle on the ground (territory, service or resource range).</summary>
    public void Ring(Vector2 center, float radius, Color color)
    {
        const int segments = 72;
        _ringMesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip, Materials.OverlayOnTop);
        for (var i = 0; i <= segments; i++)
        {
            var a = Mathf.Tau * i / segments;
            var x = center.X + Mathf.Cos(a) * radius;
            var z = center.Y + Mathf.Sin(a) * radius;
            _ringMesh.SurfaceSetColor(color);
            _ringMesh.SurfaceAddVertex(new Vector3(x, TerrainHeights.LandLevel + 0.06f, z));
        }
        _ringMesh.SurfaceEnd();
    }

    public void End()
    {
        if (_tilesOpen) _tileMesh.SurfaceEnd();
        _tilesOpen = false;
        for (var i = _ghostCount; i < _ghosts.Count; i++) _ghosts[i].Visible = false;
    }

    public void Clear()
    {
        Begin();
        End();
    }

    /// <summary>H03 footprint colours: green fits, red blocked tile, amber placement rule broken (beach, river,
    /// mountain edge, coast, fertility, cost). Built from the UI tokens so the world matches the HUD.</summary>
    public static readonly Color Fits = new(UiTokens.Success, 0.55f);
    public static readonly Color Blocked = new(UiTokens.Danger, 0.62f);
    public static readonly Color RuleBroken = new(UiTokens.Warning, 0.58f);
    public static readonly Color Existing = new(UiTokens.Warning, 0.35f);
    /// <summary>DD-130: site and road the beginner guide suggests.</summary>
    private static readonly Color Suggested = new(UiTokens.BrassHover, 0.95f);
    private static readonly Color SuggestGround = new(UiTokens.OnBrass, 0.55f);
    public static readonly Color Demolish = new(UiTokens.Danger, 0.68f);

    /// <summary>Tile statuses that break a placement rule (amber) instead of blocking the tile (red).</summary>
    public static bool IsRuleTile(PlacementTileStatus status) =>
        status is PlacementTileStatus.BeachReserved or PlacementTileStatus.NeedsStraightRiver
            or PlacementTileStatus.QuayNeedsBeach or PlacementTileStatus.BridgeNeedsRiver or PlacementTileStatus.UnsuitableTerrain;

    /// <summary>Colour of one previewed tile: valid tiles are green, or amber when the footprint breaks a rule.</summary>
    public static Color TileColor(PlacementTileStatus status, bool itemValid) =>
        status is PlacementTileStatus.Valid or PlacementTileStatus.ExistingRoad ? (itemValid ? Fits : RuleBroken)
        : IsRuleTile(status) ? RuleBroken : Blocked;

    public static Color TileColor(bool tileValid, bool itemValid) =>
        !tileValid ? Blocked : itemValid ? Fits : RuleBroken;
}
