using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

public class ResourceLandTests
{
    [Fact]
    public void Pasture_LosesTilesToRoadsFarmsAndPlantedFields()
    {
        var sim = Sites.Founded();
        var land = sim.Content.FindNaturalResource("pasture")!;
        var origin = new TilePos(50, 47);
        var road = new TilePos(52, 47);
        double Available() => sim.Grid.CountUsableResource(land, origin, 2, 2, 2);

        var initial = Available();
        Assert.Equal(20, initial);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([road])).Success);
        Assert.Equal(initial - 1, Available());
        Assert.True(sim.ExecuteNow(1, new RemoveRoadCommand([road])).Success);
        Assert.Equal(initial, Available());

        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("sheep_farm", new TilePos(53, 47))).Success);
        Assert.True(Available() < sim.Grid.CountNaturalResource(land, origin, 2, 2, 2));
        var farm = Sites.LastBuilding(sim);
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(farm.Id)).Success);
        Assert.Equal(initial, Available());

        // DD-011: planted fields and trees take grass away from grazing; clearing gives it back.
        Assert.True(sim.ExecuteNow(1, new PlantCommand([road], "grain")).Success);
        Assert.True(sim.ExecuteNow(1, new PlantCommand([road.Offset(0, 1)], null)).Success);
        Assert.Equal(initial - 2, Available());
        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([road, road.Offset(0, 1)])).Success);
        Assert.Equal(initial, Available());
    }

    [Fact]
    public void ContestedPasture_PreviewMatchesProductionAndReload()
    {
        var sim = Sites.Founded();
        var site = new TilePos(52, 47);
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("sheep_farm", new TilePos(50, 47))).Success);
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("sheep_farm", new TilePos(54, 47))).Success);
        var check = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "sheep_farm", site, 0, check));
        Assert.InRange(check.UsableResourceTiles, 1, check.NaturalResourceTiles - 1);
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("sheep_farm", site)).Success);
        var farm = Sites.LastBuilding(sim);
        var minTiles = sim.Content.GetBuilding(farm.DefId).NaturalResource!.MinTiles;
        Sites.CompleteAll(sim);
        Assert.Equal(check.UsableResourceTiles / minTiles, farm.Efficiency, 8);
        Assert.InRange(farm.Efficiency, 0.01, 0.99);

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        sim.RunTicks(20);
        loaded.RunTicks(20);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void CoastalFishing_UsesDeepWaterOnly()
    {
        var sim = Sites.Founded();
        var fish = sim.Content.FindNaturalResource("fish")!;
        var shore = new TilePos(58, 46);
        Assert.False(sim.Grid.IsUsableResourceTile(fish, shore, 1, 1, 6, new TilePos(59, 46)));
        Assert.True(sim.Grid.IsUsableResourceTile(fish, shore, 1, 1, 6, new TilePos(61, 46)));
        Assert.False(sim.Grid.IsUsableResourceTile(fish, shore, 1, 1, 6, new TilePos(65, 46)));
    }
}
