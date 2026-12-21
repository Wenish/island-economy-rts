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
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>World selection and ship orders while no build tool is active: click selects a ship / building /
/// trader, LMB-drag box-selects own ships, Shift adds/toggles, Ctrl/Cmd+1..9 stores a control group, 1..9 recalls
/// it (double tap focuses the camera). RMB on an own Trading Post or the trader = sail there and dock, elsewhere =
/// move (Shift = queue). RMB on a hostile tower or nest Kontor = bombard it (Ctrl forces it against a crew you pay
/// tribute to), on a peaceful nest = sail to its pier (DD-069). Click or box selects an own market cart (DD-062); RMB then drives it. Local feedback (marker, ring, sound) is immediate; commands go through <see cref="UiActions"/>.</summary>
public sealed partial class SelectionTool : Node, IWorldClickHandler
{
    private const float DragThreshold = 6f;
    private const double DoubleTapSeconds = 0.35;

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

    /// <summary>DD-062: market cart picking (set by GameRoot).</summary>
    public MarketCartRenderer? MarketCarts { get; set; }

    /// <summary>Raised with a short message (e.g. "Group 2: 3 ships").</summary>
    public event Action<string>? Info;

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
    }

    // ---------------------------------------------------------------- mouse

    public void LeftButton(InputEventMouseButton e)
    {
        if (e.Pressed)
        {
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
        if (_selection.Ships.Count == 0) return false;
        var ships = OwnSelectedShips();
        if (ships.Count == 0) return false;
        var queue = e.ShiftPressed;
        // DD-069: hostile towers and nest Kontore are bombarded; a peaceful nest is approached (players never dock there).
        if (BuildingUnder(e.Position) is { } clicked && Sim.Content.FindBuilding(clicked.DefId) is { } clickedDef)
        {
            var hostile = NavalCombatSystem.AreHostile(Sim, Player, clicked.OwnerId)
                || (SimConstants.IsPirate(clicked.OwnerId) && !queue && e.CtrlPressed);
            if (hostile && BuildingCombatRules.IsAttackable(clickedDef, clicked))
            {
                if (_actions.AttackBuilding(ships, clicked.Id)) _markers.ShowMoveMarker(BuildingCentre(clicked, clickedDef), dock: true);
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
        if (_camera.GroundPoint(e.Position, TerrainHeights.WaterLevel) is not { } target) return true;
        var targetShipId = _ships.PickShip(target, 0);
        if (targetShipId != 0 && Sim.State.Ships.TryGetValue(targetShipId, out var targetShip)
            && NavalCombatSystem.AreHostile(Sim, Player, targetShip.OwnerId))
        {
            if (_actions.AttackShip(ships, targetShipId)) _markers.ShowMoveMarker(target, dock: true);
            return true;
        }
        if (e.AltPressed)
        {
            if (_actions.PatrolShips(ships, target)) _markers.ShowMoveMarker(target, dock: false);
            return true;
        }
        if (_actions.MoveShips(ships, target, queue)) _markers.ShowMoveMarker(target, dock: false);
        return true;
    }

    /// <summary>DD-062: RMB with an own market cart selected drives it to the clicked land tile.</summary>
    private bool OrderMarketCart(Vector2 screen)
    {
        if (!Sim.State.MarketCarts.TryGetValue(_selection.MarketCartId, out var cart) || cart.OwnerId != Player) return false;
        if (_camera.GroundPoint(screen) is not { } g) return true;
        var tile = new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z));
        if (_actions.MoveMarketCart(cart.Id, tile)) _markers.ShowMoveMarker(new Vector3(tile.X + 0.5f, 0, tile.Y + 0.5f), dock: false);
        return true;
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("SelectionTool", t); }
    private void ProcessTimed(double delta)
    {
        if (!_pressed) return;
        var mouse = _box.GetViewport().GetMousePosition();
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

    /// <summary>Selects own ships whose screen position lies inside <paramref name="rect"/>.</summary>
    public void BoxSelect(Rect2 rect, bool add)
    {
        var cam = _camera.Camera;
        var hits = new List<int>();
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (ship.OwnerId != Player || _ships.GetShipPosition(ship.Id) is not { } p) continue;
            if (cam.IsPositionBehind(p)) continue;
            if (rect.Grow(8).HasPoint(cam.UnprojectPosition(p))) hits.Add(ship.Id);
        }
        if (hits.Count == 0 && !add && MarketCarts is not null)
        {
            foreach (var cart in Sim.State.MarketCarts.Values)
            {
                if (cart.OwnerId != Player || MarketCarts.GetPosition(cart.Id) is not { } p || cam.IsPositionBehind(p)) continue;
                if (!rect.Grow(8).HasPoint(cam.UnprojectPosition(p))) continue;
                _selection.SelectMarketCart(cart.Id);
                SoundFx.Play(Sfx.Select);
                return;
            }
        }
        if (hits.Count == 0 && !add)
        {
            _selection.Clear();
            return;
        }
        _selection.SelectShips(hits, add);
        if (hits.Count > 0) SoundFx.Play(Sfx.Select);
    }

    private void ClickSelect(Vector2 pos, bool shift)
    {
        var water = _camera.GroundPoint(pos, TerrainHeights.WaterLevel);
        var ship = water is { } w ? _ships.PickShip(w, 0) : 0;
        if (ship != 0)
        {
            var own = Sim.State.Ships.TryGetValue(ship, out var s) && s.OwnerId == Player;
            if (shift && own) _selection.ToggleShip(ship);
            else _selection.SelectShip(ship);
            SoundFx.Play(Sfx.Select);
            return;
        }
        if (shift) return; // shift-click on empty ground keeps the ship selection

        if (MarketCarts is not null && _camera.GroundPoint(pos) is { } cartGround && MarketCarts.Pick(cartGround, 0) is var cartId and not 0)
        {
            _selection.SelectMarketCart(cartId);
            SoundFx.Play(Sfx.Select);
            return;
        }

        var trader = TraderAt(pos);
        if (trader != 0)
        {
            _selection.SelectTrader(trader);
            SoundFx.Play(Sfx.Select);
            return;
        }
        if (water is { } bottom && _camera.GroundPoint(pos, 5f) is { } top
            && _heights.PickMountain(top, bottom, Sim) is { } peak && Sim.Map.GetIsland(peak) is { } mountainIsland)
        {
            var mineId = Sim.Grid.BuildingAt(peak);
            if (mineId != 0)
            {
                _selection.SelectBuilding(mineId);
                SoundFx.Play(Sfx.Select);
                return;
            }
            Info?.Invoke(GameText.Survey(Sim, Player, mountainIsland, peak));
            _selection.Clear();
            return;
        }
        if (_camera.GroundPoint(pos) is { } g)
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
                Info?.Invoke(GameText.Survey(Sim, Player, island));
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

    private BuildingState? BuildingUnder(Vector2 screen)
    {
        if (_camera.GroundPoint(screen) is not { } g) return null;
        var id = Sim.Grid.BuildingAt(new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z)));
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
        if (_camera.GroundPoint(screen) is not { } g) return 0;
        var tile = new TilePos(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Z));
        var id = Sim.Grid.BuildingAt(tile);
        if (id == 0 || !Sim.State.Buildings.TryGetValue(id, out var b) || b.IsRuin) return 0;
        if (Sim.Content.FindBuilding(b.DefId) is not { IsSettlementCore: true }) return 0;
        return b.SettlementId;
    }

    private int TraderAt(Vector2 screen)
    {
        if (_camera.GroundPoint(screen, TerrainHeights.WaterLevel) is not { } w) return 0;
        foreach (var t in Sim.State.Traders.Values)
        {
            var d = new Vector2(t.Dock.X + 0.5f - w.X, t.Dock.Y + 0.5f - w.Z);
            if (d.LengthSquared() <= 2.2f * 2.2f) return t.Id;
        }
        return 0;
    }

    // ---------------------------------------------------------------- control groups

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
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

    public void AssignGroup(int index)
    {
        var ships = OwnSelectedShips();
        _selection.SelectShips(ships, add: false);
        var n = _selection.AssignGroup(index);
        Info?.Invoke(n == 0 ? $"Group {index} cleared" : $"Group {index}: {n} ship{(n == 1 ? "" : "s")}");
        SoundFx.Play(Sfx.Click);
    }

    public void RecallGroup(int index, bool add)
    {
        var group = _selection.Group(index);
        if (group.Count == 0)
        {
            Info?.Invoke($"Group {index} is empty (Ctrl/Cmd+{index} assigns the selected ships)");
            return;
        }
        var now = Time.GetTicksMsec();
        var doubleTap = _lastGroup == index && now - _lastGroupMs < (ulong)(DoubleTapSeconds * 1000);
        _lastGroup = index;
        _lastGroupMs = now;
        _selection.SelectShips(group, add);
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
        if (count > 0) _camera.FocusOn(sum / count);
    }
}
