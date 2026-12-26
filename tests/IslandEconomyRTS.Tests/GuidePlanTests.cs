using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests;

/// <summary>DD-132: a suggestion of the beginner guide stays in place until it is built, and the road comes before the next building.</summary>
public class GuidePlanTests
{
    private const int Player = 1;
    private const string House = AiContentIds.PioneerResidence, Forester = AiContentIds.Forester;

    private readonly GameSimulation _sim;
    private readonly ScenarioBuilder _build;
    private readonly SettlementState _home;
    private readonly GuideSites _sites;
    private readonly GuidePlan _plan;
    private int _wanted;

    public GuidePlanTests()
    {
        var config = MatchConfigs.QuickPlay("Tester", 7).Calm();
        config.DevMode = true;
        _sim = MatchFactory.Create(TestUtil.Content, config);
        foreach (var ai in _sim.State.AiStates.Values) ai.Paused = true;
        _build = new ScenarioBuilder(_sim);
        _home = _build.FoundNearShip(Player, _build.FirstShip(Player));
        _build.SetTradingPostTier(_home, 3);
        _sites = new GuideSites(() => _sim, Player);
        _plan = new GuidePlan(() => _sim, Player, _sites);
    }

    private (IReadOnlyList<SitePlan> Sites, GuideRoad? Road) Hold(string defId)
    {
        _build.EnsureCost(Player, _home, _sim.Content.GetBuilding(defId).BuildCost, GuideSites.HouseCount, extraCoins: 2000);
        return _plan.ForBuilding(defId, _home, () => _wanted);
    }

    private BuildingState Place(string defId, TilePos origin, int rotation = 0)
    {
        _build.EnsureCost(Player, _home, _sim.Content.GetBuilding(defId).BuildCost, extraCoins: 2000);
        _build.Run(Player, new PlaceBuildingCommand(defId, origin, rotation));
        _sim.Grid.UpdateConnectivityFlags();
        return _sim.State.Buildings.Values.Last();
    }

    private BuildingState Place(SitePlan site) => Place(site.BuildingId, site.Origin, site.Rotation);

    private void Pave(IEnumerable<TilePos> tiles)
    {
        _build.EnsureCoins(Player, 2000);
        _build.Run(Player, new PlaceRoadCommand(tiles.ToList()));
        _sim.Grid.UpdateConnectivityFlags();
    }

    private static List<TilePos> All(GuideRoad road) => road.Roads.Concat(road.Quays).Concat(road.Bridges).ToList();

    /// <summary>A free place for a forester with a land road of at least <paramref name="length"/> tiles, not where the guide suggests one.</summary>
    private BuildingState FarForester(int length)
    {
        var def = _sim.Content.GetBuilding(Forester);
        var suggested = Hold(Forester).Sites.Select(s => s.Origin).ToHashSet();
        foreach (var origin in SettlementPlanner.For(_sim).BlockSlots(_home, def.Footprint.Width, def.Footprint.Height))
        {
            if (suggested.Contains(origin) || !PlacementCheck.CheckBuilding(_sim, Player, Forester, origin, 0, new PlacementPreview())) continue;
            var b = Place(Forester, origin);
            if (_sites.RoadTo(_home, b) is { Quays.Count: 0, Bridges.Count: 0 } road && road.Roads.Count >= length) return b;
            _build.Run(Player, new DemolishBuildingCommand(b.Id));
        }
        throw new InvalidOperationException("no place far from the roads");
    }

    [Fact]
    public void AfterTheForesterComesItsRoadAndNoSecondForester()
    {
        _wanted = 1;
        var site = Assert.Single(Hold(Forester).Sites);
        Assert.Same(site, Assert.Single(Hold(Forester).Sites));
        var roads = site.Roads.ToList();
        Place(site);
        _wanted = 0;
        var (sites, road) = Hold(Forester);
        Assert.Empty(sites);
        Assert.NotEmpty(roads);
        Assert.Equal(roads, road!.Roads);
        Assert.Equal(roads, _plan.ForRoad(_home)!.Roads); // the road tool shows the same
        Pave(roads);
        (sites, road) = Hold(Forester);
        Assert.Empty(sites);
        Assert.Null(road);

        _plan.Pick();
        Assert.Single(Hold(Forester).Sites);
    }

