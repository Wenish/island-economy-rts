using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

public class MineAccessTests
{
    // Two exposed faces: east face at (45,36) rot 3, south face at (44,37) rot 0.
    // The east road connects to the warehouse, the south portal points onto (44,38)-(45,38).
    private static readonly TilePos EastRock = new(45, 36);
    private static readonly TilePos Rock = new(44, 37);
    private static readonly TilePos Entrance = new(45, 38);

    private static GameSimulation Setup()
    {
        var sim = Eco.WithRoads();
        Sites.SetResidents(sim, Eco.Force(sim, "settler_residence", new TilePos(53, 40)), 120);
        Sites.Settlement(sim).Inventory["bricks"] = 5;
        var spur = Enumerable.Range(46, 9).Select(x => new TilePos(x, 38)).ToList();
        spur.Add(new TilePos(46, 37));
        Eco.Ok(sim, new PlaceRoadCommand(spur));
        return sim;
    }

    [Fact]
    public void OnlyTheRoadAtThePortalCollectsOreAndWorksAfterReload()
    {
        var sim = Setup();
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "iron_mine", EastRock, 3, preview));
        Assert.True(preview.WouldBeConnected);
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "iron_mine", Rock, 0, preview));
        Assert.False(preview.WouldBeConnected);
        Eco.Ok(sim, new PlaceBuildingCommand("iron_mine", Rock, 0));
        Sites.CompleteAll(sim);
        var mine = Sites.LastBuilding(sim);
        Eco.RunSeconds(sim, 245); // four 60 s cycles (DD-048)
        Assert.False(mine.IsRoadConnected);
        Assert.Equal(ProductionStatus.OutputFull, mine.Status);
        Assert.Equal(4, mine.OutputStorage["iron_ore"]);
        Assert.Equal(0, Eco.Inv(sim, "iron_ore"));
        var pathfinder = new RoadPathfinder();
        var home = sim.State.Carts.Values.First().HomeTile;
        Assert.Null(pathfinder.ToBuilding(sim, 1, home, mine));
        var plan = SettlementPlanner.For(sim).RoadToBuilding(1, Sites.Settlement(sim), mine);
        Assert.NotNull(plan);
        Assert.Equal(Entrance, Assert.Single(plan.Value.Roads));
        Assert.Empty(plan.Value.Quays);
        Eco.Ok(sim, new PlaceRoadCommand([Entrance]));
        sim.RunTicks(6);
        Assert.True(mine.IsRoadConnected);
        Assert.Equal(Entrance, pathfinder.ToBuilding(sim, 1, home, mine)![^1]);
        Assert.Contains(sim.State.Carts.Values, c => c.Activity == CartActivity.ToSource && c.Path[^1] == Entrance);

        Eco.Ok(sim, new RemoveRoadCommand([Entrance]));
        sim.Tick();
        Assert.False(mine.IsRoadConnected);
        Assert.Empty(sim.State.TransportJobs);
        Assert.Empty(mine.OutgoingReserved);
        Assert.Equal(4, mine.OutputStorage["iron_ore"]);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        foreach (var game in new[] { sim, loaded })
        {
            Eco.Ok(game, new PlaceRoadCommand([Entrance]));
            Eco.RunSeconds(game, 25);
            Assert.Equal(4, Eco.Inv(game, "iron_ore"));
            Assert.Equal(4, Eco.Total(game, "iron_ore"));
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void RoadCutBehindCartCancelsPickupBeforeItReachesTheMine()
    {
        var sim = Setup();
        Eco.Ok(sim, new PlaceBuildingCommand("iron_mine", Rock, 0));
        Eco.Ok(sim, new PlaceRoadCommand([Entrance]));
        Sites.CompleteAll(sim);
        var mine = Sites.LastBuilding(sim);
        var beforePortal = new TilePos(48, 38);
        Assert.True(Maritime.Sea.RunUntil(sim, () => sim.State.Carts.Values.Any(c =>
            c.Activity == CartActivity.ToSource && c.CurrentTile == beforePortal), 1600));
        Assert.Equal(1, mine.OutgoingReserved["iron_ore"]);
        Eco.Ok(sim, new RemoveRoadCommand([new TilePos(52, 38)]));
        Eco.RunSeconds(sim, 5);
        Assert.Empty(sim.State.TransportJobs);
        Assert.Empty(mine.OutgoingReserved);
        Assert.Equal(1, mine.OutputStorage["iron_ore"]);
        Assert.Equal(0, Eco.Inv(sim, "iron_ore"));
    }

    [Fact]
    public void IsolatedRoadDoesNotAllowPickup()
    {
        var sim = Setup();
        Eco.Ok(sim, new PlaceBuildingCommand("iron_mine", Rock, 0));
        Eco.Ok(sim, new PlaceRoadCommand([Entrance]));
        Eco.Ok(sim, new RemoveRoadCommand([new TilePos(49, 38)]));
        Sites.CompleteAll(sim);
        Eco.RunSeconds(sim, 75);
        var mine = Sites.LastBuilding(sim);
        Assert.False(mine.IsRoadConnected);
        Assert.Equal(1, mine.OutputStorage["iron_ore"]);
        Assert.Equal(0, Eco.Inv(sim, "iron_ore"));
        var repair = SettlementPlanner.For(sim).RoadToBuilding(1, Sites.Settlement(sim), mine);
        Assert.NotNull(repair);
        Assert.Equal(new TilePos(49, 38), Assert.Single(repair.Value.Roads));
        Eco.Ok(sim, new PlaceRoadCommand(repair.Value.Roads));
        Eco.RunSeconds(sim, 20);
        Assert.Equal(1, Eco.Inv(sim, "iron_ore"));
    }
}
