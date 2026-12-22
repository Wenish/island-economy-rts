using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Natives;

/// <summary>DD-083: tribe count, deterministic village placement and the start village.</summary>
public class NativePlacementTests
{
    private const string MidMap = "proc_isles_g5_rand_ns_2_5_a_tl";
    private const string BigMap = "proc_isles_g5_rand_ns_10_1_80_lh";

    private static ContentDatabase Db => TestUtil.Content;

    private static GameSimulation NewMatch(NativeMode mode = NativeMode.Normal, string mapId = MidMap, ulong seed = 42)
    {
        var config = MatchConfigs.QuickPlay("Tester", seed).Calm();
        config.NativeMode = mode;
        config.MapId = mapId;
        var sim = GameSimulation.CreateNew(Db, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static SettlementState Village(GameSimulation sim, NativeTribeState tribe) => sim.State.Settlements[tribe.SettlementId];

    private static List<BuildingState> Buildings(GameSimulation sim, NativeTribeState tribe) =>
        sim.State.Buildings.Values.Where(b => b.OwnerId == tribe.Id).OrderBy(b => b.Id).ToList();

    [Theory]
    [InlineData(NativeMode.Off, 7, 0)]
    [InlineData(NativeMode.Normal, 0, 0)]
    [InlineData(NativeMode.Normal, 1, 1)] // "min 1" wins over "at most half" for a single candidate
    [InlineData(NativeMode.Normal, 3, 1)]
    [InlineData(NativeMode.Normal, 14, 2)]
    [InlineData(NativeMode.Normal, 70, 10)]
    [InlineData(NativeMode.Few, 70, 5)]
    [InlineData(NativeMode.Many, 70, 17)]
    [InlineData(NativeMode.Many, 6, 1)]
    [InlineData(NativeMode.Many, 8, 2)]
    [InlineData(NativeMode.Many, 1000, SimConstants.MaxNativeTribes)]
    public void TribeCount_ScalesWithCandidates(NativeMode mode, int candidates, int expected) =>
        Assert.Equal(expected, NativePlacementRules.TribeCount(Db.Natives.Count, mode, candidates));

    [Fact]
    public void TribeCount_NeverAboveHalfTheCandidates()
    {
        var count = Db.Natives.Count with { ManyDivisor = 1 };
        Assert.Equal(5, NativePlacementRules.TribeCount(count, NativeMode.Many, 10));
    }

    [Fact]
    public void TribeName_RepeatsWithNumber()
    {
        var names = Db.Natives.TribeNames;
        Assert.Equal(names[0], NativePlacementRules.TribeName(Db.Natives, 0));
        Assert.Equal($"{names[1]} 2", NativePlacementRules.TribeName(Db.Natives, names.Count + 1));
    }

    [Fact]
    public void Off_PlacesNoTribes()
    {
        var sim = NewMatch(NativeMode.Off, BigMap);
        Assert.Empty(sim.State.NativeTribes);
        Assert.DoesNotContain(sim.State.Settlements.Values, s => SimConstants.IsNative(s.OwnerId));
        Assert.DoesNotContain(sim.State.Buildings.Values, b => SimConstants.IsNative(b.OwnerId));
        Assert.DoesNotContain(sim.State.Units.Values, u => SimConstants.IsNative(u.OwnerId));
    }

    [Fact]
    public void Count_ScalesWithMapSize()
    {
        var mid = NewMatch(mapId: MidMap);
        var big = NewMatch(mapId: BigMap);
        Assert.Single(mid.State.NativeTribes);
        Assert.Equal(NativePlacementRules.TribeCount(Db.Natives.Count, NativeMode.Normal, NativePlacementRules.CandidateIslands(big).Count),
            big.State.NativeTribes.Count);
        Assert.True(big.State.NativeTribes.Count > mid.State.NativeTribes.Count);
        Assert.True(NewMatch(NativeMode.Many, BigMap).State.NativeTribes.Count > big.State.NativeTribes.Count);
        Assert.True(NewMatch(NativeMode.Few, BigMap).State.NativeTribes.Count < big.State.NativeTribes.Count);
    }

    [Fact]
    public void Placement_IsDeterministic()
    {
        string Layout(GameSimulation sim) => string.Join(";", sim.State.NativeTribes.Select(t =>
            $"{t.Id}:{t.IslandId}:{t.OfferResource}:{t.Coastal}:" + string.Join(",", Buildings(sim, t).Select(b => $"{b.DefId}@{b.Origin.X},{b.Origin.Y}/{b.Rotation}"))));
        var a = NewMatch(mapId: BigMap);
        var b = NewMatch(mapId: BigMap);
        Assert.NotEmpty(a.State.NativeTribes);
        Assert.Equal(Layout(a), Layout(b));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(a.State), SaveGameSerializer.SerializeStateJson(b.State));
    }

    [Fact]
    public void Villages_OnlyOnCandidateIslandsWithTheirFertility()
    {
        var sim = NewMatch(NativeMode.Many, BigMap);
        var map = sim.Map;
        var starts = map.Definition.StartPositions.Select(p => p.HomeIslandId).ToHashSet();
        var traders = map.Definition.Traders.Select(t => t.IslandId).OfType<string>().ToHashSet();
        var candidates = NativePlacementRules.CandidateIslands(sim).Select(i => map.Islands[i].Id).ToHashSet();
        Assert.Equal(sim.State.NativeTribes.Count, sim.State.NativeTribes.Select(t => t.IslandId).Distinct().Count());
        for (var i = 0; i < sim.State.NativeTribes.Count; i++)
        {
            var tribe = sim.State.NativeTribes[i];
            Assert.Equal(SimConstants.NativeOwnerId(i), tribe.Id);
            Assert.Contains(tribe.IslandId, candidates);
            Assert.DoesNotContain(tribe.IslandId, starts);
            Assert.DoesNotContain(tribe.IslandId, traders);
            var island = map.GetIsland(tribe.IslandId)!;
            Assert.True(island.Settleable);
            var offer = Db.Natives.Offers.First(o => island.Fertilities.Contains(o.Fertility));
            Assert.Equal(offer.Resource, tribe.OfferResource);
        }
    }

    [Fact]
    public void StartVillage_HasChiefHutHutsWorkshopsStockAndWarriors()
    {
        var sim = NewMatch(mapId: BigMap);
        var v = Db.Natives.Village;
        foreach (var tribe in sim.State.NativeTribes)
        {
            var village = Village(sim, tribe);
            Assert.Equal((tribe.Id, tribe.IslandId, tribe.Name), (village.OwnerId, village.IslandId, village.Name));
            Assert.Equal(v.StorageCapacity, village.Capacity);
            Assert.Equal(tribe.ChiefHutBuildingId, village.TradingPostBuildingId);
            var buildings = Buildings(sim, tribe);
            Assert.All(buildings, b => Assert.Equal(ConstructionState.Completed, b.Construction));
            Assert.All(buildings, b => Assert.Equal(village.Id, b.SettlementId));
            Assert.Equal(v.ChiefHutBuildingId, sim.State.Buildings[tribe.ChiefHutBuildingId].DefId);

            var huts = buildings.Where(b => b.DefId == v.HutBuildingId).ToList();
            Assert.Equal(v.StartHuts, huts.Count);
            Assert.All(huts, h => Assert.Equal(4, h.Residence!.Residents));
            Assert.Equal(huts.Sum(h => h.Residence!.Residents), tribe.Workforce);

            var offer = Db.Natives.Offers.First(o => o.Resource == tribe.OfferResource);
            Assert.Contains(buildings, b => b.DefId == offer.FieldBuildingId);
            if (offer.ProcessorBuildingId is { } processor) Assert.Contains(buildings, b => b.DefId == processor);
            Assert.Contains(buildings, b => b.DefId is "native_fisher" or "native_hunting_hut");
            Assert.Contains(buildings, b => b.DefId == "native_wood_gatherer");

            foreach (var g in v.StartStock) Assert.Equal(g.Amount, village.GetAmount(g.Resource));
            Assert.Equal(Db.Natives.Warriors.Start, sim.State.Units.Values.Count(u => u.OwnerId == tribe.Id && u.DefId == Db.Natives.Warriors.UnitId));
        }
    }

    [Fact]
    public void StartVillage_WorkshopsAreConnectedByFootpaths()
    {
        var sim = NewMatch(mapId: BigMap);
        foreach (var tribe in sim.State.NativeTribes)
        {
            Assert.Contains(sim.State.Roads.Values, r => r.OwnerId == tribe.Id && r.SettlementId == tribe.SettlementId);
            foreach (var b in Buildings(sim, tribe))
            {
                var def = Db.GetBuilding(b.DefId);
                if (!def.RequiresRoad) continue;
                Assert.True(sim.Grid.IsFootprintConnected(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation, tribe.Id), $"{tribe.Name} {b.DefId}");
            }
        }
    }

    [Fact]
    public void ChiefHut_StandsNearTheCoast()
    {
        var sim = NewMatch(NativeMode.Many, BigMap);
        var maxCoast = Db.Natives.Site.MaxCoastDistance;
        foreach (var tribe in sim.State.NativeTribes)
        {
            var hut = sim.State.Buildings[tribe.ChiefHutBuildingId];
            var near = false;
            for (var y = hut.Origin.Y - maxCoast; y < hut.Origin.Y + 3 + maxCoast && !near; y++)
            for (var x = hut.Origin.X - maxCoast; x < hut.Origin.X + 3 + maxCoast && !near; x++)
                near = !sim.Map.InBounds(x, y) || sim.Map.IsWater(new TilePos(x, y));
            Assert.True(near, tribe.Name);
        }
    }

    [Fact]
    public void Territory_BlocksPlayerBuilding()
    {
        var sim = NewMatch();
        var tribe = Assert.Single(sim.State.NativeTribes);
        var def = Db.Buildings.First(b => b.Placeable && b.FactionOnly is null && b.Footprint is { Width: 1, Height: 1 }
            && !b.RequiresCoast && !b.IsMountainSite && !b.RequiresRiver);
        var preview = new PlacementPreview();
        var blocked = 0;
        for (var idx = 0; idx < sim.Map.TileCount; idx++)
        {
            if (sim.State.TerritorySettlement[idx] != tribe.SettlementId || !sim.Grid.IsFree(idx)) continue;
            var tile = sim.Map.PosOf(idx);
            if (sim.Map.GetTerrain(idx) is not (TerrainType.Grass or TerrainType.Forest)) continue;
            Assert.False(PlacementCheck.CheckBuilding(sim, 1, def.Id, tile, 0, preview));
            Assert.Equal(CommandRejectReason.NotInTerritory, preview.PrimaryReason);
            Assert.Equal(PlacementTileStatus.ForeignTerritory, preview.Tiles[0].Status);
            blocked++;
        }
        Assert.True(blocked > 10);
    }

    [Fact]
    public void Diplomacy_TribesAreHostileOnlyToPlayersAtWarWithThem()
    {
        var sim = NewMatch(mapId: BigMap);
        var (a, b) = (sim.State.NativeTribes[0], sim.State.NativeTribes[1]);
        Assert.False(DiplomacyRules.AreHostile(sim, 1, a.Id));
        Assert.False(DiplomacyRules.AreHostile(sim, a.Id, b.Id));
        Assert.False(DiplomacyRules.AreHostile(sim, -1, a.Id));
        Assert.False(DiplomacyRules.CanTrade(sim, 1, a.Id));

        a.Relation(1).AtWar = true;
        Assert.True(DiplomacyRules.AreHostile(sim, 1, a.Id));
        Assert.True(DiplomacyRules.AreHostile(sim, a.Id, 1));
        Assert.False(DiplomacyRules.AreHostile(sim, 1, b.Id));
        Assert.False(DiplomacyRules.AreHostile(sim, 2, a.Id));
    }

    [Fact]
    public void Save_RoundTripAndContinuation()
    {
        var sim = NewMatch(mapId: BigMap);
        var tribes = sim.State.NativeTribes.Count;
        sim.RunTicks(20);
        var copy = GameSimulation.FromState(Db, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(tribes, copy.State.NativeTribes.Count);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(copy.State));
        sim.RunTicks(200);
        copy.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(copy.State));
    }

    [Fact]
    public void DevScenarios_HaveNoNatives()
    {
        var sim = ScenarioCatalog.Build(Db, "maritime");
        Assert.Equal(NativeMode.Off, sim.State.Match.NativeMode);
        Assert.Empty(sim.State.NativeTribes);
    }
}
