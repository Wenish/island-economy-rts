using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-5): nest economy, build list, stages, nest shipyard and faction-only buildings.</summary>
public class PirateNestTests
{
    private const int MaxFoundingTicks = 30_000;

    private static GameSimulation NewSim()
    {
        var config = MatchConfigs.QuickPlay("Tester", 42);
        config.DisastersEnabled = false;
        config.PirateMode = PirateMode.Normal;
        config.DevMode = true;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    /// <summary>Save of a Quick Play match on the tick the first crew founded its nest (founding is slow, so it runs once).</summary>
    private static readonly Lazy<byte[]> FoundedSave = new(() =>
    {
        var sim = NewSim();
        Sea.Ok(sim, 1, new DevSpawnPirateCrewCommand());
        var crew = sim.State.PirateCrews[0];
        Assert.True(Sea.RunUntil(sim, () => crew.NestBuildingId != 0, MaxFoundingTicks), "nest was not founded");
        return SaveGameSerializer.SerializeState(sim.State);
    });

    private sealed record NestFixture(GameSimulation Sim, PirateCrewState Crew, SettlementState Nest, BuildingState Kontor);

    private static NestFixture Founded() => Wrap(GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(FoundedSave.Value)));

    private static NestFixture Reload(GameSimulation sim) =>
        Wrap(GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State))));

    private static NestFixture Wrap(GameSimulation sim)
    {
        var crew = sim.State.PirateCrews[0];
        var kontor = sim.State.Buildings[crew.NestBuildingId];
        return new NestFixture(sim, crew, sim.State.Settlements[kontor.SettlementId], kontor);
    }

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    private static void SetStock(SettlementState nest, string resource, int amount)
    {
        if (amount == 0) nest.Inventory.Remove(resource);
        else nest.Inventory[resource] = amount;
    }

    /// <summary>Plenty of coins and a full stock of the building goods.</summary>
    private static void Rich(NestFixture f)
    {
        f.Crew.Treasury = 100_000;
        foreach (var res in new[] { "wood", "tools", "cannons", "food" }) SetStock(f.Nest, res, f.Nest.Capacity);
    }

    /// <summary>Runs the nest's build step on the next tick.</summary>
    private static void Step(NestFixture f)
    {
        f.Crew.NextNestStepTick = 1;
        f.Sim.Tick();
    }

    private static List<BuildingState> CrewBuildings(NestFixture f) =>
        f.Sim.State.Buildings.Values.Where(b => b.OwnerId == f.Crew.Id && b.Id != f.Kontor.Id).ToList();

    /// <summary>Steps with a refilled stock until stage I's part of the build list stands.</summary>
    private static List<string> BuildStageOne(NestFixture f, int steps = 8)
    {
        var placed = new List<string>();
        for (var i = 0; i < steps; i++)
        {
            Rich(f);
            var before = CrewBuildings(f).Select(b => b.Id).ToHashSet();
            Step(f);
            placed.AddRange(CrewBuildings(f).Where(b => !before.Contains(b.Id)).Select(b => b.DefId));
        }
        return placed;
    }

    [Fact]
    public void Nest_does_nothing_on_the_founding_tick_and_first_acts_after_step_seconds()
    {
        var f = Founded();
        Rich(f);
        f.Sim.RunTicks(Ticks(f.Sim.Content.Pirates.Nest.StepSeconds) - 2);
        Assert.Empty(CrewBuildings(f));
        f.Sim.RunTicks(4);
        Assert.Single(CrewBuildings(f));
    }

    [Fact]
    public void Build_list_runs_in_order_up_to_the_stage_caps()
    {
        var f = Founded();
        var placed = BuildStageOne(f);
        Assert.Equal(["pirate_hut", "pirate_hut", "pirate_fisher", "pirate_woodcutter", "pirate_tower"], placed);
        Assert.Equal(0, f.Crew.NestStage);

        // Road buildings get their road to the Kontor; huts and the tower need none.
        Assert.Contains(f.Sim.State.Roads.Values, r => r.OwnerId == f.Crew.Id && r.SettlementId == f.Nest.Id);
        f.Sim.RunTicks(Ticks(45));
        foreach (var b in CrewBuildings(f).Where(b => f.Sim.Content.GetBuilding(b.DefId).RequiresRoad))
            Assert.True(f.Sim.Grid.IsConnected(b), $"{b.DefId} not connected");
        Assert.All(CrewBuildings(f), b => Assert.Equal(f.Nest.Id, b.SettlementId));
    }

    [Fact]
    public void Nothing_is_built_without_coins_or_goods()
    {
        var f = Founded();
        Rich(f);
        f.Crew.Treasury = 0;
        for (var i = 0; i < 3; i++) Step(f);
        Assert.Empty(CrewBuildings(f));

        f.Crew.Treasury = 100_000;
        SetStock(f.Nest, "wood", 0);
        for (var i = 0; i < 3; i++) Step(f);
        Assert.Empty(CrewBuildings(f));
        Assert.Equal(100_000, f.Crew.Treasury);

        SetStock(f.Nest, "wood", 10);
        Step(f);
        var hut = Assert.Single(CrewBuildings(f));
        Assert.Equal("pirate_hut", hut.DefId);
        var cost = f.Sim.Content.GetBuilding("pirate_hut").BuildCost;
        Assert.Equal(100_000 - cost.Coins, f.Crew.Treasury);
        Assert.Equal(10 - cost.Goods.Single(g => g.Resource == "wood").Amount, ConstructionRules.Available(f.Nest, "wood"));
    }

    [Fact]
    public void Stage_upgrade_needs_the_age_and_the_cost()
    {
        var f = Founded();
        BuildStageOne(f);
        var count = CrewBuildings(f).Count;
        Rich(f);
        Step(f);
        Assert.Equal(0, f.Crew.NestStage);

        var stages = f.Sim.Content.Pirates.NestStages;
        f.Crew.NestFoundedTick = f.Sim.State.Tick - Ticks(stages[1].MinAgeSeconds);
        Rich(f);
        SetStock(f.Nest, "tools", 0);
        Step(f);
        Assert.Equal(0, f.Crew.NestStage);
        Assert.Equal(count, CrewBuildings(f).Count); // the nest saves up instead of building on

        Rich(f);
        var wood = ConstructionRules.Available(f.Nest, "wood");
        var revierBefore = f.Crew.RevierIslands!;
        Step(f);
        Assert.Equal(1, f.Crew.NestStage);
        // DD-070: the revier is rebuilt for stage II; it only grows and is announced when it does.
        Assert.Equal(PirateRevier.Build(f.Sim, revierBefore[0], f.Crew.RevierX, f.Crew.RevierY, 1), f.Crew.RevierIslands);
        Assert.True(f.Crew.RevierIslands!.Count >= revierBefore.Count);
        Assert.Equal(f.Crew.RevierIslands.Count > revierBefore.Count,
            f.Sim.PendingEvents.Any(e => e.Type == SimEventType.PirateRevierExpanded && e.Value == f.Crew.Id));
        Assert.Equal("pirate_hideout", f.Kontor.DefId);
        Assert.Equal(f.Crew.Id, f.Kontor.OwnerId);
        Assert.Equal(2, f.Nest.TradingPostTier);
        Assert.Equal(stages[1].StorageCapacity, f.Nest.Capacity);
        Assert.Equal(650, f.Sim.Content.GetBuilding(f.Kontor.DefId).Defense!.MaxHealth);
        Assert.Equal(100_000 - stages[1].UpgradeCost!.Coins, f.Crew.Treasury);
        Assert.Equal(wood - stages[1].UpgradeCost!.Goods.Single(g => g.Resource == "wood").Amount, ConstructionRules.Available(f.Nest, "wood"));
        Assert.Contains(f.Sim.PendingEvents, e => e.Type == SimEventType.PirateNestUpgraded && e.Value == f.Crew.Id && e.Message == "Pirate Hideout");

        // Stage II unlocks the still and the forge, then more huts.
        var placed = BuildStageOne(f, 3);
        Assert.Equal(["pirate_distillery", "pirate_forge", "pirate_hut"], placed);
    }

    [Fact]
    public void Players_and_the_ai_cannot_place_faction_buildings()
    {
        var sim = NewSim();
        var faction = sim.Content.Buildings.Where(b => b.FactionOnly is not null).ToList();
        Assert.Equal(21, faction.Count); // 10 pirate (DD-069) + 11 native (DD-083) buildings
        var preview = new PlacementPreview();
        foreach (var def in faction)
        {
            Assert.False(def.Placeable);
            foreach (var player in sim.State.Players.Keys)
            {
                var r = sim.ExecuteNow(player, new PlaceBuildingCommand(def.Id, new TilePos(60, 60)));
                Assert.Equal(CommandRejectReason.InvalidTarget, r.Reason);
            }
            Assert.False(PlacementCheck.CheckBuilding(sim, 1, def.Id, new TilePos(60, 60), 0, preview));
            Assert.Equal("faction building", preview.Detail);
        }
    }

    [Fact]
    public void Nest_shipyard_builds_a_pirate_ship_from_stock_and_treasury()
    {
        var f = Founded();
        BuildStageOne(f);
        var shipId = f.Sim.Content.Pirates.Wave.PirateShipId;
        var lost = f.Sim.State.Ships.Values.First(s => s.OwnerId == f.Crew.Id && s.DefId == shipId);
        f.Sim.State.Ships.Remove(lost.Id);
        var shipDef = f.Sim.Content.GetShip(shipId);

        // Short of cloth: the ship waits and keeps its cannons in stock.
        f.Crew.Treasury = shipDef.BuildCost.Coins;
        foreach (var res in f.Nest.Inventory.Keys.ToList()) SetStock(f.Nest, res, 0);
        foreach (var g in shipDef.BuildCost.Goods) SetStock(f.Nest, g.Resource, g.Resource == "cloth" ? g.Amount - 1 : g.Amount);
        Step(f);
        Assert.Empty(f.Kontor.Shipyard!.Queue);
        Assert.Equal(6, ConstructionRules.Available(f.Nest, "cannons"));

        SetStock(f.Nest, "cloth", 15);
        Step(f);
        var order = Assert.Single(f.Kontor.Shipyard.Queue);
        Assert.Equal(ShipyardOrderKind.Build, order.Kind);
        Assert.Equal(0, f.Crew.Treasury);
        Assert.All(shipDef.BuildCost.Goods, g => Assert.Equal(0, ConstructionRules.Available(f.Nest, g.Resource)));

        f.Crew.Treasury = 100_000;
        foreach (var g in shipDef.BuildCost.Goods) SetStock(f.Nest, g.Resource, g.Amount);
        Step(f);
        Assert.Single(f.Kontor.Shipyard.Queue); // the stage's fleet cap counts the queued ship

        var before = f.Sim.State.Ships.Keys.ToHashSet();
        Assert.True(Sea.RunUntil(f.Sim, () => f.Kontor.Shipyard.Queue.Count == 0, Ticks(shipDef.BuildTimeSeconds + 10)));
        var built = Assert.Single(f.Sim.State.Ships.Values, s => !before.Contains(s.Id));
        Assert.Equal((f.Crew.Id, shipId, 6), (built.OwnerId, built.DefId, built.MountedCannons));
    }

    [Fact]
    public void Pirate_buildings_need_hut_workers_and_run_slower_without_rum()
    {
        var f = Founded();
        // No crew ships: a fence trip would buy rum for the huts.
        foreach (var id in f.Sim.State.Ships.Values.Where(s => s.OwnerId == f.Crew.Id).Select(s => s.Id).ToList()) f.Sim.State.Ships.Remove(id);
        BuildStageOne(f);
        f.Sim.RunTicks(Ticks(45));
        var huts = CrewBuildings(f).Where(b => b.DefId == "pirate_hut").ToList();
        var fisher = CrewBuildings(f).Single(b => b.DefId == "pirate_fisher");
        Assert.Equal(huts.Sum(h => h.Residence!.Residents), f.Crew.Workforce);
        Assert.Equal(ProductionStatus.Producing, fisher.Status);

        foreach (var h in huts) h.Residence!.NeedSatisfaction["alcohol"] = 0;
        f.Sim.RunTicks(SimConstants.TicksPerSecond);
        Assert.True(f.Crew.RumShortage);
        Assert.InRange(CountAdvances(f.Sim, fisher, 20), 9, 11);
        // DD-153: at half speed too the cycle keeps its start and end, so the boat does not change its mind.
        var cycle = IslandEconomyRTS.Simulation.Systems.FishingTrips.Cycle(f.Sim, fisher);
        for (var i = 0; i < 20; i++)
        {
            f.Sim.RunTicks(1);
            Assert.Equal(cycle, IslandEconomyRTS.Simulation.Systems.FishingTrips.Cycle(f.Sim, fisher));
        }

        foreach (var h in huts) h.Residence!.NeedSatisfaction["alcohol"] = 1;
        f.Sim.RunTicks(SimConstants.TicksPerSecond);
        Assert.False(f.Crew.RumShortage);
        Assert.InRange(CountAdvances(f.Sim, fisher, 20), 19, 20);

        foreach (var h in huts) h.Residence!.Residents = 0;
        f.Sim.RunTicks(SimConstants.TicksPerSecond);
        Assert.Equal(0, f.Crew.Workforce);
        Assert.Equal(ProductionStatus.NoWorkers, fisher.Status);
    }

    private static int CountAdvances(GameSimulation sim, BuildingState b, int ticks)
    {
        var n = 0;
        for (var i = 0; i < ticks; i++)
        {
            var before = b.ProductionTicks;
            sim.Tick();
            if (b.ProductionTicks != before) n++;
        }
        return n;
    }

    [Fact]
    public void Pirates_pay_no_upkeep_and_the_nest_continues_after_a_save()
    {
        var f = Founded();
        BuildStageOne(f, 3);
        Assert.All(CrewBuildings(f), b => Assert.Equal(0, f.Sim.Content.GetBuilding(b.DefId).UpkeepPerMinute));
        Rich(f);
        var copy = Reload(f.Sim);
        f.Sim.RunTicks(Ticks(120));
        copy.Sim.RunTicks(Ticks(120));
        Assert.Equal(CrewBuildings(f).Select(b => (b.Id, b.DefId, b.Construction)), CrewBuildings(copy).Select(b => (b.Id, b.DefId, b.Construction)));
        Assert.Equal((f.Crew.Treasury, f.Crew.Workforce, f.Crew.NextNestStepTick, f.Crew.NestStage),
            (copy.Crew.Treasury, copy.Crew.Workforce, copy.Crew.NextNestStepTick, copy.Crew.NestStage));
        Assert.Equal(f.Nest.Inventory.ToList(), copy.Nest.Inventory.ToList());
    }
}
