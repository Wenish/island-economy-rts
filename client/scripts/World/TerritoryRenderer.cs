using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>Territory border lines (player colour strips on the inner side of border edges) plus the subtle
/// build-mode grid overlay. Both rebuilt only when the grid version changes.</summary>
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
    private const float Lift = 0.035f;

    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private int _localPlayer;
    private MeshInstance3D _borders = null!, _grid = null!;
    private int _version = -1;
    private int _gridVersion = -1;
    private GridMode _gridMode = GridMode.Off;
    private GridMode _builtGridMode = GridMode.Off;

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

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        if (_driver.GridVersion != _version) RebuildBorders();
        if (_gridMode != GridMode.Off && (_gridVersion != _driver.GridVersion || _builtGridMode != _gridMode)) RebuildGrid();
    }

    private int SettlementAt(int x, int y) =>
        _sim.Map.InBounds(x, y) ? _sim.State.TerritorySettlement[_sim.Map.Index(x, y)] : 0;

    private void RebuildBorders()
    {
        _version = _driver.GridVersion;
        var map = _sim.Map;
        var kit = new SurfaceTool();
        kit.Begin(Mesh.PrimitiveType.Triangles);
        var any = false;
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            var s = SettlementAt(x, y);
            if (s == 0) continue;
            if (!_sim.State.Settlements.TryGetValue(s, out var settlement)) continue;
            var color = Palette.FromHex(_sim.State.Players.TryGetValue(settlement.OwnerId, out var p) ? p.Color : null);
            color.A = 0.9f;
            if (SettlementAt(x, y - 1) != s) { Strip(kit, x, y, x + 1, y, 0, 1, color); any = true; }
            if (SettlementAt(x, y + 1) != s) { Strip(kit, x, y + 1, x + 1, y + 1, 0, -1, color); any = true; }
            if (SettlementAt(x - 1, y) != s) { Strip(kit, x, y, x, y + 1, 1, 0, color); any = true; }
            if (SettlementAt(x + 1, y) != s) { Strip(kit, x + 1, y, x + 1, y + 1, -1, 0, color); any = true; }
        }
        _borders.Mesh = any ? kit.Commit() : null;
        _borders.MaterialOverride = Materials.Overlay;
    }

    /// <summary>Quad along the edge (x0,y0)-(x1,y1), extruded StripWidth towards (ix,iy) (into the tile).</summary>
    private void Strip(SurfaceTool st, int x0, int y0, int x1, int y1, int ix, int iy, Color color)
    {
        var a = new Vector3(x0, _heights.Corner(x0, y0) + Lift, y0);
        var b = new Vector3(x1, _heights.Corner(x1, y1) + Lift, y1);
        var off = new Vector3(ix * StripWidth, 0, iy * StripWidth);
        var inner = color with { A = 0.25f };
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(b);
        st.SetColor(inner); st.AddVertex(b + off);
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(inner); st.AddVertex(b + off);
        st.SetColor(inner); st.AddVertex(a + off);
    }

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
        if (_sim.State.TerritorySettlement[idx] != 0 || !map.IsBuildable(new TilePos(x, y))) return false;
        var island = map.GetIsland(new TilePos(x, y));
        return island is { Settleable: true };
    }

    private void RebuildGrid()
    {
        _gridVersion = _driver.GridVersion;
        _builtGridMode = _gridMode;
        var map = _sim.Map;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Lines);
        var color = new Color(1f, 0.98f, 0.9f, 0.28f);
        var any = false;
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            if (!GridTile(x, y)) continue;
            any = true;
            Line(st, x, y, x + 1, y, color);
            Line(st, x, y, x, y + 1, color);
            if (!GridTile(x + 1, y)) Line(st, x + 1, y, x + 1, y + 1, color);
            if (!GridTile(x, y + 1)) Line(st, x, y + 1, x + 1, y + 1, color);
        }
        _grid.Mesh = any ? st.Commit() : null;
        _grid.MaterialOverride = Materials.Overlay;
    }

    private void Line(SurfaceTool st, int x0, int y0, int x1, int y1, Color c)
    {
        st.SetColor(c); st.AddVertex(new Vector3(x0, _heights.Corner(x0, y0) + 0.02f, y0));
        st.SetColor(c); st.AddVertex(new Vector3(x1, _heights.Corner(x1, y1) + 0.02f, y1));
    }
}
