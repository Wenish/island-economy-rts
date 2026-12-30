using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>World selection and orders while no build tool is active (AoE2-style, DD-071).
/// Selection: click selects a land unit / ship / building / trader / market cart; LMB-drag box-selects own units and
/// ships (projected with their terrain height); Shift adds/toggles; double-click (or Ctrl+click) selects all own
/// units or ships of that type on screen; Ctrl/Cmd+1..9 stores a control group, 1..9 recalls it (double tap focuses).
/// Land units, RMB by context: ground = move (Shift queues, drag = formation front line and facing), hostile unit =
/// attack, hostile defence building = attack, hostile ship = musketeers/cannoneers fire from the shore (DD-077; selected
/// ships attack it too), own transport ship = embark, own doctor/castle = heal the wounded,
/// enemy Trading Post at war = walk there (conquest runs by itself); Alt+RMB = patrol. Keys: V then click =
/// attack-move, U stop, H hold, O toggles block/line formation (A/S/F belong to the camera).
/// Ships: RMB on an own Trading Post or the trader = dock, elsewhere = move (Shift queue, Alt patrol), hostile ship /
/// tower / nest Kontor = attack (Ctrl forces it against a crew you pay tribute to, DD-069), peaceful nest = sail to
/// its pier; a transport with units aboard + RMB on land = unload there (DD-072). Ctrl+RMB on a native warrior or
/// building attacks after a confirmation dialog (DD-083; at war with that tribe a plain RMB attacks). Mixed selections give units and
/// ships their own orders. RMB with the market cart drives it (DD-062). The cursor shows the RMB action. Local
/// feedback (marker, ring, sound) is immediate; commands go through <see cref="UiActions"/>.</summary>
public sealed partial class SelectionTool : Node, IWorldClickHandler
{
    private const float DragThreshold = 6f;
    private const float FormationDragPixels = 12f;
    private const double DoubleTapSeconds = 0.35;

    private enum UnitOrder { None, Move, AttackUnit, AttackBuilding, Embark, Heal, Capture, AttackShip }

    private readonly record struct UnitTarget(UnitOrder Kind, int Id, Vector3 Point);

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private CameraRig _camera = null!;
    private ShipRenderer _ships = null!;
    private SelectionRenderer _markers = null!;
    private Selection _selection = null!;
    private UiActions _actions = null!;
    private Panel _box = null!;

    private bool _pressed;
    private bool _boxActive;
    private bool _pressShift;
    private Vector2 _pressPos;
    private int _lastGroup = -1;
    private ulong _lastGroupMs;

    private bool _attackMovePending;
    private bool _rightDragging;
    private bool _rightShift;
    private Vector2 _rightPressPos;
    private Vector3 _rightGround;
    private readonly List<int> _rightUnits = new();
    private readonly List<int> _rightShips = new();
    private readonly List<Vector2> _preview = new();
    private Godot.Input.CursorShape _cursor = Godot.Input.CursorShape.Arrow;
    private ConfirmationDialog _confirm = null!;
    private Action? _pendingAttack;

    /// <summary>DD-062: market cart picking (set by GameRoot).</summary>
    public MarketCartRenderer? MarketCarts { get; set; }

    /// <summary>DD-071: land unit picking (set by GameRoot).</summary>
    public UnitRenderer? Units { get; set; }

    /// <summary>Free Trader harbour picking (set by GameRoot).</summary>
    public TraderRenderer? Traders { get; set; }

    /// <summary>Build tool (the RMB cursor is only shown while it is idle; set by GameRoot).</summary>
    public BuildTool? Build { get; set; }

    /// <summary>Raised with a short message (e.g. "Group 2: 3 ships").</summary>
    public event Action<string>? Info;

    /// <summary>Raised when the player clicks bare land: the island and, on rock, the clicked mountain tile.</summary>
    public event Action<IslandDefinition, TilePos?>? IslandInfo;

    /// <summary>Trade route editor hook (harbour id, building id): returns true when the click added a route stop.</summary>
    public Func<int, int, bool>? StopPicker { get; set; }

    /// <summary>The UI is hidden (DD-131): clicks do nothing, so the cursor promises no order.</summary>
    public bool Suspended { get; set; }

    /// <summary>True while V was pressed and the attack-move target click is awaited.</summary>
    public bool AttackMovePending => _attackMovePending;

    private GameSimulation Sim => _driver.Sim;
    private int Player => _driver.LocalPlayerId;

