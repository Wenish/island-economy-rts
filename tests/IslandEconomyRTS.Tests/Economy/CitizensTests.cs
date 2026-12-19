using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-040/DD-042: settlers upgrade to citizens with alcohol, spices or tobacco products (either-or need),
/// tavern and school; settlers hold 6 and citizens 15 residents (DD-045).</summary>
public class CitizensTests
{
    private const string EitherOr = "spices|tobacco_products";
    private static readonly TilePos Tavern = new(52, 42);  // 3×2, touches the main road at x=55
    private static readonly TilePos School = new(53, 44);

    /// <summary>DD-048 made the settlers' either-or need upgrade-only (no consumption). This content variant gives it
    /// 0.05 per resident and minute again so the DD-040 consumption order stays covered.</summary>
    private static readonly Lazy<IslandEconomyRTS.Simulation.Content.ContentDatabase> ConsumingEitherOr = new(() =>
    {
        var files = new Dictionary<string, string>(IslandEconomyRTS.Simulation.Content.ContentLoader.ReadEmbeddedFiles());
        const string tiers = "Content/Data/tiers.json";
        var json = System.Text.Json.Nodes.JsonNode.Parse(files[tiers])!.AsArray();
        var settlers = json.Single(t => (string?)t!["id"] == "settlers")!;
        var need = settlers["needs"]!.AsArray().Single(n => n!["targets"] is not null)!;
        need["consumptionPerResidentPerMinute"] = 0.05;
        files[tiers] = json.ToJsonString();
        return IslandEconomyRTS.Simulation.Content.ContentLoader.LoadFromFiles(files);
    });

