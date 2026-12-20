using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-048: consumption per resident is Anno 1602's table per 80 inhabitants divided by 80, production per minute
/// follows the Anno measurements, so one building supplies about as many inhabitants as in Anno.</summary>
public class AnnoRatesTests
{
    private static ContentDatabase Db => TestUtil.Content;

    /// <summary>Anno consumption per 80 inhabitants per minute; 0 = only one unit needed to upgrade.</summary>
    public static TheoryData<string, string, double> Consumption => new()
    {
        { "pioneers", "food", .95 },
        { "settlers", "food", .95 }, { "settlers", "cloth", .45 }, { "settlers", "alcohol", .35 }, { "settlers", "spices|tobacco_products", 0 },
        { "citizens", "food", .95 }, { "citizens", "cloth", .5 }, { "citizens", "alcohol", .45 }, { "citizens", "spices", .35 },
        { "citizens", "tobacco_products", .35 }, { "citizens", "cocoa", 0 },
        { "merchants", "food", .95 }, { "merchants", "cloth", .55 }, { "merchants", "alcohol", .5 }, { "merchants", "spices", .45 },
        { "merchants", "tobacco_products", .45 }, { "merchants", "cocoa", .5 }, { "merchants", "clothes", 0 }, { "merchants", "jewelry", 0 },
        { "aristocrats", "food", .95 }, { "aristocrats", "alcohol", .55 }, { "aristocrats", "spices", .45 },
        { "aristocrats", "tobacco_products", .45 }, { "aristocrats", "cocoa", .45 }, { "aristocrats", "clothes", .35 }, { "aristocrats", "jewelry", .1 },
    };

    [Theory]
    [MemberData(nameof(Consumption))]
    public void Consumption_IsAnnoTablePer80Inhabitants(string tier, string need, double per80)
    {
        var n = Db.GetTier(tier).Needs.Single(x => x.Target == need);
        Assert.Equal(per80 / 80, n.ConsumptionPerResidentPerMinute, 9);
        if (per80 == 0) Assert.False(n.RequiredForGrowth);
    }

    [Fact]
    public void Aristocrats_NeedNoCloth_PioneersOnlyFood()
    {
        Assert.DoesNotContain(Db.GetTier("aristocrats").Needs, n => n.Target == "cloth");
        Assert.Equal(["food"], Db.GetTier("pioneers").Needs.Where(n => n.Kind == NeedKind.Good).Select(n => n.Target));
    }

    /// <summary>Nominal output per minute (full efficiency, enough fields) of every producer vs. the Anno rate (±15 %).</summary>
    [Theory]
    [InlineData("fishermans_hut", 0.75)]
    [InlineData("hunting_lodge", 2.0)]
    [InlineData("cattle_farm", 2.3)]
    [InlineData("butcher", 2.4)]
    [InlineData("grain_farm", 3.0)]
    [InlineData("windmill", 3.0)]
    [InlineData("bakery", 3.0)]
    [InlineData("sheep_farm", 1.95)]
    [InlineData("weaver", 1.95)]
    [InlineData("cotton_plantation", 3.1)]
    [InlineData("sugarcane_plantation", 2.3)]
    [InlineData("distillery", 2.5)]
    [InlineData("vineyard", 1.15)]
    [InlineData("tobacco_plantation", 1.9)]
    [InlineData("tobacco_workshop", 2.0)]
    [InlineData("spice_plantation", 1.4)]
    [InlineData("cocoa_plantation", 1.4)]
    [InlineData("forester", 2.8)]
    [InlineData("stonemason", 2.9)]
    [InlineData("iron_mine", 1.0)]
    [InlineData("iron_smelter", 1.9)]
    [InlineData("tool_smith", 1.65)]
    [InlineData("gold_mine", 0.75)]
    [InlineData("goldsmith", 1.25)]
    [InlineData("swordsmith", 1.15)]
    [InlineData("gunsmith", 1.15)]
    [InlineData("cannon_foundry", 1.15)]
    public void Producer_NominalRate_MatchesAnno(string building, double perMinute)
    {
        Assert.InRange(Nominal(building), perMinute * 0.85, perMinute * 1.15);
    }

    /// <summary>Anno's "inhabitants supplied by one building" (fisher 63, weaver chain 283, distillery chain 363, tobacco
    /// 355, spices/cocoa 248, goldsmith 1000) within ±20 %, for the tier that eats the most of that good in Anno's list.</summary>
    [Theory]
    [InlineData("fishermans_hut", "aristocrats", 63)]
    [InlineData("weaver", "merchants", 283)]
    [InlineData("distillery", "aristocrats", 363)]
    [InlineData("tobacco_workshop", "aristocrats", 355)]
    [InlineData("spice_plantation", "aristocrats", 248)]
    [InlineData("cocoa_plantation", "aristocrats", 248)]
    [InlineData("goldsmith", "aristocrats", 1000)]
    public void OneBuilding_SuppliesAboutAnnoInhabitants(string building, string tier, int inhabitants)
    {
        var good = Db.GetBuilding(building).Recipe!.Outputs.Single().Resource;
        var perResident = Db.GetTier(tier).Needs.Single(n => n.Target == good).ConsumptionPerResidentPerMinute;
        Assert.InRange(Nominal(building) / perResident, inhabitants * 0.8, inhabitants * 1.2);
    }

