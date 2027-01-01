using System.Diagnostics;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests;

/// <summary>DD-130: the building suggestions of the beginner guide work and bring their full use.</summary>
public class GuideSitesTests(ITestOutputHelper output)
{
    private const int Player = 1;
    private const string House = AiContentIds.PioneerResidence, Tavern = "tavern", School = "school", FireStation = "fire_station";

    /// <summary>A player who builds exactly on the suggestions.</summary>
    private sealed class Town
    {
        public readonly GameSimulation Sim;
        public readonly ScenarioBuilder Build;
        public readonly GuideSites Sites;
        public readonly SettlementState Home;
        public double SlowestMs;

        public Town(string mapId)
        {
            var config = MatchConfigs.QuickPlay("Tester", 7).Calm();
            config.DevMode = true;
            if (mapId.Length > 0) config.MapId = mapId;
            Sim = MatchFactory.Create(TestUtil.Content, config);
            foreach (var ai in Sim.State.AiStates.Values) ai.Paused = true;
            Build = new ScenarioBuilder(Sim);
            Sites = new GuideSites(() => Sim, Player);
            Home = Found();
            Build.SetTradingPostTier(Home, 3);
        }

        private SettlementState Found()
        {
            var ship = Build.FirstShip(Player);
            var start = Sim.Map.Definition.StartPositions.First(p => p.Index == Sim.State.Players[Player].StartPositionIndex);
            var island = Sim.Map.Islands.ToList().FindIndex(i => i.Id == start.HomeIslandId);
            var (origin, rotation) = FoundingSites.Best(Sim, Player, island, ship, nearShip: false, new PlacementPreview())!.Value;
            var core = Sim.Content.SettlementCoreBuilding.Footprint;
            var nav = WaterNavigation.For(Sim);
            var water = Footprint.FrontTiles(origin, core.Width, core.Height, rotation).First(nav.IsNavigable);
            Build.TeleportShip(ship, water.X + 0.5, water.Y + 0.5);
            Build.Run(Player, new FoundSettlementCommand(ship.Id, origin, rotation));
            return Sim.State.Settlements.Values.First(s => s.OwnerId == Player);
        }

        public IReadOnlyList<SitePlan> Suggest(string defId)
        {
            Build.EnsureCost(Player, Home, Sim.Content.GetBuilding(defId).BuildCost, GuideSites.HouseCount, extraCoins: 3000);
            var clock = Stopwatch.StartNew();
            var sites = Sites.Suggest(defId, Home);
            SlowestMs = Math.Max(SlowestMs, clock.Elapsed.TotalMilliseconds);
            return sites;
        }

        public List<BuildingState> Follow(string defId, bool required = true)
        {
            var sites = Suggest(defId);
            if (required) Assert.True(sites.Count > 0, $"no site for {defId}");
            var built = new List<BuildingState>();
            foreach (var site in sites)
            {
                if (site.Roads.Count > 0) Build.Run(Player, new PlaceRoadCommand(site.Roads));
                if (site.Quays.Count > 0) Build.Run(Player, new PlaceRoadCommand(site.Quays, RoadKind.Quay));
                if (site.Bridges.Count > 0) Build.Run(Player, new PlaceRoadCommand(site.Bridges, RoadKind.Bridge));
                Build.EnsureCost(Player, Home, Sim.Content.GetBuilding(defId).BuildCost, extraCoins: 1000);
                Build.Run(Player, new PlaceBuildingCommand(defId, site.Origin, site.Rotation));
                built.Add(Sim.State.Buildings.Values.Last());
            }
            Build.CompleteConstruction();
            return built;
        }

        public void Houses(int count)
        {
            var have = Own(House).Count();
            while (Own(House).Count() < have + count && Follow(House).Count > 0) { }
        }

        public IEnumerable<BuildingState> Own(string defId) => Sim.State.Buildings.Values.Where(b => b.OwnerId == Player && b.DefId == defId);

        public IEnumerable<BuildingState> Residences => Sim.State.Buildings.Values.Where(b => b.OwnerId == Player && b.Residence is not null);