    public void Initialize(SimDriver driver, CameraRig camera, TerrainHeights heights, ShipRenderer ships, SelectionRenderer markers, Selection selection, UiActions actions, CanvasLayer overlay)
    {
        _driver = driver;
        _camera = camera;
        _heights = heights;
        _ships = ships;
        _markers = markers;
        _selection = selection;
        _actions = actions;
        var style = new StyleBoxFlat { BgColor = new Color(1f, 0.9f, 0.5f, 0.12f), BorderColor = new Color(1f, 0.88f, 0.4f, 0.9f) };
        style.SetBorderWidthAll(1);
        _box = new Panel { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _box.AddThemeStyleboxOverride("panel", style);
        overlay.AddChild(_box);
        _confirm = new ConfirmationDialog { Title = "Attack natives", OkButtonText = "Attack", CancelButtonText = "Cancel" };
        _confirm.Confirmed += () => { _pendingAttack?.Invoke(); _pendingAttack = null; };
        _confirm.Canceled += () => _pendingAttack = null;
        overlay.AddChild(_confirm);
    }

    public override void _ExitTree()
    {
        if (_cursor != Godot.Input.CursorShape.Arrow) Godot.Input.SetDefaultCursorShape();
    }

    // ---------------------------------------------------------------- mouse

    public void LeftButton(InputEventMouseButton e)
    {
        if (e.Pressed)
        {
            if (_attackMovePending)
            {
                AttackMoveAt(e.Position, e.ShiftPressed);
                return;
            }
            if (e.DoubleClick || e.IsCommandOrControlPressed())
            {
                if (SelectSameType(e.Position, e.ShiftPressed)) return;
            }
            _pressed = true;
            _boxActive = false;
            _pressShift = e.ShiftPressed;
            _pressPos = e.Position;
            return;
        }
        if (_pressed) Finish(e.Position, e.ShiftPressed);
    }

    public bool RightClick(InputEventMouseButton e)
    {
        if (_selection.MarketCartId != 0) return OrderMarketCart(e.Position);
        var units = OwnSelectedUnits();
        var ships = OwnSelectedShips();
        if (units.Count == 0 && ships.Count == 0) return false;
        if (_attackMovePending)
        {
            AttackMoveAt(e.Position, e.ShiftPressed);
            return true;
        }
        if (units.Count == 0) return RightClickShips(e, ships);

        var target = ResolveUnitTarget(e.Position, units, e.CtrlPressed);
        var queue = e.ShiftPressed;
        switch (target.Kind)
        {
            case UnitOrder.None:
                return true;
            case UnitOrder.AttackUnit:
                ConfirmAttack(Sim.State.Units.TryGetValue(target.Id, out var victim) ? victim.OwnerId : 0,
                    confirmed => _actions.AttackUnit(units, target.Id, confirmed), target.Point);
                return true;
            case UnitOrder.AttackBuilding:
                ConfirmAttack(Sim.State.Buildings.TryGetValue(target.Id, out var site) ? site.OwnerId : 0, confirmed =>
                {
                    var ok = _actions.AttackBuildingWithUnits(units, target.Id, confirmed);
                    if (ships.Count > 0) _actions.AttackBuilding(ships, target.Id, confirmed);
                    return ok;
                }, target.Point);
                return true;
            case UnitOrder.AttackShip:
                if (_actions.AttackShipWithUnits(units, target.Id)) _markers.ShowAttackMarker(target.Point);
                if (ships.Count > 0) _actions.AttackShip(ships, target.Id);
                return true;
            case UnitOrder.Embark:
                if (_actions.EmbarkUnits(units, target.Id)) _markers.ShowMoveMarker(target.Point, dock: true);
                return true;
            case UnitOrder.Heal:
                if (_actions.HealUnits(Wounded(units), target.Id)) _markers.ShowMoveMarker(target.Point, dock: true);
                return true;
            case UnitOrder.Capture:
                if (_actions.MoveUnits(units, target.Point, queue)) _markers.ShowAttackMarker(target.Point);
                return true;
        }

        // Ground: water with ships selected is the ships' move; land is the units' move (loaded transports unload).
        var onLand = IsLand(target.Point);
        if (!onLand && ships.Count > 0) return RightClickShips(e, ships);
        if (e.AltPressed) return OrderAtWorld(target.Point, queue, alt: true);
        _rightDragging = true;
        _rightShift = queue;
        _rightPressPos = e.Position;
        _rightGround = target.Point;
        _rightUnits.Clear();
        _rightUnits.AddRange(units);
        _rightShips.Clear();
        _rightShips.AddRange(ships);
        return true;
    }

    /// <summary>Ship orders (unchanged from DD-069), plus DD-072 unloading for transports with units aboard on land.</summary>
    private bool RightClickShips(InputEventMouseButton e, List<int> ships)
    {
        var queue = e.ShiftPressed;
        // DD-069: hostile towers and nest Kontore are bombarded; a peaceful nest is approached (players never dock there).
        if (BuildingUnder(e.Position) is { } clicked && Sim.Content.FindBuilding(clicked.DefId) is { } clickedDef)
        {
            var hostile = NavalCombatSystem.AreHostile(Sim, Player, clicked.OwnerId)
                || ((SimConstants.IsPirate(clicked.OwnerId) || NativeAttackable(clicked.OwnerId)) && !queue && e.CtrlPressed);
            if (hostile && BuildingCombatRules.IsAttackable(clickedDef, clicked))
            {
                ConfirmAttack(clicked.OwnerId, confirmed => _actions.AttackBuilding(ships, clicked.Id, confirmed),
                    BuildingCentre(clicked, clickedDef));
                return true;
            }
            if (SimConstants.IsPirate(clicked.OwnerId) && Sim.State.FindPirateCrew(clicked.OwnerId)?.NestBuildingId == clicked.Id
                && MaritimeRules.TryGetHarbour(Sim, clicked.SettlementId, out var nest))
            {
                var dock = new Vector3((float)nest.DockX, 0, (float)nest.DockY);
                if (_actions.MoveShips(ships, dock, queue)) _markers.ShowMoveMarker(dock, dock: false);
                return true;
            }
        }
        var harbour = HarbourAt(e.Position);
        if (harbour != 0)
        {
            if (_actions.DockShips(ships, harbour, queue) && MaritimeRules.TryGetHarbour(Sim, harbour, out var h))
                _markers.ShowMoveMarker(new Vector3((float)h.DockX, 0, (float)h.DockY), dock: true);
            return true;
        }
        if (_camera.TerrainPoint(e.Position) is { } land && IsLand(land) && LoadedShips(ships).Count > 0)
            return OrderAtWorld(land, queue, alt: false);
        if (_camera.GroundPoint(e.Position, TerrainHeights.WaterLevel) is not { } target) return true;
        var targetShipId = _ships.PickShip(target, 0);
        if (targetShipId != 0 && Sim.State.Ships.TryGetValue(targetShipId, out var targetShip)
            && NavalCombatSystem.AreHostile(Sim, Player, targetShip.OwnerId))
        {
            if (_actions.AttackShip(ships, targetShipId)) _markers.ShowAttackMarker(target);
            return true;
        }
        return OrderAtWorld(target, queue, e.AltPressed);
    }

    /// <summary>A ground order at a world point without picking (minimap, large map and the ground part of a world RMB).
    /// Units: attack-move while V is pending, else move (Shift queues) or patrol (Alt); with ships also selected, units
    /// only take land targets. Ships: on water move (Shift queues) or patrol (Alt); on land transports with units
    /// aboard unload there (DD-072) and, without units selected, empty ships sail towards it. False when nothing own
    /// is selected.</summary>
    public bool OrderAtWorld(Vector3 world, bool shift, bool alt)
    {
        var units = OwnSelectedUnits();
        var ships = OwnSelectedShips();
        if (units.Count == 0 && ships.Count == 0) return false;
        var at = new Vector3(world.X, _heights.HeightAt(world.X, world.Z), world.Z);
        if (_attackMovePending)
        {
            AttackMoveTo(at, shift);
            return true;
        }
        var onLand = IsLand(at);
        if (units.Count > 0 && (onLand || ships.Count == 0))
        {
            var ok = alt ? _actions.PatrolUnits(units, at) : _actions.MoveUnits(units, at, shift);
            if (ok) _markers.ShowMoveMarker(at, dock: false);
        }
        if (ships.Count == 0) return true;
        if (onLand)
        {
            UnloadShips(ships, at);
            var empty = units.Count == 0 ? ships.Where(id => Sim.State.Ships[id].EmbarkedCount == 0).ToList() : [];
            if (empty.Count > 0 && _actions.MoveShips(empty, at, shift) && LoadedShips(ships).Count == 0) _markers.ShowMoveMarker(at, dock: false);
            return true;
        }
        var sailed = alt ? _actions.PatrolShips(ships, at) : _actions.MoveShips(ships, at, shift);
        if (sailed) _markers.ShowMoveMarker(at, dock: false);
        return true;
    }

    /// <summary>DD-072: every selected transport with units aboard sails to the landing point nearest
    /// <paramref name="land"/> and unloads there.</summary>
    private void UnloadShips(List<int> ships, Vector3 land)
    {
        var any = false;
        foreach (var id in LoadedShips(ships))
            any |= _actions.DisembarkUnits(id, land);
        if (any) _markers.ShowMoveMarker(land, dock: true);
    }

    private List<int> LoadedShips(List<int> ships) =>
        ships.Where(id => Sim.State.Ships.TryGetValue(id, out var s) && s.EmbarkedCount > 0).ToList();

    /// <summary>DD-083: natives can be attacked on purpose (Ctrl+RMB) unless the match is peaceful.</summary>
    private bool NativeAttackable(int ownerId) =>
        SimConstants.IsNative(ownerId) && !Sim.State.Match.PeacefulMode && NativeView.Tribe(Sim, ownerId) is { Status: not NativeTribeStatus.Destroyed };

    /// <summary>Issues an attack order; DD-083: against natives it is always sent confirmed, but while not at war
    /// with that tribe only after the player confirms the dialog.</summary>
    private void ConfirmAttack(int ownerId, Func<bool, bool> order, Vector3 at)
    {
        if (!SimConstants.IsNative(ownerId) || DiplomacyRules.AreHostile(Sim, Player, ownerId))
        {
            if (order(SimConstants.IsNative(ownerId))) _markers.ShowAttackMarker(at);
            return;
        }
        var name = NativeView.TribeName(Sim, ownerId);
        _confirm.DialogText = $"Declare war on {name}?\nThe tribe stops trading with you and its warriors defend the village. "
            + "Destroying the chief hut brings a curse (drought, more fires and plague) on your settlement.";
        _pendingAttack = () => { if (order(true)) _markers.ShowAttackMarker(at); };
        _confirm.PopupCentered();
    }

    /// <summary>What a RMB at <paramref name="screen"/> means for the selected land units. <paramref name="force"/>
    /// (Ctrl) also targets natives not at war (DD-083, confirmed by a dialog).</summary>
    private UnitTarget ResolveUnitTarget(Vector2 screen, List<int> units, bool force = false)
    {
        if (Units is { } renderer)
        {
            var enemy = renderer.PickScreen(_camera.Camera, screen,
                u => u.OwnerId != Player && LandCombatRules.IsTargetable(u)
                    && (DiplomacyRules.AreHostile(Sim, Player, u.OwnerId) || (force && NativeAttackable(u.OwnerId))));
            if (enemy != 0 && renderer.GetPosition(enemy) is { } at) return new UnitTarget(UnitOrder.AttackUnit, enemy, at);
        }
        if (_camera.GroundPoint(screen, TerrainHeights.WaterLevel) is { } water)
        {
            var shipId = _ships.PickShip(water, Player);
            if (shipId != 0 && Sim.State.Ships.TryGetValue(shipId, out var ship)
                && Sim.Content.FindShip(ship.DefId) is { UnitCapacity: > 0 } && _ships.GetShipPosition(shipId) is { } sp)
                return new UnitTarget(UnitOrder.Embark, shipId, sp);
            var hostileId = _ships.PickShip(water, 0);
            if (hostileId != 0 && Sim.State.Ships.TryGetValue(hostileId, out var hostile) && hostile.Health > 0
                && DiplomacyRules.CanAttackShip(Sim, Player, hostile) && _ships.GetShipPosition(hostileId) is { } hp
                && units.Any(id => Sim.State.Units.TryGetValue(id, out var u) && Sim.Content.GetUnit(u.DefId).CanAttackShips))
                return new UnitTarget(UnitOrder.AttackShip, hostileId, hp);
        }
        if (_camera.TerrainPoint(screen) is not { } ground) return new UnitTarget(UnitOrder.None, 0, default);
        if (BuildingUnder(ground) is { } b && Sim.Content.FindBuilding(b.DefId) is { } def)
        {
            var centre = BuildingCentre(b, def);
            if (b.OwnerId != Player && (DiplomacyRules.AreHostile(Sim, Player, b.OwnerId) || (force && NativeAttackable(b.OwnerId)))
                && BuildingCombatRules.IsAttackable(def, b) && BuildingCombatRules.Health(def, b) > 0)
                return new UnitTarget(UnitOrder.AttackBuilding, b.Id, centre);
            if (HealingRules.IsHealingBuilding(Sim, b, Player, out _) && Wounded(units).Count > 0)
                return new UnitTarget(UnitOrder.Heal, b.Id, centre);
            if (def.IsSettlementCore && b.OwnerId != Player && !SimConstants.IsPirate(b.OwnerId) && b.OwnerId != 0
                && DiplomacyRules.AreHostile(Sim, Player, b.OwnerId))
                return new UnitTarget(UnitOrder.Capture, b.Id, centre);
        }
        return new UnitTarget(UnitOrder.Move, 0, ground);
    }

    private List<int> Wounded(List<int> units) =>
        units.Where(id => Sim.State.Units.TryGetValue(id, out var u) && u.Health < Sim.Content.GetUnit(u.DefId).MaxHealth).ToList();

    private bool IsLand(Vector3 p)
    {
        var tile = new TilePos(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z));
        return Sim.Map.InBounds(tile) && TerrainInfo.IsLand(Sim.Map.GetTerrain(tile.X, tile.Y));
    }

