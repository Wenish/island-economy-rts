using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Content;

public class ProductionChainTests
{
    [Fact]
    public void GrainFarmNeedsGrainFertility()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string map = "Content/Maps/archipelago_01.json";
        var definition = System.Text.Json.Nodes.JsonNode.Parse(files[map])!;
        definition["islands"]![0]!["fertilities"]!.AsArray().Clear();
        files[map] = definition.ToJsonString();
        var sim = GameSimulation.CreateNew(ContentLoader.LoadFromFiles(files), MatchConfigs.QuickPlay("Tester", 42).Calm());
        Eco.Ok(sim, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        var result = sim.ExecuteNow(1, new PlaceBuildingCommand("grain_farm", Sites.InlandGrass));
        Assert.Equal(CommandRejectReason.MissingFertility, result.Reason);
    }

    [Fact]
    public void RejectsRecipesThatCannotFitOneBatch()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string buildings = "Content/Data/buildings.json";
        files[buildings] = files[buildings].Replace("\"inputCapacity\": 6", "\"inputCapacity\": 1");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("weaver") && e.Contains("storage too small"));
    }

    [Theory]
    [InlineData("cattle_farm", "butcher", null, "food")]
    [InlineData("quarry", "stonemason", null, "bricks")]
    [InlineData("iron_mine", "iron_smelter", "tool_smith", "tools")]
    [InlineData("grain_farm", "windmill", "bakery", "food")]
    public void LocalResourcesReachIslandInventory(string source, string processor, string? finisher, string good)
    {
        var sim = Eco.WithRoads();
        // Reach rock near (45,36) from the main road. Farming uses open land farther south.
        Eco.Ok(sim, new PlaceRoadCommand(Enumerable.Range(46, 9).Select(x => new TilePos(x, 38)).ToList()));
        if (source == "iron_mine") Eco.Ok(sim, new PlaceRoadCommand([new TilePos(46, 37), new TilePos(46, 36)]));
        var producer = Eco.Force(sim, source, source switch
        {
            "iron_mine" or "quarry" => new TilePos(45, 36),
            _ => new TilePos(53, 48)
        }, rotation: source is "iron_mine" or "quarry" ? 3 : 0);
        if (sim.Content.GetBuilding(source).Harvest is not null) Assert.NotEmpty(Eco.PlantRipe(sim, producer));
        Eco.Force(sim, processor, source == "quarry" ? new TilePos(49, 36) : new TilePos(53, 42));
        if (finisher != null) Eco.Force(sim, finisher, new TilePos(53, 44));
        var initial = Eco.Inv(sim, good);
        Eco.RunSeconds(sim, 360);
        Assert.True(Eco.Inv(sim, good) > initial);
    }

    [Fact]
    public void SmelterCannotRunOnWoodAlone()
    {
        var sim = Eco.WithRoads();
        var smelter = Eco.Force(sim, "iron_smelter", new TilePos(53, 42));
        Eco.RunSeconds(sim, 120);
        Assert.True(smelter.InputStorage["wood"] > 0);
        Assert.Equal(ProductionStatus.MissingInput, smelter.Status);
        Assert.Equal(0, Eco.Total(sim, "iron"));
    }
}