        public double Share(BuildingState b)
        {
            var def = Sim.Content.GetBuilding(b.DefId);
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var need = def.NaturalResource!;
            return Sim.Grid.CountUsableResource(Sim.Content.FindNaturalResource(need.Resource)!, b.Origin, w, h, need.Radius, b.Id) / need.MinTiles;
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("proc_isles_g7_fair_ns_2_11_a_shj")]
    [InlineData("proc_isles_g7_fair_ns_2_3333_a_mm")]
    [InlineData("proc_isles_g7_rand_ns_2_222_a_tl")]
    [InlineData("proc_isles_g7_rand_ns_4_7_a_lh")]
    public void ATownBuiltOnTheSuggestionsWorks(string mapId)
    {
        var town = new Town(mapId);
        town.Follow(AiContentIds.Forester);
        town.Follow(AiContentIds.Fisherman);
        town.Follow(AiContentIds.Marketplace);
        town.Houses(10);
        var farms = town.Follow(AiContentIds.SheepFarm).Concat(town.Follow(AiContentIds.SheepFarm)).ToList();
        town.Follow(AiContentIds.Weaver);
        town.Follow(AiContentIds.Chapel);
        town.Build.FillResidences(town.Home);
        town.Build.UpgradeResidences(Player, town.Home, 8);
        town.Build.FillResidences(town.Home);
        town.Follow(FireStation);
        if (town.Follow(AiContentIds.Quarry, required: false).Count > 0) Assert.NotEmpty(town.Follow(AiContentIds.Stonemason));
        town.Follow(AiContentIds.Fisherman);
        town.Follow(AiContentIds.Forester);
        town.Follow(AiContentIds.Marketplace);
        town.Houses(12);
        town.Build.FillResidences(town.Home);
        town.Build.UpgradeResidences(Player, town.Home, 100);
        town.Build.FillResidences(town.Home);
        town.Follow(Tavern);
        town.Follow(School);

        output.WriteLine($"slowest {town.SlowestMs:0.0} ms, free land {SettlementPlanner.For(town.Sim).FreeLand(town.Home)}, houses {town.Residences.Count()}");
        foreach (var b in town.Sim.State.Buildings.Values.Where(b => b.OwnerId == Player))
        {
            var def = town.Sim.Content.GetBuilding(b.DefId);
            if (def.NaturalResource is not null) output.WriteLine($"{b.DefId} {b.Origin} share {town.Share(b):0.00}");
            if (def.Harvest is not null) output.WriteLine($"{b.DefId} {b.Origin} plants {HarvestRules.CountTargets(town.Sim, Player, def, b.Origin, b.Rotation, false)}");
            if (def.ServiceId is not null) output.WriteLine($"{b.DefId} {b.Origin} serves {town.Residences.Count(r => PopulationRules.IsCovered(town.Sim, r, def.ServiceId))}");
        }

        Assert.Empty(town.Sites.Unconnected(town.Home));
        Assert.All(town.Residences, r => Assert.True(PopulationRules.IsGoodsSupplied(town.Sim, r)));
        // One house gets every service, so it can become a Citizen house.
        Assert.Contains(town.Residences, r => new[] { AiContentIds.Chapel, Tavern, School }.All(s => PopulationRules.IsCovered(town.Sim, r, s)));
        // On a narrow island the way to more land may cost a farm a little of its pasture.
        Assert.All(farms, f => Assert.True(town.Share(f) >= 0.8, $"{f.DefId} at {town.Share(f):0.00}"));
        Assert.True(town.SlowestMs < 500, $"a suggestion took {town.SlowestMs:0} ms");
    }

