using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>Dev scenario 17 "sea_battle": two fleets at war face each other, and nothing happens until the player attacks.</summary>
public class SeaBattleScenarioTests(ITestOutputHelper output)
{
    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    private static List<ShipState> Fleet(GameSimulation sim, int owner) => sim.State.Ships.Values.Where(s => s.OwnerId == owner && s.MountedCannons > 0).ToList();

    [Fact]
    public void Fleets_lie_in_order_at_war_and_wait_for_the_player()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "sea_battle");
        Assert.Equal(DiplomaticStatus.War, DiplomacyRules.GetStatus(sim, 1, 2));
        Assert.True(sim.State.AiStates[2].Paused);
        foreach (var (owner, fleet) in new[] { (1, ScenarioCatalog.SeaBattleAttackers), (2, ScenarioCatalog.SeaBattleDefenders) })
        {
            var ships = Fleet(sim, owner);
            Assert.Equal(fleet.LargeWarships, ships.Count(s => s.DefId == "large_warship"));
            Assert.Equal(fleet.SmallWarships, ships.Count(s => s.DefId == "small_warship"));
            Assert.All(ships, s => Assert.Equal(sim.Content.GetShip(s.DefId).MaxCannons, s.MountedCannons));
        }
        Assert.NotNull(ScenarioCatalog.OpeningView(sim));

        var before = Fleet(sim, 1).Concat(Fleet(sim, 2)).ToDictionary(s => s.Id, s => (s.X, s.Y, s.Health));
        sim.RunTicks(Ticks(60));
        Assert.All(before, e =>
        {
            var ship = sim.State.Ships[e.Key];
            Assert.Equal(e.Value, (ship.X, ship.Y, ship.Health));
        });
        Assert.Null(ScenarioCatalog.OpeningView(sim));
    }

    [Fact]
    public void An_attack_sinks_the_enemy_fleet_and_the_shipyard_repairs_a_survivor()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "sea_battle");
        var start = Fleet(sim, 1).Count;
        var foes = Fleet(sim, 2);
        Sea.Ok(sim, 1, new AttackMoveShipsCommand(Fleet(sim, 1).Select(s => s.Id).ToList(), foes.Average(s => s.X), foes.Average(s => s.Y)));
        // The last balls in the air can still sink a ship.
        Assert.True(Sea.RunUntil(sim, () => (Fleet(sim, 2).Count == 0 || Fleet(sim, 1).Count == 0) && sim.State.Cannonballs.Count == 0, Ticks(240)),
            "the fleets stopped fighting");
        var left = Fleet(sim, 1);
        output.WriteLine($"over after {sim.State.Tick / SimConstants.TicksPerSecond} s, {left.Count} of {start} against {Fleet(sim, 2).Count} left: "
            + string.Join(", ", left.Select(s => $"{s.DefId} {s.Health}")));
        // A real fight, not a walk-over.
        Assert.InRange(left.Count, 2, start - 1);

        var yard = sim.State.Buildings.Values.Single(b => b.OwnerId == 1 && b.DefId == ScenarioCatalog.SeaBattleShipyard);
        var hurt = left.Where(s => s.Health < sim.Content.GetShip(s.DefId).MaxHealth).MinBy(s => s.Health)!;
        var berth = WaterNavigation.For(sim).NearestNavigable(yard.Origin, 10)!.Value;
        Sea.Ok(sim, 1, new MoveShipCommand([hurt.Id], berth.X + 0.5, berth.Y + 0.5));
        Assert.True(Sea.RunUntil(sim, () => sim.ExecuteNow(1, new RepairShipCommand(hurt.Id, yard.Id)).Success, Ticks(120)),
            $"ship at {hurt.X:0.0},{hurt.Y:0.0}, yard {yard.Origin}: {sim.ExecuteNow(1, new RepairShipCommand(hurt.Id, yard.Id))}");
        Assert.True(Sea.RunUntil(sim, () => hurt.Health == sim.Content.GetShip(hurt.DefId).MaxHealth, Ticks(180)), "not repaired");
    }
}
