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

    /// <summary>DD-106: only territory buildings may reach over the border, by at most their own footprint.</summary>
    [Theory]
    [InlineData("\"territoryRadius\": 15, \"minTerritoryTiles\": 3", "\"territoryRadius\": 15, \"minTerritoryTiles\": 13", "between 0 and the footprint area")]
    [InlineData("\"territoryRadius\": 15, \"minTerritoryTiles\": 3", "\"minTerritoryTiles\": 3", "minTerritoryTiles needs a territory radius")]
    public void Validation_RejectsInvalidMinTerritoryTiles(string from, string to, string error)
    {
        Assert.Equal(3, Db.GetBuilding("marketplace").MinTerritoryTiles);
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        var key = ContentLoader.DataPrefix + "buildings.json";
        Assert.Contains(from, files[key]);
        files[key] = files[key].Replace(from, to);
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains(error));
    }

    [Fact]
    public void Resources_IncludeProductionChains()
    {
        Assert.Equal(
            ["alcohol", "bast", "bricks", "cannons", "cattle", "cloth", "clothes", "cocoa", "coins", "flour", "food", "gold", "grain", "iron", "iron_ore", "jewelry", "muskets", "spices", "sugarcane", "swords", "tobacco", "tobacco_products", "tools", "wood", "wool"],
            Db.Resources.Select(r => r.Id).OrderBy(x => x, StringComparer.Ordinal));
        Assert.True(Db.FindResource("coins")!.IsCurrency);
        Assert.Equal(24, Db.Goods.Count);
        Assert.Equal(["bast"], Db.Goods.Where(g => !g.Tradable).Select(g => g.Id));
        Assert.DoesNotContain(Db.Goods, g => g.IsCurrency);
    }

    [Fact]
    public void Tiers_PioneersUpgradeToSettlersWithScopedNeeds()
    {
        Assert.Equal(["pioneers", "settlers", "citizens", "merchants", "aristocrats"], Db.Tiers.Select(t => t.Id));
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

    /// <summary>DD-040/DD-045/DD-046: citizens hold 15 residents, consume the five goods plus cocoa and upgrade to
    /// merchants with cocoa, church and public bath.</summary>
    [Fact]
    public void Tiers_CitizensNeedsAndCapacity()
    {
        var citizens = Db.GetTier("citizens");
        Assert.Equal(15, citizens.MaxResidentsPerResidence);
        Assert.Equal("merchants", citizens.UpgradeToTierId);
        Assert.Equal("citizen_residence", citizens.ResidenceBuildingId);
        Assert.False(Db.GetBuilding("citizen_residence").Placeable);
        Assert.Equal(Db.GetBuilding("settler_residence").Footprint, Db.GetBuilding("citizen_residence").Footprint);
        Assert.Equal(["food", "cloth", "alcohol", "tobacco_products", "spices", "cocoa"],
            citizens.Needs.Where(n => n.Kind == NeedKind.Good).Select(n => n.Target));
        Assert.Equal(["marketplace", "chapel", "tavern", "school", "church", "public_bath"],
            citizens.Needs.Where(n => n.Kind == NeedKind.Service).Select(n => n.Target));
        Assert.All(citizens.Needs, n => Assert.True(n.RequiredForUpgrade));
    }

    /// <summary>DD-045: residents per house like Anno 1602; each tier's upgrade lands on the next residence with the
    /// same footprint, and a full house meets the next tier's minimum.</summary>
    [Fact]
    public void Tiers_ResidentsPerHouseLikeAnno()
    {
        Assert.Equal([2, 6, 15, 25, 40], Db.Tiers.Select(t => t.MaxResidentsPerResidence));
        for (var i = 0; i < Db.Tiers.Count; i++)
        {
            var t = Db.Tiers[i];
            Assert.Equal(i, t.Order);
            Assert.False(i > 0 && Db.GetBuilding(t.ResidenceBuildingId).Placeable, t.Id);
            Assert.Equal(Db.GetBuilding("pioneer_residence").Footprint, Db.GetBuilding(t.ResidenceBuildingId).Footprint);
            if (i == Db.Tiers.Count - 1) { Assert.Null(t.UpgradeToTierId); continue; }
            Assert.Equal(Db.Tiers[i + 1].Id, t.UpgradeToTierId);
            Assert.Equal(t.MaxResidentsPerResidence, t.Upgrade!.MinResidents);
            Assert.True(Db.Tiers[i + 1].InitialResidents <= t.MaxResidentsPerResidence);
        }
    }

    /// <summary>DD-046: merchants and aristocrats consume the Anno goods; aristocrats no longer want cloth.</summary>
    [Fact]
    public void Tiers_MerchantsAndAristocratsNeedsLikeAnno()
    {
        var merchants = Db.GetTier("merchants");
        foreach (var good in new[] { "food", "cloth", "alcohol", "spices", "tobacco_products", "cocoa" })
            Assert.Contains(merchants.Needs, n => n.Target == good && n.Kind == NeedKind.Good);
        foreach (var need in new[] { "clothes", "jewelry", "college", "theatre", "church", "public_bath" })
            Assert.Contains(merchants.Needs, n => n.Target == need && n.RequiredForUpgrade);
        var cost = merchants.Upgrade!.Cost;
        Assert.Equal(400, cost.Coins);
        Assert.Equal([("wood", 3), ("bricks", 12), ("tools", 3)], cost.Goods.Select(g => (g.Resource, g.Amount)));
        Assert.Equal([("wood", 3), ("bricks", 9), ("tools", 3)], Db.GetTier("citizens").Upgrade!.Cost.Goods.Select(g => (g.Resource, g.Amount)));
        Assert.Equal(300, Db.GetTier("citizens").Upgrade!.Cost.Coins);

        var aristocrats = Db.GetTier("aristocrats");
        Assert.Equal(["food", "alcohol", "spices", "tobacco_products", "cocoa", "clothes", "jewelry"],
            aristocrats.Needs.Where(n => n.Kind == NeedKind.Good).Select(n => n.Target));
        Assert.DoesNotContain(aristocrats.Needs, n => n.Target == "cloth");
        Assert.Null(aristocrats.UpgradeToTierId);
        Assert.Equal("aristocrat_residence", aristocrats.ResidenceBuildingId);
    }

    /// <summary>DD-046: public buildings of tiers 4-5 with Anno size, cost, radius and unlock.</summary>
    [Theory]
    [InlineData("church", 4, 3, 1600, 7, 25, 7, 20, "citizens", 150, 50)]
    [InlineData("public_bath", 4, 3, 1200, 5, 19, 6, 19, "citizens", 210, 60)]
    [InlineData("college", 3, 3, 750, 5, 19, 6, 14, "merchants", 250, 60)]
    [InlineData("theatre", 3, 3, 1200, 5, 19, 2, 19, "merchants", 300, 80)]
    public void PublicBuildings_OfMerchantsAndAristocrats(string id, int w, int h, int coins, int wood, int bricks, int tools,
        int radius, string tier, int residents, int upkeep)
    {
        var b = Db.GetBuilding(id);
        Assert.Equal(new FootprintDefinition { Width = w, Height = h }, b.Footprint);
        Assert.Equal(coins, b.BuildCost.Coins);
        Assert.Equal([("wood", wood), ("bricks", bricks), ("tools", tools)], b.BuildCost.Goods.Select(g => (g.Resource, g.Amount)));
        Assert.Equal(id, b.ServiceId);
        Assert.Equal(radius, b.ServiceRadius);
        Assert.Equal(new UnlockRequirement { TierId = tier, MinResidents = residents }, b.Unlock);
        Assert.Equal(upkeep, b.UpkeepPerMinute);
        Assert.True(b.Placeable);
    }

    /// <summary>DD-046: every building unlock follows the Anno 1602 table.</summary>
    [Fact]
    public void Unlocks_FollowAnnoTable()
    {
        var expected = new Dictionary<string, (string Tier, int Residents)?>
        {
            ["forester"] = null, ["fishermans_hut"] = null, ["hunting_lodge"] = null, ["sheep_farm"] = null,
            ["weaver"] = null, ["marketplace"] = null, ["chapel"] = null, ["pioneer_residence"] = null,
            ["cattle_farm"] = ("pioneers", 30), ["butcher"] = ("pioneers", 30),
            ["stonemason"] = ("settlers", 15), ["quarry"] = ("settlers", 15),
            ["grain_farm"] = ("settlers", 75), ["windmill"] = ("settlers", 75), ["water_mill"] = ("settlers", 75), ["bakery"] = ("settlers", 75),
            ["sugarcane_plantation"] = ("settlers", 40), ["distillery"] = ("settlers", 40), ["tobacco_plantation"] = ("settlers", 40),
            ["tobacco_workshop"] = ("settlers", 40), ["spice_plantation"] = ("settlers", 40), ["vineyard"] = ("settlers", 40),
            ["tavern"] = ("settlers", 50), ["school"] = ("settlers", 100), ["tool_smith"] = ("settlers", 100),
            ["iron_mine"] = ("settlers", 120), ["iron_smelter"] = ("settlers", 120), ["small_shipyard"] = ("settlers", 120),
            ["swordsmith"] = ("settlers", 200),
            ["cotton_plantation"] = ("citizens", 200), ["cocoa_plantation"] = ("citizens", 200), ["tailor"] = ("citizens", 200),
            ["gold_mine"] = ("citizens", 150), ["church"] = ("citizens", 150), ["public_bath"] = ("citizens", 210),
            ["college"] = ("merchants", 250), ["goldsmith"] = ("merchants", 250), ["theatre"] = ("merchants", 300),
            ["cannon_foundry"] = ("merchants", 300), ["gunsmith"] = ("merchants", 400),
            ["fire_station"] = ("settlers", 15), ["doctor"] = ("citizens", 50), ["ornamental_tree"] = ("citizens", 250),
        };
        foreach (var (id, unlock) in expected)
        {
            var u = Db.GetBuilding(id).Unlock;
            Assert.True(unlock is null ? u is null : u is not null && u.TierId == unlock.Value.Tier && u.MinResidents == unlock.Value.Residents,
                $"{id}: {u?.TierId} {u?.MinResidents}");
        }
        Assert.Equal([null, ("settlers", 30), ("citizens", 100), ("merchants", 250)],
            Db.Balance.TradingPostTiers.Select(t => t.Unlock is { } u ? (u.TierId, u.MinResidents) : ((string, int)?)null));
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
            "gold_mine", "goldsmith", "merchant_residence", "aristocrat_residence", "church", "public_bath", "college", "theatre",
            "fire_station", "doctor", "large_iron_mine", "deep_iron_mine", "water_mill", "ornamental_tree",
            "large_shipyard", "harbour_office", "watchtower", "monument", "palace", "cathedral", "triumphal_arch",
            "castle", "large_castle", "fortress", "wall", "gate", "city_gate", "palisade", "wooden_gate",
            "pirate_trading_post", "pirate_hideout", "pirate_fortress", "pirate_hut", "pirate_fisher", "pirate_woodcutter",
            "pirate_distillery", "pirate_forge", "pirate_tower", "pirate_tower_fortified",
            "native_chief_hut", "native_hut", "native_fisher", "native_hunting_hut", "native_wood_gatherer",
            "native_tobacco_field", "native_spice_field", "native_tobacco_roller", "native_bast_field",
            "native_weaving_hut", "native_brew_hut",
        ];
        Assert.Equal(expected.Order(), Db.Buildings.Select(b => b.Id).Order());
        foreach (var b in Db.Buildings)
        {
            Assert.False(string.IsNullOrEmpty(b.VisualId));
            Assert.InRange(b.Footprint.Width, 1, 7);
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
    public void AiDifficulties_AllFourImplemented()
    {
        Assert.Equal(["easy", "medium", "hard", "unbeatable"], Db.AiDifficulties.Select(a => a.Id));
        Assert.Equal(["Easy", "Medium", "Hard", "Unbeatable"], Db.AiDifficulties.Select(a => a.Name));
        Assert.All(Db.AiDifficulties, a => { Assert.True(a.Implemented); Assert.False(string.IsNullOrWhiteSpace(a.Description)); });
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