    /// <summary>Raw-to-good ratios as in Anno.</summary>
    [Theory]
    [InlineData("weaver", "wool", 2, 1)]
    [InlineData("distillery", "sugarcane", 2, 1)]
    [InlineData("tobacco_workshop", "tobacco", 2, 1)]
    [InlineData("butcher", "cattle", 2, 1)]
    [InlineData("windmill", "grain", 2, 1)]
    [InlineData("bakery", "flour", 2, 1)]
    [InlineData("tailor", "cloth", 1, 1)]
    [InlineData("tool_smith", "iron", 1, 2)]
    [InlineData("goldsmith", "gold", 1, 2)]
    public void Processor_InputRatio_AsAnno(string building, string input, int inAmount, int outAmount)
    {
        var recipe = Db.GetBuilding(building).Recipe!;
        Assert.Equal(inAmount, recipe.Inputs.Single(i => i.Resource == input).Amount);
        Assert.Equal(outAmount, recipe.Outputs.Single().Amount);
    }

    /// <summary>Measured in the simulation (walking workers, field growth, carts): a fisher at full efficiency and a spice
    /// plantation with Anno's 24 fields reach the Anno rate; half the fields give about half.</summary>
    [Theory]
    [InlineData("fishermans_hut", 0, 0.75)]
    [InlineData("spice_plantation", 24, 1.4)]
    [InlineData("spice_plantation", 12, 0.7)]
    public void MeasuredRate_MatchesAnno(string building, int fields, double perMinute)
    {
        var sim = Sim();
        var b = Eco.Force(sim, building, building == "fishermans_hut" ? Eco.Fisherman : new TilePos(53, 48));
        var def = sim.Content.GetBuilding(building);
        var good = def.Recipe!.Outputs.Single().Resource;
        double warmup = 60;
        if (fields > 0)
        {
            Assert.Equal(fields, Eco.PlantRipe(sim, b, fields).Count);
            warmup += sim.Content.FindCrop(def.Harvest!.Crop!)!.GrowthSeconds;
        }
        Run(sim, good, warmup);
        var before = Eco.Total(sim, good);
        var drained = Run(sim, good, 1800);
        if (fields == 0) Assert.Equal(1.0, b.Efficiency);
        Assert.InRange((Eco.Total(sim, good) + drained - before) / 30.0, perMinute * 0.85, perMinute * 1.15);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    public void Validation_RejectsGrowthNeedWithoutConsumption(string rate)
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string path = "Content/Data/tiers.json";
        const string pioneerFood = "\"consumptionPerResidentPerMinute\": 0.011875";
        var tiers = files[path];
        var at = tiers.IndexOf(pioneerFood, StringComparison.Ordinal);
        Assert.True(at >= 0);
        files[path] = tiers[..at] + "\"consumptionPerResidentPerMinute\": " + rate + tiers[(at + pioneerFood.Length)..];
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("pioneers") && e.Contains("consumption rate"));
    }

    private static double Nominal(string building)
    {
        var recipe = Db.GetBuilding(building).Recipe!;
        return recipe.Outputs.Single().Amount * 60.0 / recipe.CycleSeconds;
    }

    /// <summary>Quick Play content where west_isle has spice fertility. Anno's rates hold on green soil, so brown soil
    /// (DD-057) grows as fast as green here.</summary>
    private static readonly Lazy<ContentDatabase> SpiceContent = new(() =>
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string map = "Content/Maps/archipelago_01.json";
        var definition = System.Text.Json.Nodes.JsonNode.Parse(files[map])!;
        definition["islands"]![0]!["fertilities"]!.AsArray().Add("spices");
        files[map] = definition.ToJsonString();
        const string balance = "Content/Data/balance.json";
        var bal = System.Text.Json.Nodes.JsonNode.Parse(files[balance])!;
        bal["brownSoilGrowthFactor"] = 1.0;
        files[balance] = bal.ToJsonString();
        return ContentLoader.LoadFromFiles(files);
    });

    private static GameSimulation Sim()
    {
        var sim = GameSimulation.CreateNew(SpiceContent.Value, MatchConfigs.QuickPlay("Tester", 42).Calm());
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Eco.Ok(sim, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        Sites.ToLargeStorage(sim, Sites.Settlement(sim), Sites.Ship(sim, 1));
        Eco.Ok(sim, new PlaceRoadCommand(Eco.MainRoad()));
        return sim;
    }

    /// <summary>Runs and keeps the warehouse stock of <paramref name="good"/> low so a full warehouse never stops the
    /// producer; returns the units taken out.</summary>
    private static int Run(GameSimulation sim, string good, double seconds)
    {
        var drained = 0;
        var s = Sites.Settlement(sim);
        for (var i = 0; i < SimTime.SecondsToTicks(seconds); i++)
        {
            sim.Tick();
            var v = s.GetAmount(good);
            if (v <= 30) continue;
            s.Inventory[good] = 30;
            drained += v - 30;
        }
        return drained;
    }
}
