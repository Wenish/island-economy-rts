using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>Dev scenario 13 "military" (DD-071..076): the troops board the transport, land on the AI island, destroy
/// the watchtower, beat the defenders and capture the Kontor, all through the normal commands.</summary>
public class MilitaryScenarioTests(ITestOutputHelper output)
{
    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    [Fact]
    public void Scenario_starts_at_war_with_troops_transport_tower_and_defenders()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "military");
        Assert.Equal(DiplomaticStatus.War, DiplomacyRules.GetStatus(sim, 1, 2));
        foreach (var (unit, count) in ScenarioCatalog.MilitaryUnits)
            Assert.Equal(count, sim.State.Units.Values.Count(u => u.OwnerId == 1 && u.DefId == unit));
        Assert.Equal(ScenarioCatalog.MilitaryDefenders, sim.State.Units.Values.Count(u => u.OwnerId == 2));
        var transport = Assert.Single(sim.State.Ships.Values, s => s.OwnerId == 1 && s.DefId == ScenarioCatalog.MilitaryTransport);
        Assert.Equal(12, ScenarioCatalog.MilitaryUnits.Sum(u => u.Count * TestUtil.Content.GetUnit(u.Unit).TransportSlots));
        Assert.Equal(12, TestUtil.Content.GetShip(transport.DefId).UnitCapacity);
        Assert.Contains(sim.State.Buildings.Values, b => b.OwnerId == 1 && b.DefId == ScenarioCatalog.MilitaryCastle);
        Assert.Contains(sim.State.Buildings.Values, b => b.OwnerId == 2 && b.DefId == ScenarioCatalog.MilitaryTower);
        Assert.NotNull(ScenarioCatalog.MilitaryLandingTarget(sim));
        var kontor = sim.State.Settlements.Values.Single(s => s.OwnerId == 2).TradingPostBuildingId;
        Assert.Equal(CaptureBlock.NoAttackers, ConquestRules.Status(sim, kontor)!.Value.Block);
    }

    [Fact]
    public void Troops_board_land_destroy_the_tower_and_capture_the_ai_kontor()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "military");
        var units = sim.State.Units.Values.Where(u => u.OwnerId == 1).Select(u => u.Id).OrderBy(i => i).ToList();
        var transport = sim.State.Ships.Values.Single(s => s.OwnerId == 1 && s.DefId == ScenarioCatalog.MilitaryTransport);
        var aiHome = sim.State.Settlements.Values.Single(s => s.OwnerId == 2);
        var tower = sim.State.Buildings.Values.Single(b => b.OwnerId == 2 && b.DefId == ScenarioCatalog.MilitaryTower);
        var events = new List<SimEvent>();
        List<int> Alive() => units.Where(sim.State.Units.ContainsKey).ToList();
        bool Run(Func<bool> condition, double seconds)
        {
            var ok = Sea.RunUntil(sim, condition, Ticks(seconds));
            events.AddRange(sim.DrainEvents());
            return ok;
        }

        Sea.Ok(sim, 1, new EmbarkUnitsCommand(units, transport.Id));
        Assert.True(Run(() => units.All(id => sim.State.Units[id].EmbarkedShipId == transport.Id), 120),
            $"aboard {transport.EmbarkedCount}/{units.Count}");
        output.WriteLine($"boarded at {sim.State.Tick / SimConstants.TicksPerSecond} s");

        var landing = ScenarioCatalog.MilitaryLandingTarget(sim)!.Value;
        Sea.Ok(sim, 1, new DisembarkUnitsCommand(transport.Id, landing.X + 0.5, landing.Y + 0.5));
        Assert.True(Run(() => Alive().All(id => sim.State.Units[id].IsOnLand), 180), $"aboard {transport.EmbarkedCount}");
        Assert.True(Alive().Count >= units.Count - 1, $"lost {units.Count - Alive().Count} units on the way");
        Assert.All(Alive(), id => Assert.Equal(aiHome.IslandId, sim.Map.GetIsland(sim.State.Units[id].Tile)?.Id));
        output.WriteLine($"landed at {sim.State.Tick / SimConstants.TicksPerSecond} s");

        var kontor = sim.State.Buildings[aiHome.TradingPostBuildingId];
        var def = sim.Content.GetBuilding(kontor.DefId);
        var (cx, cy) = Footprint.Center(kontor.Origin, def.Footprint.Width, def.Footprint.Height, kontor.Rotation);
        bool DefendersLeft() => sim.State.Units.Values.Any(u => u.OwnerId == 2);
        for (var i = 0; i < 12 && DefendersLeft() && Alive().Count > 0; i++)
        {
            Sea.Ok(sim, 1, new AttackMoveUnitsCommand(Alive(), cx, cy));
            Run(() => !DefendersLeft(), 10);
        }
        Assert.False(DefendersLeft(), "defenders still alive");
        output.WriteLine($"defenders beaten at {sim.State.Tick / SimConstants.TicksPerSecond} s, {Alive().Count} units left");

        Sea.Ok(sim, 1, new AttackBuildingUnitsCommand(Alive(), tower.Id));
        Assert.True(Run(() => !sim.State.Buildings.ContainsKey(tower.Id) || tower.IsRuin, 120), "tower still stands");
        output.WriteLine($"tower down at {sim.State.Tick / SimConstants.TicksPerSecond} s, {Alive().Count} units left");

        Sea.Ok(sim, 1, new MoveUnitsCommand(Alive(), cx, cy));
        Assert.True(Run(() => aiHome.OwnerId == 1, 120), $"progress {kontor.CaptureProgress:0} block {ConquestRules.Status(sim, kontor.Id)?.Block}");
        output.WriteLine($"captured {aiHome.OwnerId == 1} at {sim.State.Tick / SimConstants.TicksPerSecond} s, {Alive().Count} units left, " +
            $"progress {kontor.CaptureProgress:0} block {ConquestRules.Status(sim, kontor.Id)?.Block}");
        Assert.Equal(1, aiHome.OwnerId);
        Assert.Contains(events, e => e.Type == SimEventType.SettlementConquered && e.PlayerId == 1);
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        sim.RunTicks(Ticks(20));
        loaded.RunTicks(Ticks(20));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}