    private static void NextInterval(GameSimulation sim)
    {
        do sim.Tick(); while (sim.State.Tick % SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds) != 0);
    }

    /// <summary>A full settler residence covered by marketplace, chapel and (optionally) tavern and school, with
    /// stocked food, cloth, alcohol and upgrade materials. Spices and tobacco products as given.</summary>
    private static (GameSimulation Sim, BuildingState Residence) Setup(int spices, int tobaccoProducts, bool tavern = true, bool school = true,
        bool consumingEitherOr = false)
    {
        GameSimulation sim;
        if (consumingEitherOr)
        {
            sim = GameSimulation.CreateNew(ConsumingEitherOr.Value, MatchConfigs.QuickPlay("Tester", 42).Calm());
            foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
            Eco.Ok(sim, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
            Sites.ToLargeStorage(sim, Sites.Settlement(sim), Sites.Ship(sim, 1));
            Eco.Ok(sim, new PlaceRoadCommand(Eco.MainRoad()));
        }
        else sim = Eco.WithRoads();
        var r = Eco.Force(sim, "settler_residence", Eco.LeftResidences[0]);
        Eco.Force(sim, "marketplace", Eco.Marketplace);
        Eco.Force(sim, "chapel", Eco.Chapel);
        if (tavern) Eco.Force(sim, "tavern", Tavern);
        if (school) Eco.Force(sim, "school", School);
        r.Residence!.Residents = 6;
        var inv = Sites.Settlement(sim).Inventory;
        inv["food"] = 50;
        inv["cloth"] = 50;
        inv["alcohol"] = 50;
        inv["wood"] = 20;
        inv["bricks"] = 20;
        inv["tools"] = 20;
        inv["spices"] = spices;
        inv["tobacco_products"] = tobaccoProducts;
        return (sim, r);
    }

    [Fact]
    public void Settlers_UpgradeToCitizens_WhenAllNeedsMet()
    {
        var (sim, r) = Setup(spices: 20, tobaccoProducts: 0);
        NextInterval(sim);
        Assert.Equal(1.0, r.Residence!.NeedSatisfaction[EitherOr]);
        Assert.Equal(1.0, r.Residence.NeedSatisfaction["tavern"]);
        Assert.Equal(1.0, r.Residence.NeedSatisfaction["school"]);
        Assert.True(r.Residence.UpgradeEligible);
        Assert.Equal(UpgradeBlockers.None, PopulationRules.GetUpgradeBlockers(sim, r));

        var treasury = sim.State.Players[1].Treasury;
        var bricks = Eco.Inv(sim, "bricks");
        var id = r.Id;
        Eco.Ok(sim, new UpgradeResidenceCommand(r.Id));
        Assert.Same(r, sim.State.Buildings[id]);
        Assert.Equal("citizen_residence", r.DefId);
        Assert.Equal("citizens", r.Residence.TierId);
        Assert.Equal(15, r.Residence.MaxResidents);
        Assert.Equal(6, r.Residence.Residents);
        Assert.Equal(treasury - 200, sim.State.Players[1].Treasury);
        Assert.Equal(bricks - 6, Eco.Inv(sim, "bricks"));
        // DD-046: citizens upgrade further to merchants, but not without residents, cocoa, church and public bath.
        Assert.True(PopulationRules.GetUpgradeBlockers(sim, r).HasFlag(UpgradeBlockers.NotEnoughResidents));
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);

        // Citizens grow without tobacco products (not a growth need) but miss its happiness.
        NextInterval(sim);
        Assert.Equal(0.0, r.Residence.NeedSatisfaction["tobacco_products"]);
        Assert.Equal(1.0, r.Residence.NeedSatisfaction["spices"]);
        Assert.Equal(7, r.Residence.Residents);
        Assert.True(FinanceRules.TaxesPerMinute(sim, 1) >= 7 * 4.0);
    }

    [Fact]
    public void Upgrade_RejectedWithoutSpicesAndTobaccoProducts()
    {
        var (sim, r) = Setup(spices: 0, tobaccoProducts: 0);
        NextInterval(sim);
        Assert.Equal(0.0, r.Residence!.NeedSatisfaction[EitherOr]);
        Assert.True(PopulationRules.GetUpgradeBlockers(sim, r).HasFlag(UpgradeBlockers.NeedsUnmet));
        Assert.False(r.Residence.UpgradeEligible);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);
        Assert.Equal("settler_residence", r.DefId);
        Assert.Equal(6, r.Residence.Residents); // not a growth need: no decline
    }

    [Theory]
    [InlineData(false, true, "tavern")]
    [InlineData(true, false, "school")]
    public void Upgrade_RejectedWithoutTavernOrSchool(bool tavern, bool school, string missing)
    {
        var (sim, r) = Setup(spices: 20, tobaccoProducts: 20, tavern, school);
        NextInterval(sim);
        Assert.Equal(0.0, r.Residence!.NeedSatisfaction[missing]);
        Assert.Equal(1.0, r.Residence.NeedSatisfaction[EitherOr]);
        Assert.True(PopulationRules.GetUpgradeBlockers(sim, r).HasFlag(UpgradeBlockers.NeedsUnmet));
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);
    }

    [Fact]
    public void EitherOr_MetWithTobaccoProductsOnly()
    {
        var (sim, r) = Setup(spices: 0, tobaccoProducts: 20, consumingEitherOr: true);
        NextInterval(sim);
        Assert.Equal(1.0, r.Residence!.NeedSatisfaction[EitherOr]);
        Assert.Equal(UpgradeBlockers.None, PopulationRules.GetUpgradeBlockers(sim, r));
        Eco.RunSeconds(sim, 600);
        // 6 residents × 0.05/min × ~11 min ≈ 3 units, all from tobacco products.
        Assert.InRange(Eco.Inv(sim, "tobacco_products"), 16, 18);
        Assert.Equal(0, Eco.Inv(sim, "spices"));
    }

    [Fact]
    public void EitherOr_ConsumesFirstAlternative_ThenFallsBack()
    {
        var (sim, r) = Setup(spices: 1, tobaccoProducts: 20, consumingEitherOr: true);
        Eco.RunSeconds(sim, 660);
        Assert.Equal(1.0, r.Residence!.NeedSatisfaction[EitherOr]);
        Assert.Equal(0, Eco.Inv(sim, "spices"));
        Assert.InRange(Eco.Inv(sim, "tobacco_products"), 17, 19);
    }

    [Fact]
    public void EitherOr_PrefersFirstAlternative_WhenBothStocked()
    {
        var (sim, _) = Setup(spices: 20, tobaccoProducts: 20, consumingEitherOr: true);
        Eco.RunSeconds(sim, 660);
        Assert.Equal(20, Eco.Inv(sim, "tobacco_products"));
        Assert.InRange(Eco.Inv(sim, "spices"), 16, 18);
    }

    /// <summary>DD-048: with the shipped content the settlers' spices/tobacco need is Anno's "one unit to upgrade": stock
    /// satisfies it but nothing is consumed.</summary>
    [Fact]
    public void EitherOr_UpgradeOnly_ConsumesNothing()
    {
        var (sim, r) = Setup(spices: 1, tobaccoProducts: 1);
        Eco.RunSeconds(sim, 660);
        Assert.Equal(1.0, r.Residence!.NeedSatisfaction[EitherOr]);
        Assert.Equal((1, 1), (Eco.Inv(sim, "spices"), Eco.Inv(sim, "tobacco_products")));
    }

    [Fact]
    public void SaveContinuation_WithCitizenResidence()
    {
        var (sim, r) = Setup(spices: 20, tobaccoProducts: 20);
        NextInterval(sim);
        Eco.Ok(sim, new UpgradeResidenceCommand(r.Id));
        Eco.RunSeconds(sim, 90);

        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal("citizens", loaded.State.Buildings[r.Id].Residence!.TierId);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Eco.RunSeconds(sim, 300);
        Eco.RunSeconds(loaded, 300);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(loaded.State.Buildings[r.Id].Residence!.Residents > 6);
    }
}
