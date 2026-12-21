using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Build;

public enum ToolMode
{
    None,
    Building,
    Road,
    /// <summary>DD-015: Kai (quay) walkway, drawn like a road but only on beach.</summary>
    Quay,
    /// <summary>DD-016: wooden bridge, drawn like a road but only on river tiles.</summary>
    Bridge,
    Demolish,
    FoundSettlement,
    /// <summary>DD-011: plant trees (<see cref="BuildTool.PlantCrop"/> null) or crop fields, drag fills a rectangle.</summary>
    Plant,
}

/// <summary>Grid build tool (DD-001) and world click handling. Snaps footprints to tiles, previews every tile
/// with <see cref="PlacementCheck"/> (green valid / red blocked / amber footprint-level problem), rotates in
/// 90° steps (R, Shift/Ctrl/Cmd + wheel), places on left click and stays active, cancels with right click / Esc.
/// Roads: press-drag draws an L-shaped path. Residences: press-drag fills a rectangle. Only submits commands;
/// never mutates the simulation.</summary>
/// <summary>World clicks while no build tool is active (selection, box drag, ship orders).</summary>
public interface IWorldClickHandler
{
    void LeftButton(InputEventMouseButton e);
    /// <summary>Returns true if the click was used (an order was issued or attempted).</summary>
    bool RightClick(InputEventMouseButton e);
}

public sealed partial class BuildTool : Node3D
{
    private SimDriver _driver = null!;
    private CameraRig _camera = null!;
    private TerrainHeights _heights = null!;
    private TerritoryRenderer _territory = null!;
    private ShipRenderer _ships = null!;
    private Selection _selection = null!;
    private PreviewRenderer _preview = null!;

    private readonly PlacementPreview _check = new();
    private readonly PlacementPreview _foundScratch = new();
    private readonly List<TilePos> _origins = new(64);
    private readonly List<TilePos> _path = new(256);
    private readonly List<TilePos> _submit = new(256);
    private readonly StringBuilder _sb = new(256);

    private TilePos? _hover;
    private TilePos? _facedRock;
    private bool _dragging;
    private TilePos _dragStart;
    private int _demolishBuildingId;
    private bool _demolishVegetation;
    private long _lastKey = long.MinValue;
    private bool _dirty = true;

    public ToolMode Mode { get; private set; } = ToolMode.None;
    public string? BuildingId { get; private set; }
    /// <summary>Crop id of the active field tool; null = tree tool (only meaningful in <see cref="ToolMode.Plant"/>).</summary>
    public string? PlantCrop { get; private set; }
    /// <summary>DD-058: surface the road tool builds (only meaningful in <see cref="ToolMode.Road"/>).</summary>
    public RoadKind RoadSurface { get; private set; } = RoadKind.Road;
    public int BuildRotation { get; private set; }
    public int ShipId { get; private set; }

    /// <summary>Handles LMB/RMB when <see cref="Mode"/> is None (set by GameRoot). Null = built-in ship pick/move.</summary>
    public IWorldClickHandler? ClickHandler { get; set; }

    /// <summary>Set by tests/smoke runs to drive the tool without a mouse.</summary>
    public TilePos? ForcedHover { get; set; }

    public string TooltipText { get; private set; } = "";
    public bool TooltipVisible => Mode != ToolMode.None && _hover is not null && TooltipText.Length > 0;
    public bool TooltipOk { get; private set; }

    public event Action? ModeChanged;
    /// <summary>Immediate local feedback (e.g. clicking an invalid spot); shown as a toast.</summary>
    public event Action<string>? Feedback;

    private GameSimulation Sim => _driver.Sim;
    private int Player => _driver.LocalPlayerId;

    public void Initialize(SimDriver driver, CameraRig camera, TerrainHeights heights, TerritoryRenderer territory, ShipRenderer ships, Selection selection)
    {
        _driver = driver;
        _camera = camera;
        _heights = heights;
        _territory = territory;
        _ships = ships;
        _selection = selection;
        _preview = new PreviewRenderer { Name = "Preview" };
        AddChild(_preview);
        _preview.Initialize(heights);
    }

    // ---------------------------------------------------------------- mode selection

    public void SelectBuilding(string buildingId)
    {
        var def = Sim.Content.FindBuilding(buildingId);
        if (def is null) return;
        if (def.IsSettlementCore)
        {
            SelectFoundSettlement(_selection.ShipId);
            return;
        }
        SetMode(ToolMode.Building, buildingId);
    }

    public void SelectRoad() => SelectRoad(RoadKind.Road);

    /// <summary>Road tool with a land surface (DD-058: plain road, paved road or a plaza).</summary>
    public void SelectRoad(RoadKind surface)
    {
        if (!RoadTypes.IsLand(surface)) return;
        SetMode(ToolMode.Road, null);
        RoadSurface = surface;
        ModeChanged?.Invoke();
    }
    public void SelectQuay() => SetMode(ToolMode.Quay, null);
    public void SelectBridge() => SetMode(ToolMode.Bridge, null);
    public void SelectDemolish() => SetMode(ToolMode.Demolish, null);

    /// <summary>Tree tool (<paramref name="crop"/> null) or field tool for a crop from crops.json.</summary>
    public void SelectPlant(string? crop)
    {
        if (crop is not null && Sim.Content.FindCrop(crop) is null) return;
        SetMode(ToolMode.Plant, null);
        PlantCrop = crop;
        ModeChanged?.Invoke();
    }

