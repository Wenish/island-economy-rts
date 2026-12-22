using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-044: gold deposits, gold mine (like the iron mine, but only in surveyed gold rock) and goldsmith
/// (1 gold → 2 jewelry).</summary>
public class GoldTests
{
    /// <summary>Plain west_isle mountain (quarry rock in Four Isles) that <see cref="GoldContent"/> turns into gold.</summary>
    private static readonly TilePos GoldSite = new(45, 51);
    private static readonly TilePos IronSite = new(45, 36);

    /// <summary>Quick Play content where west_isle's plain south mountain holds gold.</summary>
    private static readonly Lazy<ContentDatabase> GoldContent = new(() =>
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string map = "Content/Maps/archipelago_01.json";
        var definition = JsonNode.Parse(files[map])!;
        definition["islands"]![0]!["goldDeposits"] = JsonNode.Parse("[ { \"x\": 45, \"y\": 51 } ]");
        files[map] = definition.ToJsonString();
        return ContentLoader.LoadFromFiles(files);
    });

    /// <summary>Founded settlement with main road, materials and 150 citizens (gold mine unlocked; the goldsmith, DD-046
    /// 250 merchants, is forced where needed so no residence consumes the jewelry).</summary>
    private static GameSimulation Sim(ContentDatabase content, bool citizens = true)
    {
        var sim = GameSimulation.CreateNew(content, MatchConfigs.QuickPlay("Tester", 42).Calm());
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Eco.Ok(sim, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        Sites.ToLargeStorage(sim, Sites.Settlement(sim), Sites.Ship(sim, 1));
        Eco.Ok(sim, new PlaceRoadCommand(Eco.MainRoad()));
        Eco.Force(sim, "marketplace", new TilePos(48, 48)); // territory over the south mountain
        if (citizens) Sites.SetResidents(sim, Eco.Force(sim, "citizen_residence", new TilePos(53, 40)), 150);
        var inventory = Sites.Settlement(sim).Inventory;
        inventory["wood"] = 40;
        inventory["bricks"] = 20;
        inventory["tools"] = 20;
        return sim;
    }

    [Fact]
    public void Content_GoldChainMatchesAnno()
    {
        var db = TestUtil.Content;
        var mine = db.GetBuilding("gold_mine");
        Assert.Equal(DepositKind.Gold, mine.Mining!.Deposit);
        Assert.Equal(DepositKind.Iron, db.GetBuilding("iron_mine").Mining!.Deposit);
        Assert.Equal("gold", mine.Recipe!.Outputs.Single().Resource);
        Assert.Equal(new FootprintDefinition { Width = 2, Height = 1 }, mine.Footprint);
        Assert.Equal(1000, mine.BuildCost.Coins);
        var smith = db.GetBuilding("goldsmith");
        Assert.Equal(1500, smith.BuildCost.Coins);
        Assert.Equal(("gold", 1), smith.Recipe!.Inputs.Select(i => (i.Resource, i.Amount)).Single());
        Assert.Equal(("jewelry", 2), smith.Recipe.Outputs.Select(o => (o.Resource, o.Amount)).Single());
        // DD-046: Anno unlocks, gold mine 150 Citizens, goldsmith 250 Merchants.
        Assert.Equal(new UnlockRequirement { TierId = "citizens", MinResidents = 150 }, mine.Unlock);
        Assert.Equal(new UnlockRequirement { TierId = "merchants", MinResidents = 250 }, smith.Unlock);
        var trader = db.Traders.Single();
        Assert.Contains(trader.Goods, g => g.Resource == "gold");
        Assert.Equal(trader.Goods.Max(g => g.BuyPrice), trader.Goods.Single(g => g.Resource == "jewelry").BuyPrice);
    }

    [Fact]
    public void MineWithoutDepositKind_IsRejectedByTheValidator()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string path = "Content/Data/buildings.json";
        files[path] = files[path].Replace("\"deposit\": \"gold\"", "\"deposit\": \"none\"");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, msg => msg.Contains("gold_mine") && msg.Contains("deposit"));
    }

    [Fact]
    public void GoldMine_OnlyOnSurveyedGoldRock()
    {
        var sim = Sim(GoldContent.Value);
        var mine = sim.Content.GetBuilding("gold_mine");
        Assert.True(sim.Validate(1, new PlaceBuildingCommand("gold_mine", GoldSite, 3)).Success);
        Assert.Equal(GoldSite, MiningRules.FindTarget(sim, 1, mine, GoldSite, 3));
        // Iron rock and an iron mine on gold are rejected without spending.
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        Assert.Equal(CommandRejectReason.MissingNaturalResource, sim.ExecuteNow(1, new PlaceBuildingCommand("gold_mine", IronSite, 3)).Reason);
        Assert.Equal(CommandRejectReason.MissingNaturalResource, sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", GoldSite, 3)).Reason);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "gold_mine", IronSite, 3, preview));
        Assert.Contains("gold-bearing", preview.Detail);
        Assert.True(sim.Validate(1, new PlaceBuildingCommand("iron_mine", IronSite, 3)).Success);
        // Unsurveyed gold stays hidden.
        sim.State.Players[1].ExploredIslands.Clear();
        Assert.Null(MiningRules.FindTarget(sim, 1, mine, GoldSite, 3));
        Assert.Equal(CommandRejectReason.MissingNaturalResource, sim.Validate(1, new PlaceBuildingCommand("gold_mine", GoldSite, 3)).Reason);
    }

    [Fact]
    public void GoldIsGone_FromTheIslandOfADestroyedNativeTribe()
    {
        var sim = Sim(GoldContent.Value);
        var mine = sim.Content.GetBuilding("gold_mine");
        Assert.Equal(GoldSite, MiningRules.FindTarget(sim, 1, mine, GoldSite, 3));
        var island = sim.Map.GetIsland(GoldSite)!.Id;
        var tribe = new NativeTribeState { Id = SimConstants.NativeOwnerId(0), Name = "Test", IslandId = island };
        sim.State.NativeTribes.Add(tribe);
        Assert.Equal(GoldSite, MiningRules.FindTarget(sim, 1, mine, GoldSite, 3));
        tribe.Status = NativeTribeStatus.Destroyed;
        Assert.Null(MiningRules.FindTarget(sim, 1, mine, GoldSite, 3));
        Assert.Equal(CommandRejectReason.MissingNaturalResource, sim.Validate(1, new PlaceBuildingCommand("gold_mine", GoldSite, 3)).Reason);
        Assert.Equal(new TilePos(45, 36), IronSite);
        Assert.True(sim.Validate(1, new PlaceBuildingCommand("iron_mine", IronSite, 3)).Success);
    }

    [Fact]
    public void GoldMine_RejectedOnPlainRock_AndLockedBeforeCitizens()
    {
        var plain = Sim(TestUtil.Content);
        Assert.Equal(CommandRejectReason.MissingNaturalResource, plain.Validate(1, new PlaceBuildingCommand("gold_mine", GoldSite, 3)).Reason);
        Assert.True(plain.Validate(1, new PlaceBuildingCommand("quarry", GoldSite, 3)).Success);
        var locked = Sim(GoldContent.Value, citizens: false);
        foreach (var id in new[] { "gold_mine", "goldsmith" })
            Assert.Equal(CommandRejectReason.NotUnlocked, locked.Validate(1, new PlaceBuildingCommand(id, id == "goldsmith" ? new TilePos(53, 42) : GoldSite, id == "goldsmith" ? 0 : 3)).Reason);
    }

    [Fact]
    public void GoldMineAndGoldsmith_ProduceJewelry_AndContinueAfterLoad()
    {
        var sim = Sim(GoldContent.Value);
        Eco.Ok(sim, new PlaceRoadCommand(Enumerable.Range(46, 9).Select(x => new TilePos(x, 51)).ToList()));
        Eco.Ok(sim, new PlaceBuildingCommand("gold_mine", GoldSite, 3));
        Sites.CompleteAll(sim);
        Assert.True(sim.Grid.IsConnected(Sites.LastBuilding(sim)));
        Eco.Force(sim, "goldsmith", new TilePos(53, 42));
        Eco.RunSeconds(sim, 150);
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        foreach (var game in new[] { sim, loaded }) Eco.RunSeconds(game, 300);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(Eco.Total(sim, "jewelry") >= 2, $"jewelry {Eco.Total(sim, "jewelry")}, gold {Eco.Total(sim, "gold")}");
        Assert.Equal(0, Eco.Total(sim, "jewelry") % 2);
    }

    [Fact]
    public void Goldsmith_TurnsOneGoldIntoTwoJewelry()
    {
        var sim = Sim(TestUtil.Content);
        Sites.Settlement(sim).Inventory["gold"] = 10;
        Eco.Force(sim, "goldsmith", new TilePos(53, 42));
        Eco.RunSeconds(sim, 300);
        var used = 10 - Eco.Total(sim, "gold");
        Assert.True(used > 0);
        Assert.Equal(2 * used, Eco.Total(sim, "jewelry"));
    }
}
