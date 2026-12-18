using IslandEconomyRTS.Simulation.Content;

namespace IslandEconomyRTS.Tests.Content;

public class ContentTests
{
    private static ContentDatabase Db => TestUtil.Content;

    [Fact]
    public void EmbeddedContent_LoadsAndValidates()
    {
        var db = ContentLoader.LoadEmbedded();
        Assert.Empty(ContentValidator.Validate(db));
    }

    [Fact]
    public void Resources_IncludeProductionChains()
    {
        Assert.Equal(
            ["alcohol", "bricks", "cannons", "cattle", "cloth", "clothes", "cocoa", "coins", "flour", "food", "gold", "grain", "iron", "iron_ore", "jewelry", "muskets", "spices", "sugarcane", "swords", "tobacco", "tobacco_products", "tools", "wood", "wool"],
            Db.Resources.Select(r => r.Id).OrderBy(x => x, StringComparer.Ordinal));
        Assert.True(Db.FindResource("coins")!.IsCurrency);
        Assert.Equal(23, Db.Goods.Count);
        Assert.DoesNotContain(Db.Goods, g => g.IsCurrency);
    }

    [Fact]
    public void Tiers_PioneersUpgradeToSettlersWithScopedNeeds()
    {
        Assert.Equal(["pioneers", "settlers", "citizens"], Db.Tiers.Select(t => t.Id));
        var pioneers = Db.GetTier("pioneers");
        Assert.Equal("settlers", pioneers.UpgradeToTierId);
        Assert.Contains(pioneers.Needs, n => n.Target == "food" && n.RequiredForUpgrade);
        Assert.Contains(pioneers.Needs, n => n.Target == "marketplace" && n.Kind == NeedKind.Service);
        var settlers = Db.GetTier("settlers");
        foreach (var need in new[] { "food", "cloth", "marketplace", "chapel", "alcohol", "spices|tobacco_products", "tavern", "school" })
            Assert.Contains(settlers.Needs, n => n.Target == need && n.RequiredForUpgrade);
        Assert.Equal("citizens", settlers.UpgradeToTierId);
        var eitherOr = settlers.Needs.Single(n => n.IsEitherOr);
        Assert.Equal(["spices", "tobacco_products"], eitherOr.Targets);
        Assert.False(eitherOr.RequiredForGrowth);
    }

    /// <summary>DD-040/DD-042: citizens hold 25 residents and consume the five goods; the top tier for now.</summary>
    [Fact]
    public void Tiers_CitizensNeedsAndCapacity()
    {
        var citizens = Db.GetTier("citizens");
        Assert.Equal(25, citizens.MaxResidentsPerResidence);
        Assert.Null(citizens.UpgradeToTierId);
        Assert.Equal("citizen_residence", citizens.ResidenceBuildingId);
        Assert.False(Db.GetBuilding("citizen_residence").Placeable);
        Assert.Equal(Db.GetBuilding("settler_residence").Footprint, Db.GetBuilding("citizen_residence").Footprint);
        Assert.Equal(["food", "cloth", "alcohol", "tobacco_products", "spices"],
            citizens.Needs.Where(n => n.Kind == NeedKind.Good).Select(n => n.Target));
        Assert.Equal(["marketplace", "chapel", "tavern", "school"],
            citizens.Needs.Where(n => n.Kind == NeedKind.Service).Select(n => n.Target));
    }

    [Fact]
    public void Fertilities_IncludePlantationCrops()
    {
        Assert.Equal(["grain", "sugarcane", "tobacco", "spices", "grapes", "cocoa", "cotton"], Db.Fertilities.Select(f => f.Id));
        Assert.Equal("tobacco", Db.GetBuilding("tobacco_plantation").RequiredFertility);
        Assert.Equal("spices", Db.GetBuilding("spice_plantation").Harvest!.Crop);
        var workshop = Db.GetBuilding("tobacco_workshop").Recipe!;
        Assert.Equal(("tobacco", 2), (workshop.Inputs.Single().Resource, workshop.Inputs.Single().Amount));
        Assert.Equal(("tobacco_products", 1), (workshop.Outputs.Single().Resource, workshop.Outputs.Single().Amount));
        Assert.Equal("tavern", Db.GetBuilding("tavern").ServiceId);
        Assert.Equal(new FootprintDefinition { Width = 3, Height = 2 }, Db.GetBuilding("tavern").Footprint);
        Assert.Equal("school", Db.GetBuilding("school").ServiceId);
    }

