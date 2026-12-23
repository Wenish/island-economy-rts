using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Natives;

/// <summary>DD-083 village economy (WP-4): goods only from staffed workshops on real resources, consumption of
/// cloth/alcohol, slow growth to maxHuts without trade, clearly faster growth when supplied, determinism.</summary>
public class NativeVillageTests
{
    private const string MapId = "proc_isles_g6_rand_ns_2_5_a_tl";
    private const int LongRunMinutes = 75;
    private static readonly string[] Luxuries = ["cloth", "alcohol"];

    private static GameSimulation NewSim()
    {
        var config = MatchConfigs.QuickPlay("Tester", 42).Calm();
        config.NativeMode = NativeMode.Normal;
        config.MapId = MapId;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static GameSimulation Copy(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static SettlementState Village(GameSimulation sim, NativeTribeState tribe) => NativeVillageRules.Village(sim.State, tribe)!;

    private static int CompletedHuts(GameSimulation sim, NativeTribeState tribe) =>
        NativeVillageRules.Huts(sim.State, Village(sim, tribe)).Count();

    private sealed record LongRun(GameSimulation Sim, int MaxHutsMinute, Dictionary<string, int> Supplied, bool Walked, bool LuxuryConsumed);

    private static readonly Lazy<LongRun> WithoutTrade = new(() => Run(supply: false));
    private static readonly Lazy<LongRun> WithSupply = new(() => Run(supply: true));

    /// <summary>Runs the village for <see cref="LongRunMinutes"/>; with <paramref name="supply"/> every minute the
    /// barter demand of cloth and alcohol is put into the stock (what WP-5 barter will deliver).</summary>
    private static LongRun Run(bool supply)
    {
        var sim = NewSim();
        var tribe = sim.State.NativeTribes[0];
        var maxHuts = sim.Content.Natives.Village.MaxHuts;
        var supplied = Luxuries.ToDictionary(g => g, _ => 0);
        var maxMinute = -1;
        var walked = false;
        var consumed = false;
        for (var minute = 1; minute <= LongRunMinutes; minute++)
        {
            if (supply)
                foreach (var good in Luxuries)
                {
                    var demand = NativeVillageRules.Demand(sim, tribe, good);
                    ConstructionRules.AddToInventory(Village(sim, tribe), good, demand);
                    supplied[good] += demand;
                }
            sim.RunTicks(SimConstants.TicksPerMinute);
            var village = Village(sim, tribe);
            walked |= sim.State.Buildings.Values.Any(b => b.SettlementId == village.Id && b.HarvestPath is { Count: > 0 });
            consumed |= NativeVillageRules.Huts(sim.State, village).Any(h => Luxuries.All(g => h.Residence!.NeedSatisfaction.GetValueOrDefault(g) > 0));
            if (maxMinute < 0 && CompletedHuts(sim, tribe) >= maxHuts) maxMinute = minute;
        }
        return new LongRun(sim, maxMinute, supplied, walked, consumed);
    }

    [Fact]
    public void WithoutTrade_VillageGrowsSlowlyToMaxHuts_OnItsOwnGoods()
    {
        var run = WithoutTrade.Value;
        var sim = run.Sim;
        var tribe = sim.State.NativeTribes[0];
        Assert.InRange(run.MaxHutsMinute, 30, LongRunMinutes);
        Assert.Equal(sim.Content.Natives.Village.MaxHuts, CompletedHuts(sim, tribe));
        Assert.True(run.Walked, "village workers should walk to forest, coast and fields");
        Assert.True(run.LuxuryConsumed, "huts should get own cloth and alcohol");
        foreach (var good in Luxuries)
            Assert.True(NativeVillageRules.ProductionPerMinute(sim, tribe, good) > 0, $"village should make its own {good}");
        // Without trade own production covers only part of the luxury need: barter demand stays open.
        Assert.True(NativeVillageRules.Demand(sim, tribe, "cloth") > 0);
        Assert.True(NativeVillageRules.LuxurySupply(sim, tribe) < 0.5);
    }

    [Fact]
    public void SuppliedLuxuries_AreConsumed_AndGrowTheVillageClearlyFaster()
    {
        var slow = WithoutTrade.Value;
        var fast = WithSupply.Value;
        Assert.InRange(fast.MaxHutsMinute, 1, slow.MaxHutsMinute - 10);
        var sim = fast.Sim;
        var village = Village(sim, sim.State.NativeTribes[0]);
        foreach (var good in Luxuries)
        {
            // Everything delivered plus own production, minus what is left: the residents used it up.
            Assert.True(fast.Supplied[good] > 0);
            Assert.True(ConstructionRules.Available(village, good) < fast.Supplied[good], $"supplied {good} should be consumed");
        }
    }

    [Fact]
    public void LongRun_HarvestOnlyOnRealResources_AndFieldsPlantedByWorkers()
    {
        var sim = WithoutTrade.Value.Sim;
        var tribe = sim.State.NativeTribes[0];
        var fields = sim.State.Vegetation.Where(kv => kv.Value.OwnerId == tribe.Id && kv.Value.Crop is not null).ToList();
        Assert.NotEmpty(fields);
        foreach (var (idx, veg) in fields)
            Assert.True(sim.Map.IslandHasFertility(sim.Map.PosOf(idx), sim.Content.FindCrop(veg.Crop!)!.Fertility));
        var village = Village(sim, tribe);
        foreach (var b in sim.State.Buildings.Values.Where(b => b.SettlementId == village.Id))
            Assert.Equal(sim.Content.GetBuilding(b.DefId).Harvest is not null, b.AutoPlant);
        // Food is secured: a fisher or hunter per listed food entry (an alternative stands in for a missing site).
        var food = sim.State.Buildings.Values.Count(b => b.SettlementId == village.Id && b.DefId is "native_fisher" or "native_hunting_hut");
        Assert.True(food >= 2, $"food producers: {food}");
    }

    [Fact]
    public void FieldsNeedTheCropsFertility()
    {
        var sim = NewSim();
        var tribe = sim.State.NativeTribes[0];
        var offer = sim.Content.Natives.Offers.Single(o => o.Resource == tribe.OfferResource);
        var crop = sim.Content.GetBuilding(offer.FieldBuildingId).Harvest!.Crop!;
        var fertility = sim.Content.FindCrop(crop)!.Fertility;
        var plantable = 0;
        for (var idx = 0; idx < sim.Map.Width * sim.Map.Height; idx += 3)
        {
            var tile = sim.Map.PosOf(idx);
            if (!HarvestRules.CanPlantField(sim, tile, crop)) continue;
            Assert.True(sim.Map.IslandHasFertility(tile, fertility));
            plantable++;
        }
        Assert.True(plantable > 0);
    }

    [Fact]
    public void WithoutWorkers_TheVillageProducesNothing()
    {
        var sim = NewSim();
        sim.RunTicks(2 * SimConstants.TicksPerMinute);
        var tribe = sim.State.NativeTribes[0];
        var village = Village(sim, tribe);
        var produced = sim.Content.Buildings.Where(d => d.FactionOnly == "natives" && d.Recipe is not null)
            .SelectMany(d => d.Recipe!.Outputs).Select(o => o.Resource).ToHashSet();
        // No residents and no food (so none move in); food taken out is still counted as made.
        var foodTaken = 0;
        void EmptyHuts()
        {
            foreach (var hut in NativeVillageRules.Huts(sim.State, village)) hut.Residence!.Residents = 0;
            var food = ConstructionRules.Available(village, "food");
            ConstructionRules.RemoveFromInventory(village, "food", food);
            foodTaken += food;
        }
        int Goods() => foodTaken + produced.Sum(g => ConstructionRules.Available(village, g))
            + sim.State.Buildings.Values.Where(b => b.SettlementId == village.Id).Sum(b => b.OutputStorage.Where(kv => produced.Contains(kv.Key)).Sum(kv => kv.Value))
            + sim.State.Carts.Values.Where(c => c.OwnerId == tribe.Id).Sum(c => c.CargoResource is { } r && produced.Contains(r) ? c.CargoAmount : 0);
        // Trips already under way finish first; then nothing new may appear.
        for (var t = 0; t < SimConstants.TicksPerMinute; t++) { EmptyHuts(); sim.RunTicks(1); }
        var before = Goods();
        for (var t = 0; t < 3 * SimConstants.TicksPerMinute; t++) { EmptyHuts(); sim.RunTicks(1); }
        Assert.Equal(0, tribe.Workforce);
        Assert.True(Goods() <= before, $"goods rose from {before} to {Goods()} without workers");
        foreach (var b in sim.State.Buildings.Values.Where(b => b.SettlementId == village.Id && b.Construction == ConstructionState.Completed))
            if (sim.Content.GetBuilding(b.DefId).Workers > 0)
                Assert.Equal(b.Enabled ? ProductionStatus.NoWorkers : ProductionStatus.Disabled, b.Status);
    }

    [Fact]
    public void Demand_IsTheConsumptionGapOverTheHorizon_AndSupplyingItCoversTheNeed()
    {
        var sim = Copy(WithoutTrade.Value.Sim);
        var tribe = sim.State.NativeTribes[0];
        var village = Village(sim, tribe);
        Assert.Equal(0, NativeVillageRules.Demand(sim, tribe, "wood"));
        var minutes = sim.Content.Natives.Growth.DemandHorizonSeconds / 60.0;
        foreach (var good in Luxuries)
        {
            var gap = (NativeVillageRules.ConsumptionPerMinute(sim, tribe, good) - NativeVillageRules.ProductionPerMinute(sim, tribe, good)) * minutes
                - ConstructionRules.Available(village, good);
            var expected = Math.Clamp((int)Math.Floor(gap + 1e-9), 0, village.Capacity - ConstructionRules.Available(village, good));
            Assert.Equal(expected, NativeVillageRules.Demand(sim, tribe, good));
            ConstructionRules.AddToInventory(village, good, expected);
            Assert.Equal(0, NativeVillageRules.Demand(sim, tribe, good));
            // Demand rounds down to whole tons: at most one ton of the horizon's need stays open.
            var need = NativeVillageRules.ConsumptionPerMinute(sim, tribe, good) * minutes;
            Assert.True(NativeVillageRules.Coverage(sim, tribe, good) >= 1 - 1 / need - 1e-9);
        }
        Assert.True(NativeVillageRules.LuxurySupply(sim, tribe) > 0.8);
    }

    [Fact]
    public void Village_IsDeterministic_AndContinuesFromASave()
    {
        var a = NewSim();
        var b = NewSim();
        a.RunTicks(15 * SimConstants.TicksPerMinute);
        b.RunTicks(15 * SimConstants.TicksPerMinute);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(a.State), SaveGameSerializer.SerializeStateJson(b.State));
        var loaded = Copy(a);
        a.RunTicks(10 * SimConstants.TicksPerMinute);
        loaded.RunTicks(10 * SimConstants.TicksPerMinute);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(a.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        var tribe = a.State.NativeTribes[0];
        Assert.True(CompletedHuts(a, tribe) > a.Content.Natives.Village.StartHuts);
    }
}
