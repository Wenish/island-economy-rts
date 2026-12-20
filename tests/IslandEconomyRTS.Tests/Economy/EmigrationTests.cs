using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-059: unhappy residences lose residents after the emigration delay, empty residences decay to ruins.
/// An unsupplied citizen house (no marketplace coverage, no chapel) sits at its base happiness 25, below the
/// threshold 30.</summary>
public sealed class EmigrationTests
{
    private static int Interval(GameSimulation sim) => SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds);

    /// <summary>Runs to (and including) the next population interval.</summary>
    private static void NextInterval(GameSimulation sim)
    {
        var interval = Interval(sim);
        do sim.Tick(); while (sim.State.Tick % interval != 0);
    }

    /// <summary>Settlement past its founding: a completed but disabled Marketplace, so it supplies none of the
    /// residences.</summary>
    private static GameSimulation Town()
    {
        var sim = Eco.WithRoads();
        Eco.Force(sim, "marketplace", Eco.Marketplace).Enabled = false;
        return sim;
    }

    private static BuildingState Citizens(GameSimulation sim, int index, int residents)
    {
        var house = Eco.Force(sim, "citizen_residence", Eco.LeftResidences[index]);
        house.Residence!.Residents = residents;
        return house;
    }

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    [Fact]
    public void UnhappyResidence_EmigratesOnlyAfterDelay_DownToZero()
    {
        var sim = Town();
        // Maximum settler tax: the house downgrades to settlers (base happiness 30) on the way down.
        Eco.Ok(sim, new SetTaxRateCommand("settlers", sim.Content.Balance.TaxRate.MaxPercent));
        var house = Citizens(sim, 0, 15);
        Assert.False(PopulationRules.IsGoodsSupplied(sim, house));
        sim.DrainEvents();

        NextInterval(sim);
        var r = house.Residence!;
        Assert.True(r.Happiness < sim.Content.Balance.EmigrationHappinessThreshold, $"happiness {r.Happiness}");
        Assert.Equal(Interval(sim), r.UnhappyTicks);
        Assert.False(PopulationRules.IsEmigrating(sim, r));
        Assert.Equal(15, r.Residents);
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.ResidentsEmigrated);

        NextInterval(sim); // 120 s unhappy
        Assert.True(PopulationRules.IsEmigrating(sim, r));
        Assert.Equal(13, r.Residents); // 15 − ceil(15 × 0.1)
        var e = Assert.Single(sim.DrainEvents(), x => x.Type == SimEventType.ResidentsEmigrated);
        Assert.Equal(house.Id, e.EntityId);
        Assert.Equal(2, e.Value);

        for (var i = 0; i < 20 && r.Residents > 0; i++) NextInterval(sim);
        Assert.Equal(0, r.Residents);
        Assert.False(house.IsRuin);
        Assert.Equal(1, PopulationRules.EmigrationLoss(sim, 1));
        Assert.Equal(0, PopulationRules.EmigrationLoss(sim, 0));
    }

    [Fact]
    public void SettlementWithoutMarketplace_IsStillFounding_AndNobodyEmigrates()
    {
        var sim = Eco.WithRoads();
        var house = Citizens(sim, 0, 15);
        Assert.False(PopulationRules.HasGoodsSupply(sim, house.SettlementId, sim.State.Buildings.Values));
        sim.DrainEvents();
        for (var i = 0; i < 4; i++) NextInterval(sim);
        Assert.True(house.Residence!.Happiness < 30);
        Assert.Equal(0, house.Residence.UnhappyTicks);
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.ResidentsEmigrated);
    }

    [Fact]
    public void PioneerHouse_AtMaximumTax_AlsoEmigrates()
    {
        var sim = Town();
        Eco.Ok(sim, new SetTaxRateCommand("pioneers", sim.Content.Balance.TaxRate.MaxPercent));
        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        house.Residence!.Residents = 5;
        sim.DrainEvents();
        NextInterval(sim);
        NextInterval(sim);
        Assert.True(house.Residence.Happiness < 30);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.ResidentsEmigrated && e.EntityId == house.Id);
    }

    [Fact]
    public void EmptyResidence_DecaysToRuin_After300Seconds()
    {
        var sim = Town();
        var house = Citizens(sim, 0, 0);
        sim.DrainEvents();
        for (var i = 0; i < 4; i++) NextInterval(sim);
        Assert.False(house.IsRuin);
        Assert.Equal(4 * Interval(sim), house.Residence!.EmptyTicks);
        Assert.Equal(60, PopulationRules.DecaySecondsLeft(sim, house));
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.ResidenceDecayed);

        NextInterval(sim);
        Assert.True(house.IsRuin);
        Assert.Equal(ProductionStatus.Ruin, house.Status);
        Assert.Equal(0, house.Residence.EmptyTicks);
        Assert.Null(PopulationRules.DecaySecondsLeft(sim, house));
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.ResidenceDecayed && e.EntityId == house.Id);
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(house.Id)).Success);
    }

    [Fact]
    public void ResidenceThatJustEmptied_GetsTheFullDecayTime()
    {
        var sim = Town();
        var house = Citizens(sim, 0, 1);
        house.Residence!.UnhappyTicks = SimTime.SecondsToTicks(sim.Content.Balance.EmigrationDelaySeconds);
        NextInterval(sim);
        Assert.Equal(0, house.Residence.Residents);
        Assert.Equal(0, house.Residence.EmptyTicks);
        for (var i = 0; i < 4; i++) NextInterval(sim);
        Assert.False(house.IsRuin);
        NextInterval(sim);
        Assert.True(house.IsRuin);
    }

    [Fact]
    public void Recovery_ResetsBothTimers()
    {
        var sim = Town();
        var unhappy = Citizens(sim, 0, 15);
        var empty = Citizens(sim, 1, 0);
        NextInterval(sim);
        NextInterval(sim);
        Assert.True(unhappy.Residence!.UnhappyTicks > 0);
        Assert.Equal(2 * Interval(sim), empty.Residence!.EmptyTicks);

        // Lowest tax: +20 happiness lifts the citizens above the threshold; someone moves into the empty house.
        Eco.Ok(sim, new SetTaxRateCommand("citizens", sim.Content.Balance.TaxRate.MinPercent));
        empty.Residence.Residents = 3;
        sim.DrainEvents();
        NextInterval(sim);
        Assert.True(unhappy.Residence.Happiness >= 30);
        Assert.Equal(0, unhappy.Residence.UnhappyTicks);
        Assert.Equal(0, empty.Residence.EmptyTicks);
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.ResidentsEmigrated);
    }

    [Fact]
    public void InfectedResidence_NeitherEmigratesNorDecays()
    {
        var sim = Town();
        var full = Citizens(sim, 0, 15);
        var empty = Citizens(sim, 2, 0);
        Assert.True(PlagueRules.Infect(sim, full));
        Assert.True(PlagueRules.Infect(sim, empty));
        sim.DrainEvents();
        for (var i = 0; i < 3; i++) NextInterval(sim); // 180 s < plague duration 240 s
        Assert.True(PlagueRules.IsInfected(full) && PlagueRules.IsInfected(empty));
        Assert.Equal(0, full.Residence!.UnhappyTicks);
        Assert.Equal(0, empty.Residence!.EmptyTicks);
        Assert.Null(PopulationRules.DecaySecondsLeft(sim, empty));
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.ResidentsEmigrated);

        // Once healthy the empty house gets the full decay time.
        for (var i = 0; i < 3; i++) NextInterval(sim);
        Assert.False(PlagueRules.IsInfected(empty));
        Assert.False(empty.IsRuin);
        Assert.True(empty.Residence.EmptyTicks < SimTime.SecondsToTicks(sim.Content.Balance.ResidenceDecaySeconds));
    }

    [Fact]
    public void SaveMidTimers_ContinuesIdentically()
    {
        var sim = Town();
        Citizens(sim, 0, 15);
        Citizens(sim, 1, 0);
        NextInterval(sim);
        NextInterval(sim);
        Eco.RunSeconds(sim, 25);

        var loaded = Reload(sim);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Contains(loaded.State.Buildings.Values, b => b.Residence is { UnhappyTicks: > 0 });
        Assert.Contains(loaded.State.Buildings.Values, b => b.Residence is { EmptyTicks: > 0 });
        Eco.RunSeconds(sim, 300);
        Eco.RunSeconds(loaded, 300);
        Assert.Contains(sim.State.Buildings.Values, b => b.Residence is not null && b.IsRuin);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}
