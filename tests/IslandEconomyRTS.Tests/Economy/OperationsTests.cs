using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-055: idle upkeep, cart pickup block, utilization and the building material lock.</summary>
public class OperationsTests
{
    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static double Upkeep(GameSimulation sim, BuildingState b) =>
        FinanceRules.UpkeepPerMinute(sim, sim.Content.GetBuilding(b.DefId), b);

    [Fact]
    public void DisabledBuilding_PaysAnnoIdleUpkeep_OrQuarterAsFallback()
    {
        var sim = Eco.WithRoads();
        Assert.Equal(60, Upkeep(sim, new BuildingState { DefId = "iron_mine" }));
        Assert.Equal(20, Upkeep(sim, new BuildingState { DefId = "iron_mine", Enabled = false }));
        Assert.Equal(20, Upkeep(sim, new BuildingState { DefId = "gold_mine", Enabled = false }));
        Assert.Equal(25, Upkeep(sim, new BuildingState { DefId = "cannon_foundry", Enabled = false }));
        Assert.Equal(0, Upkeep(sim, new BuildingState { DefId = "stonemason", Enabled = false }));
        Assert.Equal(5 * 0.25, Upkeep(sim, new BuildingState { DefId = "forester", Enabled = false }), 6);
    }

    [Fact]
    public void Shipyard_PaysIdleUpkeepOnlyWhenDisabled()
    {
        var sim = Eco.WithRoads();
        var yard = new BuildingState { DefId = "small_shipyard", Shipyard = new ShipyardState() };
        Assert.Equal(100, Upkeep(sim, yard));
        yard.Enabled = false;
        Assert.Equal(20, Upkeep(sim, yard));
    }

    [Fact]
    public void PickupBlocked_CartsLeaveOutput_UntilUnblocked()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        Eco.Ok(sim, new SetPickupBlockedCommand(f.Id, true));
        var wood = Eco.Inv(sim, "wood");
        for (var i = 0; i < 20 * 70; i++)
        {
            sim.Tick();
            Assert.DoesNotContain(sim.State.TransportJobs.Values, j => j.SourceBuildingId == f.Id);
        }
        Assert.True(f.OutputStorage.GetOrDefault("wood") >= 2);
        Assert.Equal(wood, Eco.Inv(sim, "wood"));

        Eco.Ok(sim, new SetPickupBlockedCommand(f.Id, false));
        Eco.RunSeconds(sim, 30);
        Assert.True(Eco.Inv(sim, "wood") > wood);
    }

    [Fact]
    public void PickupBlocked_ProcessorCarrierStillFetches()
    {
        var sim = Eco.WithRoads();
        Sites.Settlement(sim).Inventory.Remove("wool");
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        var sheep = Eco.Force(sim, "sheep_farm", Sites.InlandGrass);
        sheep.OutputStorage["wool"] = 5;
        Eco.Ok(sim, new SetPickupBlockedCommand(sheep.Id, true));
        for (var i = 0; i < 40 && weaver.CarrierPath is null; i++) sim.Tick();
        Assert.Equal(sheep.Id, weaver.CarrierSourceId);
    }

    [Fact]
    public void SetPickupBlocked_RejectsInvalidTargets()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new SetPickupBlockedCommand(house.Id, true)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new SetPickupBlockedCommand(f.Id, true)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new SetPickupBlockedCommand(999999, true)).Reason);
        Assert.False(f.PickupBlocked);
    }

    [Fact]
    public void Utilization_RisesWhileProducing_AndDecaysWhenDisabled()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        Assert.Equal(0, f.Utilization);
        Eco.RunSeconds(sim, 120);
        Assert.InRange(f.Utilization, 0.3, 1.0);
        var producing = f.Utilization;
        Eco.Ok(sim, new SetBuildingEnabledCommand(f.Id, false));
        Eco.RunSeconds(sim, 300);
        Assert.True(f.Utilization < producing * 0.2, $"utilization {f.Utilization} vs {producing}");
    }

    [Fact]
    public void MaterialLock_BlocksUpgrades_UntilUnlocked()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        Eco.Ok(sim, new SetBuildingMaterialLockCommand(s.Id, true));
        Eco.Ok(sim, new SetAutoUpgradeCommand(r.Id, true));
        Eco.RunSeconds(sim, 360);

        Assert.True(s.BuildingMaterialLocked);
        Assert.Equal("pioneer_residence", r.DefId);
        Assert.True(r.Residence!.UpgradeEligible);
        Assert.Equal(UpgradeBlockers.MaterialLocked, PopulationRules.GetUpgradeBlockers(sim, r));
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);

        Eco.Ok(sim, new SetBuildingMaterialLockCommand(s.Id, false));
        Eco.Ok(sim, new UpgradeResidenceCommand(r.Id));
        Assert.Equal("settler_residence", r.DefId);
    }

    [Fact]
    public void SetBuildingMaterialLock_RejectsForeignAndUnknownSettlements()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new SetBuildingMaterialLockCommand(s.Id, true)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new SetBuildingMaterialLockCommand(999999, true)).Reason);
        Assert.False(s.BuildingMaterialLocked);
    }

    [Fact]
    public void OperationsState_SurvivesSave_AndContinuesIdentically()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        var f = Eco.Force(sim, "forester", Eco.Forester);
        Eco.Ok(sim, new SetPickupBlockedCommand(f.Id, true));
        Eco.Ok(sim, new SetBuildingMaterialLockCommand(s.Id, true));
        Eco.RunSeconds(sim, 45.3);

        var loaded = Reload(sim);
        Assert.True(loaded.State.Buildings[f.Id].PickupBlocked);
        Assert.True(loaded.State.Settlements[s.Id].BuildingMaterialLocked);
        Assert.Equal(f.Utilization, loaded.State.Buildings[f.Id].Utilization);
        Assert.Equal(f.UtilizationTicks, loaded.State.Buildings[f.Id].UtilizationTicks);
        Eco.RunSeconds(sim, 60);
        Eco.RunSeconds(loaded, 60);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}
