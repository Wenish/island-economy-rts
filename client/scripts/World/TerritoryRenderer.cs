using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>Territory border lines (player colour strips on the inner side of border edges) plus the subtle
/// build-mode grid overlay. Both rebuilt only when the grid version changes; the borders additionally only when the
/// territory array or a settlement's owner colour changed (DD-019 WP-4: ~40 ms per road/building on 1000×1000).</summary>
public sealed partial class TerritoryRenderer : Node3D
{
    public enum GridMode
    {
        Off,
        /// <summary>Grid on the local player's territory (building, roads, demolish).</summary>
        OwnTerritory,
        /// <summary>Grid on unclaimed land of settleable islands (founding a settlement).</summary>
        Unclaimed,
    }

    private const float StripWidth = 0.13f;
    private const float Lift = 0.05f;

    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private int _localPlayer;
    private MeshInstance3D _borders = null!, _grid = null!;
    private int _version = -1, _shape;
    private int[] _builtTerritory = [];
    private int _builtOwners;
    private Task<(List<Vector3>, List<Color>)>? _building;
    private int _gridVersion = -1;
    private GridMode _gridMode = GridMode.Off;
    private GridMode _builtGridMode = GridMode.Off;
    private int _gridIsland = -1;
    private int _builtGridIsland = -1;
    private readonly List<int> _islands = [];

    public void Initialize(SimDriver driver, TerrainHeights heights, int localPlayer)
    {
        _driver = driver;
        _heights = heights;
        _localPlayer = localPlayer;
        _borders = new MeshInstance3D { Name = "Borders", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _grid = new MeshInstance3D { Name = "GridOverlay", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_borders);
        AddChild(_grid);
    }

    public void SetGridMode(GridMode mode)
    {
        _gridMode = mode;
        _grid.Visible = mode != GridMode.Off;
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Territory", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        UpdateBorders();
        if (_gridMode != GridMode.Off && (_gridVersion != _driver.LayoutVersion || _builtGridMode != _gridMode
                || (_gridMode == GridMode.Unclaimed && _builtGridIsland != _gridIsland))) RebuildGrid();
    }

    private int OwnerSignature()
    {
        var h = new HashCode();
        foreach (var (id, settlement) in _sim.State.Settlements)
        {
            h.Add(id);
            h.Add(_sim.State.Players.TryGetValue(settlement.OwnerId, out var p) ? p.Color : null);
        }
        return h.ToHashCode();
    }

    /// <summary>The lines of a large map take up to 20 ms, in the same frame in which the match hands over the land. They are
    /// computed in the background from a copy of the territory; the old lines stay for those few frames.</summary>
    private void UpdateBorders()
    {
        if (_building is not null)
        {
            if (!_building.IsCompleted) return;
            Show(_building.GetAwaiter().GetResult());
            _building = null;
        }
        if (_driver.LayoutVersion == _version && _heights.Mountains.Version == _shape) return;
        var started = ClientProfile.Now();
        _version = _driver.LayoutVersion;
        // The line lies on the rock, which a new mine changes.
        var reshaped = _shape != _heights.Mountains.Version;
        _shape = _heights.Mountains.Version;
        var territory = _sim.State.TerritorySettlement;
        var owners = OwnerSignature();
        if (reshaped || owners != _builtOwners || !territory.AsSpan().SequenceEqual(_builtTerritory))
        {
            var first = _builtTerritory.Length == 0;
            if (first) _builtTerritory = new int[territory.Length];
            territory.CopyTo(_builtTerritory, 0);
            _builtOwners = owners;
            var colors = new Dictionary<int, Color>();
            foreach (var (id, settlement) in _sim.State.Settlements)
                colors[id] = Palette.FromHex(_sim.State.Players.TryGetValue(settlement.OwnerId, out var p) ? p.Color : null) with { A = 0.9f };
            if (first) Show(BuildBorders(colors));
            else _building = Task.Run(() => BuildBorders(colors));
        }
        ClientProfile.Add("territory borders", started);
    }

    private void Show((List<Vector3> Points, List<Color> Colors) lines)
    {
        _borders.Mesh = null;
        if (lines.Points.Count == 0) return;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(lines.Points);
        arrays[(int)Mesh.ArrayType.Color] = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(lines.Colors);
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _borders.Mesh = mesh;
        _borders.MaterialOverride = Materials.Overlay;
    }

    /// <summary>Reads only the copied territory and the ground heights.</summary>
    private (List<Vector3>, List<Color>) BuildBorders(Dictionary<int, Color> colors)
    {
        var (points, tints) = (new List<Vector3>(), new List<Color>());
        var (width, height) = (_heights.Map.Width, _heights.Map.Height);
        int At(int x, int y) => (uint)x < (uint)width && (uint)y < (uint)height ? _builtTerritory[y * width + x] : 0;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var s = _builtTerritory[y * width + x];
            if (s == 0 || !colors.TryGetValue(s, out var color)) continue; // most of a large map is unclaimed
            if (At(x, y - 1) != s) Strip(x, y, x + 1, y, 0, 1, color);
            if (At(x, y + 1) != s) Strip(x, y + 1, x + 1, y + 1, 0, -1, color);
            if (At(x - 1, y) != s) Strip(x, y, x, y + 1, 1, 0, color);
            if (At(x + 1, y) != s) Strip(x + 1, y, x + 1, y + 1, -1, 0, color);
        }
        return (points, tints);

        // Quad along the edge (x0,y0)-(x1,y1), extruded StripWidth towards (ix,iy) (into the tile).
        void Strip(int x0, int y0, int x1, int y1, int ix, int iy, Color color)
        {
            var a = new Vector3(x0, CornerTop(x0, y0) + Lift, y0);
            var b = new Vector3(x1, CornerTop(x1, y1) + Lift, y1);
            var off = new Vector3(ix * StripWidth, 0, iy * StripWidth);
            var inner = color with { A = 0.25f };
            points.AddRange([a, b, b + off, a, b + off, a + off]);
            tints.AddRange([color, color, inner, color, inner, inner]);
        }
    }

