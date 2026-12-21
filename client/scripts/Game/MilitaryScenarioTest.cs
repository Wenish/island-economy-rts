using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>End-to-end client test for the land military scenario (DD-071..076,
/// <c>-- --scenario military --scenario-test</c>). Drives the real <see cref="SelectionTool"/> with scripted right
/// clicks at projected screen points and checks: (a) a click on a raised land tile hits that tile, the marker sits at
/// its terrain height and a single unit (then the group) arrives there; (b) a right click on the own troop transport
/// makes it sail to an embark point and all units board; (c) a right click on the AI island with the transport
/// selected lands them there; (d) the defenders are beaten (first order by clicking an enemy unit), a click on the
/// watchtower destroys it and a click on the Kontor captures the settlement; (e) health bars and the unit panel run
/// without exceptions. Fails on rejected commands of the local player and on simulation errors. Exit 0 on pass,
/// 1 on failure. Runs at 4x.</summary>
public sealed partial class MilitaryScenarioTest : Node
{
    private const double TotalTimeout = 170;
    private const float Zoom = 22f;

    private GameRoot _root = null!;
    private SelectionRenderer _markers = null!;
    private HealthBars _bars = null!;
    private int _step;
    private double _stepTime, _total;
    private long _startTick, _stepTick;
    private bool _done, _panelSeen, _captureBarSeen;
    private readonly List<string> _rejected = new();
    private readonly List<int> _units = new();
    private int _transport, _aiSettlement, _tower, _single, _ownKilled, _enemyKilled;
    private TilePos _slope;
    private double _nextOrder;

    private GameSimulation Sim => _root.Driver.Sim;
    private int Local => _root.Driver.LocalPlayerId;
    private TerrainHeights Heights => _root.CameraRig.Heights!;
    private double Elapsed => (Sim.CurrentTick - _startTick) / (double)SimConstants.TicksPerSecond;
    private double StepGame => (Sim.CurrentTick - _stepTick) / (double)SimConstants.TicksPerSecond;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        _markers = _root.GetNode<SelectionRenderer>("SelectionMarkers");
        _bars = _root.GetNode<HealthBars>("UI/HealthBars");
        _root.Driver.EventRaised += OnEvent;
        GD.Print($"MILITARY SCENARIO TEST: started ({LaunchOptions.Scenario})");
    }

    public override void _ExitTree()
    {
        if (_root?.Driver is { } d) d.EventRaised -= OnEvent;
    }

    private void OnEvent(SimEvent e)
    {
        if (e.Type == SimEventType.CommandRejected && e.PlayerId == Local)
            _rejected.Add($"{e.CommandType}: {e.Reason} {e.Message}");
        if (e.Type == SimEventType.UnitKilled)
        {
            if (e.PlayerId == Local) _ownKilled++;
            else _enemyKilled++;
        }
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        _stepTime += delta;
        _total += delta;
        if (_root.Driver.FatalError is { } err) { Fail("simulation error: " + err); return; }
        if (_total > TotalTimeout) { Fail($"total timeout in step {_step} after {Elapsed:0} game s"); return; }
        try
        {
            RunStep();
        }
        catch (Exception e)
        {
            Fail(e.ToString());
        }
    }

    private void RunStep()
    {
        switch (_step)
        {
            case 0: // scene settled: check the setup, speed up
                if (_stepTime < 0.7) return;
                if (Local != 1 || !Sim.State.AiStates.ContainsKey(2)) throw new InvalidOperationException("expected human player 1 and AI player 2");
                if (DiplomacyRules.GetStatus(Sim, 1, 2) != DiplomaticStatus.War) throw new InvalidOperationException("players are not at war");
                _units.AddRange(Sim.State.Units.Values.Where(u => u.OwnerId == Local).Select(u => u.Id).OrderBy(i => i));
                var expected = ScenarioCatalog.MilitaryUnits.Sum(u => u.Count);
                if (_units.Count != expected) throw new InvalidOperationException($"expected {expected} own units, got {_units.Count}");
                _transport = Sim.State.Ships.Values.Single(s => s.OwnerId == Local && s.DefId == ScenarioCatalog.MilitaryTransport).Id;
                _aiSettlement = Sim.State.Settlements.Values.Single(s => s.OwnerId == 2).Id;
                _tower = Sim.State.Buildings.Values.Single(b => b.OwnerId == 2 && b.DefId == ScenarioCatalog.MilitaryTower).Id;
                if (_bars.DefenseBuildings < 2) throw new InvalidOperationException($"health bars track {_bars.DefenseBuildings} defense buildings (castle + tower expected)");
                _startTick = Sim.CurrentTick;
                _root.Driver.SetSpeed(4);
                Next($"{_units.Count} units, transport {_transport}, AI settlement {_aiSettlement}, tower {_tower}, speed 4x");
                break;
            case 1: // (a) one unit: right click on a raised land tile
                _slope = PickSlopeTile();
                _single = _units.Where(id => Sim.State.Units[id].DefId == "infantry").MinBy(id => Distance(Sim.State.Units[id], _slope));
                _root.Selection.SelectUnits([_single], add: false);
                ClickTile(_slope);
                Next($"unit {_single} sent to raised tile {_slope} (height {Heights.TileTop(_slope.X, _slope.Y):0.00})");
                break;
            case 2: // the unit stands on the clicked tile; then the whole group
            {
                var u = Sim.State.Units[_single];
                if (u.IsMoving || u.Tile != _slope)
                {
                    if (StepGame > 60) throw new InvalidOperationException($"unit {_single} did not arrive on {_slope}: at ({u.X:0.00},{u.Y:0.00}) moving {u.IsMoving}");
                    return;
                }
                _root.Selection.SelectUnits(_units, add: false);
                ClickTile(_slope);
                Next($"unit arrived at ({u.X:0.00},{u.Y:0.00}) after {StepGame:0} game s; group sent");
                break;
            }
            case 3:
            {
                // The order executes with a later tick: until then the group still looks idle.
                if (StepGame < 1 || _units.Any(id => Sim.State.Units[id].IsMoving))
                {
                    if (StepGame > 60) throw new InvalidOperationException("group still moving after 60 game s");
                    return;
                }
                var nearest = _units.Min(id => Distance(Sim.State.Units[id], _slope));
                var farthest = _units.Max(id => Distance(Sim.State.Units[id], _slope));
                if (nearest > 0.75 || farthest > 3) throw new InvalidOperationException($"group not gathered on the clicked tile (nearest {nearest:0.00}, farthest {farthest:0.00})");
                Next($"group arrived, nearest {nearest:0.00} tiles from the tile centre, farthest {farthest:0.0}");
                break;
            }
            case 4: // (b) right click on the own transport: it sails to an embark point and the units board
            {
                _root.Selection.SelectUnits(_units, add: false);
                var ship = _root.Ships.GetShipPosition(_transport) ?? throw new InvalidOperationException("transport not rendered");
                var water = new Vector3(ship.X, 0, ship.Z);
                _root.CameraRig.JumpTo(water, Zoom);
                Click(Screen(water));
                Next($"embark order on transport at ({ship.X:0.0},{ship.Z:0.0})");
                break;
            }
            case 5:
            {
                var ship = Sim.State.Ships[_transport];
                if (!_units.All(id => Sim.State.Units[id].EmbarkedShipId == _transport))
                {
                    if (StepGame > 150) throw new InvalidOperationException($"only {ship.EmbarkedCount} units aboard after 150 game s (embark point {ship.EmbarkPoint})");
                    return;
                }
                Next($"all {_units.Count} units aboard after {StepGame:0} game s, transport at ({ship.X:0.0},{ship.Y:0.0})");
                break;
            }
            case 6: // (c) transport selected, right click on the AI island
            {
                var target = ScenarioCatalog.MilitaryLandingTarget(Sim) ?? throw new InvalidOperationException("no landing target");
                _root.Selection.SelectShip(_transport);
                ClickTile(target, marker: false);
                Next($"landing order at {target}");
                break;
            }
            case 7:
            {
                var island = Sim.State.Settlements[_aiSettlement].IslandId;
                var alive = Alive();
                if (alive.Count == 0) throw new InvalidOperationException("all units lost before landing");
                if (!alive.All(id => Sim.State.Units[id].IsOnLand && Sim.Map.GetIsland(Sim.State.Units[id].Tile)?.Id == island))
                {
                    if (StepGame > 200) throw new InvalidOperationException($"units not landed after 200 game s ({Sim.State.Ships[_transport].EmbarkedCount} aboard)");
                    return;
                }
                Next($"{alive.Count} units landed on {island} after {StepGame:0} game s");
                break;
            }
            case 8: // (d) select the troops, attack the nearest defender by clicking it
            {
                var alive = Alive();
                _root.Selection.SelectUnits(alive, add: false);
                if (NearestEnemy(alive) is { } enemy && _root.Units.GetPosition(enemy) is { } at)
                {
                    _root.CameraRig.JumpTo(new Vector3(at.X, 0, at.Z), Zoom);
                    Click(Screen(at));
                    Next($"attack order on defender {enemy}");
                }
                else Next("no defender left to click");
                _nextOrder = 8;
                break;
            }
            case 9: // fight until no defender is left (attack-move to the Kontor every few seconds)
            {
                if (_stepTime > 0.3 && _root.Hud.UnitPanel.Visible) _panelSeen = true;
                var alive = Alive();
                if (alive.Count == 0) throw new InvalidOperationException("all units lost against the defenders");
                if (Sim.State.Units.Values.Any(u => u.OwnerId == 2))
                {
                    if (StepGame > 120) throw new InvalidOperationException("defenders still alive after 120 game s");
                    if (StepGame >= _nextOrder)
                    {
                        _nextOrder = StepGame + 8;
                        _root.Actions.AttackMoveUnits(alive, KontorCentre(), queue: false);
                    }
                    return;
                }
                if (!_panelSeen) throw new InvalidOperationException("unit panel not shown for the selected units");
                Next($"defenders beaten after {StepGame:0} game s, {alive.Count} units left");
                break;
            }
            case 10: // right click on the watchtower
            {
                var tower = Sim.State.Buildings[_tower];
                _root.Selection.SelectUnits(Alive(), add: false);
                ClickTile(tower.Origin, marker: false);
                Next($"attack order on tower {_tower}");
                break;
            }
            case 11:
                if (Sim.State.Buildings.TryGetValue(_tower, out var t) && !t.IsRuin)
                {
                    if (Alive().Count == 0) throw new InvalidOperationException("all units lost against the tower");
                    if (StepGame > 120) throw new InvalidOperationException("tower still stands after 120 game s");
                    return;
                }
                Next($"tower down after {StepGame:0} game s, {Alive().Count} units left");
                break;
            case 12: // right click on the enemy Kontor: the units walk there and capture it
            {
                var kontor = Sim.State.Buildings[Sim.State.Settlements[_aiSettlement].TradingPostBuildingId];
                _root.Selection.SelectUnits(Alive(), add: false);
                ClickTile(kontor.Origin, marker: false);
                Next($"capture order on Kontor {kontor.Id}");
                break;
            }
            case 13:
            {
                if (_bars.CaptureBars > 0) _captureBarSeen = true;
                var settlement = Sim.State.Settlements[_aiSettlement];
                if (settlement.OwnerId != Local)
                {
                    if (Alive().Count == 0) throw new InvalidOperationException("all units lost during the capture");
                    if (StepGame > 150)
                    {
                        var status = ConquestRules.Status(Sim, settlement.TradingPostBuildingId);
                        throw new InvalidOperationException($"Kontor not captured after 150 game s (progress {status?.Progress:0}, block {status?.Block})");
                    }
                    return;
                }
                if (!_captureBarSeen) throw new InvalidOperationException("no capture bar shown during the capture");
                if (_rejected.Count > 0) throw new InvalidOperationException("rejected commands: " + string.Join("; ", _rejected.Take(5)));
                Finish($"captured after {StepGame:0} game s");
                break;
            }
        }
    }

    private void Next(string message)
    {
        GD.Print($"MILITARY SCENARIO TEST: step {_step} ok - {message}");
        _step++;
        _stepTime = 0;
        _stepTick = Sim.CurrentTick;
    }

    private List<int> Alive() => _units.Where(Sim.State.Units.ContainsKey).ToList();

    private static double Distance(UnitState u, TilePos t)
    {
        double dx = u.X - (t.X + 0.5), dy = u.Y - (t.Y + 0.5);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private Vector3 KontorCentre()
    {
        var kontor = Sim.State.Buildings[Sim.State.Settlements[_aiSettlement].TradingPostBuildingId];
        var def = Sim.Content.GetBuilding(kontor.DefId);
        var (cx, cy) = Footprint.Center(kontor.Origin, def.Footprint.Width, def.Footprint.Height, kontor.Rotation);
        return new Vector3((float)cx, 0, (float)cy);
    }

    private int? NearestEnemy(List<int> own)
    {
        double cx = own.Average(id => Sim.State.Units[id].X), cy = own.Average(id => Sim.State.Units[id].Y);
        return Sim.State.Units.Values.Where(u => u.OwnerId == 2 && u.IsOnLand)
            .OrderBy(u => (u.X - cx) * (u.X - cx) + (u.Y - cy) * (u.Y - cy)).ThenBy(u => u.Id)
            .Select(u => (int?)u.Id).FirstOrDefault();
    }

    /// <summary>The highest (and steepest) tile 5–14 tiles from the units that they can stand on.</summary>
    private TilePos PickSlopeTile()
    {
        var nav = LandNavigation.For(Sim);
        var first = Sim.State.Units[_units[0]];
        var component = nav.IslandComponentOf(first.Tile);
        double cx = _units.Average(id => Sim.State.Units[id].X), cy = _units.Average(id => Sim.State.Units[id].Y);
        TilePos? best = null;
        var bestScore = float.MinValue;
        for (var y = (int)cy - 14; y <= (int)cy + 14; y++)
        for (var x = (int)cx - 14; x <= (int)cx + 14; x++)
        {
            var p = new TilePos(x, y);
            var d = Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy));
            if (d < 5 || d > 14 || !Sim.Map.InBounds(p) || !nav.IsPassable(p, Local) || nav.IslandComponentOf(p) != component) continue;
            // Keep the neighbours passable too, so the whole group fits around the tile.
            if (!nav.IsPassable(p.Offset(1, 0), Local) || !nav.IsPassable(p.Offset(-1, 0), Local)
                || !nav.IsPassable(p.Offset(0, 1), Local) || !nav.IsPassable(p.Offset(0, -1), Local)) continue;
            float c0 = Heights.Corner(x, y), c1 = Heights.Corner(x + 1, y), c2 = Heights.Corner(x, y + 1), c3 = Heights.Corner(x + 1, y + 1);
            // Inland only: coast and river banks slope down, the wanted slope rises (towards rock).
            if (Math.Min(Math.Min(c0, c1), Math.Min(c2, c3)) < TerrainHeights.LandLevel - 0.005f) continue;
            var slope = Math.Max(Math.Max(c0, c1), Math.Max(c2, c3)) - Math.Min(Math.Min(c0, c1), Math.Min(c2, c3));
            var score = Heights.TileTop(x, y) + 2 * slope;
            if (score > bestScore) { bestScore = score; best = p; }
        }
        var tile = best ?? throw new InvalidOperationException("no raised land tile near the units");
        if (Heights.TileTop(tile.X, tile.Y) < TerrainHeights.LandLevel)
            throw new InvalidOperationException($"picked tile {tile} is not raised ({Heights.TileTop(tile.X, tile.Y):0.00})");
        return tile;
    }

    /// <summary>Centres the camera on the tile, checks the terrain pick hits it and right-clicks it; with
    /// <paramref name="marker"/> the order marker must sit on that tile at its terrain height.</summary>
    private void ClickTile(TilePos tile, bool marker = true)
    {
        var centre = Heights.TileCenter(tile.X, tile.Y);
        centre.Y = Heights.SurfaceAt(centre.X, centre.Z);
        _root.CameraRig.JumpTo(new Vector3(centre.X, 0, centre.Z), Zoom);
        var screen = Screen(centre);
        if (_root.CameraRig.TerrainPoint(screen) is not { } hit || Mathf.FloorToInt(hit.X) != tile.X || Mathf.FloorToInt(hit.Z) != tile.Y)
            throw new InvalidOperationException($"terrain pick at {screen} missed tile {tile}: {_root.CameraRig.TerrainPoint(screen)}");
        Click(screen);
        if (!marker) return;
        var at = _markers.MarkerPosition ?? throw new InvalidOperationException("no order marker after the click");
        if (Mathf.FloorToInt(at.X) != tile.X || Mathf.FloorToInt(at.Z) != tile.Y)
            throw new InvalidOperationException($"marker at {at} is not on tile {tile}");
        var ground = Heights.MarkerHeight(at.X, at.Z);
        if (Mathf.Abs(at.Y - ground - 0.05f) > 0.01f || at.Y < TerrainHeights.LandLevel - 0.01f)
            throw new InvalidOperationException($"marker height {at.Y:0.000} does not match the terrain {ground:0.000}");
    }

    private Vector2 Screen(Vector3 world)
    {
        var cam = _root.CameraRig.Camera;
        if (cam.IsPositionBehind(world)) throw new InvalidOperationException($"{world} is behind the camera");
        var screen = cam.UnprojectPosition(world);
        if (!GetViewport().GetVisibleRect().HasPoint(screen)) throw new InvalidOperationException($"{world} is off screen ({screen})");
        return screen;
    }

    /// <summary>A right click (press, then release at the same point) through the selection tool.</summary>
    private void Click(Vector2 screen)
    {
        var press = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = screen, GlobalPosition = screen };
        if (!_root.SelectTool.RightClick(press)) throw new InvalidOperationException($"right click at {screen} was not handled");
        _root.SelectTool.ReleaseRight(screen);
    }

    private void Finish(string message)
    {
        _done = true;
        GD.Print($"MILITARY SCENARIO TEST PASSED ({message}; {Elapsed:0} game s, tick {Sim.CurrentTick}, {Alive().Count}/{_units.Count} units alive, " +
            $"own losses {_ownKilled}, enemy losses {_enemyKilled}, unit panel {_panelSeen}, capture bar {_captureBarSeen})");
        var tree = GetTree();
        MatchLauncher.ReturnToMenu(tree);
        tree.CreateTimer(0.4).Timeout += () => tree.Quit();
    }

    private void Fail(string message)
    {
        _done = true;
        GD.PushError($"MILITARY SCENARIO TEST FAILED: {message}");
        GD.Print($"MILITARY SCENARIO TEST FAILED: {message}");
        GetTree().Quit(1);
    }
}
