using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.World;

/// <summary>Selection indicators (pulsing rings under selected ships, footprint outline of the selected
/// building, ring around the selected trader) and the move/dock order marker. Presentation only.</summary>
public sealed partial class SelectionRenderer : Node3D
{
    private static readonly Color ShipRingColor = new(1f, 0.88f, 0.35f, 0.9f);
    private static readonly Color BuildingColor = new(1f, 0.9f, 0.45f, 0.85f);
    private static readonly Color MoveColor = new(0.55f, 1f, 0.6f, 0.9f);
    private static readonly Color DockColor = new(0.55f, 0.85f, 1f, 0.95f);

    private SimDriver _driver = null!;
    private Selection _selection = null!;
    private ShipRenderer _ships = null!;
    private TerrainHeights _heights = null!;
    private readonly List<MeshInstance3D> _rings = new();
    private MeshInstance3D _outline = null!, _marker = null!, _traderRing = null!;
    private StandardMaterial3D _markerMat = null!;
    private int _outlineBuilding;
    private string _outlineDef = "";
    private double _time, _markerTime;

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, Selection selection, ShipRenderer ships, TerrainHeights heights)
    {
        _driver = driver;
        _selection = selection;
        _ships = ships;
        _heights = heights;
        _outline = new MeshInstance3D { Name = "BuildingOutline", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_outline);
        _traderRing = Ring(1.9f, 2.05f, new Color(0.9f, 0.95f, 1f, 0.85f));
        _markerMat = Unshaded(MoveColor);
        _marker = new MeshInstance3D
        {
            Name = "MoveMarker",
            Mesh = new TorusMesh { InnerRadius = 0.45f, OuterRadius = 0.6f, Rings = 24, RingSegments = 4 },
            MaterialOverride = _markerMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_marker);
    }

    private static StandardMaterial3D Unshaded(Color c) => new()
    {
        AlbedoColor = c,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
    };

    private MeshInstance3D Ring(float inner, float outer, Color color)
    {
        var m = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = inner, OuterRadius = outer, Rings = 32, RingSegments = 4 },
            MaterialOverride = Unshaded(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(m);
        return m;
    }

    /// <summary>Immediate local order feedback (before the command executes).</summary>
    public void ShowMoveMarker(Vector3 at, bool dock)
    {
        _markerMat.AlbedoColor = dock ? DockColor : MoveColor;
        _marker.Position = new Vector3(at.X, 0.05f, at.Z);
        _marker.Visible = true;
        _markerTime = 0.9;
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        _time += delta;
        var pulse = 1f + 0.06f * (float)Math.Sin(_time * 5);

        // Ship rings (pool grows as needed).
        var n = 0;
        foreach (var id in _selection.Ships)
        {
            if (_ships.GetShipPosition(id) is not { } p) continue;
            if (n == _rings.Count) _rings.Add(Ring(0.95f, 1.08f, ShipRingColor));
            var ring = _rings[n++];
            ring.Visible = true;
            ring.Position = new Vector3(p.X, 0.03f, p.Z);
            ring.Scale = new Vector3(pulse, 1, pulse);
        }
        for (var i = n; i < _rings.Count; i++) _rings[i].Visible = false;

        UpdateOutline();

        if (_selection.TraderId != 0 && Sim.State.Traders.TryGetValue(_selection.TraderId, out var t))
        {
            _traderRing.Visible = true;
            _traderRing.Position = new Vector3(t.Dock.X + 0.5f, 0.04f, t.Dock.Y + 0.5f);
            _traderRing.Scale = new Vector3(pulse, 1, pulse);
        }
        else _traderRing.Visible = false;

        if (_marker.Visible)
        {
            _markerTime -= delta;
            var k = (float)Math.Max(0, _markerTime / 0.9);
            _marker.Scale = new Vector3(1.6f - 0.6f * k, 1, 1.6f - 0.6f * k);
            if (_markerTime <= 0) _marker.Visible = false;
        }
    }

    private void UpdateOutline()
    {
        var id = _selection.BuildingId;
        if (id == 0 || !Sim.State.Buildings.TryGetValue(id, out var b))
        {
            _outline.Visible = false;
            _outlineBuilding = 0;
            return;
        }
        _outline.Visible = true;
        if (_outlineBuilding == id && _outlineDef == b.DefId) return;
        _outlineBuilding = id;
        _outlineDef = b.DefId;
        var def = Sim.Content.GetBuilding(b.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var y = _heights.FootprintBase(b.Origin.X, b.Origin.Y, w, h) + 0.06f;
        float x0 = b.Origin.X - 0.05f, z0 = b.Origin.Y - 0.05f, x1 = b.Origin.X + w + 0.05f, z1 = b.Origin.Y + h + 0.05f;
        const float t = 0.12f;
        var k = new MeshKit();
        var up = Vector3.Up;
        void Strip(float ax, float az, float bx, float bz) =>
            k.QuadFacing(new Vector3(ax, y, az), new Vector3(bx, y, az), new Vector3(bx, y, bz), new Vector3(ax, y, bz), BuildingColor, up);
        Strip(x0, z0, x1, z0 + t);
        Strip(x0, z1 - t, x1, z1);
        Strip(x0, z0 + t, x0 + t, z1 - t);
        Strip(x1 - t, z0 + t, x1, z1 - t);
        if (def.Mining?.RequiresIron == true && b.OwnerId == _driver.LocalPlayerId)
        {
            var road = MiningRules.Entrance(b.Origin, b.Rotation);
            var p = _heights.TileCenter(road.X, road.Y) + Vector3.Up * .08f;
            var dx = Vector3.Right * .4f;
            var dz = Vector3.Back * .4f;
            k.QuadFacing(p - dx - dz, p + dx - dz, p + dx + dz, p - dx + dz, new Color(.15f, .85f, 1f, .55f), up);
        }
        _outline.Mesh = k.ToMesh(Materials.OverlayOnTop);
    }
}
