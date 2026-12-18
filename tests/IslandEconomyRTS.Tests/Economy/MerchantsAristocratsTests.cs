using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-045/DD-046: citizens upgrade to merchants with cocoa, church and public bath; merchants to aristocrats
/// with clothes, jewelry, college and theatre. Residents per house 2/6/15/25/40; higher tiers count toward unlocks of
/// lower tiers.</summary>
public class MerchantsAristocratsTests
{
    private static readonly TilePos Tavern = new(52, 42);  // 3×2, touches the main road at x=55
    private static readonly TilePos School = new(53, 44);
    private static readonly TilePos Church = new(51, 46);  // 4×3
    private static readonly TilePos PublicBath = new(51, 49); // 4×3
    private static readonly TilePos College = new(52, 52); // 3×3
    private static readonly TilePos Theatre = new(56, 32); // 3×3, touches the road end at (55,34)

    private static readonly string[] Goods = ["food", "cloth", "alcohol", "spices", "tobacco_products", "cocoa", "clothes", "jewelry"];

    private static void NextInterval(GameSimulation sim)
    {
        do sim.Tick(); while (sim.State.Tick % SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds) != 0);
    }

    /// <summary>A full residence of the given building covered by every service except <paramref name="missing"/>,
    /// with every consumer good (except <paramref name="missing"/>) and the upgrade materials in stock.</summary>
    private static (GameSimulation Sim, BuildingState Residence) Setup(string residence, string? missing = null)
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, residence, Eco.LeftResidences[0]);
        foreach (var (id, at) in new[] { ("marketplace", Eco.Marketplace), ("chapel", Eco.Chapel), ("tavern", Tavern), ("school", School),
                     ("church", Church), ("public_bath", PublicBath), ("college", College), ("theatre", Theatre) })
            if (id != missing) Eco.Force(sim, id, at);
        r.Residence!.Residents = r.Residence.MaxResidents;
        var inv = Sites.Settlement(sim).Inventory;
        foreach (var good in Goods) inv[good] = good == missing ? 0 : 50;
        inv["wood"] = 30;
        inv["bricks"] = 30;
        inv["tools"] = 30;
        sim.State.Players[1].Treasury = 10_000;
        return (sim, r);
    }

    [Fact]
    public void Citizens_UpgradeToMerchants_WhenAllNeedsMet()
    {
        var (sim, r) = Setup("citizen_residence");
        Assert.Equal(15, r.Residence!.MaxResidents);
        NextInterval(sim);
        foreach (var need in new[] { "cocoa", "church", "public_bath" }) Assert.Equal(1.0, r.Residence.NeedSatisfaction[need]);
        Assert.Equal(UpgradeBlockers.None, PopulationRules.GetUpgradeBlockers(sim, r));
        Assert.True(r.Residence.UpgradeEligible);

        var treasury = sim.State.Players[1].Treasury;
        var (wood, bricks, tools) = (Eco.Inv(sim, "wood"), Eco.Inv(sim, "bricks"), Eco.Inv(sim, "tools"));
        var id = r.Id;
        Eco.Ok(sim, new UpgradeResidenceCommand(r.Id));
        Assert.Same(r, sim.State.Buildings[id]);
        Assert.Equal("merchant_residence", r.DefId);
        Assert.Equal("merchants", r.Residence.TierId);
        Assert.Equal(25, r.Residence.MaxResidents);
        Assert.Equal(15, r.Residence.Residents);
        Assert.Equal(treasury - 300, sim.State.Players[1].Treasury);
        Assert.Equal((wood - 3, bricks - 9, tools - 3), (Eco.Inv(sim, "wood"), Eco.Inv(sim, "bricks"), Eco.Inv(sim, "tools")));
        // Merchants grow with their growth goods (incl. cocoa) and pay 6 per resident.
        NextInterval(sim);
        Assert.Equal(16, r.Residence.Residents);
        Assert.True(FinanceRules.TaxesPerMinute(sim, 1) >= 16 * 6.0);
    }

    [Theory]
    [InlineData("cocoa")]
    [InlineData("church")]
    [InlineData("public_bath")]
    public void CitizensUpgrade_RejectedWithoutCocoaChurchOrBath(string missing)
    {
        var (sim, r) = Setup("citizen_residence", missing);
        NextInterval(sim);
        Assert.Equal(0.0, r.Residence!.NeedSatisfaction[missing]);
        Assert.True(PopulationRules.GetUpgradeBlockers(sim, r).HasFlag(UpgradeBlockers.NeedsUnmet));
        Assert.False(r.Residence.UpgradeEligible);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);
        Assert.Equal("citizen_residence", r.DefId);
        Assert.Equal(15, r.Residence.Residents);
    }

    [Fact]
    public void Merchants_UpgradeToAristocrats_WhenAllNeedsMet()
    {
        var (sim, r) = Setup("merchant_residence");
        Assert.Equal(25, r.Residence!.MaxResidents);
        NextInterval(sim);
        foreach (var need in new[] { "clothes", "jewelry", "college", "theatre" }) Assert.Equal(1.0, r.Residence.NeedSatisfaction[need]);
        Assert.Equal(UpgradeBlockers.None, PopulationRules.GetUpgradeBlockers(sim, r));

        var treasury = sim.State.Players[1].Treasury;
        var (wood, bricks, tools) = (Eco.Inv(sim, "wood"), Eco.Inv(sim, "bricks"), Eco.Inv(sim, "tools"));
        Eco.Ok(sim, new UpgradeResidenceCommand(r.Id));
        Assert.Equal("aristocrat_residence", r.DefId);
        Assert.Equal("aristocrats", r.Residence.TierId);
        Assert.Equal(40, r.Residence.MaxResidents);
        Assert.Equal(25, r.Residence.Residents);
        Assert.Equal(treasury - 400, sim.State.Players[1].Treasury);
        Assert.Equal((wood - 3, bricks - 12, tools - 3), (Eco.Inv(sim, "wood"), Eco.Inv(sim, "bricks"), Eco.Inv(sim, "tools")));
        Assert.Equal(UpgradeBlockers.MaxTier, PopulationRules.GetUpgradeBlockers(sim, r));
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);
    }

    [Theory]
    [InlineData("clothes")]
    [InlineData("jewelry")]
    [InlineData("college")]
    [InlineData("theatre")]
    public void MerchantsUpgrade_RejectedWithoutClothesJewelryCollegeOrTheatre(string missing)
    {
        var (sim, r) = Setup("merchant_residence", missing);
        NextInterval(sim);
        Assert.Equal(0.0, r.Residence!.NeedSatisfaction[missing]);
        Assert.True(PopulationRules.GetUpgradeBlockers(sim, r).HasFlag(UpgradeBlockers.NeedsUnmet));
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeResidenceCommand(r.Id)).Reason);
        Assert.Equal("merchant_residence", r.DefId);
        Assert.Equal(25, r.Residence.Residents);
    }

    /// <summary>DD-046: aristocrats no longer consume cloth.</summary>
    [Fact]
    public void Aristocrats_ConsumeClothesAndJewelry_ButNoCloth()
    {
        var (sim, r) = Setup("aristocrat_residence");
        Assert.Equal(40, r.Residence!.MaxResidents);
        Eco.RunSeconds(sim, 300);
        Assert.Equal(50, Eco.Inv(sim, "cloth"));
        Assert.True(Eco.Inv(sim, "clothes") < 50);
        Assert.True(Eco.Inv(sim, "jewelry") < 50);
        Assert.False(r.Residence.NeedSatisfaction.ContainsKey("cloth"));
    }

    /// <summary>DD-045 rebalance: a full house pays about what it did before for pioneers, settlers and citizens
    /// (8, 30, 75 per minute) and eats the same food; merchants and aristocrats pay clearly more.</summary>
    [Fact]
    public void Taxes_PerFullHouse_KeepEarlyTiersAndRiseForMerchantsAndAristocrats()
    {
        var db = TestUtil.Content;
        double House(string tier) => db.GetTier(tier).MaxResidentsPerResidence * db.GetTier(tier).TaxPerResidentPerMinute;
        double Food(string tier) => db.GetTier(tier).MaxResidentsPerResidence * db.GetTier(tier).Needs.Single(n => n.Target == "food").ConsumptionPerResidentPerMinute;
        Assert.Equal(8, House("pioneers"), 6);
        Assert.Equal(30, House("settlers"), 6);
        Assert.Equal(75, House("citizens"), 6);
        Assert.True(House("merchants") > House("citizens") * 1.5);
        Assert.True(House("aristocrats") > House("merchants") * 1.5);
        Assert.True(db.GetTier("merchants").TaxPerResidentPerMinute >= db.GetTier("citizens").TaxPerResidentPerMinute);
        Assert.True(db.GetTier("aristocrats").TaxPerResidentPerMinute >= db.GetTier("merchants").TaxPerResidentPerMinute);
        Assert.Equal(0.4, Food("pioneers"), 2);
        Assert.Equal(0.75, Food("settlers"), 2);
        Assert.Equal(1.25, Food("citizens"), 2);
    }

    /// <summary>DD-046 (Anno): residents of higher tiers count toward unlocks of lower tiers, not the other way round.</summary>
    [Fact]
    public void Unlocks_CountHigherTiers_NotLowerOnes()
    {
        var sim = Eco.WithRoads();
        var gunsmith = sim.Content.GetBuilding("gunsmith"); // 400 merchants
        var ironMine = sim.Content.GetBuilding("iron_mine"); // 120 settlers
        var house = Eco.Force(sim, "citizen_residence", Eco.LeftResidences[0]);
        house.Residence!.Residents = 500;
        Assert.True(ConstructionRules.IsUnlocked(sim, 1, ironMine));
        Assert.False(ConstructionRules.IsUnlocked(sim, 1, gunsmith));
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.Validate(1, new PlaceBuildingCommand("gunsmith", Eco.LeftResidences[2])).Reason);

        house.Residence.TierId = "aristocrats";
        house.Residence.Residents = 399;
        Assert.False(ConstructionRules.IsUnlocked(sim, 1, gunsmith));
        house.Residence.Residents = 400;
        Assert.True(ConstructionRules.IsUnlocked(sim, 1, gunsmith));
        Assert.Equal(400, ConstructionRules.PlayerResidentsAtOrAbove(sim, 1, "settlers"));
        Assert.Equal(400, ConstructionRules.PlayerResidentsAtOrAbove(sim, 1, "merchants"));
        Assert.Equal(400, ConstructionRules.PlayerResidentsAtOrAbove(sim, 1, "pioneers"));

        // Exactly at the Anno threshold: 15 settlers unlock the stonemason, 14 do not.
        house.Residence.TierId = "settlers";
        house.Residence.Residents = 14;
        Assert.False(ConstructionRules.IsUnlocked(sim, 1, sim.Content.GetBuilding("stonemason")));
        house.Residence.Residents = 15;
        Assert.True(ConstructionRules.IsUnlocked(sim, 1, sim.Content.GetBuilding("stonemason")));
    }

    [Fact]
    public void SaveContinuation_WithMerchantAndAristocratResidences()
    {
        var (sim, r) = Setup("citizen_residence");
        NextInterval(sim);
        Eco.Ok(sim, new UpgradeResidenceCommand(r.Id));
        var aristocrats = Eco.Force(sim, "aristocrat_residence", Eco.LeftResidences[1]);
        Eco.RunSeconds(sim, 90);

        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal("merchants", loaded.State.Buildings[r.Id].Residence!.TierId);
        Assert.Equal("aristocrats", loaded.State.Buildings[aristocrats.Id].Residence!.TierId);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Eco.RunSeconds(sim, 300);
        Eco.RunSeconds(loaded, 300);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(loaded.State.Buildings[r.Id].Residence!.Residents > 15);
    }
}