    /// <summary>Found a settlement with the given ship (0 = first own ship).</summary>
    public void SelectFoundSettlement(int shipId)
    {
        if (shipId == 0 || !Sim.State.Ships.TryGetValue(shipId, out var s) || s.OwnerId != Player)
        {
            shipId = 0;
            foreach (var ship in Sim.State.Ships.Values)
            {
                if (ship.OwnerId != Player) continue;
                shipId = ship.Id;
                break;
            }
        }
        if (shipId == 0)
        {
            Feedback?.Invoke("You need a ship to found a settlement");
            return;
        }
        ShipId = shipId;
        _selection.SelectShip(shipId);
        SetMode(ToolMode.FoundSettlement, Sim.Content.SettlementCoreBuilding.Id);
    }

    public void Cancel() => SetMode(ToolMode.None, null);

    private void SetMode(ToolMode mode, string? buildingId)
    {
        _facedRock = null;
        Mode = mode;
        BuildingId = buildingId;
        PlantCrop = null;
        RoadSurface = RoadKind.Road;
        _dragging = false;
        _dirty = true;
        _territory.SetGridIsland(-1);
        _territory.SetGridMode(mode switch
        {
            ToolMode.None => TerritoryRenderer.GridMode.Off,
            ToolMode.FoundSettlement => TerritoryRenderer.GridMode.Unclaimed,
            _ => TerritoryRenderer.GridMode.OwnTerritory,
        });
        if (mode == ToolMode.None) _preview.Clear();
        ModeChanged?.Invoke();
    }

    public void RotateBy(int dir)
    {
        if (Mode == ToolMode.FoundSettlement)
        {
            // DD-021: the quay always faces the water; R only switches between water sides near the cursor.
            if (_hover is not { } hover) return;
            for (var turn = 1; turn < 4; turn++)
            {
                var candidate = Footprint.NormalizeRotation(BuildRotation + dir * turn);
                if (SnapFounding(hover, candidate) is not { } snap || snap.Rotation != candidate) continue;
                BuildRotation = candidate;
                _dirty = true;
                return;
            }
            return;
        }
        if (CurrentDef?.IsMountainSite == true && _hover is { } origin)
        {
            _facedRock = origin;
            for (var turn = 1; turn <= 4; turn++)
            {
                var candidate = Footprint.NormalizeRotation(BuildRotation + dir * turn);
                if (!MiningRules.IsEntranceValid(Sim, Player, origin, candidate)) continue;
                BuildRotation = candidate;
                _dirty = true;
                return;
            }
        }
        BuildRotation = Footprint.NormalizeRotation(BuildRotation + dir);
        _dirty = true;
    }

    // ---------------------------------------------------------------- input

    public override void _UnhandledInput(InputEvent e)
    {
        if (_driver?.Sim is null) return;
        var vp = GetViewport();
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel
                when Mode is ToolMode.Building or ToolMode.FoundSettlement && (wheel.ShiftPressed || wheel.IsCommandOrControlPressed()):
                RotateBy(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                vp.SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left when Mode == ToolMode.None && !_dragging && ClickHandler is not null:
                ClickHandler.LeftButton(left);
                vp.SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                UpdateHoverFromMouse();
                if (left.Pressed) Press();
                else Release();
                vp.SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right:
                if (Mode != ToolMode.None)
                {
                    if (_dragging) CancelDrag();
                    else Cancel();
                    vp.SetInputAsHandled();
                }
                else if (ClickHandler is not null)
                {
                    if (ClickHandler.RightClick(right)) vp.SetInputAsHandled();
                }
                else if (_selection.ShipId != 0 && _camera.GroundPoint(right.Position, TerrainHeights.WaterLevel) is { } target)
                {
                    OrderShipTo(target, right.ShiftPressed);
                    vp.SetInputAsHandled();
                }
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                if (key.IsActionPressed("build_rotate") && Mode != ToolMode.None) { RotateBy(1); vp.SetInputAsHandled(); }
                else if (key.IsActionPressed("cancel"))
                {
                    if (_dragging) CancelDrag();
                    else if (Mode != ToolMode.None) Cancel();
                    else _selection.Clear();
                    vp.SetInputAsHandled();
                }
                else if (key.IsActionPressed("build_road")) { SelectRoad(); vp.SetInputAsHandled(); }
                else if (key.IsActionPressed("build_quay")) { SelectQuay(); vp.SetInputAsHandled(); }
                else if (key.IsActionPressed("build_bridge")) { SelectBridge(); vp.SetInputAsHandled(); }
                else if (key.IsActionPressed("build_demolish")) { SelectDemolish(); vp.SetInputAsHandled(); }
                break;
        }
    }

    /// <summary>Left button down: starts a drag (roads, residences, road removal) or selects a ship.</summary>
    public void Press()
    {
        UpdateHoverFromMouse();
        if (_hover is not { } hover) return;
        if (Mode == ToolMode.None)
        {
            var ground = new Vector3(hover.X + 0.5f, 0, hover.Y + 0.5f);
            if (ForcedHover is null && _camera.GroundPoint(GetViewport().GetMousePosition(), TerrainHeights.WaterLevel) is { } g) ground = g;
            _selection.SelectShip(_ships.PickShip(ground, Player));
            return;
        }
        _dragging = true;
        _dragStart = Mode == ToolMode.Building ? OriginFor(hover) : hover;
        _demolishBuildingId = Mode == ToolMode.Demolish ? Sim.Grid.BuildingAt(hover) : 0;
        _demolishVegetation = Mode == ToolMode.Demolish && _demolishBuildingId == 0 && IsClearableVegetation(hover);
        _dirty = true;
    }

