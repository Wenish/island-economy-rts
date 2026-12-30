using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

public class AiTests(ITestOutputHelper output)
{
    private static GameSimulation AiOnly(int count, ulong seed = 3) =>
        MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(count, seed: seed).Calm());

    /// <summary>Runs whole minutes, draining events and counting AI command rejections.</summary>
    private static int RunMinutes(GameSimulation sim, int minutes)
    {
        var rejected = 0;
        for (var m = 0; m < minutes; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            rejected += sim.DrainEvents().Count(e => e.Type == SimEventType.CommandRejected && sim.State.Players.TryGetValue(e.PlayerId, out var p) && p.IsAi);
        }
        return rejected;
    }

    private static int Residents(GameSimulation sim, int player, string? tier = null) =>
        sim.State.Buildings.Values.Where(b => b.OwnerId == player && b.Residence is not null && (tier is null || b.Residence.TierId == tier))
            .Sum(b => b.Residence!.Residents);

    [Fact]
    public void Medium_ai_alone_founds_and_develops_a_producing_settlement_with_settlers()
    {
        var sim = AiOnly(1);
        var rejected = RunMinutes(sim, 15);
        var ai = sim.State.AiStates[1];
        foreach (var e in ai.Log.TakeLast(15)) output.WriteLine($"{e.Tick / 20}s {e.Text}");

        Assert.Equal(AiPhases.Develop, ai.Phase);
        var home = sim.State.Settlements[ai.HomeSettlementId];
        Assert.Equal(1, home.OwnerId);
        var buildings = sim.State.Buildings.Values.Where(b => b.SettlementId == home.Id).ToList();
        // DD-048: felled trees regrow for 820 s, so after the first clearing a forester may briefly wait for a ripe
        // tree (MissingResource); it must stand in a wood with enough trees (any age) in range.
        var foresterDef = sim.Content.GetBuilding(AiContentIds.Forester);
        Assert.Contains(buildings, b => b.DefId == AiContentIds.Forester && b.Construction == ConstructionState.Completed
            && b.Status is ProductionStatus.Producing or ProductionStatus.OutputFull or ProductionStatus.MissingResource
            && HarvestRules.CountTargets(sim, 1, foresterDef, b.Origin, b.Rotation, readyOnly: false) >= SettlementPlanner.WantedPlants(sim, foresterDef));
        Assert.Contains(buildings, b => b.DefId == AiContentIds.Fisherman && b.Construction == ConstructionState.Completed);
        Assert.Contains(buildings, b => b.DefId == AiContentIds.Marketplace && b.Construction == ConstructionState.Completed);
        Assert.All(buildings.Where(b => b.Construction == ConstructionState.Completed && sim.Content.GetBuilding(b.DefId).RequiresRoad), b => Assert.True(b.IsRoadConnected, $"{b.DefId} {b.Id} unconnected"));
        Assert.True(Residents(sim, 1) >= 60, $"residents {Residents(sim, 1)}");
        Assert.True(Residents(sim, 1, "settlers") > 0, "no settlers");
        // DD-033: goods reach houses only through a Marketplace, so every finished home residence must be covered.
        Assert.All(buildings.Where(b => b.Residence is not null && b.Construction == ConstructionState.Completed),
            b => Assert.True(PopulationRules.IsGoodsSupplied(sim, b), $"residence {b.Id} not covered by a Marketplace"));
        Assert.True(sim.State.Roads.Values.Count(r => r.OwnerId == 1) > 10);
        Assert.True(ai.CommandsIssued > 20);
        Assert.Equal(0, ai.CommandsRejected);
        Assert.Equal(0, rejected);
        Assert.InRange(ai.Log.Count, 1, AiState.MaxLogEntries);
    }

    [Fact]
    public void Medium_ai_places_weaver_with_sheep_farm_in_carrier_reach_and_produces_cloth()
    {
        // DD-009: the weaver's carrier fetches wool from a sheep farm in its catchment; sheep farms need no road.
        var sim = AiOnly(1);
        BuildingState? weaver = null;
        for (var m = 0; m < 40 && weaver is null; m++)
        {
            RunMinutes(sim, 1);
            weaver = sim.State.Buildings.Values.FirstOrDefault(b => b.OwnerId == 1 && b.DefId == AiContentIds.Weaver && b.Construction == ConstructionState.Completed);
        }
        Assert.NotNull(weaver);
        var weaverDef = sim.Content.GetBuilding(AiContentIds.Weaver);
        bool InReach(BuildingState farm)
        {
            var def = sim.Content.GetBuilding(farm.DefId);
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, farm.Rotation);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (CarrierRules.InReach(weaverDef, weaver.Origin, weaver.Rotation, farm.Origin.Offset(x, y))) return true;
            return false;
        }
        var farms = sim.State.Buildings.Values.Where(b => b.OwnerId == 1 && b.DefId == AiContentIds.SheepFarm).ToList();
        Assert.Contains(farms, InReach);
        var home = sim.State.Settlements[sim.State.AiStates[1].HomeSettlementId];
        var farmPlan = SettlementPlanner.For(sim).FindSite(1, home, new SiteRequest(AiContentIds.SheepFarm, SiteFocus.Tile, weaver.Origin));
        if (farmPlan is { IsValid: true })
        {
            Assert.Empty(farmPlan.Roads);
            Assert.True(CarrierRules.InReach(weaverDef, weaver.Origin, weaver.Rotation, farmPlan.Origin), "new sheep farm outside weaver reach");
        }

        var fetchedWool = false;
        var producedCloth = false;
        for (var t = 0; t < 15 * SimConstants.TicksPerMinute && !(fetchedWool && producedCloth); t += SimConstants.TicksPerSecond)
        {
            sim.RunTicks(SimConstants.TicksPerSecond);
            fetchedWool |= weaver.CarrierReturning && weaver.CarrierResource == "wool" && weaver.CarrierAmount > 0 &&
                           sim.State.Buildings.TryGetValue(weaver.CarrierSourceId, out var src) && src.DefId == AiContentIds.SheepFarm;
            producedCloth |= weaver.Status == ProductionStatus.Producing || ProductionRules.Amount(weaver.OutputStorage, "cloth") > 0;
        }
        Assert.True(fetchedWool, "weaver carrier never brought wool from a sheep farm");
        Assert.True(producedCloth, "weaver never produced cloth");
        Assert.Equal(0, sim.State.AiStates[1].CommandsRejected);
    }

    [Fact]
    public void Medium_ai_upgrades_its_trading_post_once_unlocked()
    {
        // DD-034: Trading Post II unlocks at 50 Settlers; the AI upgrades once its colony route runs and storage is full.
        var sim = AiOnly(1);
        var unlock = TestUtil.Content.Balance.TradingPostTiers[1].Unlock!;
        SettlementState? home = null;
        var unlockedAt = -1;
        var rejected = 0;
        for (var m = 0; m < 100 && !(home?.TradingPostTier >= 2); m++)
        {
            rejected += RunMinutes(sim, 1);
            home ??= sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == 1);
            if (unlockedAt < 0 && ConstructionRules.PlayerResidentsAtOrAbove(sim, 1, unlock.TierId) >= unlock.MinResidents) unlockedAt = m;
        }
        output.WriteLine($"unlocked at minute {unlockedAt}, tier {home?.TradingPostTier}");
        Assert.True(unlockedAt >= 0, "AI never reached the Trading Post II unlock");
        Assert.Equal(2, home!.TradingPostTier);
        Assert.Equal(TestUtil.Content.Balance.TradingPostTiers[1].StorageCapacity,
            home.Capacity - sim.State.Buildings.Values.Where(b => b.SettlementId == home.Id && b.Construction == ConstructionState.Completed)
                .Sum(b => sim.Content.GetBuilding(b.DefId).StorageCapacityBonus));
        Assert.Contains(sim.State.AiStates[1].Log, e => e.Text.Contains("Trading Post"));
        Assert.Equal(0, rejected);
    }

    [Fact]
    public void Medium_ai_reaches_second_ship_colony_and_trade_route()
    {
        var sim = AiOnly(1);
        var ai = sim.State.AiStates[1];
        // WP-2: once its own tool smith produces, the AI rarely visits the trader, so the bounded log is scanned
        // during the run.
        var usedTrader = false;
        for (var m = 0; m < 65; m += 5)
        {
            RunMinutes(sim, 5);
            usedTrader |= ai.Log.Any(e => e.Text.Contains("trader") || e.Text.Contains("Bought"));
        }
        Assert.True(sim.State.Ships.Values.Count(s => s.OwnerId == 1) >= 2, "no second ship");
        Assert.Contains(sim.State.Buildings.Values, b => b.OwnerId == 1 && b.DefId == AiContentIds.Stonemason);
        Assert.NotEqual(0, ai.ColonySettlementId);
        var colony = sim.State.Settlements[ai.ColonySettlementId];
        Assert.Contains("sugarcane", sim.Map.GetIsland(colony.IslandId)!.Fertilities);
        Assert.True(sim.State.TradeRoutes.TryGetValue(ai.TradeRouteId, out var route));
        Assert.Single(route.ShipIds);
        Assert.Contains(sim.State.Buildings.Values, b => b.SettlementId == colony.Id && b.DefId == "distillery");
        Assert.Contains(sim.State.Buildings.Values, b => b.SettlementId == colony.Id && b.DefId == AiContentIds.Marketplace);
        var home = sim.State.Settlements[ai.HomeSettlementId];
        for (var i = 0; i < 10 && home.GetAmount("alcohol") == 0; i++) RunMinutes(sim, 1);
        Assert.True(home.GetAmount("alcohol") > 0, "no alcohol delivered from the colony");
        Assert.True(usedTrader, "never bought at the trader");
    }

    [Fact]
    public void Ai_vs_ai_runs_without_exceptions_or_rejected_commands()
    {
        var sim = AiOnly(2, seed: 11);
        var rejected = RunMinutes(sim, 20);
        foreach (var ai in sim.State.AiStates.Values)
        {
            Assert.Equal(AiPhases.Develop, ai.Phase);
            Assert.True(Residents(sim, ai.PlayerId) > 40, $"AI {ai.PlayerId} residents {Residents(sim, ai.PlayerId)}");
            Assert.True(ai.CommandsRejected <= ai.CommandsIssued / 50, $"AI {ai.PlayerId}: {ai.CommandsRejected}/{ai.CommandsIssued} rejected");
        }
        Assert.True(rejected <= 5, $"{rejected} rejected AI commands");
        // Home settlements on different islands; nothing overlaps.
        var homes = sim.State.AiStates.Values.Select(a => sim.State.Settlements[a.HomeSettlementId].IslandId).ToList();
        Assert.Equal(homes.Count, homes.Distinct().Count());
    }

    [Fact]
    public void Ai_is_deterministic_for_the_same_seed()
    {
        static byte[] Run()
        {
            var sim = AiOnly(2, seed: 5);
            sim.RunTicks(SimConstants.TicksPerMinute * 6);
            return SaveGameSerializer.SerializeStateJson(sim.State);
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Ai_state_survives_save_and_load_mid_game()
    {
        var direct = TestUtil.NewQuickPlayWithAi(seed: 9);
        direct.RunTicks(SimConstants.TicksPerMinute * 4 + 37);
        var bytes = SaveGameSerializer.SerializeState(direct.State);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(bytes));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.NotEmpty(loaded.State.AiStates[2].Log);

        direct.RunTicks(SimConstants.TicksPerMinute * 3);
        loaded.RunTicks(SimConstants.TicksPerMinute * 3);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Chosen_difficulty_plays_as_itself_also_from_an_old_save()
    {
        var config = MatchConfigs.AiOnly(1, seed: 3).Calm();
        config.Slots[0].AiDifficultyId = "hard";
        var sim = MatchFactory.Create(TestUtil.Content, config);
        var ai = sim.State.AiStates[1];
        Assert.Equal("hard", ai.DifficultyId);
        Assert.Equal("hard", ai.EffectiveDifficultyId);
        // Saves from before DD-133 recorded Medium as the effective level.
        ai.EffectiveDifficultyId = "medium";
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal("hard", ai.EffectiveDifficultyId);
        Assert.DoesNotContain(ai.Log, e => e.Text.Contains("not implemented"));
        Assert.NotEqual(AiPhases.Start, ai.Phase);
    }

    [Fact]
    public void Paused_ai_does_nothing_and_log_is_bounded()
    {
        var sim = AiOnly(1);
        var ai = sim.State.AiStates[1];
        ai.Paused = true;
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(0, ai.Decisions);
        Assert.Empty(sim.State.Settlements);

        for (var i = 0; i < AiState.MaxLogEntries * 2; i++) ai.AddLog(i, $"entry {i}");
        Assert.Equal(AiState.MaxLogEntries, ai.Log.Count);
        Assert.Equal($"entry {AiState.MaxLogEntries * 2 - 1}", ai.Log[^1].Text);
    }

    [Fact]
    public void Ai_decisions_follow_the_difficulty_interval()
    {
        var sim = AiOnly(1);
        var interval = SimTime.SecondsToTicks(TestUtil.Content.FindAiDifficulty("medium")!.DecisionIntervalSeconds);
        sim.RunTicks(interval * 10);
        Assert.InRange(sim.State.AiStates[1].Decisions, 9, 11);
    }

    /// <summary>DD-011: the Medium AI replants fields around its crop farms and trees around a forester without
    /// trees through normal PlantCommands, capped by coins above its reserve.</summary>
    [Fact]
    public void Medium_ai_plants_fields_and_trees_for_its_harvest_buildings_within_its_coins()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "chains");
        var ai = sim.State.AiStates[2];
        var reserve = sim.Content.AiDifficulties.First(d => d.Id == "medium").ReserveCoins;
        var farm = sim.State.Buildings.Values.First(b => b.OwnerId == 2 && b.DefId == "grain_farm");
        var forester = sim.State.Buildings.Values.First(b => b.OwnerId == 2 && b.DefId == AiContentIds.Forester);
        var farmDef = sim.Content.GetBuilding(farm.DefId);
        var foresterDef = sim.Content.GetBuilding(forester.DefId);

        // Remove every grain field of the AI and every tree around the forester (test setup).
        var fields = sim.State.Vegetation.Values.Where(v => v.OwnerId == 2 && v.Crop == "grain").Select(v => v.Tile).ToList();
        Assert.True(sim.ExecuteNow(2, new ClearVegetationCommand(fields)).Success);
        var r = foresterDef.Harvest!.Radius;
        for (var y = forester.Origin.Y - r; y < forester.Origin.Y + 2 + r; y++)
        for (var x = forester.Origin.X - r; x < forester.Origin.X + 2 + r; x++)
        {
            if (!sim.Map.InBounds(x, y)) continue;
            var idx = sim.Map.Index(x, y);
            sim.State.Vegetation.Remove(idx);
            if (sim.Map.GetTerrain(idx) == TerrainType.Forest) sim.State.ClearedForestTiles.Add(idx);
        }
        sim.Grid.Rebuild();
        Assert.Equal(0, HarvestRules.CountTargets(sim, 2, farmDef, farm.Origin, farm.Rotation, readyOnly: false));
        Assert.Equal(0, HarvestRules.CountTargets(sim, 2, foresterDef, forester.Origin, forester.Rotation, readyOnly: false));

        // Few coins above the reserve: at most two plants (5 coins each).
        ScenarioBuilder.SetTreasury(sim, 2, reserve + 10);
        ai.NextDecisionTick = sim.State.Tick;
        sim.RunTicks(1);
        Assert.InRange(sim.State.Vegetation.Values.Count(v => v.OwnerId == 2 && v.Crop == "grain")
            + HarvestRules.CountTargets(sim, 2, foresterDef, forester.Origin, forester.Rotation, readyOnly: false), 0, 2);

        ScenarioBuilder.SetTreasury(sim, 2, reserve + 5000);
        ai.NextDecisionTick = sim.State.Tick;
        sim.RunTicks(1);
        foreach (var line in ai.Log.TakeLast(10)) output.WriteLine($"{line.Tick}: {line.Text}");
        Assert.True(HarvestRules.CountTargets(sim, 2, farmDef, farm.Origin, farm.Rotation, readyOnly: false) >= SettlementPlanner.WantedPlants(sim, farmDef));
        Assert.True(HarvestRules.CountTargets(sim, 2, foresterDef, forester.Origin, forester.Rotation, readyOnly: false) >= SettlementPlanner.WantedPlants(sim, foresterDef));
        // Freshly planted: nothing is ripe yet; the plants belong to the AI.
        Assert.Equal(0, HarvestRules.CountTargets(sim, 2, farmDef, farm.Origin, farm.Rotation, readyOnly: true));
        Assert.All(sim.State.Vegetation.Values.Where(v => v.Crop == "grain" && v.OwnerId == 2), v => Assert.True(v.ReadyTick > sim.State.Tick));
        Assert.Equal(0, ai.CommandsRejected);
    }
}