    [Fact]
    public void Buildings_AllWithRequiredFields()
    {
        string[] expected =
        [
            "trading_post", "marketplace", "pioneer_residence", "settler_residence", "forester", "fishermans_hut",
            "sheep_farm", "weaver", "sugarcane_plantation", "distillery", "chapel", "storage_extension", "small_shipyard",
            "quarry", "stonemason", "grain_farm", "windmill", "bakery", "iron_mine", "iron_smelter", "tool_smith", "cattle_farm", "butcher",
            "citizen_residence", "tobacco_plantation", "tobacco_workshop", "spice_plantation", "tavern", "school",
            "hunting_lodge", "vineyard", "cotton_plantation", "tailor", "cocoa_plantation", "swordsmith", "gunsmith", "cannon_foundry",
            "gold_mine", "goldsmith",
        ];
        Assert.Equal(expected.Order(), Db.Buildings.Select(b => b.Id).Order());
        foreach (var b in Db.Buildings)
        {
            Assert.False(string.IsNullOrEmpty(b.VisualId));
            Assert.InRange(b.Footprint.Width, 1, 6);
        }
        Assert.True(Db.SettlementCoreBuilding.RequiresCoast);
        Assert.Equal("trading_post", Db.SettlementCoreBuilding.Id);
        Assert.Equal("sugarcane", Db.GetBuilding("sugarcane_plantation").RequiredFertility);
        Assert.Equal("pasture", Db.GetBuilding("sheep_farm").NaturalResource!.Resource);
        Assert.Null(Db.GetBuilding("sheep_farm").RequiredFertility);
        Assert.Equal(HarvestTarget.Tree, Db.GetBuilding("forester").Harvest!.Target);
        Assert.Null(Db.GetBuilding("forester").NaturalResource);
        Assert.Equal("grain", Db.GetBuilding("grain_farm").Harvest!.Crop);
        Assert.Equal("sugarcane", Db.GetBuilding("sugarcane_plantation").Harvest!.Crop);
        Assert.Null(Db.FindNaturalResource("field"));
        Assert.True(Db.GetBuilding("fishermans_hut").RequiresCoast);
        Assert.Equal("wool", Db.GetBuilding("weaver").Recipe!.Inputs.Single().Resource);
        Assert.Equal("alcohol", Db.GetBuilding("distillery").Recipe!.Outputs.Single().Resource);
        Assert.True(Db.GetBuilding("storage_extension").StorageCapacityBonus > 0);
        Assert.Contains("small_trading_ship", Db.GetBuilding("small_shipyard").BuildableShips);
        Assert.False(Db.GetBuilding("settler_residence").Placeable);
    }

    [Fact]
    public void Ship_SmallTradingShipDefined()
    {
        var ship = Db.GetShip("small_trading_ship");
        Assert.True(ship.CargoSlots > 0 && ship.SlotCapacity > 0 && ship.MaxSpeed > 0);
        Assert.Equal("small_shipyard", ship.ShipyardBuildingId);
    }

    [Fact]
    public void AiDifficulties_OnlyMediumImplemented()
    {
        Assert.Equal(["easy", "medium", "hard", "unbeatable"], Db.AiDifficulties.Select(a => a.Id));
        Assert.Equal(["medium"], Db.AiDifficulties.Where(a => a.Implemented).Select(a => a.Id));
    }

    [Fact]
    public void ContentHash_IsStableAndHex()
    {
        var a = ContentLoader.LoadEmbedded().ContentHash;
        var b = ContentLoader.LoadEmbedded().ContentHash;
        Assert.Equal(a, b);
        Assert.Matches("^[0-9a-f]{64}$", a);
    }

    [Fact]
    public void ContentHash_IgnoresLineEndings_ButDetectsChanges()
    {
        var files = ContentLoader.ReadEmbeddedFiles();
        // A checkout may already use CRLF. Generate each fixture from logical lines.
        var lf = files.ToDictionary(kv => kv.Key, kv => kv.Value.ReplaceLineEndings("\n"));
        var crlf = files.ToDictionary(kv => kv.Key, kv => kv.Value.ReplaceLineEndings("\r\n"));
        Assert.NotEqual(lf["Content/Data/balance.json"], crlf["Content/Data/balance.json"]);
        Assert.Equal(ContentLoader.ComputeHash(lf), ContentLoader.ComputeHash(crlf));
        Assert.Equal(ContentLoader.ComputeHash(files), ContentLoader.ComputeHash(lf));

        var changed = new Dictionary<string, string>(files);
        changed["Content/Data/balance.json"] = changed["Content/Data/balance.json"].Replace("\"storageCapacity\": 30", "\"storageCapacity\": 31");
        Assert.NotEqual(ContentLoader.ComputeHash(files), ContentLoader.ComputeHash(changed));
    }

