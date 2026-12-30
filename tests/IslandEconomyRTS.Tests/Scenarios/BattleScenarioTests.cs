using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Tests.Maritime;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>Dev scenario 16 "battle": two armies at war face each other, and nothing happens until the player attacks.</summary>
public class BattleScenarioTests(ITestOutputHelper output)
{
    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    private static List<UnitState> Army(GameSimulation sim, int owner) => sim.State.Units.Values
        .Where(u => u.OwnerId == owner && sim.Map.GetIsland(u.Tile)?.Id == "sugar_isle").ToList();

    [Fact]
    public void Armies_stand_in_order_at_war_and_wait_for_the_player()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "battle");
        Assert.Equal(DiplomaticStatus.War, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.True(sim.State.AiStates[2].Paused);
        foreach (var (owner, army) in new[] { (1, ScenarioCatalog.BattleAttackers), (2, ScenarioCatalog.BattleDefenders) })
        {
            var units = Army(sim, owner);
            Assert.Equal(army.InfantryRows * army.InfantryPerRow, units.Count(u => u.DefId == "infantry"));
            Assert.Equal(army.CavalryPerWing * 2, units.Count(u => u.DefId == "cavalry"));
            Assert.Equal(army.Musketeers, units.Count(u => u.DefId == "musketeer"));
            Assert.Equal(army.Cannoneers, units.Count(u => u.DefId == "cannoneer"));
        }
        Assert.Contains(sim.State.Buildings.Values, b => b.OwnerId == 1 && b.DefId == ScenarioCatalog.MilitaryCastle);
        Assert.Contains(sim.State.Ships.Values, s => s.OwnerId == 1 && s.DefId == ScenarioCatalog.MilitaryTransport);
        Assert.NotNull(ScenarioCatalog.OpeningView(sim));

        var before = sim.State.Units.Values.ToDictionary(u => u.Id, u => (u.X, u.Y, u.Health));
        sim.RunTicks(Ticks(60));
        Assert.Equal(before.Count, sim.State.Units.Count);
        // Neighbours may shuffle a little, but nobody marches or fights.
        Assert.All(sim.State.Units.Values, u =>
        {
            var (x, y, health) = before[u.Id];
            Assert.Equal(health, u.Health);
            Assert.True(UnitRules.Distance(x, y, u.X, u.Y) < 0.3, $"{u.DefId} {u.Id} moved from {x:0.0},{y:0.0} to {u.X:0.0},{u.Y:0.0}");
        });
        Assert.Null(ScenarioCatalog.OpeningView(sim));
    }

    [Fact]
    public void An_attack_beats_the_defenders_and_captures_the_outpost()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "battle");
        var outpost = sim.State.Settlements.Values.Single(s => s.OwnerId == 2 && s.IslandId == "sugar_isle");
        var kontor = sim.State.Buildings[outpost.TradingPostBuildingId];
        List<int> Mine() => Army(sim, 1).Select(u => u.Id).ToList();
        var start = Mine().Count;

        var (x, y) = UnitRules.FootprintCentre(kontor, sim.Content.GetBuilding(kontor.DefId));
        Sea.Ok(sim, 1, new AttackMoveUnitsCommand(Mine(), x, y));
        Assert.True(Sea.RunUntil(sim, () => Army(sim, 2).Count == 0, Ticks(120)), $"{Army(sim, 2).Count} defenders left");
        output.WriteLine($"beaten after {sim.State.Tick / SimConstants.TicksPerSecond} s, {Mine().Count} of {start} left");
        // A real fight, not a walk-over.
        Assert.InRange(Mine().Count, 5, start - 10);

        foreach (var tower in sim.State.Buildings.Values.Where(b => b.SettlementId == outpost.Id && b.DefId == ScenarioCatalog.MilitaryTower).ToList())
        {
            Sea.Ok(sim, 1, new AttackBuildingUnitsCommand(Mine(), tower.Id));
            Assert.True(Sea.RunUntil(sim, () => !sim.State.Buildings.ContainsKey(tower.Id) || tower.IsRuin, Ticks(120)), "tower still stands");
        }
        Sea.Ok(sim, 1, new MoveUnitsCommand(Mine(), x, y));
        Assert.True(Sea.RunUntil(sim, () => outpost.OwnerId == 1, Ticks(180)), $"progress {kontor.CaptureProgress:0} block {ConquestRules.Status(sim, kontor.Id)?.Block}");
        output.WriteLine($"captured after {sim.State.Tick / SimConstants.TicksPerSecond} s, {Mine().Count} left");
    }
}
