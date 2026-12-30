using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.World;

/// <summary>Selection indicators (pulsing rings under selected ships, land units and the market cart, footprint outline
/// of the selected building and of the selected trader harbour), the order marker and the formation preview of a
/// right-drag. Rings, markers and ghosts sit on the terrain height of their point (islands are raised above the water);
/// unit rings tilt with the slope. Marks at sea are painted on the water (<see cref="Materials.SeaMark"/>). Presentation only.</summary>
public sealed partial class SelectionRenderer : Node3D
{
    private static readonly Color ShipRingColor = new(1f, 0.88f, 0.35f, 0.9f);
    private static readonly Color UnitRingColor = new(0.55f, 1f, 0.5f, 0.95f);
    private static readonly Color BuildingColor = new(1f, 0.9f, 0.45f, 0.85f);
    private static readonly Color MoveColor = new(0.55f, 1f, 0.6f, 0.9f);
    private static readonly Color DockColor = new(0.55f, 0.85f, 1f, 0.95f);
    private static readonly Color AttackColor = new(1f, 0.35f, 0.3f, 0.95f);
    private static readonly Color GhostColor = new(0.7f, 1f, 0.7f, 0.55f);
    /// <summary>Lift above the ground so markers never sink into the terrain mesh.</summary>
    private const float Lift = 0.05f;
    /// <summary>Lift of marks above the sea.</summary>
    private const float SeaLift = 0.02f;
    /// <summary>Water around a ring that the plane of the mark needs (MARGIN in sea_mark.gdshader).</summary>
    private const float SeaMargin = 0.35f;
    private const double MarkerSeconds = 0.9, SeaMarkerSeconds = 1.5;
    private static readonly PlaneMesh SeaPlane = new() { Size = new Vector2(2, 2) };

    private SimDriver _driver = null!;
    private Selection _selection = null!;
    private ShipRenderer _ships = null!;
    private TerrainHeights _heights = null!;
    private readonly List<MeshInstance3D> _rings = new();
    private readonly List<MeshInstance3D> _unitRings = new();
    private readonly List<MeshInstance3D> _ghosts = new();
    private MeshInstance3D _outline = null!, _coverage = null!, _marker = null!, _seaMarker = null!, _traderOutline = null!, _cartRing = null!;
    private StandardMaterial3D _markerMat = null!, _unitRingMat = null!, _ghostMat = null!;
    private int _outlineBuilding, _outlineLayout, _outlineTrader;
    private MeshInstance3D _hover = null!, _group = null!;
    private int _hoverBuilding;
    private string _groupKey = "";
    private static readonly Color HoverColor = new(0.93f, 0.9f, 0.84f, 0.95f);
    private string _outlineDef = "";
    private double _time, _markerTime, _markerSeconds = MarkerSeconds;
    private float _markerScale = 1f;

    /// <summary>DD-071 land units (rings follow their interpolated position; set by GameRoot).</summary>
    public UnitRenderer? Units { get; set; }

    /// <summary>DD-062 market carts (ring under the selected cart; set by GameRoot).</summary>
    public MarketCartRenderer? MarketCarts { get; set; }

    /// <summary>Free Trader harbours (outline of the selected one; set by GameRoot).</summary>
    public TraderRenderer? Traders { get; set; }

    /// <summary>True while the build tool shows the reach of a building of its own (set by GameRoot).</summary>
    public Func<bool>? Placing { get; set; }