    /// <summary>Corners on the coast and in rivers lie under water; lines stay visible above it.</summary>
    private float CornerTop(int x, int y) => _heights.CornerTop(x, y);

    /// <summary>Island the Unclaimed grid is drawn on (-1 = none). Founding only ever targets one island, so drawing
    /// every settleable island cost a full-map scan plus a huge line mesh on large maps.</summary>
    public void SetGridIsland(int islandIndex) => _gridIsland = islandIndex;

    private bool GridTile(int x, int y)
    {
        var map = _sim.Map;
        if (!map.InBounds(x, y)) return false;
        var idx = map.Index(x, y);
        if (_gridMode == GridMode.OwnTerritory)
        {
            var s = _sim.State.TerritorySettlement[idx];
            return s != 0 && _sim.State.Settlements.TryGetValue(s, out var st) && st.OwnerId == _localPlayer;
        }
        if (map.GetIslandIndex(idx) != _gridIsland) return false;
        if (_sim.State.TerritorySettlement[idx] != 0 || !map.IsBuildable(new TilePos(x, y))) return false;
        var island = map.GetIsland(new TilePos(x, y));
        return island is { Settleable: true };
    }

    /// <summary>Islands whose tiles can hold grid tiles: the hovered island when founding, otherwise the islands of
    /// the local player's settlements (territory never crosses islands). Avoids scanning the whole map.</summary>
    private void CollectGridIslands()
    {
        _islands.Clear();
        if (_gridMode == GridMode.Unclaimed)
        {
            if (_gridIsland >= 0) _islands.Add(_gridIsland);
            return;
        }
        foreach (var settlement in _sim.State.Settlements.Values)
        {
            if (settlement.OwnerId != _localPlayer) continue;
            var island = _sim.Map.GetIslandIndex(settlement.IslandId);
            if (island >= 0 && !_islands.Contains(island)) _islands.Add(island);
        }
    }

    private void RebuildGrid()
    {
        var started = ClientProfile.Now();
        _gridVersion = _driver.LayoutVersion;
        _builtGridMode = _gridMode;
        _builtGridIsland = _gridIsland;
        var map = _sim.Map;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Lines);
        var color = new Color(1f, 0.98f, 0.9f, 0.28f);
        var any = false;
        CollectGridIslands();
        foreach (var island in _islands)
        foreach (var idx in map.IslandTileIndices(island))
        {
            var x = idx % map.Width;
            var y = idx / map.Width;
            if (!GridTile(x, y)) continue;
            any = true;
            Line(st, x, y, x + 1, y, color);
            Line(st, x, y, x, y + 1, color);
            if (!GridTile(x + 1, y)) Line(st, x + 1, y, x + 1, y + 1, color);
            if (!GridTile(x, y + 1)) Line(st, x, y + 1, x + 1, y + 1, color);
        }
        _grid.Mesh = any ? st.Commit() : null;
        _grid.MaterialOverride = Materials.Overlay;
        ClientProfile.Add("build grid", started);
    }

    private void Line(SurfaceTool st, int x0, int y0, int x1, int y1, Color c)
    {
        st.SetColor(c); st.AddVertex(new Vector3(x0, CornerTop(x0, y0) + 0.02f, y0));
        st.SetColor(c); st.AddVertex(new Vector3(x1, CornerTop(x1, y1) + 0.02f, y1));
    }
}
