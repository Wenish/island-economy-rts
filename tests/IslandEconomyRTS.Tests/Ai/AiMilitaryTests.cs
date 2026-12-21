using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;
using IslandEconomyRTS.Tests.Military;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-075 (WP-12): the Medium AI defends with castle, garrison, healing and counter-attacks at its Trading
/// Posts, through normal commands, and does nothing military in peace without a threat.</summary>
public class AiMilitaryTests(ITestOutputHelper output)
{
    private sealed record Fixture(GameSimulation Sim, AiState Ai, SettlementState Home);

    /// <summary>Player 1's founded settlement (Trading Post x 57..58, y 40..42) driven by a Medium AI brain that is
    /// called directly; 200 settlers (castle and infantry unlocked), building goods and coins in stock.</summary>
    private static Fixture Setup(bool war)
    {
        var sim = Troops.NewSim();
        var home = Sites.Settlement(sim);
        var house = Eco.Force(sim, "pioneer_residence", Sites.Residence);
        house.Residence!.TierId = "settlers";
        house.Residence.Residents = 200;
        foreach (var res in new[] { "wood", "bricks", "tools" }) home.Inventory[res] = 30;
        sim.State.Players[1].Treasury = 20_000;
        if (war) Sea.Ok(sim, 2, new DeclareWarCommand(1));
        var ai = new AiState { PlayerId = 1, HomeSettlementId = home.Id, Phase = AiPhases.Develop };
        return new Fixture(sim, ai, home);
    }

    private static MediumAi Brain(Fixture f) => new(f.Sim, f.Ai, MatchFactory.EffectiveAiDifficulty(f.Sim.Content, f.Ai.DifficultyId));

    private static List<BuildingState> Castles(Fixture f) =>
        f.Sim.State.Buildings.Values.Where(b => b.OwnerId == 1 && b.DefId == MediumAi.CastleId).ToList();

    private static BuildingState ForceCastle(Fixture f) => Eco.Force(f.Sim, MediumAi.CastleId, Sites.InlandGrass);

    private void Dump(Fixture f)
    {
        foreach (var e in f.Ai.Log) output.WriteLine($"{e.Tick / 20}s {e.Text}");
    }

    [Fact]
    public void At_war_the_ai_builds_a_castle_and_trains_a_garrison_with_its_swords()
    {
        var f = Setup(war: true);
        Assert.Equal(5, Brain(f).GarrisonTarget()); // 4 + 200 / 150
        Brain(f).ManageMilitary(f.Home);
        Dump(f);
        var castle = Assert.Single(Castles(f));
        Assert.Equal(f.Home.Id, castle.SettlementId);
        Assert.Equal(0, f.Ai.CommandsRejected);

        Brain(f).ManageMilitary(f.Home);
        Assert.Single(Castles(f)); // one castle only

        ConstructionRules.OnCompleted(f.Sim, castle, f.Sim.Content.GetBuilding(castle.DefId), emit: false);
        Brain(f).ManageMilitary(f.Home);
        Assert.Null(castle.Training); // no swords yet
        Assert.Equal(15, Brain(f).SwordsToBuy(f.Home)); // 5 missing infantry × 3 swords
        Assert.Contains(f.Ai.Log, e => e.Text.Contains("no weapons"));

        f.Home.Inventory[MediumAi.SwordsId] = 30;
        Brain(f).ManageMilitary(f.Home);
        var order = Assert.Single(castle.Training!);
        Assert.Equal((MediumAi.InfantryId, 3), (order.UnitDefId, order.Remaining));
        Assert.Equal(21, f.Home.Inventory[MediumAi.SwordsId]);
        Assert.Equal(0, Brain(f).SwordsToBuy(f.Home)); // enough in stock for the remaining two

        Brain(f).ManageMilitary(f.Home);
        Assert.Single(castle.Training!); // one order at a time

        Assert.True(Sea.RunUntil(f.Sim, () => f.Sim.State.Units.Values.Any(u => u.OwnerId == 1), SimTime.SecondsToTicks(65)), "no unit trained");
        Assert.Equal(0, f.Ai.CommandsRejected);
    }