    /// <summary>Left button up: submits the previewed command. The tool stays active.</summary>
    public void Release()
    {
        UpdateHoverFromMouse();
        if (!_dragging || Mode == ToolMode.None) return;
        Recompute();
        _dragging = false;
        _dirty = true;
        switch (Mode)
        {
            case ToolMode.Building: SubmitBuildings(); break;
            case ToolMode.FoundSettlement: SubmitFound(); break;
            case ToolMode.Road:
            case ToolMode.Quay:
            case ToolMode.Bridge: SubmitRoads(); break;
            case ToolMode.Demolish: SubmitDemolish(); break;
            case ToolMode.Plant: SubmitPlant(); break;
        }
    }

    /// <summary>Right-click order for the selected ship: move (Shift = queue). Docking targets come with the
    /// ship UI (WP-7). Shows a move marker immediately; rejections arrive as events.</summary>
    public void OrderShipTo(Vector3 target, bool queue)
    {
        var ids = new[] { _selection.ShipId };
        IGameCommand cmd = queue
            ? new QueueShipCommand(ids, target.X, target.Z)
            : new MoveShipCommand(ids, target.X, target.Z);
        var result = _driver.Validate(cmd);
        if (!result.Success)
        {
            Feedback?.Invoke(GameText.Rejection(result.Reason, result.Detail));
            return;
        }
        _driver.Submit(cmd);
        ShowMoveMarker(target);
    }

    private MeshInstance3D? _marker;
    private double _markerTime;

    private void ShowMoveMarker(Vector3 at)
    {
        _marker ??= CreateMarker();
        _marker.Position = new Vector3(at.X, 0.05f, at.Z);
        _marker.Visible = true;
        _markerTime = 0.8;
    }

    private MeshInstance3D CreateMarker()
    {
        var m = new MeshInstance3D
        {
            Name = "MoveMarker",
            Mesh = new TorusMesh { InnerRadius = 0.45f, OuterRadius = 0.6f, Rings = 24, RingSegments = 4 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.55f, 1f, 0.6f, 0.9f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(m);
        return m;
    }

    public void CancelDrag()
    {
        _dragging = false;
        _dirty = true;
    }

    // ---------------------------------------------------------------- per frame

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("BuildTool", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        if (_marker is { Visible: true })
        {
            _markerTime -= delta;
            var k = (float)Math.Max(0, _markerTime / 0.8);
            _marker.Scale = new Vector3(1.6f - 0.6f * k, 1, 1.6f - 0.6f * k);
            if (_markerTime <= 0) _marker.Visible = false;
        }
        UpdateHoverFromMouse();
        if (Mode == ToolMode.None) return;
        if (Mode == ToolMode.FoundSettlement && !Sim.State.Ships.ContainsKey(ShipId)) { Cancel(); return; }
        // Founding grid only on the hovered island; over water keep the last island so the grid doesn't flicker.
        if (Mode == ToolMode.FoundSettlement && _hover is { } hovered && Sim.Map.GetIslandIndex(hovered) is >= 0 and var island)
            _territory.SetGridIsland(island);
        var key = HashCode.Combine(Mode, BuildingId ?? PlantCrop, BuildRotation, _hover, _dragging, _dragStart, _driver.GridVersion);
        var full = ((long)key << 20) ^ Sim.CurrentTick ^ (Sim.State.Players.TryGetValue(Player, out var p) ? p.Treasury : 0);
        if (!_dirty && full == _lastKey) return;
        _lastKey = full;
        _dirty = false;
        Recompute();
        Draw();
    }

    private void UpdateHoverFromMouse()
    {
        if (ForcedHover is { } forced)
        {
            _hover = forced;
            return;
        }
        var vp = GetViewport();
        if (vp.GuiGetHoveredControl() is not null && !_dragging)
        {
            _hover = null;
            return;
        }
        var cursor = vp.GetMousePosition();
        if ((CurrentDef?.IsMountainSite == true || Mode == ToolMode.Demolish)
            && _camera.GroundPoint(cursor, 5f) is { } top && _camera.GroundPoint(cursor, 0) is { } bottom
            && _heights.PickMountain(top, bottom, Sim) is { } rock)
        {
            _hover = rock;
            return;
        }
        var ground = _camera.GroundPoint(cursor);
        if (ground is not { } g)
        {
            _hover = null;
            return;
        }
        var tile = new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z));
        _hover = Sim.Map.InBounds(tile) ? tile : null;
    }

    private BuildingDefinition? CurrentDef => BuildingId is null ? null : Sim.Content.FindBuilding(BuildingId);

    /// <summary>Footprint origin so the cursor tile is the footprint centre.</summary>
    private TilePos OriginFor(TilePos hover) => OriginFor(hover, BuildRotation);

    private TilePos OriginFor(TilePos hover, int rotation)
    {
        if (CurrentDef is not { } def) return hover;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        return new TilePos(hover.X - (w - 1) / 2, hover.Y - (h - 1) / 2);
    }

    /// <summary>Tiles around the cursor searched for a water-facing Trading Post (DD-021).</summary>
    private const int FoundSnapRadius = 2;

