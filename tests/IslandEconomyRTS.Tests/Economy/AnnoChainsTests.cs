using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-044: remaining Anno 1602 chains: hunter (wildlife in the forest), vineyard (grapes → alcohol),
/// cotton plantation (cotton → wool), cocoa plantation, tailor, swordsmith, gunsmith and cannon foundry.</summary>
public class AnnoChainsTests
{
    /// <summary>Grass next to the main road (x=55) with natural forest to the north-west in hunting range.</summary>
    private static readonly TilePos Hunter = new(54, 34);
    /// <summary>Grass next to the main road without any forest within 5 tiles.</summary>
    private static readonly TilePos NoForest = new(54, 40);

    /// <summary>Quick Play content where west_isle additionally has cotton, grape and cocoa fertility.</summary>
    private static readonly Lazy<ContentDatabase> TropicalContent = new(() =>
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string map = "Content/Maps/archipelago_01.json";
        var definition = System.Text.Json.Nodes.JsonNode.Parse(files[map])!;
        var fertilities = definition["islands"]![0]!["fertilities"]!.AsArray();
        foreach (var f in new[] { "cotton", "grapes", "cocoa" }) fertilities.Add(f);
        files[map] = definition.ToJsonString();
        return ContentLoader.LoadFromFiles(files);
    });

    private static GameSimulation TropicalSim()
    {
        var sim = GameSimulation.CreateNew(TropicalContent.Value, MatchConfigs.QuickPlay("Tester", 42).Calm());
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Eco.Ok(sim, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        Sites.ToLargeStorage(sim, Sites.Settlement(sim), Sites.Ship(sim, 1));
        Eco.Ok(sim, new PlaceRoadCommand(Eco.MainRoad()));
        return sim;
    }

    [Fact]
    public void Content_NewChainsMatchAnno()
    {
        var db = TestUtil.Content;
        Assert.Equal("wool", db.FindCrop("cotton")!.Resource);
        Assert.Equal("alcohol", db.FindCrop("grapes")!.Resource);
        Assert.Equal("cocoa", db.FindCrop("cocoa")!.Resource);
        Assert.Equal("wool", db.GetBuilding("cotton_plantation").Recipe!.Outputs.Single().Resource);
        Assert.Equal("alcohol", db.GetBuilding("vineyard").Recipe!.Outputs.Single().Resource);
        Assert.Empty(db.GetBuilding("vineyard").Recipe!.Inputs);
        Assert.Equal("wildlife", db.GetBuilding("hunting_lodge").NaturalResource!.Resource);
        Assert.Null(db.GetBuilding("hunting_lodge").Unlock);
        Assert.Equal(new FootprintDefinition { Width = 3, Height = 3 }, db.GetBuilding("cannon_foundry").Footprint);
        Assert.Equal(["iron", "wood"], db.GetBuilding("gunsmith").Recipe!.Inputs.Select(i => i.Resource));
        // Anno costs coins/wood/bricks/tools.
        Assert.Equal(50, Cost("hunting_lodge"));
        Assert.Equal(450, db.GetBuilding("swordsmith").BuildCost.Coins);
        Assert.Equal(15, db.GetBuilding("cannon_foundry").BuildCost.Goods.Single(g => g.Resource == "bricks").Amount);
        var trader = db.Traders.Single();
        foreach (var good in new[] { "cocoa", "clothes", "swords", "muskets", "cannons" })
            Assert.Contains(trader.Goods, g => g.Resource == good);
        Assert.Equal(trader.Goods.Max(g => g.BuyPrice), trader.Goods.Single(g => g.Resource == "jewelry").BuyPrice);
        Assert.True(trader.Goods.Single(g => g.Resource == "jewelry").BuyPrice > trader.Goods.Single(g => g.Resource == "cannons").BuyPrice);

        static int Cost(string id) => TestUtil.Content.GetBuilding(id).BuildCost.Coins;
    }

    [Fact]
    public void Hunter_AvailableFromStart_ProducesFoodFromNaturalForest()
    {
        var sim = Eco.WithRoads();
        var wildlife = sim.Content.FindNaturalResource("wildlife")!;
        Assert.True(sim.Grid.CountUsableResource(wildlife, Hunter, 1, 1, 5) >= 12);
        var hunter = Eco.Build(sim, "hunting_lodge", Hunter);
        var initial = Eco.Total(sim, "food");
        Eco.RunSeconds(sim, 200);
        Assert.Equal(1.0, hunter.Efficiency);
        Assert.True(Eco.Total(sim, "food") > initial);
    }

    [Fact]
    public void Hunter_RejectedWithoutForest()
    {
        var sim = Eco.WithRoads();
        var r = sim.ExecuteNow(1, new PlaceBuildingCommand("hunting_lodge", NoForest));
        Assert.Equal(CommandRejectReason.MissingNaturalResource, r.Reason);
    }

    [Fact]
    public void Hunter_WorksInPlantedForest()
    {
        var sim = Eco.WithRoads();
        var wildlife = sim.Content.FindNaturalResource("wildlife")!;
        var pasture = sim.Content.FindNaturalResource("pasture")!;
        Assert.Equal(0, sim.Grid.CountNaturalResource(wildlife, NoForest, 1, 1, 5));
        var grass = sim.Grid.CountNaturalResource(pasture, NoForest, 1, 1, 5);

        List<TilePos> trees = [];
        for (var x = 51; x <= 53; x++)
        for (var y = 38; y <= 41; y++)
            trees.Add(new TilePos(x, y));
        Eco.Ok(sim, new PlantCommand(trees, null));
        Assert.Equal(12, sim.Grid.CountNaturalResource(wildlife, NoForest, 1, 1, 5));
        Assert.Equal(grass - 12, sim.Grid.CountNaturalResource(pasture, NoForest, 1, 1, 5));

        var hunter = Eco.Build(sim, "hunting_lodge", NoForest);
        var initial = Eco.Total(sim, "food");
        Eco.RunSeconds(sim, 200);
        Assert.Equal(1.0, hunter.Efficiency);
        Assert.True(Eco.Total(sim, "food") > initial);

        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(12, loaded.Grid.CountNaturalResource(wildlife, NoForest, 1, 1, 5));

        // Without the trees the game is gone.
        foreach (var tree in trees) sim.Grid.RemoveVegetation(sim.Map.Index(tree));
        Eco.RunSeconds(sim, 1);
        Assert.Equal(0.0, hunter.Efficiency);
    }

    [Fact]
    public void Hunter_FelledForestKeepsItsWildlife()
    {
        var sim = Eco.WithRoads();
        var wildlife = sim.Content.FindNaturalResource("wildlife")!;
        var before = sim.Grid.CountNaturalResource(wildlife, Hunter, 1, 1, 5);
        var felled = 0;
        for (var y = Hunter.Y - 5; y <= Hunter.Y + 5; y++)
        for (var x = Hunter.X - 5; x <= Hunter.X + 5; x++)
            if (sim.Grid.ResetGrowth(sim.Map.Index(new TilePos(x, y)), sim.State.Tick + 10_000)) felled++;
        Assert.True(felled > 0);
        Assert.Equal(before, sim.Grid.CountNaturalResource(wildlife, Hunter, 1, 1, 5));
    }

    [Fact]
    public void Hunter_FieldsAreNoWildlife()
    {
        var sim = Eco.WithRoads();
        var wildlife = sim.Content.FindNaturalResource("wildlife")!;
        Assert.True(Eco.PlantField(sim, [new TilePos(52, 40), new TilePos(52, 41)], "grain").Success);
        Assert.Equal(0, sim.Grid.CountNaturalResource(wildlife, NoForest, 1, 1, 5));
    }

    [Theory]
    [InlineData("vineyard", "alcohol")]
    [InlineData("cotton_plantation", "wool")]
    [InlineData("cocoa_plantation", "cocoa")]
    public void Plantation_HarvestsFieldsIntoItsGood(string building, string good)
    {
        var sim = TropicalSim();
        var plantation = Eco.Force(sim, building, new TilePos(53, 48));
        Assert.NotEmpty(Eco.PlantRipe(sim, plantation));
        var initial = Eco.Total(sim, good);
        Eco.RunSeconds(sim, 360);
        Assert.True(Eco.Total(sim, good) > initial);
    }

    [Fact]
    public void Plantations_NeedTheirFertility()
    {
        var sim = Eco.WithRoads(); // west_isle has grain fertility only
        foreach (var id in new[] { "vineyard", "cotton_plantation", "cocoa_plantation" })
            Assert.Equal(CommandRejectReason.MissingFertility, sim.Validate(1, new PlaceBuildingCommand(id, new TilePos(53, 48))).Reason);
    }

    [Fact]
    public void LaterChains_AreLockedAtGameStart()
    {
        var sim = TropicalSim();
        foreach (var id in new[] { "vineyard", "cotton_plantation", "tailor", "cocoa_plantation", "swordsmith", "gunsmith" })
            Assert.Equal(CommandRejectReason.NotUnlocked, sim.Validate(1, new PlaceBuildingCommand(id, new TilePos(53, 48))).Reason);
    }

    [Theory]
    [InlineData("tailor", "clothes", "cloth")]
    [InlineData("swordsmith", "swords", "iron")]
    [InlineData("gunsmith", "muskets", "iron")]
    [InlineData("cannon_foundry", "cannons", "iron")]
    public void Processor_TurnsStoredInputsIntoGoods(string building, string good, string input)
    {
        var sim = Eco.WithRoads();
        Sites.Settlement(sim).Inventory[input] = 30;
        Eco.Force(sim, building, building == "cannon_foundry" ? new TilePos(52, 42) : new TilePos(53, 42));
        Eco.RunSeconds(sim, 360);
        Assert.True(Eco.Total(sim, good) > 0);
        Assert.True(Eco.Total(sim, input) < 30);
    }

    [Fact]
    public void Save_ContinuesHunterAndProcessorIdentically()
    {
        var sim = Eco.WithRoads();
        Sites.Settlement(sim).Inventory["iron"] = 30;
        Eco.Build(sim, "hunting_lodge", Hunter);
        Eco.Force(sim, "cannon_foundry", new TilePos(52, 42));
        Eco.RunSeconds(sim, 45);
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        foreach (var game in new[] { sim, loaded }) Eco.RunSeconds(game, 200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(Eco.Total(loaded, "cannons") > 0);
    }
}