    /// <summary>The guide remembers what fits. It must notice a new quarry, and the quick check before the walk to it must not lose a site.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("proc_isles_g7_fair_rc_2_914_a_th")]
    [InlineData("proc_isles_g7_fair_rc_2_470_a_sm")]
    [InlineData("proc_isles_g7_fair_fc_2_2838_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_2542_a_ts")]
    [InlineData("proc_isles_g7_fair_ns_2_3333_a_mm")]
    [InlineData("proc_isles_g7_rand_ns_2_222_a_tl")]
    public void AMasonFitsOnlyOnceAQuarryStands(string mapId)
    {
        var town = new Town(mapId);
        var (sim, planner) = (town.Sim, SettlementPlanner.For(town.Sim));
        var mason = sim.Content.GetBuilding(AiContentIds.Stonemason);
        Assert.False(planner.HasFreeQuarry(Player, town.Home));
        Assert.False(town.Sites.HasSite(mason.Id, town.Home));

        // Settlers unlock the quarry.
        town.Follow(AiContentIds.Fisherman);
        town.Follow(AiContentIds.Marketplace);
        town.Houses(10);
        town.Build.FillResidences(town.Home);
        town.Build.UpgradeResidences(Player, town.Home, 8);
        town.Build.FillResidences(town.Home);
        for (var i = 0; i < 4 && town.Follow(AiContentIds.Quarry, required: false).Count == 0; i++) town.Follow(AiContentIds.Marketplace);
        var quarry = Assert.Single(town.Own(AiContentIds.Quarry));
        Assert.True(planner.HasFreeQuarry(Player, town.Home));
        Assert.True(town.Sites.HasSite(mason.Id, town.Home));

        var (w, h) = Footprint.RotatedSize(sim.Content.GetBuilding(quarry.DefId).Footprint.Width, sim.Content.GetBuilding(quarry.DefId).Footprint.Height, quarry.Rotation);
        var (mw, mh) = (mason.Footprint.Width, mason.Footprint.Height);
        var reached = 0;
        for (var y = -25; y < 25; y++)
        for (var x = -25; x < 25; x++)
        {
            var at = quarry.Origin.Offset(x, y);
            if (!sim.Map.InBounds(at) || QuarryRules.FindQuarry(sim, Player, mason, at, 0) is null) continue;
            reached++;
            var gap = Math.Max(Math.Max(-(x + mw - 1), x - (w - 1)), Math.Max(-(y + mh - 1), y - (h - 1)));
            Assert.True(gap <= mason.QuarryRange + 2, $"a mason {gap} tiles away reaches the quarry");
        }
        Assert.True(reached > 0);
    }

    [Fact]
    public void ABuildingWithoutARoadGetsOne()
    {
        var town = new Town("");
        var site = Assert.Single(town.Suggest(AiContentIds.Forester));
        Assert.Null(town.Sites.Road(town.Home));
        town.Build.Run(Player, new PlaceBuildingCommand(site.BuildingId, site.Origin, site.Rotation));
        town.Sim.Grid.UpdateConnectivityFlags();
        var road = town.Sites.Road(town.Home);
        if (site.Roads.Count == 0) Assert.Null(road);
        else
        {
            Assert.NotNull(road);
            Assert.Equal(site.Roads.Count, road.Roads.Count);
            town.Build.Run(Player, new PlaceRoadCommand(road.Roads));
            town.Sim.Grid.UpdateConnectivityFlags();
            Assert.Null(town.Sites.Road(town.Home));
        }
    }

    [Fact]
    public void HousesComeInGroupsThePlayerCanPay()
    {
        var town = new Town("");
        town.Follow(AiContentIds.Marketplace);
        var sites = town.Suggest(House);
        Assert.Equal(GuideSites.HouseCount, sites.Count);
        Assert.Equal(sites.Count, sites.Select(s => s.Origin).Distinct().Count());
        Assert.Equal(sites.Sum(s => s.Roads.Count), sites.SelectMany(s => s.Roads).Distinct().Count());

        ScenarioBuilder.SetTreasury(town.Sim, Player, town.Sim.Content.GetBuilding(House).BuildCost.Coins * 2 + 5);
        Assert.InRange(town.Sites.Suggest(House, town.Home).Count, 0, 2);
        ScenarioBuilder.SetTreasury(town.Sim, Player, 0);
        Assert.Empty(town.Sites.Suggest(House, town.Home));
        Assert.Empty(town.Sites.Suggest(School, town.Home)); // locked
    }

    [Fact]
    public void ASiteThatNoRoadCanReachIsKnown()
    {
        var town = new Town("");
        var def = town.Sim.Content.GetBuilding(House);
        var free = SettlementPlanner.For(town.Sim).BlockSlots(town.Home, 2, 2);
        Assert.Contains(free, o => town.Sites.CanReach(town.Home, def, o, 0));
        // A house enclosed by others has no way out.
        var inner = free.First(o => town.Sites.CanReach(town.Home, def, o, 0) && new[] { (-2, 0), (2, 0), (0, -2), (0, 2) }.All(d =>
            PlacementCheck.CheckBuilding(town.Sim, Player, House, o.Offset(d.Item1, d.Item2), 0, new PlacementPreview())));
        foreach (var (dx, dy) in new[] { (-2, 0), (2, 0), (0, -2), (0, 2) })
        {
            town.Build.EnsureCost(Player, town.Home, def.BuildCost);
            town.Build.Run(Player, new PlaceBuildingCommand(House, inner.Offset(dx, dy)));
        }
        Assert.False(town.Sites.CanReach(town.Home, def, inner, 0));
    }
}
