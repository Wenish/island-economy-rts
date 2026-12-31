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
using Tone = IslandEconomyRTS.Client.UI.Kit.Tone;

namespace IslandEconomyRTS.Client.Build;

public enum ToolMode
{
    None,
    Building,
    Road,
    /// <summary>DD-015: Kai (quay) walkway, drawn like a road but only on beach.</summary>
    Quay,
    Demolish,
    FoundSettlement,
    /// <summary>DD-011: plant trees (<see cref="BuildTool.PlantCrop"/> null) or crop fields, drag fills a rectangle.</summary>
    Plant,
}

/// <summary>World clicks while no build tool is active (selection, box drag, ship orders).</summary>
public interface IWorldClickHandler
{
    void LeftButton(InputEventMouseButton e);
    /// <summary>Returns true if the click was used (an order was issued or attempted).</summary>
    bool RightClick(InputEventMouseButton e);
}

/// <summary>Grid build tool (DD-001) and world click handling. Snaps footprints to tiles, previews every tile
/// with <see cref="PlacementCheck"/> (H03: green fits, red blocked tile, amber rule broken), rotates in 90 degree
/// steps (R, Shift/Ctrl/Cmd + wheel), places on left click and stays active, cancels with right click / Esc.
/// Roads: press-drag draws an L-shaped path, rivers on it get a bridge (DD-093). Residences: press-drag fills a rectangle. Fills <see cref="Tip"/>
/// and <see cref="Badges"/> for the HUD. Only submits commands; never mutates the simulation.</summary>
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

    private TilePos? _hover;
    private TilePos? _facedRock;
    /// <summary>Tile on which the player turned a gate with R: it keeps this side there (DD-161).</summary>
    private TilePos? _turnedGate;
    private bool _dragging;
    private TilePos _dragStart;
    private int _demolishBuildingId;
    private bool _demolishVegetation;
    private long _lastKey = long.MinValue;
    private bool _dirty = true;
    /// <summary>DD-109: the previewed founding site is fine but out of range; the ship sails to this water tile first.</summary>
    private TilePos? _voyage;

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

    /// <summary>Plain text of <see cref="Tip"/> (tests and diagnostics).</summary>
    public string TooltipText { get; private set; } = "";
    public bool TooltipVisible => Mode != ToolMode.None && _hover is not null && TooltipText.Length > 0;
    public bool TooltipOk { get; private set; }

    /// <summary>H03 info card content of the current preview: title, status pill, reason, cost, rows, notes.</summary>
    public PlacementTip Tip { get; } = new();
    /// <summary>Changes whenever <see cref="Tip"/> or <see cref="Badges"/> were rebuilt.</summary>
    public int TipVersion { get; private set; }
    /// <summary>Tile under the cursor (or <see cref="ForcedHover"/>), null over the HUD or off the map.</summary>
    public TilePos? HoverTile => _hover;

    /// <summary>H03 badge over a raw-good producer near a processor being placed: in reach of its carrier or too far.</summary>
    public readonly record struct SupplierBadge(Vector3 World, string Resource, bool InReach);
    private readonly List<SupplierBadge> _badges = new();
    /// <summary>Producer badges of the current building preview (empty for other tools).</summary>
    public IReadOnlyList<SupplierBadge> Badges => _badges;

    public event Action? ModeChanged;
    /// <summary>Immediate local feedback (e.g. clicking an invalid spot); shown as a toast.</summary>
    public event Action<string>? Feedback;
    /// <summary>A building or settlement placement was submitted (the tool stays active for buildings, founding closes it).</summary>
    public event Action? Placed;
    /// <summary>DD-109: a ship was sent to a founding site out of range (ship id, water in front of the quay).</summary>
    public event Action<int, TilePos>? FoundingVoyage;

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
        _suggestions = new PreviewRenderer { Name = "Suggestions" };
        AddChild(_suggestions);
        _suggestions.Initialize(heights);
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
        Suggestions?.Pick();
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
        // DD-109: say at once what is missing; the player may still look for a site.
        if (MissingForFounding() is { Length: > 0 } missing) Feedback?.Invoke(missing);
    }

    public void Cancel() => SetMode(ToolMode.None, null);

    private void SetMode(ToolMode mode, string? buildingId)
    {
        _facedRock = null;
        _turnedGate = null;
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
        if (mode == ToolMode.None)
        {
            _preview.Clear();
            _badges.Clear();
            Tip.Clear();
            TooltipText = "";
            TipVersion++;
        }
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
            for (var turn = 1; turn < 4; turn++)
            {
                var candidate = Footprint.NormalizeRotation(BuildRotation + dir * turn);
                if (SnapToFace(CurrentDef, origin, candidate) is not { } face || face.Rotation != candidate) continue;
                BuildRotation = candidate;
                _dirty = true;
                return;
            }
        }
        if (CurrentDef is { } def && ShoreDocks.IsWaterfront(def.Id) && _hover is { } shore)
        {
            // The pier always faces the sea; R switches between the water sides, if there are several.
            for (var turn = 1; turn < 4; turn++)
            {
                var candidate = Footprint.NormalizeRotation(BuildRotation + dir * turn);
                if (ShoreDocks.SeaFront(Sim.Map, def, OriginFor(shore, candidate), candidate) == 0) continue;
                BuildRotation = candidate;
                _dirty = true;
                return;
            }
            if (ShoreDocks.SeaFront(Sim.Map, def, OriginFor(shore), BuildRotation) > 0) return;
        }
        _turnedGate = _hover;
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
            case ToolMode.Quay: SubmitRoads(); break;
            case ToolMode.Demolish: SubmitDemolish(); break;
            case ToolMode.Plant: SubmitPlant(); break;
        }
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
        UpdateHoverFromMouse();
        UpdateSuggestions(delta);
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
            && _camera.GroundPoint(cursor, _heights.MaxHeight) is { } top && _camera.GroundPoint(cursor, 0) is { } bottom
            && _heights.PickMountain(top, bottom) is { } rock)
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
    /// prefers, in this order: a free site (whatever the ship's distance and cargo, DD-109), the <paramref name="preferred"/> rotation, the nearest.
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
            if (!PlacementCheck.CheckFoundSettlement(Sim, Player, ShipId, origin, rotation, _foundScratch) && _foundScratch.PrimaryReason
                is not (CommandRejectReason.OutOfRange or CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources)) score += 1000;
            if (score >= bestScore) continue;
            bestScore = score;
            best = (origin, rotation);
        }
        return best;
    }

    /// <summary>Tiles around the cursor searched for a mine or quarry site: a high mountain hides its own edge.</summary>
    private const int FaceSnapRadius = 4;

    /// <summary>DD-090: mines and quarries snap to the nearest straight face around the cursor where they can be built now, or
    /// at least have a clear entrance. At similar distance a face with a connected road wins; a given
    /// <paramref name="preferred"/> rotation (R key) always wins. Null if there is none.</summary>
    private (TilePos Origin, int Rotation)? SnapToFace(BuildingDefinition def, TilePos hover, int? preferred)
    {
        (TilePos, int)? best = null;
        var bestScore = double.MaxValue;
        for (var dy = -FaceSnapRadius; dy <= FaceSnapRadius; dy++)
        for (var dx = -FaceSnapRadius; dx <= FaceSnapRadius; dx++)
        {
            var origin = hover.Offset(dx, dy);
            if (!Sim.Map.InBounds(origin) || Sim.Map.GetTerrain(origin) != TerrainType.Rock) continue;
            for (var rotation = 0; rotation < 4; rotation++)
            {
                if (!Footprint.Tiles(origin, def.Footprint.Width, def.Footprint.Height, rotation).All(t => _heights.SolidRock(t.X, t.Y))
                    || !MiningRules.IsEntranceValid(Sim, Player, def, origin, rotation)) continue;
                var (cx, cy) = Footprint.Center(origin, def.Footprint.Width, def.Footprint.Height, rotation);
                var score = (cx - hover.X - 0.5) * (cx - hover.X - 0.5) + (cy - hover.Y - 0.5) * (cy - hover.Y - 0.5);
                if (preferred is { } wanted && rotation != wanted) score += 1000;
                if (def.QuarrySlots == 0 && Sim.Grid.IsMineConnected(origin, def, rotation, Player)) score -= 1.5;
                PlacementCheck.CheckBuildings(Sim, Player, def.Id, [origin], rotation, _foundScratch);
                if (_foundScratch.Tiles.Any(t => !t.IsValid)) score += 10000;
                if (score >= bestScore) continue;
                bestScore = score;
                best = (origin, rotation);
            }
        }
        return best;
    }

    private void Recompute()
    {
        _check.Clear();
        _origins.Clear();
        _path.Clear();
        _voyage = null;
        if (_hover is not { } hover) return;
        switch (Mode)
        {
            case ToolMode.Building:
            {
                var def = CurrentDef!;
                var origin = OriginFor(hover);
                if (!_dragging) BuildRotation = ShoreDocks.Facing(Sim.Map, def, origin, BuildRotation);
                if (_dragging && def.IsResidence)
                    GridShapes.RectangleFill(_dragStart, origin, def.Footprint.Width, def.Footprint.Height, BuildRotation, _origins);
                else if (_dragging && IsWallPiece(def))
                {
                    // DD-071: walls, palisades and 1x1 gates are dragged along an L-shaped line like roads.
                    GridShapes.LPath(_dragStart, origin, _origins, HorizontalFirst(origin));
                    if (_origins.Count > PlacementCheck.MaxItems) _origins.RemoveRange(PlacementCheck.MaxItems, _origins.Count - PlacementCheck.MaxItems);
                }
                else
                {
                    if (def.IsMountainSite && SnapToFace(def, hover, _facedRock == hover ? BuildRotation : null) is { } face)
                        (origin, BuildRotation) = face;
                    if (def.IsMountainSite) _facedRock = hover;
                    _origins.Add(origin);
                }
                PlacementCheck.CheckBuildings(Sim, Player, def.Id, _origins, BuildRotation, _check);
                if (_turnedGate != hover) TurnGateToRoad(def, hover);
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
                if (!PlacementCheck.CheckFoundSettlement(Sim, Player, ShipId, origin, BuildRotation, _check) && _check.PrimaryReason == CommandRejectReason.OutOfRange)
                    _voyage = PlacementCheck.FoundingApproach(Sim, Sim.State.Ships[ShipId], origin, BuildRotation);
                break;
            }
            case ToolMode.Road:
            case ToolMode.Quay:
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

    /// <summary>DD-161: a wide gate lies across the road below the cursor: turn it by a quarter when that lets the road through.</summary>
    private void TurnGateToRoad(BuildingDefinition def, TilePos hover)
    {
        if (!def.Gate || def.Footprint.Width == def.Footprint.Height || !AcrossRoad()) return;
        var before = BuildRotation;
        BuildRotation = Footprint.NormalizeRotation(before + 1);
        Check();
        if (!AcrossRoad()) return;
        BuildRotation = before;
        Check();

        bool AcrossRoad() => _check.Tiles.Any(t => t.Status == PlacementTileStatus.OccupiedByRoad);
        void Check()
        {
            _origins.Clear();
            _origins.Add(OriginFor(hover));
            PlacementCheck.CheckBuildings(Sim, Player, def.Id, _origins, BuildRotation, _check);
        }
    }

    /// <summary>Own planted trees/fields, or natural trees inside own territory (DD-012).</summary>
    private bool IsClearableVegetation(TilePos tile) => PlacementCheck.CanClearVegetation(Sim, Player, tile);

    private RoadKind CurrentRoadKind => Mode == ToolMode.Quay ? RoadKind.Quay : RoadSurface;

    private static bool IsWallPiece(BuildingDefinition def) =>
        def.Category == BuildingCategory.Military && def.Footprint is { Width: 1, Height: 1 } && def.Defense is not null && !def.TrainsUnits;

    private bool HorizontalFirst(TilePos hover) => Math.Abs(hover.X - _dragStart.X) >= Math.Abs(hover.Y - _dragStart.Y);

    // ---------------------------------------------------------------- visuals + tooltip

    private void Draw()
    {
        _preview.Begin();
        Tip.Clear();
        _badges.Clear();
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
        TooltipText = Tip.ToPlainText();
        TipVersion++;
    }

    private static string F1(double v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>DD-158: the masonry a wall or tower gets at the edge of the island, so its ghost does not float.</summary>
    private void DrawFoundations(BuildingDefinition def)
    {
        if (!ShoreDocks.HasFoundation(def)) return;
        _planned.Clear();
        foreach (var t in _check.Tiles)
            if (Sim.Map.InBounds(t.Pos)) _planned.Add(Sim.Map.Index(t.Pos));
        var wall = ShoreDocks.OnTimber(def) ? RoadMeshes.TimberWall : RoadMeshes.QuayWall;
        foreach (var item in _check.Items)
        {
            ShoreDocks.Foundation(Sim, def, item.Origin, item.Rotation, _foundation, _planned);
            foreach (var (tile, open) in _foundation)
                for (var s = 0; s < ShoreDocks.Sides.Length; s++)
                    if ((open >> s & 1) != 0) _preview.Ghost(wall, RoadRenderer.WallAt(tile, s), item.IsValid);
        }
    }

    private readonly HashSet<int> _planned = [];
    private readonly List<(TilePos Tile, int Open)> _foundation = [];

    private void DrawBuildings()
    {
        var def = CurrentDef!;
        var mesh = BuildingMeshFactory.Get(def.VisualId, def.Footprint.Width, def.Footprint.Height);
        foreach (var t in _check.Tiles)
        {
            var itemValid = _voyage is not null || (t.ItemIndex < _check.Items.Count && _check.Items[t.ItemIndex].IsValid);
            _preview.Tile(t.Pos, PreviewRenderer.TileColor(t.Status, itemValid));
        }
        foreach (var item in _check.Items)
            _preview.Ghost(mesh, BuildingRenderer.BuildingTransform(_heights, def, item.Origin, item.Rotation), item.IsValid || _voyage is not null, def.IsMountainSite);
        DrawFoundations(def);

        var found = Mode == ToolMode.FoundSettlement;
        Tip.Title = found ? "Found a settlement" : def.Name;
        if (_check.Items.Count > 1) Tip.Title += " x" + _check.Items.Count;
        if (_voyage is not null)
        {
            TooltipOk = true;
            SetStatus("Ship sails here", Tone.Success, null);
        }
        else ApplyStatus(true, "Can build");
        AddCost(_check.RequestedCoins, _check.RequestedGoods);
        if (_check.Items.Count > 1) Tip.Row("Fits", $"{_check.ValidCount} of {_check.Items.Count}", _check.AllValid ? Tone.Neutral : Tone.Warning);
        if (found) Tip.Note("Goods come from the ship cargo. The quay faces the water.");

        if (_check.Items.Count > 0)
        {
            var first = _check.Items[0];
            _preview.Coverage(CoverageOverlay.Build(Sim, _heights, def, first.Origin, first.Rotation, Player));
            DrawReach(def, first);
            if (def.IsMountainSite)
            {
                var tint = MiningRules.IsEntranceValid(Sim, Player, def, first.Origin, first.Rotation)
                    ? new Color(.15f, .85f, 1f, .85f) : PreviewRenderer.Blocked;
                foreach (var entrance in MiningRules.Entrances(first.Origin, def, first.Rotation))
                    _preview.Tile(entrance, tint);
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
        }

        var efficiency = 1.0;
        var exact = true;
        if (_check.NaturalResourceTiles >= 0 && def.NaturalResource is { } res)
        {
            var usable = _check.UsableResourceTiles;
            efficiency = res.MinTiles <= 0 ? (usable > 0 ? 1 : 0) : Math.Min(1, usable / res.MinTiles);
            var name = Sim.Content.FindNaturalResource(res.Resource)?.Name ?? res.Resource;
            Tip.Row($"{name} tiles", $"{F1(usable)} of {res.MinTiles}", efficiency >= 1 ? Tone.Neutral : Tone.Warning);
        }
        if (_check.HarvestTiles >= 0 && def.Harvest is { } harvest)
        {
            var tree = harvest.Target == HarvestTarget.Tree;
            Tip.Row(tree ? "Trees in range" : HarvestFieldName(harvest) + " in range",
                $"{_check.HarvestTiles}, {_check.HarvestReadyTiles} {(tree ? "grown" : "ripe")}", _check.HarvestTiles == 0 ? Tone.Warning : Tone.Neutral);
            if (_check.HarvestTiles == 0)
                Tip.Note(tree ? "Plant trees nearby with the Tree tool." : "Plant fields nearby with the Field tool.");
            exact = false;
            if (_check.HarvestTiles == 0) efficiency = 0;
        }
        if (def.IsMountainSite && _hover is { } rock)
        {
            var quarry = def.QuarrySlots > 0;
            Tip.Note(quarry ? "Build on a straight mountain edge (2 x 1). No road needed." : "Build on a straight surveyed mountain edge (2 x 1).");
            var site = _check.Items.Count > 0 ? _check.Items[0].Origin : rock;
            if (!MiningRules.IsEntranceValid(Sim, Player, def, site, BuildRotation))
                Tip.Note("Needs a clear entrance in your territory.");
            else if (quarry)
                Tip.Note("Blue tiles show the worker entrance.");
            else
                Tip.Row("Cart pickup", _check.WouldBeConnected ? "Connected" : "Connect a blue tile", _check.WouldBeConnected ? Tone.Success : Tone.Warning);
            if (quarry) Tip.Row("Workplaces", def.QuarrySlots.ToString(System.Globalization.CultureInfo.InvariantCulture));
            exact = false;
        }
        if (def.QuarryRange > 0 && _check.Items.Count > 0)
        {
            var first = _check.Items[0];
            Tip.Row("Walking range", $"{def.QuarryRange} tiles");
            var target = QuarryRules.FindQuarry(Sim, Player, def, first.Origin, first.Rotation)
                ?? QuarryRules.FindQuarry(Sim, Player, def, first.Origin, first.Rotation, false);
            if (target == null)
            {
                Tip.Row("Quarry", "None in reach", Tone.Warning);
                Tip.Note("Keep a clear path to the quarry entrance.");
                efficiency = 0;
            }
            else
            {
                var used = QuarryRules.Occupancy(Sim, target);
                var quarryDef = Sim.Content.GetBuilding(target.DefId);
                var free = used < quarryDef.QuarrySlots;
                Tip.Row("Quarry", $"{used} of {quarryDef.QuarrySlots} workplaces used", free ? Tone.Neutral : Tone.Warning);
                var tint = free ? PreviewRenderer.Fits : PreviewRenderer.Blocked;
                foreach (var entrance in MiningRules.Entrances(target.Origin, quarryDef, target.Rotation))
                    _preview.Tile(entrance, tint);
            }
        }
        if (def.FetchRadius > 0 && def.Recipe is { } fetchRecipe && _check.Items.Count > 0)
            efficiency = Math.Min(efficiency, DrawCatchment(def, fetchRecipe, _check.Items[0]));
        else if (!def.RequiresRoad && def.Recipe is { Outputs.Count: > 0 } && !def.IsMountainSite && Mode == ToolMode.Building)
            Tip.Note("No road needed: processors in reach send carriers.");
        if (Mode == ToolMode.Building && def.RequiresRoad && !def.IsMountainSite)
            Tip.Row("Road to Trading Post", _check.WouldBeConnected ? "Connected" : "Not connected", _check.WouldBeConnected ? Tone.Success : Tone.Warning);
        if (Mode == ToolMode.Building && def.Recipe is { Outputs.Count: > 0 } recipe && recipe.CycleSeconds > 0)
        {
            var output = recipe.Outputs[0];
            var perMinute = output.Amount * 60.0 / recipe.CycleSeconds * efficiency;
            Tip.Row("Expected output", $"{(exact ? "" : "up to ")}{F1(perMinute)} {GameText.ResourceName(Sim, output.Resource)} / min",
                efficiency <= 0 ? Tone.Warning : Tone.Neutral);
        }
        if ((def.IsMountainSite || def.RequiredFertility != null || found)
            && _hover is { } hoverTile && Sim.Map.GetIsland(hoverTile) is { } island)
            Tip.Note(GameText.Survey(Sim, Player, island,
                def.IsMountainSite && Sim.Map.GetTerrain(hoverTile) == TerrainType.Rock ? hoverTile : null));
        if (_check.Items.Count > 0) AddSuggestionTip(def, _check.Items[0]);
    }

    /// <summary>DD-099: marks the houses the service building would serve at this site and counts them in the info card.</summary>
    private void DrawReach(BuildingDefinition def, PlacementItem first)
    {
        if (def.ServiceId is null || def.ServiceRadius <= 0 || Mode != ToolMode.Building || !Sim.Map.InBounds(first.Origin)) return;
        var planned = new BuildingState { DefId = def.Id, Origin = first.Origin, Rotation = first.Rotation, OwnerId = Player, SettlementId = first.SettlementId };
        var reach = _preview.Reach;
        reach.Show(Sim, planned, !def.RequiresRoad || _check.WouldBeConnected);
        var fire = def.ServiceId == Sim.Content.Balance.FireStationServiceId;
        Tip.Row(fire ? "Buildings protected" : "Houses served", reach.ServedCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
            reach.ServedCount > 0 ? Tone.Success : Tone.Warning);
        if (reach.NoRoadCount > 0) Tip.Row("In reach without road", reach.NoRoadCount.ToString(System.Globalization.CultureInfo.InvariantCulture), Tone.Warning);
    }

    /// <summary>Buildings the current preview marks as served and as in reach without a road (tests).</summary>
    public (int Served, int NoRoad) PreviewReach => (_preview.Reach.ServedCount, _preview.Reach.NoRoadCount);

    /// <summary>DD-009 carrier catchment: per input the producers of the settlement in reach (with a badge each,
    /// plus in reach, cross too far), the source the carrier would use and the supply share. Returns the expected
    /// efficiency (0..1) from the producers in reach, 1 when a marketplace supplies the input.</summary>
    private double DrawCatchment(BuildingDefinition def, RecipeDefinition recipe, PlacementItem first)
    {
        var r = def.FetchRadius;
        var efficiency = 1.0;
        var settlement = Sim.Map.InBounds(first.Origin) && Sim.Grid.TerritoryOwnerAt(first.Origin) == Player ? Sim.Grid.TerritoryAt(first.Origin) : 0;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, first.Rotation);
        var names = new List<string>(recipe.Inputs.Count);
        foreach (var input in recipe.Inputs)
        {
            names.Add(GameText.ResourceName(Sim, input.Resource));
            var inReach = 0;
            var total = 0;
            var supply = 0.0;
            foreach (var b in Sim.State.Buildings.Values)
            {
                if (settlement == 0 || b.SettlementId != settlement || b.OwnerId != Player || b.IsRuin) continue;
                var bdef = Sim.Content.GetBuilding(b.DefId);
                if (bdef.Recipe is not { } pr || pr.CycleSeconds <= 0) continue;
                var amount = 0;
                foreach (var o in pr.Outputs)
                    if (o.Resource == input.Resource) amount += o.Amount;
                if (amount == 0) continue;
                total++;
                var (bw, bh) = EconomyUtilSize(bdef, b);
                var reach = Gap(first.Origin.X, first.Origin.X + w - 1, b.Origin.X, b.Origin.X + bw - 1) <= r
                         && Gap(first.Origin.Y, first.Origin.Y + h - 1, b.Origin.Y, b.Origin.Y + bh - 1) <= r;
                if (reach)
                {
                    inReach++;
                    supply += amount * 60.0 / pr.CycleSeconds;
                }
                var (cx, cy) = Footprint.Center(b.Origin, bdef.Footprint.Width, bdef.Footprint.Height, b.Rotation);
                var distance = Math.Max(Math.Abs(cx - (first.Origin.X + w / 2.0)), Math.Abs(cy - (first.Origin.Y + h / 2.0)));
                if (distance <= r * 2 + 8)
                    _badges.Add(new SupplierBadge(new Vector3((float)cx, _heights.HeightAt((float)cx, (float)cy) + 1.4f, (float)cy), input.Resource, reach));
            }
            var label = ProducerLabel(input.Resource);
            BuildingState? source = null;
            if (Sim.Map.InBounds(first.Origin))
                source = CarrierRules.FindSource(Sim, Player, def, first.Origin, first.Rotation, input.Resource, requireStock: false);
            var fromMarket = source is not null && Sim.Content.GetBuilding(source.DefId).IsWarehouse;
            var value = total == 0 ? (fromMarket ? "From the Marketplace" : "None on the island") : $"{inReach} of {total}";
            Tip.Row(label + " in reach", value, inReach > 0 || fromMarket ? Tone.Neutral : Tone.Warning);
            var demand = input.Amount * 60.0 / recipe.CycleSeconds;
            if (inReach > 0 && demand > 0) efficiency = Math.Min(efficiency, supply / demand);
            else if (!fromMarket) efficiency = 0;
            if (source is null) continue;
            var sdef = Sim.Content.GetBuilding(source.DefId);
            var (sw, sh) = Footprint.RotatedSize(sdef.Footprint.Width, sdef.Footprint.Height, source.Rotation);
            var tint = sdef.IsWarehouse ? new Color(.4f, .75f, 1f, .6f) : new Color(.24f, .94f, .54f, .6f);
            for (var y = 0; y < sh; y++)
            for (var x = 0; x < sw; x++)
                _preview.Tile(source.Origin.Offset(x, y), tint);
        }
        if (names.Count > 0) Tip.Note($"Fetches {string.Join(" and ", names)} within {r} tiles.");
        return Math.Clamp(efficiency, 0, 1);
    }

    private static (int W, int H) EconomyUtilSize(BuildingDefinition def, BuildingState b) =>
        Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);

    private static int Gap(int aMin, int aMax, int bMin, int bMax) => Math.Max(0, Math.Max(bMin - aMax, aMin - bMax));

    /// <summary>"Sheep Farms" when one building kind makes the good, else "Wool producers".</summary>
    private string ProducerLabel(string resource)
    {
        string? only = null;
        var kinds = 0;
        foreach (var d in Sim.Content.Buildings)
        {
            if (d.FactionOnly is not null || !d.Placeable || d.Recipe is not { } rec) continue;
            foreach (var o in rec.Outputs)
            {
                if (o.Resource != resource) continue;
                kinds++;
                only ??= d.Name;
                break;
            }
        }
        if (kinds == 1 && only is not null) return only + "s";
        return GameText.ResourceName(Sim, resource) + " producers";
    }

    private void DrawRoads(bool removing)
    {
        foreach (var t in _check.Tiles)
        {
            var color = removing
                ? (t.IsValid ? PreviewRenderer.Demolish : PreviewRenderer.Blocked)
                : t.Status == PlacementTileStatus.ExistingRoad ? PreviewRenderer.Existing
                : PreviewRenderer.TileColor(t.Status, _check.Items[t.ItemIndex].IsValid);
            _preview.Tile(t.Pos, color);
        }
        if (removing)
        {
            Tip.Title = "Remove road";
            ApplyStatus(true, "Can remove");
            if (_check.ValidCount > 0) Tip.Row("Tiles", _check.ValidCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Tip.Note("Roads give no refund.");
            return;
        }
        var stone = RoadTypes.IsFast(CurrentRoadKind);
        Tip.Title = _check.Tiles.Count == 1 && IsRiver(_check.Tiles[0].Pos) ? stone ? "Stone Bridge" : "Wooden Bridge"
            : Mode == ToolMode.Quay ? "Quay"
            : RoadTypes.Definition(Sim.Content.Balance, RoadSurface)?.Name ?? "Road";
        ApplyStatus(true, "Can build");
        AddCost(_check.TotalCoins, _check.TotalGoods);
        if (_check.NewTileCount > 0) Tip.Row("New tiles", _check.NewTileCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (_check.NewBridgeCount > 0) Tip.Row("Bridges", _check.NewBridgeCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        WarnMissingBridges();
        if (Mode == ToolMode.Quay) Tip.Note("Only on the shore. Connects like a road.");
        Tip.Note($"Rivers on the way get a {(stone ? "stone" : "wooden")} bridge.");
        if (Mode == ToolMode.Road && RoadTypes.Definition(Sim.Content.Balance, RoadSurface) is { } surface)
            Tip.Note($"Carts and carriers move {F1(surface.SpeedFactor)}x faster. Paves over existing roads.");
    }

    private bool IsRiver(TilePos tile) => Sim.Map.InBounds(tile) && Sim.Map.GetTerrain(tile) == TerrainType.River;

    /// <summary>DD-093: a road that can be paid but whose bridge cannot would end at the river, so say what is missing.</summary>
    private void WarnMissingBridges()
    {
        if (_check.NewTileCount == 0) return;
        var missing = 0;
        var reason = CommandRejectReason.None;
        foreach (var t in _check.Tiles)
        {
            var why = _check.Items[t.ItemIndex].Reason;
            if (why is not (CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources) || !IsRiver(t.Pos)) continue;
            missing++;
            if (reason == CommandRejectReason.None) reason = why;
        }
        if (missing == 0) return;
        var kind = RoadTypes.KindOn(TerrainType.River, CurrentRoadKind);
        var what = reason == CommandRejectReason.InsufficientFunds ? "coins"
            : string.Join(" and ", PlacementCheck.RoadCost(Sim.Content, kind).Goods.Select(g => GameText.ResourceName(Sim, g.Resource)));
        Tip.Row("Bridge missing", $"Not enough {what}", Tone.Warning);
    }

    private string HarvestFieldName(HarvestDefinition harvest) =>
        harvest.Crop is { } c && Sim.Content.FindCrop(c) is { } crop ? GameText.ResourceName(Sim, crop.Resource) + " fields" : "Fields";

    // DD-011: tree / field planting preview, cost and growth time.
    private void DrawPlant(TilePos hover)
    {
        foreach (var t in _check.Tiles)
        {
            var itemValid = t.ItemIndex < _check.Items.Count && _check.Items[t.ItemIndex].IsValid;
            _preview.Tile(t.Pos, PreviewRenderer.TileColor(t.Status, itemValid));
        }
        var crop = PlantCrop is null ? null : Sim.Content.FindCrop(PlantCrop);
        Tip.Title = crop is null ? "Tree" : GameText.ResourceName(Sim, crop.Resource) + " Field";
        if (_check.Items.Count > 1) Tip.Title += " x" + _check.Items.Count;
        ApplyStatus(true, "Can plant");
        AddCost(_check.Items.Count > 1 ? _check.TotalCoins : _check.RequestedCoins, _check.Items.Count > 1 ? _check.TotalGoods : _check.RequestedGoods);
        if (_check.Items.Count > 1) Tip.Row("Fits", $"{_check.ValidCount} of {_check.Items.Count}", _check.AllValid ? Tone.Neutral : Tone.Warning);
        var brown = Sim.Map.InBounds(hover) && SoilRules.IsBrown(Sim, Sim.Map.Index(hover));
        var seconds = Sim.Map.InBounds(hover) ? SoilRules.GrowthSeconds(Sim, Sim.Map.Index(hover), crop?.Id)
            : crop?.GrowthSeconds ?? Sim.Content.Balance.TreeGrowthSeconds;
        Tip.Row(crop is null ? "Grown after" : "Ripe after", seconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s");
        if (crop is not null)
            Tip.Row("Needs fertility", Sim.Content.FindFertility(crop.Fertility)?.Name ?? crop.Fertility);
        Tip.Note(crop is null ? "Grows on grass or cleared forest." : "Grows on grass.");
        if (crop is not null && brown)
            Tip.Note($"Brown soil: fields grow {F1(Sim.Content.Balance.BrownSoilGrowthFactor)}x slower.");
        if (crop is not null && Sim.Map.GetIsland(hover) is { } island)
            Tip.Note(GameText.Survey(Sim, Player, island, null));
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
                _preview.Tile(t, own ? PreviewRenderer.Demolish : PreviewRenderer.Blocked);
            Tip.Title = "Demolish " + def.Name;
            if (b.OwnerId != Player) SetStatus("Not yours", Tone.Danger, "It belongs to another player.");
            else if (coreBlocked) SetStatus("Blocked", Tone.Danger, "Demolish all other buildings on this island first.");
            else
            {
                TooltipOk = true;
                Tip.Status = "Can demolish";
                Tip.StatusTone = Tone.Success;
                var full = b.Construction == Simulation.State.ConstructionState.UnderConstruction;
                Tip.Row("Refund", b.IsRuin ? "None, it is a ruin" : full ? "Full, still under construction"
                    : $"{(int)(Sim.Content.Balance.DemolishRefundFraction * 100)} % of the build cost");
                if (def.IsSettlementCore) Tip.Note("Abandons the island. Roads, plantings and stored goods are lost.");
            }
            return;
        }
        if (_dragging ? _demolishVegetation : IsClearableVegetation(hover))
        {
            foreach (var t in _check.Tiles)
                _preview.Tile(t.Pos, t.IsValid ? PreviewRenderer.Demolish : PreviewRenderer.Blocked);
            Tip.Title = "Clear trees and fields";
            ApplyStatus(true, "Can clear");
            if (_check.ValidCount > 0) Tip.Row("Tiles", _check.ValidCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Tip.Note("Clearing gives no refund.");
            return;
        }
        DrawRoads(true);
    }

    private void SetStatus(string status, Tone tone, string? reason)
    {
        Tip.Status = status;
        Tip.StatusTone = tone;
        Tip.Reason = reason;
        Tip.ReasonTone = tone;
    }

    /// <summary>Status pill and reason line from the placement check: Can build (green), Blocked (a red tile),
    /// Not here (amber, a placement rule), Missing goods / coins, Locked.</summary>
    private void ApplyStatus(bool okIfAny, string okWord)
    {
        if (_check.AllValid || (okIfAny && _check.Items.Count > 1 && _check.AnyValid))
        {
            TooltipOk = true;
            Tip.Status = okWord;
            Tip.StatusTone = Tone.Success;
            return;
        }
        if (_check.Items.Count == 0) return;
        var reason = ProblemText();
        if (_check.PrimaryReason == CommandRejectReason.None)
        {
            SetStatus("Already built", Tone.Neutral, null);
            return;
        }
        var redTile = false;
        var amberTile = false;
        foreach (var t in _check.Tiles)
        {
            if (t.IsValid) continue;
            if (PreviewRenderer.IsRuleTile(t.Status)) amberTile = true;
            else redTile = true;
        }
        var (status, tone) = _check.PrimaryReason switch
        {
            CommandRejectReason.InsufficientFunds => ("Missing coins", Tone.Danger),
            CommandRejectReason.InsufficientResources => ("Missing goods", Tone.Danger),
            CommandRejectReason.NotUnlocked => ("Locked", Tone.Neutral),
            _ when redTile => ("Blocked", Tone.Danger),
            _ when amberTile => ("Not here", Tone.Warning),
            CommandRejectReason.InvalidPlacement or CommandRejectReason.NotInTerritory => ("Blocked", Tone.Danger),
            _ => ("Not here", Tone.Warning),
        };
        SetStatus(status, tone, reason.Length > 0 ? reason : null);
    }

    /// <summary>Cost with goods icons; goods the island (founding: the ship) cannot pay and coins over the treasury are marked missing.</summary>
    private void AddCost(int coins, IReadOnlyList<GoodAmount> goods)
    {
        Tip.HasCost = true;
        Tip.Coins = coins;
        Tip.CoinsMissing = coins > 0 && Sim.State.Players.TryGetValue(Player, out var p) && p.Treasury < coins;
        foreach (var g in goods)
        {
            if (g.Amount <= 0) continue;
            var missing = Mode == ToolMode.FoundSettlement
                ? Sim.State.Ships.TryGetValue(ShipId, out var ship) && ship.CargoAmount(g.Resource) < g.Amount
                : g.SettlementId != 0 && Sim.State.Settlements.TryGetValue(g.SettlementId, out var s)
                    && ConstructionRules.Available(s, g.Resource) < g.Amount;
            Tip.Goods.Add((g.Resource, g.Amount, missing));
        }
        Tip.CostText = GameText.Cost(Sim, coins, goods);
    }

    /// <summary>Most specific reason: the first blocked tile, else the item reason.</summary>
    private string ProblemText()
    {
        if (_check.PrimaryReason is CommandRejectReason.InvalidPlacement or CommandRejectReason.NotInTerritory)
        {
            foreach (var t in _check.Tiles)
            {
                if (t.IsValid) continue;
                if (t.Status == PlacementTileStatus.NotInTerritory && Mode == ToolMode.Building && CurrentDef is { MinTerritoryTiles: > 0 } def)
                    return $"Needs at least {def.MinTerritoryTiles} tiles in your territory";
                return GameText.TileStatus(t.Status, Sim.Map.InBounds(t.Pos) ? Sim.Map.GetTerrain(t.Pos) : null);
            }
        }
        if (Mode == ToolMode.FoundSettlement)
        {
            if (_check.PrimaryReason is CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources) return MissingForFounding();
            if (_check.PrimaryReason == CommandRejectReason.OutOfRange) return "The ship cannot reach this coast";
        }
        if (_check.PrimaryReason == CommandRejectReason.None) return _check.Items.Count == 0 ? "" : Mode == ToolMode.Quay ? "Already built" : "Road already built";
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
            Placed?.Invoke();
            return;
        }
        var origins = new List<TilePos>(_check.Items.Count);
        foreach (var item in _check.Items)
            if (item.IsValid) origins.Add(item.Origin);
        _driver.Submit(new PlaceBuildingsCommand(def.Id, origins, BuildRotation));
        Placed?.Invoke();
    }

    private string MissingForFounding() =>
        Sim.State.Ships.TryGetValue(ShipId, out var ship) ? GameText.MissingForFounding(Sim, ship) : "";

    /// <summary>DD-109: founds at once in range, otherwise the ship sails there. Either way the tool closes; missing
    /// coins or cargo are reported before anything about the site.</summary>
    private void SubmitFound()
    {
        if (MissingForFounding() is { Length: > 0 } missing)
        {
            Feedback?.Invoke(missing);
            return;
        }
        if (!_check.AllValid && _voyage is null)
        {
            Feedback?.Invoke(ProblemText());
            return;
        }
        var item = _check.Items[0];
        var voyage = _voyage;
        _driver.Submit(new FoundSettlementCommand(ShipId, item.Origin, item.Rotation));
        Placed?.Invoke();
        Cancel();
        if (voyage is { } water) FoundingVoyage?.Invoke(ShipId, water);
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
        SoundFx.Play(Sfx.Place);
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

/// <summary>H03 info card of the build tool: title, status pill, the reason as first line when something is
/// wrong, cost with goods (missing ones flagged), label / value rows and short notes. Rendered by the HUD,
/// <see cref="ToPlainText"/> feeds <see cref="BuildTool.TooltipText"/> for tests. Texts follow the design text
/// rules (plain sentences, no dashes, dots or semicolons as separators).</summary>
public sealed class PlacementTip
{
    public string Title = "";
    public string Status = "";
    public Tone StatusTone = Tone.Neutral;
    public string? Reason;
    public Tone ReasonTone = Tone.Danger;
    public bool HasCost;
    public int Coins;
    public bool CoinsMissing;
    public string CostText = "";
    public readonly List<(string Resource, int Amount, bool Missing)> Goods = new(4);
    public readonly List<(string Label, string Value, Tone Tone)> Rows = new(8);
    public readonly List<string> Notes = new(4);

    public void Clear()
    {
        Title = "";
        Status = "";
        StatusTone = Tone.Neutral;
        Reason = null;
        ReasonTone = Tone.Danger;
        HasCost = false;
        Coins = 0;
        CoinsMissing = false;
        CostText = "";
        Goods.Clear();
        Rows.Clear();
        Notes.Clear();
    }

    public void Row(string label, string value, Tone tone = Tone.Neutral) => Rows.Add((label, value, tone));

    /// <summary>Adds a note. Survey lines from <see cref="GameText.Survey"/> are split and cleaned of separators.</summary>
    public void Note(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var clean = line.Replace(" \u00b7 ", ". ").Replace("\u00b7", ",").Trim();
            if (clean.Length == 0) continue;
            if (!clean.EndsWith('.') && !clean.EndsWith(':')) clean += ".";
            Notes.Add(clean);
        }
    }

    public string ToPlainText()
    {
        if (Title.Length == 0) return "";
        var sb = new StringBuilder(Title);
        if (Status.Length > 0) sb.Append(" (").Append(Status).Append(')');
        if (Reason is { Length: > 0 }) sb.Append('\n').Append(Reason);
        if (HasCost) sb.Append("\nCost: ").Append(CostText);
        foreach (var (label, value, _) in Rows) sb.Append('\n').Append(label).Append(": ").Append(value);
        foreach (var note in Notes) sb.Append('\n').Append(note);
        return sb.ToString();
    }
}
