using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Headless smoke test (<c>-- --smoke-test</c>): drives the real build tool through a short Quick Play
/// session (found settlement, road drag, residence rectangle drag, speed 4x, demolish) and exits with code 0 on
/// success, 1 on failure. Locations are chosen with read-only <see cref="PlacementCheck"/> queries.</summary>
public sealed partial class SmokeTest : Node
{
    private const double StepTimeout = 8.0;
    private const double TotalTimeout = 60.0;

    private GameRoot _root = null!;
    private int _step;
    private double _stepTime, _total;
    private long _tickMark;
    private int _countMark;
    private int _target;
    private bool _done;
    private readonly PlacementPreview _check = new();

    private GameSimulation Sim => _root.Driver.Sim;
    private int Player => _root.Driver.LocalPlayerId;
    private BuildTool Tool => _root.Tool;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        GD.Print("SMOKE: started");
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        _stepTime += delta;
        _total += delta;
        if (_root.Driver.FatalError is { } err) { Fail("simulation error: " + err); return; }
        if (_total > TotalTimeout) { Fail($"total timeout in step {_step}"); return; }
        if (_stepTime > StepTimeout) { Fail($"step {_step} timed out"); return; }
        try
        {
            RunStep();
        }
        catch (Exception e)
        {
            Fail(e.ToString());
        }
    }

    private void Next(string message)
    {
        GD.Print($"SMOKE: step {_step} ok - {message}");
        _step++;
        _stepTime = 0;
    }

    private void RunStep()
    {
        switch (_step)
        {
            case 0: // found a settlement with the starting ship
                if (_stepTime < 0.3) return;
                var ship = Sim.State.Ships.Values.First(s => s.OwnerId == Player);
                var origin = FindFoundOrigin(ship.Id) ?? throw new InvalidOperationException("no valid Trading Post spot near the ship");
                Tool.SelectFoundSettlement(ship.Id);
                Click(origin.Offset(1, 1), origin.Offset(1, 1));
                _step = 1;
                _stepTime = 0;
                break;
            case 1:
                if (!Sim.State.Settlements.Values.Any(s => s.OwnerId == Player)) return;
                if (Tool.Mode != ToolMode.None) throw new InvalidOperationException("found tool should close after founding");
                Next("settlement founded");
                break;
            case 2: // road drag
            {
                var (start, end) = FindRoad() ?? throw new InvalidOperationException("no road path found");
                _countMark = Sim.State.Roads.Count;
                Tool.SelectRoad();
                Click(start, end);
                _step = 3;
                _stepTime = 0;
                break;
            }
            case 3:
                if (Sim.State.Roads.Count <= _countMark) return;
                Next($"{Sim.State.Roads.Count} road tiles");
                break;
            case 4: // residence rectangle drag
            {
                var (start, end) = FindResidences() ?? throw new InvalidOperationException("no residence area found");
                _countMark = CountResidences();
                Tool.SelectBuilding("pioneer_residence");
                Click(start, end);
                Tool.Cancel();
                _step = 5;
                _stepTime = 0;
                break;
            }
            case 5:
                if (CountResidences() < _countMark + 2) return;
                Next($"{CountResidences()} residences placed");
                break;
            case 6: // speed up and let it run
                _root.Driver.SetSpeed(4);
                _tickMark = Sim.CurrentTick;
                _step = 7;
                _stepTime = 0;
                break;
            case 7:
                if (_stepTime < 2.0) return;
                if (Sim.State.Speed != 4) throw new InvalidOperationException("speed command not applied");
                if (Sim.CurrentTick - _tickMark < 40) throw new InvalidOperationException($"only {Sim.CurrentTick - _tickMark} ticks in 2 s at 4x");
                Next($"advanced {Sim.CurrentTick - _tickMark} ticks at 4x");
                break;
            case 8: // demolish one residence
            {
                var b = Sim.State.Buildings.Values.First(x => x.OwnerId == Player && x.DefId == "pioneer_residence");
                _target = b.Id;
                Tool.SelectDemolish();
                Click(b.Origin, b.Origin);
                Tool.Cancel();
                _step = 9;
                _stepTime = 0;
                break;
            }
            case 9:
                if (Sim.State.Buildings.ContainsKey(_target)) return;
                Next("residence demolished");
                break;
            case 10: // optional screenshot, then exit
                if (LaunchOptions.ScreenshotPath is { } path && DisplayServer.GetName() != "headless")
                {
                    if (_stepTime < 0.2)
                    {
                        var tp = Sim.State.Buildings.Values.First(x => x.OwnerId == Player && x.DefId == "trading_post");
                        _root.CameraRig.JumpTo(new Vector3(tp.Origin.X + 1.5f, 0, tp.Origin.Y + 1.5f), 18f);
                        Tool.SelectBuilding("forester");
                        Tool.ForcedHover = tp.Origin.Offset(-3, 4);
                        return;
                    }
                    if (_stepTime < 1.5) return;
                    var err = GetViewport().GetTexture().GetImage().SavePng(path);
                    GD.Print($"SMOKE: screenshot {path} ({err})");
                }
                _done = true;
                GD.Print($"SMOKE TEST PASSED (tick {Sim.CurrentTick}, {Sim.State.Buildings.Count} buildings, {Sim.State.Roads.Count} roads)");
                GetTree().Quit(0);
                break;
        }
    }

    /// <summary>Press at <paramref name="from"/>, drag to <paramref name="to"/>, release (same path as the mouse).</summary>
    private void Click(TilePos from, TilePos to)
    {
        Tool.ForcedHover = from;
        Tool.Press();
        Tool.ForcedHover = to;
        Tool.Release();
        Tool.ForcedHover = null;
    }

    private int CountResidences() => Sim.State.Buildings.Values.Count(b => b.OwnerId == Player && b.DefId == "pioneer_residence");

    private TilePos? FindFoundOrigin(int shipId)
    {
        var ship = Sim.State.Ships[shipId];
        var r = (int)Sim.Content.Balance.FoundSettlementMaxShipDistance;
        TilePos? best = null;
        var bestD = int.MaxValue;
        for (var y = (int)ship.Y - r; y <= (int)ship.Y + r; y++)
        for (var x = (int)ship.X - r; x <= (int)ship.X + r; x++)
        {
            var o = new TilePos(x, y);
            if (!PlacementCheck.CheckFoundSettlement(Sim, Player, shipId, o, 0, _check)) continue;
            var d = o.DistanceSquared(new TilePos((int)ship.X, (int)ship.Y));
            if (d < bestD) { bestD = d; best = o; }
        }
        return best;
    }

    private SettlementState Settlement => Sim.State.Settlements.Values.First(s => s.OwnerId == Player);

    private (TilePos, TilePos)? FindRoad()
    {
        var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId];
        var path = new List<TilePos>();
        foreach (var start in Footprint.AdjacentTiles(tp.Origin, 3, 3, tp.Rotation))
        {
            foreach (var d in TilePos.Orthogonal)
            {
                var end = new TilePos(start.X + d.X * 6, start.Y + d.Y * 6);
                GridShapes.LPath(start, end, path);
                PlacementCheck.CheckRoads(Sim, Player, path, _check);
                if (_check.AllValid && _check.NewTileCount == path.Count) return (start, end);
            }
        }
        return null;
    }

    private (TilePos, TilePos)? FindResidences()
    {
        var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId];
        var origins = new List<TilePos>();
        for (var r = 2; r < 12; r++)
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var o = new TilePos(tp.Origin.X + dx, tp.Origin.Y + dy);
            GridShapes.RectangleFill(o, o.Offset(2, 0), 2, 2, 0, origins);
            if (!PlacementCheck.CheckBuildings(Sim, Player, "pioneer_residence", origins, 0, _check) || !_check.AllValid) continue;
            // Build tool centres the footprint on the cursor: for 2x2 the cursor tile is the origin.
            return (o, o.Offset(2, 0));
        }
        return null;
    }

    private void Fail(string message)
    {
        _done = true;
        GD.PushError($"SMOKE TEST FAILED: {message}");
        GD.Print($"SMOKE TEST FAILED: {message}");
        GetTree().Quit(1);
    }
}