    [Fact]
    public void Own_sword_production_means_no_sword_purchase()
    {
        var f = Setup(war: true);
        ForceCastle(f);
        Brain(f).ManageMilitary(f.Home);
        Assert.True(Brain(f).SwordsToBuy(f.Home) > 0);
        Eco.Force(f.Sim, "swordsmith", Sites.ForestSite);
        Assert.Equal(0, Brain(f).SwordsToBuy(f.Home));
    }

    [Fact]
    public void The_garrison_attacks_units_besieging_the_trading_post()
    {
        var f = Setup(war: true);
        var garrison = Troops.Spawn(f.Sim, MediumAi.InfantryId, 4, Troops.WestX, Troops.RowY);
        var enemies = Troops.Spawn(f.Sim, MediumAi.InfantryId, 3, 55.5, 41.5, owner: 2);
        Sea.Ok(f.Sim, 2, new HoldUnitsCommand(Troops.Ids(enemies)));

        Brain(f).ManageMilitary(f.Home);
        Dump(f);
        Assert.All(garrison, u => Assert.Equal(UnitOrderKind.AttackMove, Assert.Single(u.Orders).Kind));
        Assert.Contains(f.Ai.Log, e => e.Text.Contains("against the attackers"));
        var issued = f.Ai.CommandsIssued;
        Brain(f).ManageMilitary(f.Home);
        Assert.Equal(issued, f.Ai.CommandsIssued); // already on their way

        Assert.True(Sea.RunUntil(f.Sim, () => enemies.Count(e => f.Sim.State.Units.ContainsKey(e.Id)) < enemies.Count, SimTime.SecondsToTicks(60)),
            "no attacker killed");
        Assert.Equal(1, f.Sim.State.Settlements[f.Home.Id].OwnerId);
    }

    [Fact]
    public void Wounded_units_go_to_heal_and_healthy_idle_units_return_to_the_castle()
    {
        var f = Setup(war: false);
        var castle = ForceCastle(f);
        var wounded = Troops.Spawn(f.Sim, MediumAi.InfantryId, 1, Troops.WestX, Troops.RowY)[0];
        var scratched = Troops.Spawn(f.Sim, MediumAi.InfantryId, 1, 42.5, Troops.RowY)[0];
        wounded.Health = 30;
        scratched.Health = 60;

        Brain(f).ManageMilitary(f.Home);
        Dump(f);
        Assert.Equal(castle.Id, wounded.HealTargetId);
        Assert.Equal(0, scratched.HealTargetId);
        Assert.Equal(UnitOrderKind.Move, Assert.Single(scratched.Orders).Kind); // back next to the castle
        Assert.Equal(0, f.Ai.CommandsRejected);
        Assert.True(Sea.RunUntil(f.Sim, () => wounded.HealingAtId == castle.Id, SimTime.SecondsToTicks(30)), "not healing");
        Assert.Single(Castles(f)); // peace: no further castle
    }

    [Fact]
    public void In_peace_without_threat_or_in_peaceful_mode_the_ai_does_nothing_military()
    {
        var f = Setup(war: false);
        f.Home.Inventory[MediumAi.SwordsId] = 30;
        Brain(f).ManageMilitary(f.Home);
        Assert.Empty(Castles(f));
        Assert.Equal(0, f.Ai.CommandsIssued);
        Assert.Equal(0, Brain(f).SwordsToBuy(f.Home));

        var peaceful = Setup(war: false);
        peaceful.Sim.State.Match.PeacefulMode = true;
        Troops.Spawn(peaceful.Sim, MediumAi.InfantryId, 3, 55.5, 41.5, owner: 2);
        Brain(peaceful).ManageMilitary(peaceful.Home);
        Assert.Empty(Castles(peaceful));
        Assert.Equal(0, peaceful.Ai.CommandsIssued);
    }
}
