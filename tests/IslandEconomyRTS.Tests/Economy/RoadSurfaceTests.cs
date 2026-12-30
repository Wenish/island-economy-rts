using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-058: paved roads, plazas and the ornamental tree.</summary>
public class RoadSurfaceTests
{
    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static readonly TilePos[] Main = [new(55, 34), new(55, 35)];

    /// <summary>Main road plus test residents of <paramref name="defId"/> and bricks in stock.</summary>
    private static GameSimulation Setup(string defId = "settler_residence", int residents = 20, int bricks = 60)
    {
        var sim = Eco.WithRoads();
        Sites.SetResidents(sim, Eco.Force(sim, defId, new TilePos(52, 46)), residents);
        Sites.Settlement(sim).Inventory["bricks"] = bricks;
        return sim;
    }

    private static RoadKind KindAt(GameSimulation sim, TilePos p) => sim.State.Roads[sim.Map.Index(p)].Kind;

    private static List<TilePos> Column(int x, int y0, int y1)
    {
        var tiles = new List<TilePos>();
        for (var y = y0; y <= y1; y++) tiles.Add(new TilePos(x, y));
        return tiles;
    }

    [Fact]
    public void Content_FollowsDd058()
    {
        var bal = TestUtil.Content.Balance;
        Assert.Equal(5, bal.PavedRoad.Cost.Coins);
        Assert.Equal(("bricks", 1), (bal.PavedRoad.Cost.Goods.Single().Resource, bal.PavedRoad.Cost.Goods.Single().Amount));
        Assert.Equal(1.5, bal.PavedRoad.SpeedFactor);
        Assert.Equal(new UnlockRequirement { TierId = "settlers", MinResidents = 15 }, bal.PavedRoad.Unlock);
        Assert.Equal(new UnlockRequirement { TierId = "settlers", MinResidents = 200 }, bal.Plaza1.Unlock);
        Assert.Equal(new UnlockRequirement { TierId = "citizens", MinResidents = 250 }, bal.Plaza2.Unlock);
        Assert.Equal(new UnlockRequirement { TierId = "citizens", MinResidents = 250 }, bal.Plaza3.Unlock);
        foreach (var plaza in new[] { bal.Plaza1, bal.Plaza2, bal.Plaza3 })
        {
            Assert.Equal(bal.PavedRoad.SpeedFactor, plaza.SpeedFactor); // DD-150
            Assert.Equal(10, plaza.Cost.Coins);
        }
        Assert.Equal(100, RoadTypes.SpeedPercent(bal, RoadKind.Road));
        Assert.Equal(100, RoadTypes.SpeedPercent(bal, RoadKind.Bridge));
        Assert.Equal(150, RoadTypes.SpeedPercent(bal, RoadKind.Paved));
        Assert.Equal(150, RoadTypes.SpeedPercent(bal, RoadKind.Plaza3));
        var tree = TestUtil.Content.GetBuilding("ornamental_tree");
        Assert.Equal(new FootprintDefinition { Width = 1, Height = 1 }, tree.Footprint);
        Assert.Null(tree.Recipe);
        Assert.Null(tree.ServiceId);
    }

