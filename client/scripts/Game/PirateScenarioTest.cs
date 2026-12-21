using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Game;

/// <summary>End-to-end client test for the pirates scenario (DD-069,
/// <c>-- --scenario pirates --scenario-test</c>). Runs the real match scene at 4x and checks: crew -1 arrived (active,
/// PirateWaveArrived seen or already active at load), its nest was founded, at least one further pirate building was
/// placed, a pirate ship exists, the nest Kontor's building panel names the crew and stage, the scene keeps running
/// <see cref="AfterNestSeconds"/> game seconds after that with pirate ships, no rejected commands of the local player
/// and no simulation errors. Exit 0 on pass, 1 on failure. Read-only apart from the game speed.</summary>
public sealed partial class PirateScenarioTest : Node
{
    private const double NestTimeoutGameSeconds = 180;
    private const double AfterNestSeconds = 90;
    private const double TotalTimeout = 180;

    private GameRoot _root = null!;
    private int _step;
    private double _stepTime, _total;
    private long _startTick, _nestTick = -1;
    private bool _done, _arrivedEvent, _foundedEvent, _panelOk;
    private readonly List<string> _rejected = new();
    private readonly HashSet<SimEventType> _pirateEvents = new();

    private GameSimulation Sim => _root.Driver.Sim;
    private int Local => _root.Driver.LocalPlayerId;
    private double Elapsed => (Sim.CurrentTick - _startTick) / (double)SimConstants.TicksPerSecond;
    private PirateCrewState Crew => Sim.State.PirateCrews[0];

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        _root.Driver.EventRaised += OnEvent;
        GD.Print($"PIRATE SCENARIO TEST: started ({LaunchOptions.Scenario})");
    }

    public override void _ExitTree()
    {
        if (_root?.Driver is { } d) d.EventRaised -= OnEvent;
    }

    private void OnEvent(SimEvent e)
    {
        if (e.Type == SimEventType.CommandRejected && e.PlayerId == Local)
            _rejected.Add($"p{e.PlayerId} {e.CommandType}: {e.Reason} {e.Message}");
        if (e.Type == SimEventType.PirateWaveArrived) _arrivedEvent = true;
        if (e.Type == SimEventType.PirateNestFounded) _foundedEvent = true;
        if (e.Type >= SimEventType.PirateWaveArrived) _pirateEvents.Add(e.Type);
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
            case 0: // scene settled: the crew is already on its way
                if (_stepTime < 0.5) return;
                if (Local != 1) throw new InvalidOperationException("expected human player 1");
                if (!Sim.State.Match.PiratesEnabled || Sim.State.PirateCrews.Count == 0) throw new InvalidOperationException("pirates are off");
                if (Crew.Status != PirateCrewStatus.Active) throw new InvalidOperationException($"crew {Crew.Id} not arrived ({Crew.Status})");
                if (!PirateShipExists()) throw new InvalidOperationException("no pirate ship at start");
                _startTick = Sim.CurrentTick;
                _root.Driver.SetSpeed(4);
                Next($"crew {PirateView.CrewName(Sim, Crew.Id)} active, speed 4x");
                break;
            case 1: // nest founded and the first pirate building placed
                if (_nestTick < 0 && Crew.NestBuildingId != 0) _nestTick = Sim.CurrentTick;
                if (Crew.NestBuildingId == 0 || !PirateBuildingPlaced())
                {
                    if (Elapsed > NestTimeoutGameSeconds) throw new InvalidOperationException($"no nest with a building after {Elapsed:0} game s (nest {Crew.NestBuildingId})");
                    return;
                }
                CheckNestPanel();
                CheckRevierMask();
                Next($"nest {Crew.NestBuildingId} founded, {PirateBuildings()} pirate buildings at {Elapsed:0} game s");
                break;
            case 2: // keep running with the nest economy, ships and intel systems active
                if ((Sim.CurrentTick - _nestTick) / (double)SimConstants.TicksPerSecond < AfterNestSeconds) return;
                Evaluate();
                Finish();
                break;
        }
    }

    private void Next(string message)
    {
        GD.Print($"PIRATE SCENARIO TEST: step {_step} ok - {message}");
        _step++;
        _stepTime = 0;
    }

    private bool PirateShipExists() =>
        Sim.State.Ships.Values.Any(s => s.OwnerId == Crew.Id && s.DefId == Sim.Content.Pirates.Wave.PirateShipId);

    private int PirateBuildings() =>
        Sim.State.Buildings.Values.Count(b => b.OwnerId == Crew.Id && b.Id != Crew.NestBuildingId && !b.IsRuin);

    private bool PirateBuildingPlaced() => PirateBuildings() > 0;

    private void CheckNestPanel()
    {
        var panel = _root.Hud.BuildingPanel;
        _root.Selection.SelectBuilding(Crew.NestBuildingId);
        panel.Visible = true;
        panel.Refresh();
        var text = panel.InfoText;
        if (!text.Contains("Pirates: " + PirateView.CrewName(Sim, Crew.Id), StringComparison.Ordinal)
            || !text.Contains(PirateView.StageName(Sim, Crew), StringComparison.Ordinal))
            throw new InvalidOperationException("nest panel shows no crew/stage:\n" + text);
        _root.Selection.Clear();
        _panelOk = true;
    }

    /// <summary>DD-070: the crew's revier mask is coast-following (water, border) and cached while the revier stays.</summary>
    private void CheckRevierMask()
    {
        var mask = PirateView.RevierMask(Sim, Crew) ?? throw new InvalidOperationException("no revier mask");
        if (mask.Water.Length == 0 || mask.Border.Length < 4 || mask.WaterRuns.Length == 0)
            throw new InvalidOperationException($"empty revier mask (water {mask.Water.Length}, border {mask.Border.Length})");
        var builds = PirateView.MaskBuilds;
        if (!ReferenceEquals(PirateView.RevierMask(Sim, Crew), mask) || PirateView.MaskBuilds != builds)
            throw new InvalidOperationException("revier mask rebuilt without a revier change");
        GD.Print($"PIRATE SCENARIO TEST: revier mask {Crew.RevierIslands?.Count ?? 0} islands, {mask.Water.Length} water tiles, " +
            $"{mask.Border.Length / 2} border segments, {mask.WaterRuns.Length} runs");
    }

    private void Evaluate()
    {
        if (!_panelOk) throw new InvalidOperationException("nest panel not checked");
        if (!_foundedEvent) throw new InvalidOperationException("no PirateNestFounded event seen");
        if (Crew.NestBuildingId == 0) throw new InvalidOperationException("nest lost during the run");
        if (!PirateShipExists()) throw new InvalidOperationException("no pirate ship left");
        if (_rejected.Count > 0) throw new InvalidOperationException("rejected commands: " + string.Join("; ", _rejected.Take(5)));
    }

    private void Finish()
    {
        _done = true;
        GD.Print($"PIRATE SCENARIO TEST PASSED (pirates, {Elapsed:0} game s, tick {Sim.CurrentTick}, nest {Crew.NestBuildingId} " +
            $"stage {PirateView.StageName(Sim, Crew)}, {PirateBuildings()} pirate buildings, " +
            $"{Sim.State.Ships.Values.Count(s => s.OwnerId == Crew.Id)} crew ships, treasury {Crew.Treasury}, " +
            $"arrival event {(_arrivedEvent ? "seen" : "before load")}, pirate events {string.Join(",", _pirateEvents.OrderBy(t => t))})");
        var tree = GetTree();
        MatchLauncher.ReturnToMenu(tree);
        tree.CreateTimer(0.4).Timeout += () => tree.Quit();
    }

    private void Fail(string message)
    {
        _done = true;
        GD.PushError($"PIRATE SCENARIO TEST FAILED: {message}");
        GD.Print($"PIRATE SCENARIO TEST FAILED: {message}");
        GetTree().Quit(1);
    }
}