    /// <summary>DD-099: houses the selected building serves.</summary>
    public ReachMarks Reach { get; private set; } = null!;
    private (int Id, string Def, int Grid, bool Works) _reachKey;

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, Selection selection, ShipRenderer ships, TerrainHeights heights)
    {
        _driver = driver;
        _selection = selection;
        _ships = ships;
        _heights = heights;
        _outline = new MeshInstance3D { Name = "BuildingOutline", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        _coverage = new MeshInstance3D
        {
            Name = "BuildingCoverage",
            MaterialOverride = Materials.Overlay,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_coverage);
        AddChild(_outline);
        Reach = new ReachMarks { Name = "ReachMarks" };
        AddChild(Reach);
        Reach.Initialize(heights);
        _hover = new MeshInstance3D { Name = "HoverOutline", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_hover);
        _group = new MeshInstance3D { Name = "GroupOutline", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_group);
        _traderOutline = new MeshInstance3D { Name = "TraderOutline", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_traderOutline);
        _seaMarker = SeaMark(MoveColor);
        _seaMarker.Name = "SeaMoveMarker";
        _cartRing = Ring(0.55f, 0.65f, ShipRingColor);
        _unitRingMat = Unshaded(UnitRingColor);
        _unitRingMat.NoDepthTest = true;
        _ghostMat = Unshaded(GhostColor);
        _ghostMat.NoDepthTest = true;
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

    private MeshInstance3D Ring(float inner, float outer, Color color, Material? material = null)
    {
        var m = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = inner, OuterRadius = outer, Rings = 32, RingSegments = 4 },
            MaterialOverride = material ?? Unshaded(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(m);
        return m;
    }

    /// <summary>Mark on the sea; <see cref="PlaceSeaMark"/> gives it a size and place.</summary>
    private MeshInstance3D SeaMark(Color color)
    {
        var m = new MeshInstance3D { Mesh = SeaPlane, MaterialOverride = Materials.SeaMark, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(m);
        m.SetInstanceShaderParameter("tint", color);
        m.SetInstanceShaderParameter("progress", -1f);
        return m;
    }

    private static void PlaceSeaMark(MeshInstance3D mark, float x, float z, float yaw, float radiusX, float radiusZ)
    {
        mark.Transform = new Transform3D(new Basis(Vector3.Up, yaw) * Basis.FromScale(new Vector3(radiusX + SeaMargin, 1f, radiusZ + SeaMargin)),
            new Vector3(x, TerrainHeights.WaterLevel + SeaLift, z));
        mark.Visible = true;
    }

    /// <summary>Point on the terrain (land height, water plane at sea) plus a small lift.</summary>
    public Vector3 OnGround(float x, float z) => new(x, _heights.MarkerHeight(x, z) + Lift, z);

    /// <summary>Immediate local order feedback (before the command executes), at the terrain height of the point.</summary>
    public void ShowMoveMarker(Vector3 at, bool dock) => ShowMarker(at, dock ? DockColor : MoveColor);

    /// <summary>Position of the order marker while it is shown.</summary>
    public Vector3? MarkerPosition => _marker.Visible ? _marker.Position : _seaMarker.Visible ? _seaMarker.Position : null;

    /// <summary>Red marker for attack orders (attack, attack-move).</summary>
    public void ShowAttackMarker(Vector3 at) => ShowMarker(at, AttackColor);

    private void ShowMarker(Vector3 at, Color color)
    {
        var (tx, tz) = (Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Z));
        var atSea = !Sim.Map.InBounds(tx, tz) || TerrainInfo.IsWater(Sim.Map.GetTerrain(tx, tz));
        _markerTime = _markerSeconds = atSea ? SeaMarkerSeconds : MarkerSeconds;
        _marker.Visible = _seaMarker.Visible = false;
        if (atSea)
        {
            _seaMarker.SetInstanceShaderParameter("tint", color);
            _seaMarker.SetInstanceShaderParameter("progress", 0f);
            PlaceSeaMark(_seaMarker, at.X, at.Z, 0f, SeaMarkerRadius, SeaMarkerRadius);
            return;
        }
        _markerMat.AlbedoColor = color;
        _marker.Position = OnGround(at.X, at.Z);
        _markerScale = MarkerScale();
        _marker.Scale = new Vector3(_markerScale, 1, _markerScale);
        _marker.Visible = true;
    }

    private const float SeaMarkerRadius = 1.15f;

    private float MarkerScale()
    {
        if (_selection.Ships.Count > 0) return 1f;
        if (_selection.MarketCartId != 0) return 0.75f;
        if (_selection.Units.Count > 0)
        {
            var maxRadius = 0.0;
            foreach (var id in _selection.Units)
                if (Sim.State.Units.TryGetValue(id, out var u))
                    maxRadius = Math.Max(maxRadius, Sim.Content.GetUnit(u.DefId).Radius);
            if (maxRadius > 0) return Mathf.Clamp((float)maxRadius / 0.45f, 0.4f, 1f);
        }
        return 1f;
    }

    /// <summary>Ghost discs where the units of a right-drag formation will stand (terrain height).</summary>
    public void ShowFormationPreview(IReadOnlyList<Vector2> points)
    {
        for (var i = 0; i < points.Count; i++)
        {
            if (i == _ghosts.Count)
            {
                var g = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.17f, Height = 0.02f, RadialSegments = 12, Rings = 1 },
                    MaterialOverride = _ghostMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                AddChild(g);
                _ghosts.Add(g);
            }
            _ghosts[i].Visible = true;
            _ghosts[i].Position = OnGround(points[i].X, points[i].Y);
        }
        for (var i = points.Count; i < _ghosts.Count; i++) _ghosts[i].Visible = false;
    }

    public void HideFormationPreview()
    {
        foreach (var g in _ghosts) g.Visible = false;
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
            if (_ships.GetShipPose(id) is not { } ship) continue;
            if (n == _rings.Count) _rings.Add(SeaMark(ShipRingColor));
            // An oval around the hull that turns with it.
            PlaceSeaMark(_rings[n++], ship.Position.X, ship.Position.Z, ship.Yaw, (ship.Model.Length * 0.5f + 0.38f) * pulse, (ship.Model.Beam * 0.5f + 0.45f) * pulse);
        }
        for (var i = n; i < _rings.Count; i++) _rings[i].Visible = false;

        UpdateUnitRings(pulse);

        if (_selection.MarketCartId != 0 && MarketCarts?.GetPosition(_selection.MarketCartId) is { } cart)
        {
            _cartRing.Visible = true;
            _cartRing.Position = OnGround(cart.X, cart.Z);
            _cartRing.Scale = new Vector3(pulse, 1, pulse);
        }
        else _cartRing.Visible = false;

        UpdateOutline();
        UpdateReach();
        UpdateHoverAndGroup();

        UpdateTraderOutline();

        if (_marker.Visible)
        {
            _markerTime -= delta;
            var k = (float)Math.Max(0, _markerTime / _markerSeconds);
            var s = _markerScale * (1.6f - 0.6f * k);
            _marker.Scale = new Vector3(s, 1, s);
            if (_markerTime <= 0) _marker.Visible = false;
        }
        else if (_seaMarker.Visible)
        {
            _markerTime -= delta;
            _seaMarker.SetInstanceShaderParameter("progress", (float)Math.Clamp(1 - _markerTime / _markerSeconds, 0, 1));
            if (_markerTime <= 0) _seaMarker.Visible = false;
        }
    }

    /// <summary>Rings under selected land units at their interpolated position, tilted to the local slope.</summary>
    private void UpdateUnitRings(float pulse)
    {
        var n = 0;
        if (Units is { } units)
        {
            foreach (var id in _selection.Units)
            {
                if (units.GetPosition(id) is not { } p) continue;
                if (n == _unitRings.Count) _unitRings.Add(Ring(0.3f, 0.36f, UnitRingColor, _unitRingMat));
                var ring = _unitRings[n++];
                ring.Visible = true;
                var scale = Sim.State.Units.TryGetValue(id, out var u) ? (float)Sim.Content.GetUnit(u.DefId).Radius / 0.3f : 1f;
                var s = pulse * scale;
                const float e = 0.3f;
                var dx = _heights.HeightAt(p.X + e, p.Z) - _heights.HeightAt(p.X - e, p.Z);
                var dz = _heights.HeightAt(p.X, p.Z + e) - _heights.HeightAt(p.X, p.Z - e);
                var up = new Vector3(-dx, 2 * e, -dz).Normalized();
                var right = up.Cross(Vector3.Back).Normalized();
                var back = right.Cross(up).Normalized();
                ring.Transform = new Transform3D(new Basis(right * s, up, back * s), p + up * 0.04f);
            }
        }
        for (var i = n; i < _unitRings.Count; i++) _unitRings[i].Visible = false;
    }

    /// <summary>Outline of the building under the pointer in a panel list (supplier rows) and of the other houses of a
    /// Ctrl+click selection.</summary>
    private void UpdateHoverAndGroup()
    {
        var hover = _selection.HoverBuildingId;
        if (hover != _hoverBuilding)
        {
            _hoverBuilding = hover;
            _hover.Mesh = hover != 0 && Sim.State.Buildings.TryGetValue(hover, out var hb) ? OutlineMesh([hb], HoverColor, 0.16f) : null;
        }
        _hover.Visible = _hover.Mesh is not null;
        var key = string.Join(",", _selection.Buildings);
        if (key != _groupKey)
        {
            _groupKey = key;
            var list = new List<Simulation.State.BuildingState>();
            foreach (var id in _selection.Buildings)
                if (id != _selection.BuildingId && Sim.State.Buildings.TryGetValue(id, out var b)) list.Add(b);
            _group.Mesh = list.Count > 0 ? OutlineMesh(list, BuildingColor, 0.1f) : null;
        }
        _group.Visible = _group.Mesh is not null;
    }

    private Mesh? OutlineMesh(IReadOnlyList<Simulation.State.BuildingState> buildings, Color color, float t)
    {
        var k = new MeshKit();
        var up = Vector3.Up;
        foreach (var b in buildings)
        {
            if (Sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var y = _heights.FootprintBase(b.Origin.X, b.Origin.Y, w, h) + 0.07f;
            float x0 = b.Origin.X - 0.08f, z0 = b.Origin.Y - 0.08f, x1 = b.Origin.X + w + 0.08f, z1 = b.Origin.Y + h + 0.08f;
            void Strip(float ax, float az, float bx, float bz) =>
                k.QuadFacing(new Vector3(ax, y, az), new Vector3(bx, y, az), new Vector3(bx, y, bz), new Vector3(ax, y, bz), color, up);
            Strip(x0, z0, x1, z0 + t);
            Strip(x0, z1 - t, x1, z1);
            Strip(x0, z0 + t, x0 + t, z1 - t);
            Strip(x1 - t, z0 + t, x1, z1 - t);
        }
        return k.ToMesh(Materials.OverlayOnTop);
    }

    /// <summary>Band around house, mole and quay head of the selected trader, level with the quay.</summary>
    private void UpdateTraderOutline()
    {
        var id = _selection.TraderId;
        if (id == _outlineTrader) return;
        _outlineTrader = id;
        const float width = 0.12f;
        var edge = Traders?.Outline(id, 0.05f) ?? [];
        _traderOutline.Visible = edge.Length > 2;
        if (!_traderOutline.Visible)
        {
            _traderOutline.Mesh = null;
            return;
        }
        // Inner edge: every corner moves in along the bisector of its two sides.
        var turn = Mathf.Sign(TraderRenderer.SignedArea(edge));
        var inner = new Vector2[edge.Length];
        for (var i = 0; i < edge.Length; i++)
        {
            var a = (edge[i] - edge[(i + edge.Length - 1) % edge.Length]).Normalized();
            var b = (edge[(i + 1) % edge.Length] - edge[i]).Normalized();
            var (na, nb) = (new Vector2(-a.Y, a.X) * turn, new Vector2(-b.Y, b.X) * turn);
            inner[i] = edge[i] + (na + nb) * (width / Mathf.Max(1f + na.Dot(nb), 0.5f));
        }
        var k = new MeshKit();
        const float y = ArtStyle.HarbourBase + 0.06f;
        Vector3 At(Vector2 p) => new(p.X, y, p.Y);
        for (var i = 0; i < edge.Length; i++)
        {
            var j = (i + 1) % edge.Length;
            k.QuadFacing(At(edge[i]), At(edge[j]), At(inner[j]), At(inner[i]), BuildingColor, Vector3.Up);
        }
        _traderOutline.Mesh = k.ToMesh(Materials.OverlayOnTop);
    }

    /// <summary>Follows roads, new houses, upgrades and the state of the selected building.</summary>
    private void UpdateReach()
    {
        Reach.Visible = Placing?.Invoke() != true;
        if (_selection.BuildingId == 0 || !Sim.State.Buildings.TryGetValue(_selection.BuildingId, out var b) || b.IsRuin)
        {
            _reachKey = default;
            Reach.Clear();
            return;
        }
        var def = Sim.Content.GetBuilding(b.DefId);
        var works = b.Enabled && (!def.RequiresRoad || b.IsRoadConnected);
        var key = (b.Id, b.DefId, _driver.GridVersion, works);
        if (key == _reachKey) return;
        _reachKey = key;
        Reach.Show(Sim, b, works);
    }

    private void UpdateOutline()
    {
        var id = _selection.BuildingId;
        if (id == 0 || !Sim.State.Buildings.TryGetValue(id, out var b))
        {
            _outline.Visible = false;
            _coverage.Visible = false;
            _coverage.Mesh = null;
            _outlineBuilding = 0;
            return;
        }
        _outline.Visible = true;
        // The marked area leaves out built-up tiles, so it follows the layout.
        if (_outlineBuilding == id && _outlineDef == b.DefId && _outlineLayout == _driver.LayoutVersion) return;
        _outlineLayout = _driver.LayoutVersion;
        _outlineBuilding = id;
        _outlineDef = b.DefId;
        var def = Sim.Content.GetBuilding(b.DefId);
        var coverage = CoverageOverlay.Build(Sim, _heights, def, b.Origin, b.Rotation, b.OwnerId);
        _coverage.Mesh = coverage;
        _coverage.Visible = coverage != null;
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
        if (def.IsMountainSite && b.OwnerId == _driver.LocalPlayerId)
        {
            var dx = Vector3.Right * .4f;
            var dz = Vector3.Back * .4f;
            foreach (var road in MiningRules.Entrances(b.Origin, def, b.Rotation))
            {
                var p = _heights.TileCenter(road.X, road.Y) + Vector3.Up * .08f;
                k.QuadFacing(p - dx - dz, p + dx - dz, p + dx + dz, p - dx + dz, new Color(.15f, .85f, 1f, .55f), up);
            }
        }
        _outline.Mesh = k.ToMesh(Materials.OverlayOnTop);
    }
}
