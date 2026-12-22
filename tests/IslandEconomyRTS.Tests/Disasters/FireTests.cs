using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Disasters;

/// <summary>DD-049 WP-2: fire ignition, spread, burn-down to a ruin, fire station carts and ruin demolition.
/// Layout from <see cref="Eco"/> (road column x=55): fire station on the chapel site (56,36), residences left of the road.</summary>
public sealed class FireTests
{
    /// <summary>Content with a high ignition chance (0.5 per building and minute) so random fires happen in short runs.</summary>
    private static readonly Lazy<ContentDatabase> Hot = new(() =>
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/balance.json"] = files["Content/Data/balance.json"].Replace(
            "\"fireIgnitionChancePerBuildingPerMinute\": 0.001", "\"fireIgnitionChancePerBuildingPerMinute\": 0.5");
        var db = ContentLoader.LoadFromFiles(files);
        Assert.Equal(0.5, db.Balance.FireIgnitionChancePerBuildingPerMinute);
        return db;
    });

    private static GameSimulation Reload(GameSimulation sim, ContentDatabase? content = null) =>
        GameSimulation.FromState(content ?? sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    /// <summary>Eco roads with a few buildings, reloaded with the hot content.</summary>
    private static GameSimulation HotTown(bool disasters, ulong seed = 42)
    {
        var sim = Eco.WithRoads(seed);
        foreach (var p in Eco.LeftResidences.Take(3))
        {
            var residence = Eco.Force(sim, "settler_residence", p);
            residence.Residence!.Residents = 5;
        }
        Eco.Force(sim, "weaver", Eco.Weaver);
        Eco.Force(sim, "chapel", Eco.Chapel);
        sim.State.Match.DisastersEnabled = disasters;
        return Reload(sim, Hot.Value);
    }

    private static List<string> Fires(GameSimulation sim) =>
        sim.State.Buildings.Values.Where(b => b.FireTicks > 0 || b.IsRuin).Select(b => $"{b.Id}:{b.FireTicks}:{b.IsRuin}").ToList();

    [Fact]
    public void RandomIgnition_IsDeterministicPerSeed()
    {
        var a = HotTown(true);
        var b = HotTown(true);
        var caught = 0;
        for (var i = 0; i < 12; i++)
        {
            Eco.RunSeconds(a, 10);
            Eco.RunSeconds(b, 10);
            caught += a.DrainEvents().Count(e => e.Type == SimEventType.BuildingCaughtFire);
            b.DrainEvents();
            Assert.Equal(Fires(a), Fires(b));
        }
        Assert.True(caught > 0, "expected random fires with the hot ignition chance");
        Assert.Equal(SaveGameSerializer.SerializeStateJson(a.State), SaveGameSerializer.SerializeStateJson(b.State));
    }

    [Fact]
    public void DisastersDisabled_NeverIgnites_AndDrawsNothing()
    {
        var sim = HotTown(false);
        var rng = (sim.State.DisasterRng.State, sim.State.DisasterRng.Increment);
        Eco.RunSeconds(sim, 180);
        Assert.Empty(Fires(sim));
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.BuildingCaughtFire);
        Assert.Equal(rng, (sim.State.DisasterRng.State, sim.State.DisasterRng.Increment));
    }

    [Fact]
    public void RandomIgnition_RequiresUnlock_AndEnoughResidents_InTheSameSettlement()
    {
        var sim = HotTown(true);
        var target = sim.State.Buildings.Values.First(b => b.Residence is not null);
        var settlement = sim.State.Settlements[target.SettlementId];
        var station = sim.Content.GetBuilding("fire_station");

        foreach (var residence in sim.State.Buildings.Values.Where(b => b.Residence is not null))
            residence.Residence!.Residents = 0;
        Assert.False(ConstructionRules.IsUnlocked(sim, target.OwnerId, station));
        Assert.False(FireRules.CanRandomlyIgnite(sim, sim.Content.GetBuilding(target.DefId), target));

        var remote = Eco.Force(sim, "settler_residence", Eco.RightResidences[2]);
        remote.SettlementId = 999;
        remote.Residence!.Residents = station.Unlock!.MinResidents;
        Assert.True(ConstructionRules.IsUnlocked(sim, target.OwnerId, station));
        Assert.False(ConstructionRules.IsUnlockedInSettlement(sim, target.OwnerId, settlement.Id, station));
        Assert.False(FireRules.CanRandomlyIgnite(sim, sim.Content.GetBuilding(target.DefId), target));

        var local = sim.State.Buildings.Values.First(b => b.Residence is not null && b.SettlementId == settlement.Id);
        local.Residence!.TierId = station.Unlock.TierId;
        local.Residence.Residents = station.Unlock.MinResidents;
        Assert.True(FireRules.CanRandomlyIgnite(sim, sim.Content.GetBuilding(target.DefId), target));
    }

    [Fact]
    public void RandomIgnition_SkipsProductionBuildings_EvenWhenUnlocked()
    {
        var sim = HotTown(true);
        var station = sim.Content.GetBuilding("fire_station");
        var weaver = sim.State.Buildings.Values.First(b => b.DefId == "weaver");
        var local = sim.State.Buildings.Values.First(b => b.Residence is not null && b.SettlementId == weaver.SettlementId);
        local.Residence!.TierId = station.Unlock!.TierId;
        local.Residence.Residents = station.Unlock.MinResidents;
        Assert.True(ConstructionRules.IsUnlockedInSettlement(sim, weaver.OwnerId, weaver.SettlementId, station));

        Assert.False(FireRules.CanRandomlyIgnite(sim, sim.Content.GetBuilding(weaver.DefId), weaver));
        Assert.True(FireRules.CanRandomlyIgnite(sim, sim.Content.GetBuilding(local.DefId), local));
    }

    [Fact]
    public void Fire_SpreadsToProductionBuilding_NextToBurningHouse()
    {
        var sim = Eco.WithRoads();
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        var weaver = Eco.Force(sim, "weaver", Eco.LeftResidences[1]); // directly below, same 2x2 footprint
        Assert.True(FireRules.Ignite(sim, house));
        sim.RunTicks(FireRules.SpreadTicks(sim));
        Assert.True(weaver.FireTicks > 0);
        Assert.Equal(ProductionStatus.Burning, weaver.Status);
    }

    [Fact]
    public void RandomIgnition_DoesNotDraw_WhenOnlyAnotherSettlementIsLargeEnough()
    {
        var sim = HotTown(true);
        var station = sim.Content.GetBuilding("fire_station");
        foreach (var residence in sim.State.Buildings.Values.Where(b => b.Residence is not null))
            residence.Residence!.Residents = 0;
        var remote = Eco.Force(sim, "settler_residence", Eco.RightResidences[2]);
        remote.SettlementId = 999;
        remote.Residence!.Residents = station.Unlock!.MinResidents;
        var rng = (sim.State.DisasterRng.State, sim.State.DisasterRng.Increment);

        Eco.RunSeconds(sim, 180);

        Assert.Empty(Fires(sim));
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.BuildingCaughtFire);
        Assert.Equal(rng, (sim.State.DisasterRng.State, sim.State.DisasterRng.Increment));
    }

    [Fact]
    public void TradingPostAndWarehouses_CannotBurn()
    {
        var sim = Eco.WithRoads();
        var post = sim.State.Buildings[Sites.Settlement(sim).TradingPostBuildingId];
        Assert.False(FireRules.Ignite(sim, post));
        var market = Eco.Force(sim, "marketplace", Eco.Marketplace);
        Assert.False(FireRules.Ignite(sim, market));
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Assert.True(FireRules.Ignite(sim, house));
        Assert.False(FireRules.Ignite(sim, house)); // already burning
    }

    [Fact]
    public void Fire_SpreadsToNeighbours_AfterSpreadTime()
    {
        var sim = Eco.WithRoads();
        var first = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        var next = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[1]); // directly below
        var far = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[3]);
        Assert.True(FireRules.Ignite(sim, first));
        var spread = FireRules.SpreadTicks(sim);
        sim.RunTicks(spread - 2);
        Assert.Equal(0, next.FireTicks);
        sim.RunTicks(2);
        Assert.True(next.FireTicks > 0);
        Assert.Equal(0, far.FireTicks);
        Assert.Equal(ProductionStatus.Burning, next.Status);
    }

    [Fact]
    public void BurnDown_LeavesRuin_WithoutResidentsGoodsUpkeepOrProduction()
    {
        var sim = Eco.WithRoads();
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        var input = sim.Content.GetBuilding("weaver").Recipe!.Inputs[0].Resource;
        var output = sim.Content.GetBuilding("weaver").Recipe!.Outputs[0].Resource;
        weaver.InputStorage[input] = 2;
        weaver.OutputStorage[output] = 1;
        Assert.True(house.Residence!.Residents > 0);
        var upkeepBefore = FinanceRules.BuildingUpkeepPerMinute(sim, 1);

        Assert.True(FireRules.Ignite(sim, house));
        Assert.True(FireRules.Ignite(sim, weaver));
        sim.Tick();
        Assert.Equal(ProductionStatus.Burning, weaver.Status);
        sim.RunTicks(FireRules.BurnDownTicks(sim));
        var events = sim.DrainEvents();
        Assert.Equal(2, events.Count(e => e.Type == SimEventType.BuildingBurnedDown));

        foreach (var b in new[] { house, weaver })
        {
            Assert.True(b.IsRuin);
            Assert.Equal(0, b.FireTicks);
            Assert.False(b.Enabled);
            Assert.Equal(ProductionStatus.Ruin, b.Status);
            Assert.True(sim.State.Buildings.ContainsKey(b.Id)); // keeps its footprint
            Assert.Equal(b.Id, sim.Grid.BuildingAt(b.Origin));
        }
        Assert.Equal(0, house.Residence.Residents);
        Assert.Empty(weaver.InputStorage);
        Assert.Empty(weaver.OutputStorage);
        var expected = upkeepBefore - sim.Content.GetBuilding("weaver").UpkeepPerMinute - sim.Content.GetBuilding("pioneer_residence").UpkeepPerMinute;
        Assert.Equal(expected, FinanceRules.BuildingUpkeepPerMinute(sim, 1), 6);

        // Nothing happens afterwards: no production, no residents moving back in, ruins cannot be re-enabled.
        weaver.InputStorage[input] = 10;
        Eco.RunSeconds(sim, sim.Content.Balance.PopulationIntervalSeconds * 3);
        Assert.Empty(weaver.OutputStorage);
        Assert.Equal(ProductionStatus.Ruin, weaver.Status);
        Assert.Equal(0, house.Residence.Residents);
        Assert.False(sim.ExecuteNow(1, new SetBuildingEnabledCommand(weaver.Id, true)).Success);
    }

    [Fact]
    public void FireStation_SendsCart_AndExtinguishes()
    {
        var sim = Eco.WithRoads();
        var station = Eco.Force(sim, "fire_station", Eco.Chapel);
        Assert.True(station.IsRoadConnected);
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[2]);
        Assert.True(FireRules.Covers(sim, station, house));
        Assert.True(FireRules.Ignite(sim, house));

        var sawCart = false;
        var limit = FireRules.BurnDownTicks(sim);
        for (var i = 0; i < limit && house.FireTicks > 0; i++)
        {
            sim.Tick();
            if (FireRules.GetFireCart(sim, station) is { Returning: false, TargetId: var t } && t == house.Id) sawCart = true;
        }
        Assert.True(sawCart);
        Assert.Equal(0, house.FireTicks);
        Assert.False(house.IsRuin);
        var done = sim.DrainEvents().Single(e => e.Type == SimEventType.FireExtinguished);
        Assert.Equal(house.Id, done.EntityId);
        Assert.Equal(station.Id, done.Value);
        Assert.True(station.FireCartReturning);

        // The cart drives home; the building works normally again.
        Eco.RunSeconds(sim, 30);
        Assert.Null(station.FireCartPath);
        Assert.Null(FireRules.GetFireCart(sim, station));
        Assert.True(house.Residence!.Residents > 0);
    }

    [Fact]
    public void BuildingWithoutRoad_BurnsDown_DespiteFireStation()
    {
        var sim = Eco.WithRoads();
        var station = Eco.Force(sim, "fire_station", Eco.Chapel);
        var house = Eco.Force(sim, "pioneer_residence", Sites.InlandGrass); // not next to the road
        Assert.False(FireRules.Covers(sim, station, house));
        Assert.True(FireRules.Ignite(sim, house));
        sim.RunTicks(FireRules.BurnDownTicks(sim));
        Assert.True(house.IsRuin);
        Assert.Null(station.FireCartPath);
    }

    [Fact]
    public void DisabledFireStation_DoesNotHelp()
    {
        var sim = Eco.WithRoads();
        var station = Eco.Force(sim, "fire_station", Eco.Chapel);
        Eco.Ok(sim, new SetBuildingEnabledCommand(station.Id, false));
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[2]);
        Assert.True(FireRules.Ignite(sim, house));
        sim.RunTicks(FireRules.BurnDownTicks(sim));
        Assert.True(house.IsRuin);
    }

    [Fact]
    public void DemolishRuin_IsFree_AndReturnsNothing()
    {
        var sim = Eco.WithRoads();
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        Assert.True(FireRules.Ignite(sim, weaver));
        sim.RunTicks(FireRules.BurnDownTicks(sim));
        Assert.True(weaver.IsRuin);
        var settlement = Sites.Settlement(sim);
        var treasury = sim.State.Players[1].Treasury;
        var inventory = settlement.Inventory.ToDictionary(kv => kv.Key, kv => kv.Value);

        Eco.Ok(sim, new DemolishBuildingCommand(weaver.Id));
        Assert.False(sim.State.Buildings.ContainsKey(weaver.Id));
        Assert.Equal(0, sim.Grid.BuildingAt(weaver.Origin));
        Assert.Equal(treasury, sim.State.Players[1].Treasury);
        Assert.Equal(inventory, settlement.Inventory.ToDictionary(kv => kv.Key, kv => kv.Value));
    }

    [Fact]
    public void DemolishRuin_OfOtherPlayer_IsRejected()
    {
        var sim = Eco.WithRoads();
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Assert.True(FireRules.Ignite(sim, house));
        sim.RunTicks(FireRules.BurnDownTicks(sim));
        var other = sim.State.Players.Keys.First(id => id != 1);
        var r = sim.ExecuteNow(other, new DemolishBuildingCommand(house.Id));
        Assert.False(r.Success);
        Assert.Equal(CommandRejectReason.NotOwner, r.Reason);
        Assert.True(sim.State.Buildings.ContainsKey(house.Id));
    }

    [Fact]
    public void SaveMidFire_ContinuesIdentically()
    {
        var sim = Eco.WithRoads();
        var station = Eco.Force(sim, "fire_station", Eco.Chapel);
        Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[2]);
        var other = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[5]);
        var lonely = Eco.Force(sim, "pioneer_residence", Sites.InlandGrass);
        sim.State.Match.DisastersEnabled = true;
        Assert.True(FireRules.Ignite(sim, other));
        Assert.True(FireRules.Ignite(sim, lonely));
        for (var i = 0; i < 400 && station.FireCartPath is null; i++) sim.Tick();
        Assert.NotNull(station.FireCartPath);
        sim.RunTicks(3);

        var loaded = Reload(sim);
        Assert.Equal(station.FireCartPath, loaded.State.Buildings[station.Id].FireCartPath);
        sim.RunTicks(SimTime.SecondsToTicks(90));
        loaded.RunTicks(SimTime.SecondsToTicks(90));
        Assert.True(sim.State.Buildings[lonely.Id].IsRuin);
        Assert.False(sim.State.Buildings[other.Id].IsRuin);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}
