using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-047: a residence whose entry requirements (the requiredForUpgrade needs of the tier below) stay unmet
/// longer than the tier's downgradeToleranceSeconds drops one tier in place; short gaps reset the timer.</summary>
public class DowngradeTests
{
    private static readonly TilePos Tavern = new(52, 42);
    private static readonly TilePos School = new(53, 44);
    private static readonly TilePos Church = new(51, 46);
    private static readonly TilePos PublicBath = new(51, 49);
    private static readonly TilePos College = new(52, 52);
    private static readonly TilePos Theatre = new(56, 32);

    private static readonly string[] Goods = ["food", "cloth", "alcohol", "spices", "tobacco_products", "cocoa", "clothes", "jewelry"];

    private static void NextInterval(GameSimulation sim)
    {
        do sim.Tick(); while (sim.State.Tick % SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds) != 0);
    }

    private static void Intervals(GameSimulation sim, int count)
    {
        for (var i = 0; i < count; i++) NextInterval(sim);
    }

    private static int IntervalTicks(GameSimulation sim) => SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds);

    /// <summary>Full residence covered by every service and every consumer good in stock (except <paramref name="missing"/>).</summary>
    private static (GameSimulation Sim, BuildingState Residence) Setup(string residence, params string[] missing)
    {
        var sim = Eco.WithRoads();
        var r = Eco.Force(sim, residence, Eco.LeftResidences[0]);
        foreach (var (id, at) in new[] { ("marketplace", Eco.Marketplace), ("chapel", Eco.Chapel), ("tavern", Tavern), ("school", School),
                     ("church", Church), ("public_bath", PublicBath), ("college", College), ("theatre", Theatre) })
            if (!missing.Any(sim.Content.GetBuilding(id).ProvidesService)) Eco.Force(sim, id, at);
        r.Residence!.Residents = r.Residence.MaxResidents;
        var inv = Sites.Settlement(sim).Inventory;
        foreach (var good in Goods) inv[good] = missing.Contains(good) ? 0 : 50;
        sim.State.Players[1].Treasury = 10_000;
        return (sim, r);
    }

    private static void SetStock(GameSimulation sim, string good, int amount) => Sites.Settlement(sim).Inventory[good] = amount;

    [Fact]
    public void Tolerance_IsDataDrivenAndLongerThanPopulationInterval()
    {
        var content = Eco.WithRoads().Content;
        foreach (var id in new[] { "settlers", "citizens", "merchants", "aristocrats" })
            Assert.True(content.GetTier(id).DowngradeToleranceSeconds > content.Balance.PopulationIntervalSeconds, id);
    }

    [Fact]
    public void Citizens_DowngradeToSettlers_AfterTolerance_KeepIdAndClampResidents()
    {
        var (sim, r) = Setup("citizen_residence", "alcohol");
        var id = r.Id;
        var tolerance = sim.Content.GetTier("citizens").DowngradeToleranceSeconds;
        var withinTolerance = (int)(tolerance / sim.Content.Balance.PopulationIntervalSeconds);

        Intervals(sim, withinTolerance);
        Assert.Equal("citizens", r.Residence!.TierId);
        Assert.Equal(withinTolerance * IntervalTicks(sim), r.Residence.UnmetEntryTicks);

        NextInterval(sim);
        Assert.Same(r, sim.State.Buildings[id]);
        Assert.Equal("settler_residence", r.DefId);
        Assert.Equal("settlers", r.Residence.TierId);
        Assert.Equal(6, r.Residence.MaxResidents);
        Assert.Equal(6, r.Residence.Residents);
        Assert.Equal(0, r.Residence.UnmetEntryTicks);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.ResidenceDowngraded && e.EntityId == id && e.Message == "settler_residence");
    }

    [Theory]
    [InlineData("tavern")]
    [InlineData("chapel")]
    [InlineData("school")]
    [InlineData("cloth")]
    public void Citizens_Downgrade_WhenAnyEntryRequirementMissing(string missing)
    {
        var (sim, r) = Setup("citizen_residence", missing);
        Intervals(sim, 4);
        Assert.Equal("settlers", r.Residence!.TierId);
    }

    [Fact]
    public void ShortGap_ResetsTimer_NoDowngrade()
    {
        var (sim, r) = Setup("citizen_residence");
        SetStock(sim, "alcohol", 0);
        Intervals(sim, 3);
        Assert.True(r.Residence!.UnmetEntryTicks > 0);
        SetStock(sim, "alcohol", 50);
        NextInterval(sim);
        Assert.Equal(0, r.Residence.UnmetEntryTicks);
        SetStock(sim, "alcohol", 0);
        Intervals(sim, 3);
        Assert.Equal("citizens", r.Residence.TierId);
    }

    [Fact]
    public void EitherOrEntryRequirement_MetByOneAlternative()
    {
        // Settlers upgrade with spices OR tobacco; citizens consume both, but one of them keeps them citizens.
        var (sim, r) = Setup("citizen_residence", "spices");
        Intervals(sim, 6);
        Assert.Equal("citizens", r.Residence!.TierId);
        Assert.Equal(0, r.Residence.UnmetEntryTicks);

        SetStock(sim, "tobacco_products", 0);
        Intervals(sim, 4);
        Assert.Equal("settlers", r.Residence.TierId);
    }

    [Fact]
    public void Aristocrats_DowngradeToMerchants_WithoutJewelry()
    {
        var (sim, r) = Setup("aristocrat_residence", "jewelry");
        Intervals(sim, 4);
        Assert.Equal("merchant_residence", r.DefId);
        Assert.Equal(25, r.Residence!.Residents);
    }

    [Fact]
    public void Aristocrats_DoNotNeedCloth_ToStay()
    {
        var (sim, r) = Setup("aristocrat_residence", "cloth");
        Intervals(sim, 6);
        Assert.Equal("aristocrats", r.Residence!.TierId);
        Assert.Equal(0, r.Residence.UnmetEntryTicks);
    }

    [Fact]
    public void Pioneers_NeverDowngrade()
    {
        var (sim, r) = Setup("pioneer_residence", "food", "marketplace");
        Intervals(sim, 8);
        Assert.Equal("pioneer_residence", r.DefId);
        Assert.Equal(0, r.Residence!.UnmetEntryTicks);
        Assert.True(r.Residence.Residents >= 1);
    }

    [Fact]
    public void DowngradedResidence_DoesNotAutoUpgradeBackWhileRequirementMissing()
    {
        var (sim, r) = Setup("citizen_residence", "alcohol");
        Sites.Settlement(sim).Inventory["wood"] = 50;
        Sites.Settlement(sim).Inventory["bricks"] = 50;
        Sites.Settlement(sim).Inventory["tools"] = 50;
        Eco.Ok(sim, new SetAutoUpgradeCommand(r.Id, true));
        Intervals(sim, 4);
        Assert.Equal("settlers", r.Residence!.TierId);
        Intervals(sim, 6);
        Assert.Equal("settlers", r.Residence.TierId);
        Assert.DoesNotContain(sim.PendingEvents, e => e.Type == SimEventType.ResidenceUpgraded);
    }

    [Fact]
    public void SaveContinuation_MidTimer_IsDeterministic()
    {
        var (sim, r) = Setup("citizen_residence", "alcohol");
        Intervals(sim, 2);
        Assert.Equal(2 * IntervalTicks(sim), r.Residence!.UnmetEntryTicks);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(r.Residence.UnmetEntryTicks, loaded.State.Buildings[r.Id].Residence!.UnmetEntryTicks);

        Intervals(sim, 2);
        Intervals(loaded, 2);
        Assert.Equal("settlers", loaded.State.Buildings[r.Id].Residence!.TierId);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));

        // Same setup run twice gives the same state.
        var (again, _) = Setup("citizen_residence", "alcohol");
        Intervals(again, 4);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(again.State));
    }
}