    [Fact]
    public void TheNextSiteComesWhenTheGuideAsksForOneMore()
    {
        _wanted = 1;
        var first = Assert.Single(Hold(AiContentIds.SheepFarm).Sites);
        Place(first);
        if (first.Roads.Count > 0) Pave(first.Roads);
        var second = Assert.Single(Hold(AiContentIds.SheepFarm).Sites);
        Assert.NotEqual(first.Origin, second.Origin);
    }

    [Fact]
    public void ABuildingInAnotherPlaceGetsTheRoad()
    {
        _wanted = 1;
        var forester = FarForester(4);
        _wanted = 0;
        var (sites, road) = Hold(Forester);
        Assert.Empty(sites);
        Assert.Equal(forester.Id, road!.Building.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HalfARoadLeavesTheOtherHalf(bool fromTheBuilding)
    {
        var forester = FarForester(6);
        var tiles = _plan.ForRoad(_home)!.Roads.ToList();
        var half = tiles.Count / 2;
        var built = fromTheBuilding ? tiles.Skip(half).ToList() : tiles.Take(half).ToList();
        Pave(built);
        Assert.False(forester.IsRoadConnected);
        var rest = tiles.Except(built).ToList();
        Assert.Equal(rest, _plan.ForRoad(_home)!.Roads);

        // Also without the memory (a loaded match) the road goes on from the started one and is no longer than before.
        var fresh = All(_sites.RoadTo(_home, forester)!);
        Assert.Equal(rest.Count, fresh.Count);
        Pave(rest);
        Assert.True(forester.IsRoadConnected);
        Assert.Null(_plan.ForRoad(_home));
    }

    [Fact]
    public void ABlockedRoadFindsAnotherWay()
    {
        var forester = FarForester(6);
        var tiles = _plan.ForRoad(_home)!.Roads.ToList();
        _build.EnsureCost(Player, _home, _sim.Content.GetBuilding(House).BuildCost, extraCoins: 2000);
        var preview = new PlacementPreview();
        // A house on the way, but not the only way out of the forester.
        var blocked = tiles.Skip(1).SkipLast(2).First(t => PlacementCheck.CheckBuilding(_sim, Player, House, t, 0, preview)
            && _sites.CanReach(_home, _sim.Content.GetBuilding(Forester), forester.Origin, forester.Rotation));
        Place(House, blocked);
        var road = _plan.ForRoad(_home);
        Assert.NotNull(road);
        Assert.DoesNotContain(blocked, All(road));
        Assert.All(All(road), t => Assert.Equal(0, _sim.Grid.BuildingAt(t)));
    }

    [Fact]
    public void HousesStayInTheirGroupAndGetTheirRoadBeforeTheNext()
    {
        _wanted = GuideSites.HouseCount;
        var group = Hold(House).Sites.ToList();
        Assert.Equal(GuideSites.HouseCount, group.Count);
        var roads = group.SelectMany(s => s.Roads).ToHashSet();
        Assert.All(group, s => Assert.Empty(s.Quays.Concat(s.Bridges)));
        while (group.Count > 0)
        {
            Place(group[0]);
            group.RemoveAt(0);
            if (group.Count > 0) Assert.Equal(group.Select(s => s.Origin), Hold(House).Sites.Select(s => s.Origin));
        }
        Assert.NotEmpty(roads);
        var (sites, road) = Hold(House);
        Assert.Empty(sites);
        Assert.Equal(roads, All(road!).ToHashSet());
        Pave(roads);
        Assert.Empty(_sites.Unconnected(_home));
        Assert.Equal(GuideSites.HouseCount, Hold(House).Sites.Count);
    }

    [Fact]
    public void TheLastGroupOnlyHasTheHousesStillNeeded()
    {
        _wanted = 2;
        Assert.Equal(2, Hold(House).Sites.Count);
    }

    [Fact]
    public void SitesComeBackInTheSamePlaceOnceTheyCanBePaid()
    {
        _wanted = GuideSites.HouseCount;
        var group = Hold(House).Sites.Select(s => s.Origin).ToList();
        ScenarioBuilder.SetTreasury(_sim, Player, 0);
        Assert.Empty(_plan.ForBuilding(House, _home, () => _wanted).Sites);
        Assert.Equal(group, Hold(House).Sites.Select(s => s.Origin));
    }
}
