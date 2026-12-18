using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-032: buildings have a fixed worker count that only adds to the displayed total population.</summary>
public class WorkerPopulationTests
{
    [Fact]
    public void Content_ProductionAndPublicBuildingsHaveWorkers_ResidencesNone()
    {
        foreach (var b in TestUtil.Content.Buildings)
        {
            if (b.IsResidence) Assert.Equal(0, b.Workers);
            else if (b.Category is BuildingCategory.Production or BuildingCategory.Public && b.QuarrySlots == 0)
                Assert.True(b.Workers > 0, $"{b.Id} has no workers");
            Assert.True(b.Workers >= 0);
        }
    }

    [Fact]
    public void FoundedSettlement_CountsTradingPostWorkers()
    {
        var sim = Eco.WithRoads();
        var tp = sim.Content.SettlementCoreBuilding.Workers;
        Assert.Equal(0, PopulationRules.PlayerResidents(sim, 1));
        Assert.Equal(tp, PopulationRules.PlayerWorkers(sim, 1));
        Assert.Equal(tp, PopulationRules.PlayerTotalPopulation(sim, 1));
        Assert.Equal(0, PopulationRules.PlayerTotalPopulation(sim, 99));
    }

    [Fact]
    public void Workers_CountOnlyCompletedBuildings_DisabledIncluded()
    {
        var sim = Eco.WithRoads();
        var before = PopulationRules.PlayerWorkers(sim, 1);
        Eco.Ok(sim, new PlaceBuildingCommand("forester", Eco.Forester));
        var forester = Sites.LastBuilding(sim);
        Assert.Equal(ConstructionState.UnderConstruction, forester.Construction);
        Assert.Equal(before, PopulationRules.PlayerWorkers(sim, 1));

        Sites.CompleteAll(sim);
        var workers = sim.Content.GetBuilding("forester").Workers;
        Assert.Equal(before + workers, PopulationRules.PlayerWorkers(sim, 1));

        forester.Enabled = false;
        Assert.Equal(before + workers, PopulationRules.PlayerWorkers(sim, 1));
    }

    [Fact]
    public void Total_IsResidentsPlusWorkers_UnlocksStillUseResidentsOnly()
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        r.Residence!.Residents = 5;
        Eco.Force(sim, "weaver", Eco.Weaver);
        var workers = sim.Content.SettlementCoreBuilding.Workers + sim.Content.GetBuilding("weaver").Workers;

        Assert.Equal(workers, PopulationRules.PlayerWorkers(sim, 1));
        Assert.Equal(5, PopulationRules.PlayerResidents(sim, 1));
        Assert.Equal(5 + workers, PopulationRules.PlayerTotalPopulation(sim, 1));
        Assert.Equal(5, ConstructionRules.PlayerResidentsAtOrAbove(sim, 1, "pioneers"));
    }
}