    /// <summary>DD-021: the Trading Post snaps to the coast with its quay facing the water, like Anno 1602. Searches
    /// footprints centred within <see cref="FoundSnapRadius"/> tiles of the cursor whose quay faces navigable water and
    /// prefers, in this order: a site that can be founded now, the <paramref name="preferred"/> rotation, the nearest.
    /// Null if no footprint near the cursor faces the water.</summary>
    private (TilePos Origin, int Rotation)? SnapFounding(TilePos hover, int preferred)
    {
        (TilePos, int)? best = null;
        var bestScore = int.MaxValue;
        for (var dy = -FoundSnapRadius; dy <= FoundSnapRadius; dy++)
        for (var dx = -FoundSnapRadius; dx <= FoundSnapRadius; dx++)
        for (var rotation = 0; rotation < 4; rotation++)
        {
            var origin = OriginFor(hover.Offset(dx, dy), rotation);
            if (!PlacementCheck.FacesWater(Sim, origin, rotation)) continue;
            var score = dx * dx + dy * dy + (rotation == preferred ? 0 : 100);
            if (!PlacementCheck.CheckFoundSettlement(Sim, Player, ShipId, origin, rotation, _foundScratch)) score += 1000;
            if (score >= bestScore) continue;
            bestScore = score;
            best = (origin, rotation);
        }
        return best;
    }

    private void Recompute()
    {
        _check.Clear();
        _origins.Clear();
        _path.Clear();
        if (_hover is not { } hover) return;
        switch (Mode)
        {
            case ToolMode.Building:
            {
                var def = CurrentDef!;
                var origin = OriginFor(hover);
                if (_dragging && def.IsResidence)
                    GridShapes.RectangleFill(_dragStart, origin, def.Footprint.Width, def.Footprint.Height, BuildRotation, _origins);
                else if (_dragging && IsWallPiece(def))
                {
                    // DD-071: walls, palisades and 1x1 gates are dragged along an L-shaped line like roads.
                    GridShapes.LPath(_dragStart, origin, _origins, HorizontalFirst(origin));
                    if (_origins.Count > PlacementCheck.MaxItems) _origins.RemoveRange(PlacementCheck.MaxItems, _origins.Count - PlacementCheck.MaxItems);
                }
                else
                    _origins.Add(origin);
                if (def.IsMountainSite && _facedRock != origin)
                {
                    _facedRock = origin;
                    var best = -1;
                    for (var rotation = 0; rotation < 4; rotation++)
                    {
                        if (!MiningRules.IsEntranceValid(Sim, Player, origin, rotation)) continue;
                        var entry = MiningRules.Entrance(origin, rotation);
                        var score = def.QuarrySlots > 0 ? 0 : Sim.Grid.IsMineConnected(origin, rotation, Player)
                            ? 2 : Sim.Grid.RoadOwner(entry) == Player ? 1 : 0;
                        if (score <= best) continue;
                        best = score;
                        BuildRotation = rotation;
                    }
                }
                PlacementCheck.CheckBuildings(Sim, Player, def.Id, _origins, BuildRotation, _check);
                break;
            }
            case ToolMode.FoundSettlement:
            {
                var origin = OriginFor(hover);
                if (SnapFounding(hover, BuildRotation) is { } snap)
                {
                    origin = snap.Origin;
                    BuildRotation = snap.Rotation;
                }
                _origins.Add(origin);
                PlacementCheck.CheckFoundSettlement(Sim, Player, ShipId, origin, BuildRotation, _check);
                break;
            }
            case ToolMode.Road:
            case ToolMode.Quay:
            case ToolMode.Bridge:
                if (_dragging) GridShapes.LPath(_dragStart, hover, _path, HorizontalFirst(hover));
                else _path.Add(hover);
                PlacementCheck.CheckRoads(Sim, Player, _path, _check, CurrentRoadKind);
                break;
            case ToolMode.Plant:
                if (_dragging) GridShapes.RectangleFill(_dragStart, hover, 1, 1, 0, _path);
                else _path.Add(hover);
                PlacementCheck.CheckPlanting(Sim, Player, _path, PlantCrop, _check);
                break;
            case ToolMode.Demolish:
                if (_demolishBuildingId != 0 || (!_dragging && Sim.Grid.BuildingAt(hover) != 0)) break;
                if (_dragging ? _demolishVegetation : IsClearableVegetation(hover))
                {
                    // DD-011/DD-012: clear own planted trees/fields and natural trees in own territory (rectangle like planting).
                    if (_dragging) GridShapes.RectangleFill(_dragStart, hover, 1, 1, 0, _path);
                    else _path.Add(hover);
                    PlacementCheck.CheckClearVegetation(Sim, Player, _path, _check);
                    break;
                }
                if (_dragging) GridShapes.LPath(_dragStart, hover, _path, HorizontalFirst(hover));
                else _path.Add(hover);
                PlacementCheck.CheckRemoveRoads(Sim, Player, _path, _check);
                break;
        }
    }

    /// <summary>Own planted trees/fields, or natural trees inside own territory (DD-012).</summary>
    private bool IsClearableVegetation(TilePos tile) => PlacementCheck.CanClearVegetation(Sim, Player, tile);

    private RoadKind CurrentRoadKind => Mode switch
    {
        ToolMode.Quay => RoadKind.Quay,
        ToolMode.Bridge => RoadKind.Bridge,
        _ => RoadSurface,
    };

    private static bool IsWallPiece(BuildingDefinition def) =>
        def.Category == BuildingCategory.Military && def.Footprint is { Width: 1, Height: 1 } && def.Defense is not null && !def.TrainsUnits;