    private void AttackMoveAt(Vector2 screen, bool queue)
    {
        if (_camera.TerrainPoint(screen) is { } p && (IsLand(p) || OwnSelectedShips().Count == 0)) AttackMoveTo(p, queue);
        else if (_camera.GroundPoint(screen, TerrainHeights.WaterLevel) is { } water) AttackMoveTo(water, queue);
        else _attackMovePending = queue;
    }

    /// <summary>DD-155: with units and ships selected a land target is for the units and a water target for the ships.</summary>
    private void AttackMoveTo(Vector3 at, bool queue)
    {
        _attackMovePending = queue; // Shift keeps queueing attack-move waypoints
        var units = OwnSelectedUnits();
        var ships = OwnSelectedShips();
        var forUnits = units.Count > 0 && (ships.Count == 0 || IsLand(at));
        if (forUnits ? _actions.AttackMoveUnits(units, at, queue) : _actions.AttackMoveShips(ships, at, queue)) _markers.ShowAttackMarker(at);
    }

    /// <summary>DD-062: RMB with an own market cart selected drives it to the clicked land tile.</summary>
    private bool OrderMarketCart(Vector2 screen)
    {
        if (!Sim.State.MarketCarts.TryGetValue(_selection.MarketCartId, out var cart) || cart.OwnerId != Player) return false;
        if (_camera.TerrainPoint(screen) is not { } g) return true;
        var tile = new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z));
        if (_actions.MoveMarketCart(cart.Id, tile)) _markers.ShowMoveMarker(new Vector3(tile.X + 0.5f, 0, tile.Y + 0.5f), dock: false);
        return true;
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("SelectionTool", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        var mouse = _box.GetViewport().GetMousePosition();
        ProcessRightDrag(mouse);
        UpdateCursor(mouse);
        if (!_pressed) return;
        if (!Godot.Input.IsMouseButtonPressed(MouseButton.Left))
        {
            // Release happened over a UI control: finish here so the box never gets stuck.
            Finish(mouse, _pressShift);
            return;
        }
        if (!_boxActive && mouse.DistanceTo(_pressPos) > DragThreshold) _boxActive = true;
        if (!_boxActive) return;
        var rect = new Rect2(_pressPos, mouse - _pressPos).Abs();
        _box.Position = rect.Position;
        _box.Size = rect.Size;
        _box.Visible = true;
    }

    // ---------------------------------------------------------------- right-drag formation

    /// <summary>While RMB is held after a ground order: a drag draws the front line of the formation (width = slots
    /// per row, facing = away from the group) with ghost discs on the terrain; release issues the move.</summary>
    private void ProcessRightDrag(Vector2 mouse, bool released = false)
    {
        if (!_rightDragging) return;
        var dragged = mouse.DistanceTo(_rightPressPos) > FormationDragPixels;
        var end = dragged ? _camera.TerrainPoint(mouse) : null;
        var formation = end is { } e ? FormationFor(_rightUnits, _rightGround, e) : null;
        if (!released && Godot.Input.IsMouseButtonPressed(MouseButton.Right))
        {
            if (formation is { } f)
            {
                PreviewSlots(_rightUnits, f.Target, f.Facing, f.Width);
                _markers.ShowFormationPreview(_preview);
            }
            else _markers.HideFormationPreview();
            return;
        }
        _rightDragging = false;
        _markers.HideFormationPreview();
        var units = _rightUnits.Where(id => Sim.State.Units.TryGetValue(id, out var u) && u.OwnerId == Player && u.IsOnLand).ToList();
        var ok = formation is { } fm
            ? _actions.MoveUnits(units, fm.Target, _rightShift, fm.Facing, fm.Width)
            : _actions.MoveUnits(units, _rightGround, _rightShift);
        if (ok) _markers.ShowMoveMarker(formation?.Target ?? _rightGround, dock: false);
        UnloadShips(_rightShips, formation?.Target ?? _rightGround);
    }

    /// <summary>Mouse-up of a pending RMB ground order at <paramref name="screen"/>, for scripted input without a real
    /// mouse (scenario tests).</summary>
    public void ReleaseRight(Vector2 screen) => ProcessRightDrag(screen, released: true);

    /// <summary>Formation whose front row runs from <paramref name="a"/> to <paramref name="b"/>; null when the line
    /// is too short to mean anything.</summary>
    private (Vector3 Target, Vector2 Facing, int Width)? FormationFor(List<int> unitIds, Vector3 a, Vector3 b)
    {
        var count = 0;
        var centroid = Vector2.Zero;
        foreach (var id in unitIds)
        {
            if (!Sim.State.Units.TryGetValue(id, out var u) || !u.IsOnLand) continue;
            centroid += new Vector2((float)u.X, (float)u.Y);
            count++;
        }
        var line = new Vector2(b.X - a.X, b.Z - a.Z);
        if (count == 0 || line.Length() < 0.5f) return null;
        centroid /= count;
        var spacing = (float)Sim.Content.Military.FormationSpacing;
        var width = Math.Clamp((int)Mathf.Round(line.Length() / spacing) + 1, 1, Math.Min(count, UnitRules.MaxUnitsPerCommand));
        var mid = new Vector2((a.X + b.X) * 0.5f, (a.Z + b.Z) * 0.5f);
        var facing = new Vector2(-line.Y, line.X).Normalized();
        if (facing.Dot(mid - centroid) < 0) facing = -facing;
        var rows = (count + width - 1) / width;
        var target = mid - facing * ((rows - 1) * 0.5f * spacing);
        return (new Vector3(target.X, 0, target.Y), facing, width);
    }

    /// <summary>Slot positions the planner will use (same slot layout as <see cref="UnitRules.FormationSlots"/>).</summary>
    private void PreviewSlots(List<int> unitIds, Vector3 target, Vector2 facing, int width)
    {
        _preview.Clear();
        UnitState? first = null;
        var count = 0;
        foreach (var id in unitIds)
        {
            if (!Sim.State.Units.TryGetValue(id, out var u) || !u.IsOnLand) continue;
            first ??= u;
            count++;
        }
        if (first is null) return;
        var slots = UnitRules.FormationSlots(count, first.Formation, width, Sim.Content.Military.FormationSpacing);
        var lateral = new Vector2(-facing.Y, facing.X);
        foreach (var (lat, depth) in slots)
            _preview.Add(new Vector2(target.X, target.Z) + facing * (float)depth + lateral * (float)lat);
    }

    // ---------------------------------------------------------------- cursor

    /// <summary>Shows the RMB action as the mouse cursor: attack = cross, embark = drop, conquest = hand, heal = help.</summary>
    private void UpdateCursor(Vector2 mouse)
    {
        var shape = Godot.Input.CursorShape.Arrow;
        var idle = !Suspended && (Build is null || Build.Mode == ToolMode.None);
        if (idle && _box.GetViewport().GuiGetHoveredControl() is null)
        {
            if (_attackMovePending) shape = Godot.Input.CursorShape.Cross;
            else if (!_rightDragging && _selection.Units.Count > 0)
            {
                var units = OwnSelectedUnits();
                if (units.Count > 0)
                    shape = ResolveUnitTarget(mouse, units, Godot.Input.IsKeyPressed(Key.Ctrl)).Kind switch
                    {
                        UnitOrder.AttackUnit or UnitOrder.AttackBuilding or UnitOrder.AttackShip => Godot.Input.CursorShape.Cross,
                        UnitOrder.Embark => Godot.Input.CursorShape.CanDrop,
                        UnitOrder.Capture => Godot.Input.CursorShape.PointingHand,
                        UnitOrder.Heal => Godot.Input.CursorShape.Help,
                        _ => Godot.Input.CursorShape.Arrow,
                    };
            }
        }
        if (shape == _cursor) return;
        _cursor = shape;
        Godot.Input.SetDefaultCursorShape(shape);
    }

    // ---------------------------------------------------------------- selection

    private void Finish(Vector2 pos, bool shift)
    {
        _pressed = false;
        _box.Visible = false;
        if (_boxActive)
        {
            _boxActive = false;
            BoxSelect(new Rect2(_pressPos, pos - _pressPos).Abs(), shift);
            return;
        }
        ClickSelect(pos, shift);
    }

    /// <summary>Selects own land units and ships whose screen position (with terrain height) lies inside
    /// <paramref name="rect"/>.</summary>
    public void BoxSelect(Rect2 rect, bool add)
    {
        var cam = _camera.Camera;
        var hits = new List<int>();
        var grown = rect.Grow(8);
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (ship.OwnerId != Player || _ships.GetShipPosition(ship.Id) is not { } p) continue;
            if (cam.IsPositionBehind(p)) continue;
            if (grown.HasPoint(cam.UnprojectPosition(p))) hits.Add(ship.Id);
        }
        var unitHits = Units?.InScreenRect(cam, grown, u => u.OwnerId == Player) ?? [];
        if (hits.Count == 0 && unitHits.Count == 0 && !add && MarketCarts is not null)
        {
            foreach (var cart in Sim.State.MarketCarts.Values)
            {
                if (cart.OwnerId != Player || MarketCarts.GetPosition(cart.Id) is not { } p || cam.IsPositionBehind(p)) continue;
                if (!grown.HasPoint(cam.UnprojectPosition(p))) continue;
                _selection.SelectMarketCart(cart.Id);
                SoundFx.Play(Sfx.Select);
                return;
            }
        }
        if (hits.Count == 0 && unitHits.Count == 0 && !add)
        {
            _selection.Clear();
            return;
        }
        _selection.SelectGroup(hits, unitHits, add);
        if (hits.Count + unitHits.Count > 0) SoundFx.Play(Sfx.Select);
    }

    /// <summary>Double-click / Ctrl+click: all own units (or ships) of the clicked type visible on screen.</summary>
    private bool SelectSameType(Vector2 pos, bool add)
    {
        var cam = _camera.Camera;
        var screen = _box.GetViewport().GetVisibleRect();
        var unitId = Units?.PickScreen(cam, pos, u => u.OwnerId == Player) ?? 0;
        if (unitId != 0 && Sim.State.Units.TryGetValue(unitId, out var unit))
        {
            var defId = unit.DefId;
            _selection.SelectUnits(Units!.InScreenRect(cam, screen, u => u.OwnerId == Player && u.DefId == defId), add);
            SoundFx.Play(Sfx.Select);
            return true;
        }
        var shipId = _camera.GroundPoint(pos, TerrainHeights.WaterLevel) is { } w ? _ships.PickShip(w, Player) : 0;
        if (shipId == 0 || !Sim.State.Ships.TryGetValue(shipId, out var ship)) return SelectSameHouses(pos, cam, screen);
        var hits = new List<int>();
        foreach (var s in Sim.State.Ships.Values)
        {
            if (s.OwnerId != Player || s.DefId != ship.DefId || _ships.GetShipPosition(s.Id) is not { } p || cam.IsPositionBehind(p)) continue;
            if (screen.HasPoint(cam.UnprojectPosition(p))) hits.Add(s.Id);
        }
        _selection.SelectShips(hits, add);
        SoundFx.Play(Sfx.Select);
        return true;
    }

    /// <summary>Design S02: Ctrl+click or double click on an own house selects every own house of that tier on the same
    /// island that is on screen, so "Upgrade automatically" can be set for a whole street.</summary>
    private bool SelectSameHouses(Vector2 pos, Camera3D cam, Rect2 screen)
    {
        if (_camera.TerrainPoint(pos) is not { } g) return false;
        var id = Sim.Grid.BuildingAt(new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z)));
        if (id == 0 || !Sim.State.Buildings.TryGetValue(id, out var house) || house.OwnerId != Player || house.Residence is null || house.IsRuin) return false;
        var hits = new List<int> { id };
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.Id == id || b.OwnerId != Player || b.SettlementId != house.SettlementId || b.DefId != house.DefId || b.IsRuin || b.Residence is null) continue;
            var p = new Vector3(b.Origin.X + 0.5f, _heights.HeightAt(b.Origin.X + 0.5f, b.Origin.Y + 0.5f), b.Origin.Y + 0.5f);
            if (!cam.IsPositionBehind(p) && screen.HasPoint(cam.UnprojectPosition(p))) hits.Add(b.Id);
        }
        _selection.SelectBuildings(hits);
        SoundFx.Play(Sfx.Select);
        return true;
    }

    private void ClickSelect(Vector2 pos, bool shift)
    {
        // F02: while the trade route editor is open, a click on a Trading Post, the trader pier or a native chief hut
        // adds it as the next stop instead of selecting it.
        if (!shift && StopPicker is { } pick)
        {
            var harbour = HarbourAt(pos);
            var building = BuildingUnder(pos)?.Id ?? 0;
            if ((harbour != 0 || building != 0) && pick(harbour, building))
            {
                SoundFx.Play(Sfx.Select);
                return;
            }
        }
        var unitId = Units?.PickScreen(_camera.Camera, pos) ?? 0;
        if (unitId != 0 && Sim.State.Units.TryGetValue(unitId, out var unit))
        {
            if (shift && unit.OwnerId == Player) _selection.ToggleUnit(unitId);
            else if (!shift) _selection.SelectUnits([unitId], add: false);
            SoundFx.Play(Sfx.Select);
            return;
        }
        var water = _camera.GroundPoint(pos, TerrainHeights.WaterLevel);
        var ship = water is { } w ? _ships.PickShip(w, 0) : 0;
        var trader = TraderUnder(pos, out var house);
        // The trading house hides ships behind it, but ships at the quay lie in front of the mole.
        if (ship != 0 && !(house && HouseHides(trader, ship)))
        {
            var own = Sim.State.Ships.TryGetValue(ship, out var s) && s.OwnerId == Player;
            if (shift && own) _selection.ToggleShip(ship);
            else _selection.SelectShip(ship);
            SoundFx.Play(Sfx.Select);
            return;
        }
        if (shift) return; // shift-click on empty ground keeps the ship and unit selection

        if (MarketCarts is not null && _camera.TerrainPoint(pos) is { } cartGround && MarketCarts.Pick(cartGround, 0) is var cartId and not 0)
        {
            _selection.SelectMarketCart(cartId);
            SoundFx.Play(Sfx.Select);
            return;
        }

        if (trader != 0)
        {
            _selection.SelectTrader(trader);
            SoundFx.Play(Sfx.Select);
            return;
        }
        if (water is { } bottom && _camera.GroundPoint(pos, _heights.MaxHeight) is { } top
            && _heights.PickMountain(top, bottom) is { } peak && Sim.Map.GetIsland(peak) is { } mountainIsland)
        {
            var mineId = Sim.Grid.BuildingAt(peak);
            if (mineId != 0)
            {
                _selection.SelectBuilding(mineId);
                SoundFx.Play(Sfx.Select);
                return;
            }
            IslandInfo?.Invoke(mountainIsland, peak);
            _selection.Clear();
            return;
        }
        if (_camera.TerrainPoint(pos) is { } g)
        {
            var tile = new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z));
            var building = Sim.Grid.BuildingAt(tile);
            if (building != 0)
            {
                _selection.SelectBuilding(building);
                SoundFx.Play(Sfx.Select);
                return;
            }
            if (Sim.Map.GetIsland(tile) is { } island)
                IslandInfo?.Invoke(island, null);
        }
        _selection.Clear();
    }

    private List<int> OwnSelectedShips()
    {
        var list = new List<int>(_selection.Ships.Count);
        foreach (var id in _selection.Ships)
            if (Sim.State.Ships.TryGetValue(id, out var s) && s.OwnerId == Player) list.Add(id);
        return list;
    }

    /// <summary>Own selected land units that are on land (not aboard a ship or healing inside a building).</summary>
    private List<int> OwnSelectedUnits()
    {
        var list = new List<int>(_selection.Units.Count);
        foreach (var id in _selection.Units)
            if (Sim.State.Units.TryGetValue(id, out var u) && u.OwnerId == Player && u.IsOnLand) list.Add(id);
        return list;
    }

    private BuildingState? BuildingUnder(Vector2 screen) =>
        _camera.TerrainPoint(screen) is { } g ? BuildingUnder(g) : null;

    private BuildingState? BuildingUnder(Vector3 ground)
    {
        var id = Sim.Grid.BuildingAt(new TilePos(Mathf.FloorToInt(ground.X), Mathf.FloorToInt(ground.Z)));
        return id != 0 && Sim.State.Buildings.TryGetValue(id, out var b) && !b.IsRuin ? b : null;
    }

    private static Vector3 BuildingCentre(BuildingState b, Simulation.Content.BuildingDefinition def)
    {
        var (x, y) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3((float)x, 0, (float)y);
    }

    /// <summary>Trading Post of any player (settlement id, DD-061) or trader id under the cursor, else 0.</summary>
    public int HarbourAt(Vector2 screen)
    {
        var trader = TraderAt(screen);
        if (trader != 0) return trader;
        if (_camera.TerrainPoint(screen) is not { } g) return 0;
        var tile = new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z));
        var id = Sim.Grid.BuildingAt(tile);
        if (id == 0 || !Sim.State.Buildings.TryGetValue(id, out var b) || b.IsRuin) return 0;
        if (Sim.Content.FindBuilding(b.DefId) is not { IsSettlementCore: true }) return 0;
        return b.SettlementId;
    }

    /// <summary>Trader whose house, mole or quay head is drawn under the cursor, else 0.</summary>
    private int TraderUnder(Vector2 screen, out bool house)
    {
        house = false;
        return Traders is { } traders && _camera.TerrainPoint(screen) is { } ground
            ? traders.Pick(_camera.Camera.ProjectRayOrigin(screen), ground, out house) : 0;
    }

    /// <summary>The ship lies further away from the viewer than the trading house.</summary>
    private bool HouseHides(int trader, int ship)
    {
        if (Traders?.HousePosition(trader) is not { } house || _ships.GetShipPosition(ship) is not { } at) return false;
        var view = -_camera.Camera.GlobalBasis.Z;
        return new Vector2(at.X - house.X, at.Z - house.Z).Dot(new Vector2(view.X, view.Z)) > 0;
    }

    /// <summary>Trader for ship orders and route stops: the harbour itself or the water around its dock.</summary>
    private int TraderAt(Vector2 screen)
    {
        if (TraderUnder(screen, out _) is var hit and not 0) return hit;
        if (_camera.GroundPoint(screen, TerrainHeights.WaterLevel) is not { } w) return 0;
        foreach (var t in Sim.State.Traders.Values)
        {
            var d = new Vector2(t.Dock.X + 0.5f - w.X, t.Dock.Y + 0.5f - w.Z);
            if (d.LengthSquared() <= 2.2f * 2.2f) return t.Id;
        }
        return 0;
    }

    // ---------------------------------------------------------------- keys: control groups and unit orders

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (HandleUnitKey(key))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        var digit = key.PhysicalKeycode switch
        {
            >= Key.Key1 and <= Key.Key9 => (int)(key.PhysicalKeycode - Key.Key0),
            _ => -1,
        };
        if (digit < 0 || key.AltPressed) return;
        if (key.IsCommandOrControlPressed()) AssignGroup(digit);
        else RecallGroup(digit, key.ShiftPressed);
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Own selected ships that can fight: warships, and merchants with cannons aboard.</summary>
    private List<int> OwnSelectedArmedShips() =>
        OwnSelectedShips().Where(id => Sim.State.Ships[id] is var s && (s.MountedCannons > 0 || Sim.Content.GetShip(s.DefId).Sight > 0)).ToList();

    /// <summary>Arms attack move for the selected own units and warships: the next left click picks the target (panel button, V).</summary>
    public void BeginAttackMove()
    {
        if (OwnSelectedUnits().Count == 0 && OwnSelectedArmedShips().Count == 0) return;
        _attackMovePending = true;
        Info?.Invoke("Attack move: click the target. Esc cancels.");
    }

    /// <summary>V attack-move (then click), U stop, H stand ground, O formation; Esc cancels a pending attack-move.</summary>
    private bool HandleUnitKey(InputEventKey key)
    {
        if (_attackMovePending && key.IsActionPressed("cancel"))
        {
            _attackMovePending = false;
            return true;
        }
        var units = OwnSelectedUnits();
        if (key.IsActionPressed("unit_stop"))
        {
            var ships = OwnSelectedShips();
            if (units.Count == 0 && ships.Count == 0) return false;
            _attackMovePending = false;
            _actions.StopUnits(units);
            _actions.StopShips(ships);
            return true;
        }
        var armed = OwnSelectedArmedShips();
        if (units.Count == 0 && armed.Count == 0) return false;
        if (key.IsActionPressed("unit_attack_move"))
        {
            BeginAttackMove();
            return true;
        }
        if (key.IsActionPressed("unit_hold"))
        {
            _attackMovePending = false;
            _actions.HoldUnits(units);
            if (_actions.StopShips(armed)) _actions.SetShipStance(armed, UnitStance.Hold);
            return true;
        }
        if (units.Count == 0) return false;
        if (key.IsActionPressed("unit_formation"))
        {
            var next = Sim.State.Units[units[0]].Formation == UnitFormation.Block ? UnitFormation.Line : UnitFormation.Block;
            if (_actions.SetFormation(units, next)) Info?.Invoke(next == UnitFormation.Line ? "Formation: line" : "Formation: block");
            return true;
        }
        return false;
    }

    public void AssignGroup(int index)
    {
        _selection.SelectGroup(OwnSelectedShips(), _selection.Units.Where(id => Sim.State.Units.TryGetValue(id, out var u) && u.OwnerId == Player).ToList(), add: false);
        var ships = _selection.Ships.Count;
        var units = _selection.Units.Count;
        var n = _selection.AssignGroup(index);
        Info?.Invoke(n == 0 ? $"Group {index} cleared" : $"Group {index}: {Describe(ships, units)}");
        SoundFx.Play(Sfx.Click);
    }

    private static string Describe(int ships, int units)
    {
        var parts = new List<string>(2);
        if (units > 0) parts.Add($"{units} unit{(units == 1 ? "" : "s")}");
        if (ships > 0) parts.Add($"{ships} ship{(ships == 1 ? "" : "s")}");
        return string.Join(", ", parts);
    }

    public void RecallGroup(int index, bool add)
    {
        var group = _selection.Group(index);
        var unitGroup = _selection.UnitGroup(index);
        if (group.Count == 0 && unitGroup.Count == 0)
        {
            Info?.Invoke($"Group {index} is empty (Ctrl/Cmd+{index} assigns the selected units and ships)");
            return;
        }
        var now = Time.GetTicksMsec();
        var doubleTap = _lastGroup == index && now - _lastGroupMs < (ulong)(DoubleTapSeconds * 1000);
        _lastGroup = index;
        _lastGroupMs = now;
        _selection.SelectGroup(group, unitGroup, add);
        SoundFx.Play(Sfx.Select);
        if (!doubleTap) return;
        var sum = Vector3.Zero;
        var count = 0;
        foreach (var id in group)
        {
            if (_ships.GetShipPosition(id) is not { } p) continue;
            sum += p;
            count++;
        }
        foreach (var id in unitGroup)
        {
            if (Units?.GetPosition(id) is not { } p) continue;
            sum += p;
            count++;
        }
        if (count > 0) _camera.FocusOn(sum / count);
    }
}