    [Fact]
    public void Paved_RejectedUntilSettlersUnlockIt()
    {
        var sim = Setup(residents: 10);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlaceRoadCommand(Main, RoadKind.Paved)).Reason);
        Assert.Equal(RoadKind.Road, KindAt(sim, Main[0]));
    }

    [Fact]
    public void Paved_UpgradesDirtRoad_PayingBricksAndCoins()
    {
        var sim = Setup();
        var player = sim.State.Players[1];
        var coins = player.Treasury;
        var bricks = Eco.Inv(sim, "bricks");
        var version = sim.Grid.Version;

        Eco.Ok(sim, new PlaceRoadCommand(Main, RoadKind.Paved));

        Assert.All(Main, p => Assert.Equal(RoadKind.Paved, KindAt(sim, p)));
        Assert.Equal(coins - 10, player.Treasury);
        Assert.Equal(bricks - 2, Eco.Inv(sim, "bricks"));
        Assert.True(sim.Grid.Version > version);
        Assert.True(sim.Grid.HasFastRoads);
        Assert.Equal(150, sim.Grid.RoadSpeedPercent(Main[0]));
        // Same surface again, or a plain road over it: nothing new to build, the pavement stays.
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceRoadCommand(Main, RoadKind.Paved)).Reason);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceRoadCommand(Main)).Reason);
        Assert.Equal(RoadKind.Paved, KindAt(sim, Main[0]));
        Assert.Equal(coins - 10, player.Treasury);
    }

    [Fact]
    public void Paved_RejectedWithoutBricks_AndOnForeignRoads()
    {
        var sim = Setup(bricks: 0);
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new PlaceRoadCommand(Main, RoadKind.Paved)).Reason);
        Sites.Settlement(sim).Inventory["bricks"] = 10;
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(2, new PlaceRoadCommand(Main, RoadKind.Paved)).Reason);
        Assert.Equal(RoadKind.Road, KindAt(sim, Main[0]));
    }

    [Fact]
    public void PavedRoad_StaysOffBeach()
    {
        var sim = Setup();
        var map = sim.Map;
        var s = Sites.Settlement(sim);
        TilePos? beach = null;
        for (var i = 0; i < map.TileCount && beach is null; i++)
            if (map.GetTerrain(i) == TerrainType.Beach && sim.State.TerritorySettlement[i] == s.Id && sim.Grid.IsFree(i)) beach = map.PosOf(i);
        Assert.NotNull(beach);
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [beach!.Value], preview, RoadKind.Paved));
        Assert.Equal(PlacementTileStatus.BeachReserved, preview.Tiles[0].Status);
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [beach.Value], preview, RoadKind.Plaza1));
        Assert.Equal(PlacementTileStatus.BeachReserved, preview.Tiles[0].Status);
    }

    [Fact]
    public void Plazas_NeedTheirTier()
    {
        var sim = Setup(residents: 200);
        var tile = new[] { new TilePos(55, 34) };
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlaceRoadCommand(tile, RoadKind.Plaza2)).Reason);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlaceRoadCommand(tile, RoadKind.Plaza3)).Reason);
        var coins = sim.State.Players[1].Treasury;
        Eco.Ok(sim, new PlaceRoadCommand(tile, RoadKind.Plaza1));
        Assert.Equal(RoadKind.Plaza1, KindAt(sim, tile[0]));
        Assert.Equal(coins - 10, sim.State.Players[1].Treasury);

        var citizens = Setup("citizen_residence", 250);
        Eco.Ok(citizens, new PlaceRoadCommand(tile, RoadKind.Plaza3));
        Assert.Equal(RoadKind.Plaza3, KindAt(citizens, tile[0]));
    }

    [Fact]
    public void RemovingPavedRoad_RefundsNothing()
    {
        var sim = Setup();
        Eco.Ok(sim, new PlaceRoadCommand(Main, RoadKind.Paved));
        var coins = sim.State.Players[1].Treasury;
        var bricks = Eco.Inv(sim, "bricks");
        Eco.Ok(sim, new RemoveRoadCommand([Main[0]]));
        Assert.False(sim.Grid.HasRoad(Main[0]));
        Assert.Equal(coins, sim.State.Players[1].Treasury);
        Assert.Equal(bricks, Eco.Inv(sim, "bricks"));
        Eco.Ok(sim, new RemoveRoadCommand([Main[1]]));
        Assert.False(sim.Grid.HasFastRoads);
    }

    [Fact]
    public void Pathfinder_PrefersFasterDetour()
    {
        var sim = Setup(residents: 200, bricks: 100);
        var detour = Column(54, 36, 44);
        Eco.Ok(sim, new PlaceRoadCommand(detour));
        Assert.All(detour, p => Assert.Equal(RoadKind.Road, KindAt(sim, p)));
        var start = new TilePos(55, 36);
        var goal = new TilePos(55, 44);
        var paths = new RoadPathfinder();
        var plain = paths.ToTile(sim, 1, start, goal)!;
        Assert.Equal(9, plain.Length);
        Assert.DoesNotContain(new TilePos(54, 40), plain);

        Eco.Ok(sim, new PlaceRoadCommand(detour, RoadKind.Plaza1));
        var fast = paths.ToTile(sim, 1, start, goal)!;
        Assert.Contains(new TilePos(54, 40), fast);
        Assert.Equal(11, fast.Length);
        Assert.Equal(start, fast[0]);
        Assert.Equal(goal, fast[^1]);
        // Deterministic: a fresh pathfinder (and a reloaded game) finds the same route.
        Assert.Equal(fast, new RoadPathfinder().ToTile(Reload(sim), 1, start, goal));
    }

    [Fact]
    public void Pathfinder_WithFastRoadsElsewhere_KeepsPlainShortestPath()
    {
        var sim = Setup();
        Eco.Ok(sim, new PlaceRoadCommand([new TilePos(55, 54)], RoadKind.Paved));
        var path = new RoadPathfinder().ToTile(sim, 1, new TilePos(55, 36), new TilePos(55, 44))!;
        Assert.Equal(Column(55, 36, 44), path);
    }

    /// <summary>Ticks the first cart needs from leaving its warehouse until it is idle again.</summary>
    private static int FirstCartTrip(bool paved)
    {
        var sim = Setup(residents: 20, bricks: 100);
        if (paved)
        {
            var road = Eco.MainRoad();
            Eco.Ok(sim, new PlaceRoadCommand(road, RoadKind.Paved));
            Assert.All(road, p => Assert.Equal(RoadKind.Paved, KindAt(sim, p)));
        }
        var forester = Eco.Force(sim, "forester", Eco.Forester);
        forester.OutputStorage["wood"] = 4;
        CartState? cart = null;
        for (var i = 0; i < 2000 && cart is null; i++)
        {
            sim.Tick();
            cart = sim.State.Carts.Values.FirstOrDefault(c => c.Activity != CartActivity.Idle);
        }
        Assert.NotNull(cart);
        var ticks = 0;
        while (cart!.Activity != CartActivity.Idle && ticks < 4000)
        {
            sim.Tick();
            ticks++;
        }
        Assert.True(ticks < 4000);
        return ticks;
    }

    [Fact]
    public void Carts_AreFasterOnPavedRoads()
    {
        var dirt = FirstCartTrip(false);
        var paved = FirstCartTrip(true);
        Assert.True(paved < dirt * 0.8, $"paved {paved} vs dirt {dirt}");
        Assert.True(paved > dirt / 1.5 - 5, $"paved {paved} vs dirt {dirt}");
    }

    [Fact]
    public void Walkers_AreFasterBetweenPlazaTiles()
    {
        var sim = Setup(residents: 200, bricks: 100);
        var path = Column(54, 37, 43);
        Eco.Ok(sim, new PlaceRoadCommand(path));
        var plain = FootPaths.Cost(path, sim.Grid);
        Assert.Equal(FootPaths.Cost(path), plain);
        Eco.Ok(sim, new PlaceRoadCommand(path, RoadKind.Plaza1));
        Assert.Equal(FootPaths.Straight + 6 * 7, FootPaths.Cost(path, sim.Grid));
        Assert.Equal(FootPaths.Diagonal, FootPaths.StepCost(new TilePos(53, 37), new TilePos(54, 38), sim.Grid));
    }

    [Fact]
    public void RoadSurfaces_SurviveSave_AndContinueIdentically()
    {
        var sim = Setup(residents: 200, bricks: 100);
        Eco.Ok(sim, new PlaceRoadCommand(Eco.MainRoad(), RoadKind.Paved));
        Eco.Ok(sim, new PlaceRoadCommand(Column(54, 38, 44)));
        Eco.Ok(sim, new PlaceRoadCommand(Column(54, 38, 44), RoadKind.Plaza1));
        var forester = Eco.Force(sim, "forester", Eco.Forester);
        forester.OutputStorage["wood"] = 4;
        Eco.Force(sim, "weaver", Eco.Weaver);
        Eco.RunSeconds(sim, 7.35);

        var loaded = Reload(sim);
        Assert.Equal(RoadKind.Plaza1, KindAt(loaded, new TilePos(54, 40)));
        Assert.Equal(RoadKind.Paved, KindAt(loaded, new TilePos(55, 50)));
        Assert.True(loaded.Grid.HasFastRoads);
        Eco.RunSeconds(sim, 60);
        Eco.RunSeconds(loaded, 60);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void OrnamentalTree_NeedsCitizens_AndIsDecorative()
    {
        var sim = Setup(residents: 200);
        var site = new TilePos(50, 41);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlaceBuildingCommand("ornamental_tree", site)).Reason);

        var citizens = Setup("citizen_residence", 250);
        var coins = citizens.State.Players[1].Treasury;
        var tree = Eco.Build(citizens, "ornamental_tree", site);
        Assert.True(citizens.State.Players[1].Treasury <= coins - 15);
        Assert.Equal(0, FinanceRules.UpkeepPerMinute(citizens, citizens.Content.GetBuilding(tree.DefId), tree));
        Assert.Equal(tree.Id, citizens.Grid.BuildingAt(site));
    }
}