    private bool HorizontalFirst(TilePos hover) => Math.Abs(hover.X - _dragStart.X) >= Math.Abs(hover.Y - _dragStart.Y);

    // ---------------------------------------------------------------- visuals + tooltip

    private void Draw()
    {
        _preview.Begin();
        _sb.Clear();
        TooltipOk = false;
        if (_hover is { } hover)
        {
            switch (Mode)
            {
                case ToolMode.Building:
                case ToolMode.FoundSettlement:
                    DrawBuildings();
                    break;
                case ToolMode.Road:
                case ToolMode.Quay:
                case ToolMode.Bridge:
                    DrawRoads(false);
                    break;
                case ToolMode.Demolish:
                    DrawDemolish(hover);
                    break;
                case ToolMode.Plant:
                    DrawPlant(hover);
                    break;
            }
        }
        _preview.End();
        TooltipText = _sb.ToString();
    }

    private void DrawBuildings()
    {
        var def = CurrentDef!;
        var mesh = BuildingMeshFactory.Get(def.VisualId, def.Footprint.Width, def.Footprint.Height);
        foreach (var t in _check.Tiles)
        {
            var itemValid = t.ItemIndex < _check.Items.Count && _check.Items[t.ItemIndex].IsValid;
            _preview.Tile(t.Pos, PreviewRenderer.TileColor(t.IsValid, itemValid));
        }
        foreach (var item in _check.Items)
            _preview.Ghost(mesh, BuildingRenderer.FootprintTransform(_heights, item.Origin, def.Footprint.Width, def.Footprint.Height, item.Rotation), item.IsValid);

        if (_check.Items.Count > 0)
        {
            var first = _check.Items[0];
            var (cx, cy) = Footprint.Center(first.Origin, def.Footprint.Width, def.Footprint.Height, first.Rotation);
            var c = new Vector2((float)cx, (float)cy);
            if (def.TerritoryRadius > 0) _preview.Ring(c, def.TerritoryRadius, new Color(1f, 0.95f, 0.7f, 0.85f));
            if (def.ServiceRadius > 0) _preview.Ring(c, def.ServiceRadius, new Color(0.6f, 0.85f, 1f, 0.85f));
            if (def.IsMountainSite)
            {
                var entrance = MiningRules.Entrance(first.Origin, first.Rotation);
                _preview.Tile(entrance, MiningRules.IsEntranceValid(Sim, Player, first.Origin, first.Rotation)
                    ? new Color(.15f, .85f, 1f, .85f) : Palette.TileInvalid);
            }
            if (Sim.Map.InBounds(first.Origin) && def.Harvest is { } hv)
            {
                // DD-011: plants of the harvest kind in range (bright = grown/ripe, dim = still growing).
                var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, first.Rotation);
                var ready = new Color(0.55f, 0.95f, 0.5f, 0.45f);
                var growing = new Color(0.85f, 0.85f, 0.45f, 0.28f);
                for (var y = -hv.Radius; y < h + hv.Radius; y++)
                for (var x = -hv.Radius; x < w + hv.Radius; x++)
                {
                    var tile = first.Origin.Offset(x, y);
                    if (!HarvestRules.InArea(Sim, Player, first.Origin, w, h, hv.Radius, tile) || Sim.Grid.BuildingAt(tile) != 0) continue;
                    var idx = Sim.Map.Index(tile);
                    if (HarvestRules.IsReady(Sim, hv, idx)) _preview.Tile(tile, ready);
                    else if (HarvestRules.IsPlant(Sim, hv, idx)) _preview.Tile(tile, growing);
                }
            }
            if (Sim.Map.InBounds(first.Origin) && def.NaturalResource is { } nr && Sim.Content.FindNaturalResource(nr.Resource) is { } resource)
            {
                var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, first.Rotation);
                var tint = new Color(0.55f, 0.95f, 0.5f, 0.32f);
                for (var y = -nr.Radius; y < h + nr.Radius; y++)
                for (var x = -nr.Radius; x < w + nr.Radius; x++)
                {
                    var tile = first.Origin.Offset(x, y);
                    if (Sim.Grid.IsUsableResourceTile(resource, first.Origin, w, h, nr.Radius, tile))
                        _preview.Tile(tile, tint);
                }
            }
        }

        // Tooltip: name (+count), cost, problem or hints.
        _sb.Append(Mode == ToolMode.FoundSettlement ? "Found settlement: " : "").Append(def.Name);
        if (_check.Items.Count > 1) _sb.Append("  x").Append(_check.ValidCount).Append('/').Append(_check.Items.Count);
        _sb.Append('\n').Append("Cost: ").Append(GameText.Cost(Sim, _check.RequestedCoins, _check.RequestedGoods));
        if (Mode == ToolMode.FoundSettlement) _sb.Append(" (goods from ship cargo)");
        if (def.UpkeepPerMinute > 0) _sb.Append("\nUpkeep: ").Append(def.UpkeepPerMinute.ToString("0.#")).Append(" coins/min");
        if (_check.NaturalResourceTiles >= 0 && def.NaturalResource is { } res)
        {
            var usable = _check.UsableResourceTiles;
            _sb.Append('\n').Append(Sim.Content.FindNaturalResource(res.Resource)?.Name ?? res.Resource)
                .Append("  ").Append(usable.ToString("0.#")).Append('/').Append(res.MinTiles)
                .Append(" tiles · ").Append(Math.Min(1, usable / res.MinTiles).ToString("P0")).Append(" yield");
        }
        if (_check.HarvestTiles >= 0 && def.Harvest is { } harvest)
        {
            var tree = harvest.Target == HarvestTarget.Tree;
            _sb.Append('\n').Append(tree ? "Trees" : HarvestFieldName(harvest)).Append(" in range: ").Append(_check.HarvestTiles)
                .Append(" (").Append(_check.HarvestReadyTiles).Append(tree ? " grown)" : " ripe)");
            if (_check.HarvestTiles == 0)
                _sb.Append(tree ? "\nPlant trees nearby with the Tree tool." : "\nPlant fields nearby with the Field tool.");
        }
        if (def.IsMountainSite && _hover is { } rock)
        {
            var quarry = def.QuarrySlots > 0;
            _sb.Append(quarry ? "\nBuild on a mountain edge. No road needed." : "\nBuild on the edge of surveyed iron rock.");
            var entrance = MiningRules.Entrance(rock, BuildRotation);
            if (!MiningRules.IsEntranceValid(Sim, Player, rock, BuildRotation))
                _sb.Append("\nNeeds a clear entrance in your territory.");
            else
                _sb.Append(quarry ? "\nBlue tile · worker entrance" :
                        _check.WouldBeConnected ? "\nCart pickup connected" : "\nConnect the blue tile for cart pickup")
                    .Append(" (").Append(entrance.X).Append(", ").Append(entrance.Y).Append(')');
            if (quarry) _sb.Append("\nWorkplaces: ").Append(def.QuarrySlots);
        }
        if (def.QuarryRange > 0 && _check.Items.Count > 0)
        {
            var first = _check.Items[0];
            _sb.Append("\nWalking range: ").Append(def.QuarryRange).Append(" tiles");
            var target = QuarryRules.FindQuarry(Sim, Player, def, first.Origin, first.Rotation)
                ?? QuarryRules.FindQuarry(Sim, Player, def, first.Origin, first.Rotation, false);
            if (target == null)
                _sb.Append("\nNo reachable quarry. Keep a clear path to its entrance.");
            else
            {
                var used = QuarryRules.Occupancy(Sim, target);
                var slots = Sim.Content.GetBuilding(target.DefId).QuarrySlots;
                _sb.Append("\nQuarry · ").Append(used).Append('/').Append(slots).Append(" workplaces occupied");
                var tint = used < slots ? new Color(.24f, .94f, .54f, .82f) : Palette.TileInvalid;
                _preview.Tile(MiningRules.Entrance(target.Origin, target.Rotation), tint);
            }
        }
        if (def.FetchRadius > 0 && def.Recipe is { } fetchRecipe && _check.Items.Count > 0) DrawCatchment(def, fetchRecipe, _check.Items[0]);
        else if (!def.RequiresRoad && def.Recipe is { Outputs.Count: > 0 } && !def.IsMountainSite && Mode == ToolMode.Building)
            _sb.Append("\nNo road needed: processors in reach send carriers.");
        if ((def.IsMountainSite || def.RequiredFertility != null || Mode == ToolMode.FoundSettlement)
            && _hover is { } hoverTile && Sim.Map.GetIsland(hoverTile) is { } island)
            _sb.Append('\n').Append(GameText.Survey(Sim, Player, island,
                def.IsMountainSite && Sim.Map.GetTerrain(hoverTile) == TerrainType.Rock ? hoverTile : null));
        AppendProblem();
        if (_check.AnyValid && Mode == ToolMode.Building && def.RequiresRoad && !_check.WouldBeConnected)
            _sb.Append("\nHint: connect it to a road");
        _sb.Append(Mode == ToolMode.FoundSettlement ? "\nThe quay faces the water  [R] other water side  [RMB] cancel"
            : def.IsResidence ? "\n[R] rotate  [drag] fill area  [RMB] cancel" : "\n[R] rotate  [RMB] cancel");
    }

    // DD-009: square catchment outline and the source each input's carrier would use from here.
    private void DrawCatchment(BuildingDefinition def, RecipeDefinition recipe, PlacementItem first)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, first.Rotation);
        var r = def.FetchRadius;
        var edge = new Color(1f, .85f, .35f, .5f);
        for (var x = -r; x < w + r; x++)
        {
            Edge(first.Origin.Offset(x, -r), edge);
            Edge(first.Origin.Offset(x, h + r - 1), edge);
        }
        for (var y = -r + 1; y < h + r - 1; y++)
        {
            Edge(first.Origin.Offset(-r, y), edge);
            Edge(first.Origin.Offset(w + r - 1, y), edge);
        }
        foreach (var input in recipe.Inputs)
        {
            var name = GameText.ResourceName(Sim, input.Resource);
            _sb.Append("\nFetches ").Append(name).Append(" within ").Append(r).Append(" tiles");
            // A producer in reach counts even before it has produced anything (DD-009).
            if (!Sim.Map.InBounds(first.Origin) ||
                CarrierRules.FindSource(Sim, Player, def, first.Origin, first.Rotation, input.Resource, requireStock: false) is not { } source)
            {
                _sb.Append(" · no source in reach");
                continue;
            }
            var sdef = Sim.Content.GetBuilding(source.DefId);
            _sb.Append(" · from ").Append(sdef.Name);
            var (sw, sh) = Footprint.RotatedSize(sdef.Footprint.Width, sdef.Footprint.Height, source.Rotation);
            var tint = sdef.IsWarehouse ? new Color(.4f, .75f, 1f, .6f) : new Color(.24f, .94f, .54f, .6f);
            for (var y = 0; y < sh; y++)
            for (var x = 0; x < sw; x++)
                _preview.Tile(source.Origin.Offset(x, y), tint);
        }
    }

    private void Edge(TilePos tile, Color color)
    {
        if (Sim.Map.InBounds(tile)) _preview.Tile(tile, color);
    }

    private void DrawRoads(bool removing)
    {
        foreach (var t in _check.Tiles)
        {
            var color = removing
                ? (t.IsValid ? Palette.TileDemolish : Palette.TileInvalid)
                : t.Status == PlacementTileStatus.ExistingRoad ? Palette.TileExisting
                : PreviewRenderer.TileColor(t.IsValid, _check.Items[t.ItemIndex].IsValid);
            _preview.Tile(t.Pos, color);
        }
        if (removing)
        {
            _sb.Append("Remove road");
            if (_check.ValidCount > 0) _sb.Append("  ").Append(_check.ValidCount).Append(" tiles (no refund)");
        }
        else
        {
            _sb.Append(Mode switch
            {
                ToolMode.Quay => "Quay",
                ToolMode.Bridge => "Bridge",
                _ => RoadTypes.Definition(Sim.Content.Balance, RoadSurface)?.Name ?? "Road",
            });
            if (_check.NewTileCount > 0) _sb.Append("  ").Append(_check.NewTileCount).Append(" tiles");
            _sb.Append("\nCost: ").Append(GameText.Cost(Sim, _check.TotalCoins, _check.TotalGoods));
        }
        AppendProblem();
        if (!removing && Mode == ToolMode.Quay) _sb.Append("\nOnly on beach · connects like a road");
        if (!removing && Mode == ToolMode.Bridge) _sb.Append("\nOnly across rivers · connects like a road");
        if (!removing && Mode == ToolMode.Road && RoadTypes.Definition(Sim.Content.Balance, RoadSurface) is { } surface)
            _sb.Append("\nCarts and carriers ").Append(surface.SpeedFactor.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))
                .Append("x faster · paves over existing roads");
        _sb.Append(_dragging ? "\n[release] build  [RMB] cancel drag" : "\n[drag] draw path  [RMB] cancel");
    }

    private string HarvestFieldName(HarvestDefinition harvest) =>
        harvest.Crop is { } c && Sim.Content.FindCrop(c) is { } crop ? GameText.ResourceName(Sim, crop.Resource) + " fields" : "Fields";

    // DD-011: tree / field planting preview, cost and growth time.
    private void DrawPlant(TilePos hover)
    {
        foreach (var t in _check.Tiles)
        {
            var itemValid = t.ItemIndex < _check.Items.Count && _check.Items[t.ItemIndex].IsValid;
            _preview.Tile(t.Pos, PreviewRenderer.TileColor(t.IsValid, itemValid));
        }
        var crop = PlantCrop is null ? null : Sim.Content.FindCrop(PlantCrop);
        _sb.Append(crop?.Name ?? "Tree");
        if (_check.Items.Count > 1) _sb.Append("  x").Append(_check.ValidCount).Append('/').Append(_check.Items.Count);
        _sb.Append("\nCost: ").Append(GameText.Cost(Sim, _check.Items.Count > 1 ? _check.TotalCoins : _check.RequestedCoins,
            _check.Items.Count > 1 ? _check.TotalGoods : _check.RequestedGoods));
        var brown = Sim.Map.InBounds(hover) && SoilRules.IsBrown(Sim, Sim.Map.Index(hover));
        var seconds = Sim.Map.InBounds(hover) ? SoilRules.GrowthSeconds(Sim, Sim.Map.Index(hover), crop?.Id)
            : crop?.GrowthSeconds ?? Sim.Content.Balance.TreeGrowthSeconds;
        _sb.Append(crop is null ? "\nGrown after " : "\nRipe after ").Append(seconds.ToString("0")).Append(" s");
        _sb.Append(crop is null ? " · on grass, beach or cleared forest" : " · on grass");
        if (crop is not null && brown)
            _sb.Append("\nBrown soil: fields grow ").Append(Sim.Content.Balance.BrownSoilGrowthFactor.ToString("0.#")).Append("x slower");
        if (crop is not null && Sim.Map.GetIsland(hover) is { } island)
            _sb.Append("\nNeeds fertility: ").Append(Sim.Content.FindFertility(crop.Fertility)?.Name ?? crop.Fertility)
                .Append('\n').Append(GameText.Survey(Sim, Player, island, null));
        AppendProblem();
        _sb.Append(_dragging ? "\n[release] plant  [RMB] cancel drag" : "\n[drag] fill area  [RMB] cancel");
    }

    private void DrawDemolish(TilePos hover)
    {
        var bid = _demolishBuildingId != 0 ? _demolishBuildingId : (_dragging ? 0 : Sim.Grid.BuildingAt(hover));
        if (bid != 0 && Sim.State.Buildings.TryGetValue(bid, out var b))
        {
            var def = Sim.Content.GetBuilding(b.DefId);
            // DD-026: the Trading Post is only demolishable once no other building of its settlement exists.
            var coreBlocked = def.IsSettlementCore && DemolishBuildingCommand.HasOtherBuildings(Sim, b);
            var own = b.OwnerId == Player && !coreBlocked;
            foreach (var t in Footprint.Tiles(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation))
                _preview.Tile(t, own ? Palette.TileDemolish : Palette.TileInvalid);
            _sb.Append("Demolish ").Append(def.Name);
            if (b.OwnerId != Player) _sb.Append("\nNot yours");
            else if (coreBlocked) _sb.Append("\nDemolish all other buildings on this island first");
            else
            {
                TooltipOk = true;
                var full = b.Construction == Simulation.State.ConstructionState.UnderConstruction;
                if (b.IsRuin) _sb.Append("\nRefund: none (ruin)");
                else _sb.Append(full ? "\nRefund: full (still under construction)" : $"\nRefund: {(int)(Sim.Content.Balance.DemolishRefundFraction * 100)}% of build cost");
                if (def.IsSettlementCore) _sb.Append("\nAbandons the island: roads, plantings and stored goods are lost");
            }
            return;
        }
        if (_dragging ? _demolishVegetation : IsClearableVegetation(hover))
        {
            foreach (var t in _check.Tiles)
                _preview.Tile(t.Pos, t.IsValid ? Palette.TileDemolish : Palette.TileInvalid);
            _sb.Append("Clear trees and fields");
            if (_check.ValidCount > 0) _sb.Append("  ").Append(_check.ValidCount).Append(" tiles (no refund)");
            AppendProblem();
            _sb.Append(_dragging ? "\n[release] clear  [RMB] cancel drag" : "\n[drag] clear area  [RMB] cancel");
            return;
        }
        DrawRoads(true);
    }

    private void AppendProblem()
    {
        if (_check.AllValid || (_check.Items.Count > 1 && _check.AnyValid))
        {
            TooltipOk = _check.AnyValid;
            return;
        }
        var text = ProblemText();
        if (text.Length > 0) _sb.Append('\n').Append(text);
    }

    /// <summary>Most specific reason: the first blocked tile, else the item reason.</summary>
    private string ProblemText()
    {
        if (_check.PrimaryReason is CommandRejectReason.InvalidPlacement or CommandRejectReason.NotInTerritory)
        {
            foreach (var t in _check.Tiles)
                if (!t.IsValid) return GameText.TileStatus(t.Status, Sim.Map.InBounds(t.Pos) ? Sim.Map.GetTerrain(t.Pos) : null);
        }
        if (_check.PrimaryReason == CommandRejectReason.None) return _check.Items.Count == 0 ? "" : Mode is ToolMode.Quay or ToolMode.Bridge ? "Already built" : "Road already built";
        return GameText.Rejection(_check.PrimaryReason, _check.Detail);
    }

    // ---------------------------------------------------------------- submit

    private void SubmitBuildings()
    {
        var def = CurrentDef!;
        if (!_check.AnyValid)
        {
            Feedback?.Invoke(ProblemText());
            return;
        }
        if (_check.Items.Count == 1)
        {
            var item = _check.Items[0];
            _driver.Submit(new PlaceBuildingCommand(def.Id, item.Origin, item.Rotation));
            return;
        }
        var origins = new List<TilePos>(_check.Items.Count);
        foreach (var item in _check.Items)
            if (item.IsValid) origins.Add(item.Origin);
        _driver.Submit(new PlaceBuildingsCommand(def.Id, origins, BuildRotation));
    }

    private void SubmitFound()
    {
        if (!_check.AllValid)
        {
            Feedback?.Invoke(ProblemText());
            return;
        }
        var item = _check.Items[0];
        _driver.Submit(new FoundSettlementCommand(ShipId, item.Origin, item.Rotation));
    }

    private void SubmitRoads()
    {
        _submit.Clear();
        foreach (var t in _check.Tiles)
            if (t.Status == PlacementTileStatus.Valid) _submit.Add(t.Pos);
        if (_submit.Count == 0)
        {
            var text = ProblemText();
            if (text.Length > 0) Feedback?.Invoke(text);
            return;
        }
        _driver.Submit(new PlaceRoadCommand(_submit.ToArray(), CurrentRoadKind));
    }

    private void SubmitDemolish()
    {
        if (_demolishBuildingId != 0)
        {
            var id = _demolishBuildingId;
            _demolishBuildingId = 0;
            if (_hover is { } h && Sim.Grid.BuildingAt(h) != id) return; // released elsewhere = cancel
            var cmd = new DemolishBuildingCommand(id);
            var result = _driver.Validate(cmd);
            if (!result.Success)
            {
                Feedback?.Invoke(GameText.Rejection(result.Reason, result.Detail));
                return;
            }
            _driver.Submit(cmd);
            return;
        }
        _submit.Clear();
        foreach (var t in _check.Tiles)
            if (t.IsValid) _submit.Add(t.Pos);
        if (_submit.Count == 0) return;
        if (_demolishVegetation) _driver.Submit(new ClearVegetationCommand(_submit.ToArray()));
        else _driver.Submit(new RemoveRoadCommand(_submit.ToArray()));
        _demolishVegetation = false;
    }

    private void SubmitPlant()
    {
        _submit.Clear();
        foreach (var item in _check.Items)
            if (item.IsValid) _submit.Add(item.Origin);
        if (_submit.Count == 0)
        {
            var text = ProblemText();
            if (text.Length > 0) Feedback?.Invoke(text);
            return;
        }
        _driver.Submit(new PlantCommand(_submit.ToArray(), PlantCrop));
    }
}
