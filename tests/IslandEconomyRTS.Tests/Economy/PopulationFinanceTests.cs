using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

public class PopulationFinanceTests
{
    /// <summary>Runs to just after the next population interval.</summary>
    private static void NextInterval(GameSimulation sim)
    {
        do sim.Tick(); while (sim.State.Tick % IslandEconomyRTS.Simulation.Core.SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds) != 0);
    }

    [Fact]
    public void Residence_CoveredByMarketplace_WithFood_GrowsToMaximum()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        Assert.Equal(1, r.Residence!.Residents);
        NextInterval(sim);
        Assert.True(PopulationRules.IsGoodsSupplied(sim, r));
        Assert.Equal(1.0, r.Residence.NeedSatisfaction["food"]);
        Assert.Equal(1.0, r.Residence.NeedSatisfaction["marketplace"]);
        Assert.Equal(100, r.Residence.Happiness); // 40 base + 35 food + 25 marketplace
        Assert.Equal(2, r.Residence.Residents);
        Eco.RunSeconds(sim, 360);
        Assert.Equal(2, r.Residence.Residents);
    }

    /// <summary>DD-033: the Trading Post's inventory does not reach a residence without a Marketplace in range.</summary>
    [Fact]
    public void Residence_WithoutMarketplace_GetsNoGoods_AndDeclines()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        r.Residence!.Residents = 6;
        var food = Eco.Inv(sim, "food");
        Assert.True(food > 0);
        NextInterval(sim);
        Assert.False(PopulationRules.IsGoodsSupplied(sim, r));
        Assert.Equal(0.0, r.Residence.NeedSatisfaction["food"]);
        Assert.Equal(40, r.Residence.Happiness); // base only, as if food were missing
        Assert.Equal(6, r.Residence.Residents);
        Eco.RunSeconds(sim, 60);
        Assert.Equal(5, r.Residence.Residents); // declines after the 60 s tolerance
        Assert.Equal(food, Eco.Inv(sim, "food")); // nothing consumed
    }

    /// <summary>DD-033: with a Marketplace present only covered residences get goods; an uncovered residence of the
    /// same settlement neither eats nor counts towards the demand.</summary>
    [Fact]
    public void Marketplace_SuppliesOnlyCoveredResidences()
    {
        var sim = Eco.WithRoads();
        var covered = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        // In territory but not connected to the road network → outside the Marketplace's service.
        var uncovered = Eco.Force(sim, "pioneer_residence", new IslandEconomyRTS.Simulation.Core.TilePos(49, 47));
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        sim.Tick();
        Assert.True(PopulationRules.IsGoodsSupplied(sim, covered));
        Assert.False(PopulationRules.IsGoodsSupplied(sim, uncovered));
        // Scarce food: 1 unit; with only the covered residence demanding, its ratio stays 1.
        Sites.Settlement(sim).Inventory["food"] = 1;
        NextInterval(sim);
        Assert.Equal(1.0, covered.Residence!.NeedSatisfaction["food"]);
        Assert.Equal(0.0, uncovered.Residence!.NeedSatisfaction["food"]);
        Assert.Equal(2, covered.Residence.Residents);
        Assert.Equal(1, uncovered.Residence.Residents);
    }

    [Fact]
    public void Consumption_TakesFoodFromInventory()
    {
        var sim = Eco.WithRoads();
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        for (var i = 0; i < 6; i++) Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[i]);
        var food = Eco.Inv(sim, "food");
        Eco.RunSeconds(sim, 300);
        // 6 residences grow towards 48 residents × 0.05/min: several units eaten in 5 minutes.
        Assert.InRange(Eco.Inv(sim, "food"), food - 12, food - 4);
    }

    [Fact]
    public void Residence_WithoutFood_DeclinesAfterTolerance()
    {
        var sim = Eco.WithRoads();
        Sites.Settlement(sim).Inventory["food"] = 0;
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        r.Residence!.Residents = 6;
        NextInterval(sim);
        Assert.Equal(0.0, r.Residence.NeedSatisfaction["food"]);
        Assert.Equal(65, r.Residence.Happiness); // 40 base + 25 marketplace
        Eco.RunSeconds(sim, 50); // 60 s tolerance not exceeded yet
        Assert.Equal(6, r.Residence.Residents);
        Eco.RunSeconds(sim, 10);
        Assert.Equal(5, r.Residence.Residents);
        Eco.RunSeconds(sim, 300);
        Assert.Equal(1, r.Residence.Residents); // never empties completely
    }

    [Fact]
    public void Marketplace_CoversResidencesOnSameNetworkWithinRadius()
    {
        var sim = Eco.WithRoads();
        var near = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        // Residence in territory but not connected to the road network.
        var isolated = Eco.Force(sim, "pioneer_residence", new IslandEconomyRTS.Simulation.Core.TilePos(49, 47));
        var mp = Eco.Force(sim, "marketplace", Eco.Marketplace);
        sim.Tick();
        Assert.True(mp.IsRoadConnected);
        Assert.True(PopulationRules.IsCovered(sim, near, "marketplace"));
        Assert.False(PopulationRules.IsCovered(sim, isolated, "marketplace"));
        Assert.False(PopulationRules.IsCovered(sim, near, "chapel"));
        NextInterval(sim);
        Assert.Equal(100, near.Residence!.Happiness);
    }

    [Fact]
    public void TaxRate_ChangesHappinessAndIncome_InvalidRejected()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        var player = sim.State.Players[1];
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new SetTaxRateCommand("pioneers", 155)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new SetTaxRateCommand("pioneers", 40)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new SetTaxRateCommand("kings", 100)).Reason);
        Assert.Equal(100, player.TaxRates["pioneers"]);
        var baseTaxes = FinanceRules.TaxesPerMinute(sim, 1);

        Eco.Ok(sim, new SetTaxRateCommand("pioneers", 150));
        Assert.Equal(150, player.TaxRates["pioneers"]);
        Assert.Equal(baseTaxes * 1.5, FinanceRules.TaxesPerMinute(sim, 1), 6);
        NextInterval(sim);
        Assert.Equal(80, r.Residence!.Happiness); // 100 − 50 % × 0.4
        Assert.Equal(100, sim.State.Players[2].TaxRates["pioneers"]); // other player unaffected
    }

    [Fact]
    public void Upgrade_RejectedUntilEligible_ThenUpgradesInPlace()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        var res = sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id));
        Assert.Equal(CommandRejectReason.InvalidState, res.Reason);
        Assert.Equal("pioneer_residence", r.DefId);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new UpgradeResidenceCommand(r.Id)).Reason);

        Eco.RunSeconds(sim, 360);
        Assert.Equal(2, r.Residence!.Residents);
        Assert.True(r.Residence.UpgradeEligible);
        Assert.Equal(UpgradeBlockers.None, PopulationRules.GetUpgradeBlockers(sim, r));

        var treasury = sim.State.Players[1].Treasury;
        var tools = Eco.Inv(sim, "tools");
        var id = r.Id;
        sim.DrainEvents();
        Eco.Ok(sim, new UpgradeResidenceCommand(r.Id));
        Assert.Same(r, sim.State.Buildings[id]);
        Assert.Equal("settler_residence", r.DefId);
        Assert.Equal("settlers", r.Residence.TierId);
        Assert.Equal(6, r.Residence.MaxResidents);
        Assert.Equal(2, r.Residence.Residents);
        Assert.Equal(treasury - 120, sim.State.Players[1].Treasury);
        Assert.Equal(tools - 1, Eco.Inv(sim, "tools"));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.ResidenceUpgraded && e.EntityId == id);
        // DD-040: settlers can upgrade further, but not without alcohol, spices or tobacco products, tavern and school.
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);
    }

    [Fact]
    public void Upgrade_RejectedWithoutMaterials()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        Eco.RunSeconds(sim, 360);
        Sites.Settlement(sim).Inventory["tools"] = 0;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);
        Assert.Equal("pioneer_residence", r.DefId);
    }

    [Fact]
    public void AutoUpgrade_UpgradesInPopulationInterval()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        Eco.Ok(sim, new SetAutoUpgradeCommand(r.Id, true));
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new SetAutoUpgradeCommand(Eco.Force(sim, "forester", Eco.Forester).Id, true)).Reason);
        Eco.RunSeconds(sim, 360);
        Assert.Equal("settler_residence", r.DefId);
    }

    [Fact]
    public void Finance_BooksTaxesAndUpkeep_AndRollsWindow()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        r.Residence!.Residents = 2;
        r.Residence.MaxResidents = 2;
        var player = sim.State.Players[1];
        // DD-045: 2 × 4 = 8 taxes/min (same per house as the old 8 × 1); upkeep Trading Post 15/min.
        Assert.Equal(8.0, FinanceRules.TaxesPerMinute(sim, 1), 6);
        Assert.Equal(15, FinanceRules.BuildingUpkeepPerMinute(sim, 1), 6);
        var rates = FinanceRules.GetRates(sim, 1);
        Assert.Equal(15, rates.ShipUpkeep, 6);

        Eco.RunSeconds(sim, 61);
        Assert.Equal(8.0, player.Finance.LastWindow.Taxes, 3);
        Assert.Equal(15, player.Finance.LastWindow.BuildingUpkeep, 3);
        Assert.True(player.Finance.Lifetime.Taxes > 0);
    }

    [Fact]
    public void DisabledBuilding_HasReducedUpkeep()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        Assert.Equal(20, FinanceRules.BuildingUpkeepPerMinute(sim, 1), 6);
        Eco.Ok(sim, new SetBuildingEnabledCommand(f.Id, false));
        Assert.Equal(15 + 5 * 0.25, FinanceRules.BuildingUpkeepPerMinute(sim, 1), 6);
    }

    [Fact]
    public void Debt_IsRecoverable_ClampedAtLimit_AndBlocksConstruction()
    {
        var sim = Eco.WithRoads();
        var player = sim.State.Players[1];
        // Isolate building upkeep from ship upkeep (charged by the maritime systems).
        foreach (var ship in sim.State.Ships.Values.Where(x => x.OwnerId == 1).ToList()) sim.State.Ships.Remove(ship.Id);
        player.Treasury = 1;
        Eco.RunSeconds(sim, 30);
        Assert.True(player.Treasury < 0);
        Assert.False(player.IsDefeated);
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Eco.LeftResidences[0])).Reason);

        player.Treasury = sim.Content.Balance.DebtLimit + 1;
        Eco.RunSeconds(sim, 30);
        Assert.Equal(sim.Content.Balance.DebtLimit, player.Treasury);

        // Taxes pull the treasury back up.
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        r.Residence!.Residents = 8;
        Eco.Ok(sim, new SetTaxRateCommand("pioneers", 150));
        FinanceRules.Book(sim, 1, FinanceCategory.TradeIncome, 6000);
        Assert.True(player.Treasury > 0);
    }
}