    [Fact]
    public void Validation_RejectsUnknownReference()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/buildings.json"] = files["Content/Data/buildings.json"].Replace("\"requiredFertility\": \"grain\"", "\"requiredFertility\": \"bananas\"");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("bananas"));
    }

    [Theory]
    [InlineData("\"targets\": [ \"spices\", \"tobacco_products\" ]", "\"targets\": [ \"spices\", \"bananas\" ]", "bananas")]
    [InlineData("\"targets\": [ \"spices\", \"tobacco_products\" ]", "\"targets\": [ \"spices\" ]", "at least two distinct goods")]
    [InlineData("\"targets\": [ \"spices\", \"tobacco_products\" ]", "\"target\": \"spices\", \"targets\": [ \"spices\", \"tobacco_products\" ]", "cannot also set target")]
    [InlineData("\"kind\": \"good\", \"targets\"", "\"kind\": \"service\", \"targets\"", "must be a good need")]
    public void Validation_RejectsInvalidEitherOrNeed(string from, string to, string error)
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        var tiers = files["Content/Data/tiers.json"];
        Assert.Contains(from, tiers);
        files["Content/Data/tiers.json"] = tiers.Replace(from, to);
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains(error));
    }

    [Fact]
    public void Validation_RejectsGoodsSupplyServiceWithoutProvider()
    {
        Assert.Equal("marketplace", Db.Balance.GoodsSupplyServiceId); // DD-033
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/balance.json"] = files["Content/Data/balance.json"].Replace("\"goodsSupplyServiceId\": \"marketplace\"", "\"goodsSupplyServiceId\": \"bazaar\"");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("goodsSupplyServiceId") && e.Contains("bazaar"));
    }

    [Fact]
    public void Validation_RejectsUnknownJsonField()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/ships.json"] = files["Content/Data/ships.json"].Replace("\"maxSpeed\"", "\"maxSpeeed\"");
        Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
    }

    [Fact]
    public void Validation_RejectsMissingFile()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files.Remove("Content/Data/tiers.json");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("tiers.json"));
    }
}

/// <summary>Balancing guarantees against early deadlocks (scope: "No early deadlock").</summary>
public class BalanceTests
{
    private static ContentDatabase Db => TestUtil.Content;

    [Fact]
    public void StandardStart_AffordsFirstSettlement()
    {
        var start = Db.FindStartingConditions("standard")!;
        var goods = new Dictionary<string, int>();
        foreach (var c in start.ShipCargo) goods[c.Resource] = goods.GetValueOrDefault(c.Resource) + c.Amount;
        var coins = start.Treasury;

        void Pay(string building, int count = 1)
        {
            var cost = Db.GetBuilding(building).BuildCost;
            for (var i = 0; i < count; i++)
            {
                coins -= cost.Coins;
                foreach (var g in cost.Goods) goods[g.Resource] = goods.GetValueOrDefault(g.Resource) - g.Amount;
            }
        }

        Pay("trading_post");
        Pay("marketplace");
        Pay("forester");
        Pay("fishermans_hut", 2);
        Pay("pioneer_residence", 10);
        coins -= 40 * Db.Balance.RoadCost.Coins;

        Assert.True(coins > 0, $"coins {coins}");
        Assert.All(goods, kv => Assert.True(kv.Value >= 0, $"{kv.Key} {kv.Value}"));
        // Enough wood left over to keep building residences while the forester ramps up.
        Assert.True(goods["wood"] >= 10);
    }

    [Fact]
    public void StartCargo_FitsIntoTradingPostIVStorage()
    {
        // DD-034: Trading Post I stores only 30 per good; the excess stays on the ship (TradingPostTierTests).
        foreach (var s in Db.StartingConditions)
        {
            foreach (var group in s.ShipCargo.GroupBy(c => c.Resource))
                Assert.True(group.Sum(c => c.Amount) <= Db.Balance.TradingPostTiers[^1].StorageCapacity, $"{s.Id}/{group.Key}");
        }
    }

    [Fact]
    public void Trader_SellsToolsAffordably()
    {
        var trader = Db.Traders.Single();
        var tools = trader.Goods.Single(g => g.Resource == "tools");
        Assert.True(tools.InitialStock >= 10);
        Assert.True(tools.RestockPerMinute > 0);
        Assert.True(tools.BuyPrice * 10 < Db.FindStartingConditions("standard")!.Treasury / 10);
        // Every good the economy needs early can be bought.
        foreach (var g in new[] { "wood", "tools", "food", "cloth" })
            Assert.Contains(trader.Goods, x => x.Resource == g);
    }

    [Fact]
    public void ToolsCanBeMadeFromIron()
    {
        var recipe = Db.GetBuilding("tool_smith").Recipe!;
        Assert.Equal("iron", recipe.Inputs.Single().Resource);
        Assert.Equal("tools", recipe.Outputs.Single().Resource);
        Assert.Equal(2, recipe.Outputs.Single().Amount);
    }
}
