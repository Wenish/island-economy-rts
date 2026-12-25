using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

public class NavigationTests
{
    private static WaterNavigation Nav() => new(TestUtil.Content.GetTileMap("archipelago_01"));

    [Fact]
    public void WaterBodies_StartsAndTraderAreConnected_LandIsNot()
    {
        var nav = Nav();
        Assert.True(nav.IsReachable(new TilePos(64, 42), new TilePos(80, 86)));
        Assert.True(nav.IsReachable(new TilePos(64, 42), new TilePos(95, 117)));
        Assert.Equal(0, nav.ComponentOf(new TilePos(40, 42)));
        Assert.False(nav.IsReachable(new TilePos(64, 42), new TilePos(40, 42)));
    }

    [Fact]
    public void FindPath_IsNavigable_NoCornerCutting_AndEndsAtGoal()
    {
        var nav = Nav();
        var start = new TilePos(64, 42);
        var goal = new TilePos(80, 86);
        var path = nav.FindPath(start, goal);
        Assert.True(path.Count >= 2);
        Assert.Equal(start, path[0]);
        Assert.Equal(goal, path[^1]);
        for (var i = 0; i + 1 < path.Count; i++)
            Assert.True(nav.LineOfSight(path[i], path[i + 1], out _), $"segment {path[i]}→{path[i + 1]} crosses land");
    }

    [Fact]
    public void FindPath_AroundAnIsland_AvoidsLand()
    {
        var nav = Nav();
        // From west of west_isle to east of it: must go around.
        var path = nav.FindPath(new TilePos(8, 42), new TilePos(64, 42));
        Assert.NotEmpty(path);
        for (var i = 0; i + 1 < path.Count; i++) Assert.True(nav.LineOfSight(path[i], path[i + 1], out _));
    }

    [Fact]
    public void FindPath_ResultDoesNotDependOnCacheState()
    {
        var warm = Nav();
        var cold = Nav();
        var goal = new TilePos(80, 86);
        // Warm the cache with a nearby start in the same region.
        warm.FindPath(new TilePos(65, 43), goal);
        var a = warm.FindPath(new TilePos(64, 42), goal);
        var b = cold.FindPath(new TilePos(64, 42), goal);
        Assert.Equal(b, a);
        Assert.True(warm.Stats.CacheHits > 0);
    }

    [Fact]
    public void FindPath_Unreachable_ReturnsEmpty()
    {
        var nav = Nav();
        Assert.Empty(nav.FindPath(new TilePos(64, 42), new TilePos(40, 42)));
    }

    [Fact]
    public void PathRequests_AreBudgetedPerTick()
    {
        var sim = Sites.NewSim();
        var ids = new List<int>();
        for (var i = 0; i < 12; i++) ids.Add(Sea.Spawn(sim, 1, 64.5 + (i % 4) * 1.5, 30.5 + i / 4 * 1.5).Id);
        Sea.Ok(sim, 1, new MoveShipCommand(ids, 80.5, 88.5));
        sim.Tick();
        var stats = WaterNavigation.For(sim).Stats;
        Assert.Equal(WaterNavigation.RequestsPerTick, stats.RequestsLastTick);
        Assert.Equal(12 - WaterNavigation.RequestsPerTick, stats.PendingRequests);
        sim.Tick();
        Assert.Equal(0, stats.PendingRequests);
        Assert.All(ids, id => Assert.NotEmpty(sim.State.Ships[id].Path));
    }
}

public class ShipMovementTests
{
    [Fact]
    public void MoveShip_ReactsImmediately_ArrivesOnWater_RespectsMaxSpeed()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        var def = sim.Content.GetShip(ship.DefId);
        var nav = WaterNavigation.For(sim);
        var startRotation = ship.Rotation;
        Sea.Ok(sim, 1, new MoveShipCommand([ship.Id], 80.5, 88.5));
        sim.Tick();
        Assert.True(ship.Speed > 0 || ship.Rotation != startRotation);
        Assert.Equal(ShipActivity.Moving, ship.Activity);
        var maxSpeed = 0.0;
        var arrived = Sea.RunUntil(sim, () =>
        {
            Assert.True(nav.IsNavigable(WaterNavigation.TileAt(ship.X, ship.Y)), $"ship on land at {ship.X:F2},{ship.Y:F2}");
            maxSpeed = Math.Max(maxSpeed, ship.Speed);
            return ship.Orders.Count == 0;
        }, 3000);
        Assert.True(arrived);
        var top = FleetRules.MaxSpeed(sim, ship, def); // DD-060: the starting cargo slows the ship
        Assert.True(maxSpeed <= top + 1e-9);
        Assert.True(maxSpeed > top * 0.9);
        Assert.InRange(Math.Abs(ship.X - 80.5) + Math.Abs(ship.Y - 88.5), 0, 1.0);
        Assert.Equal(ShipActivity.Idle, ship.Activity);
        Assert.Equal(0, ship.Speed);
    }

    [Fact]
    public void MoveShip_LandTargetSnapsToWater()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        // (58,42) is beach next to the water at x=59.
        Sea.MoveTo(sim, 1, ship, 58.5, 42.5);
        Assert.True(WaterNavigation.For(sim).IsNavigable(WaterNavigation.TileAt(ship.X, ship.Y)));
    }

    [Fact]
    public void MoveShip_Rejects_DeepInland_ForeignShip_UnknownShip_StateUnchanged()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        var foreign = Sites.Ship(sim, 2);
        var before = ship.Orders.Count;
        Assert.Equal(CommandRejectReason.Unreachable, sim.ExecuteNow(1, new MoveShipCommand([ship.Id], 36.5, 42.5)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(1, new MoveShipCommand([foreign.Id], 80.5, 88.5)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new MoveShipCommand([9999], 80.5, 88.5)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new MoveShipCommand([], 80.5, 88.5)).Reason);
        Assert.Equal(CommandRejectReason.OutOfRange, sim.ExecuteNow(1, new MoveShipCommand([ship.Id], -5, 10)).Reason);
        Assert.Equal(before, ship.Orders.Count);
        Assert.Empty(foreign.Orders);
    }

    [Fact]
    public void StopShip_ClearsOrders_AndShipBrakesToZero()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        Sea.Ok(sim, 1, new MoveShipCommand([ship.Id], 80.5, 88.5));
        sim.RunTicks(60);
        Assert.True(ship.Speed > 0);
        Sea.Ok(sim, 1, new StopShipCommand([ship.Id]));
        Assert.Empty(ship.Orders);
        Assert.True(Sea.RunUntil(sim, () => ship.Speed == 0, 100));
        var x = ship.X;
        sim.RunTicks(20);
        Assert.Equal(x, ship.X);
        Assert.Equal(ShipActivity.Idle, ship.Activity);
    }

    [Fact]
    public void QueueShip_VisitsWaypointsInOrder()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        Sea.Ok(sim, 1, new MoveShipCommand([ship.Id], 70.5, 60.5));
        Sea.Ok(sim, 1, new QueueShipCommand([ship.Id], 80.5, 88.5));
        Assert.Equal(2, ship.Orders.Count);
        var reachedFirst = Sea.RunUntil(sim, () => ship.Orders.Count == 1, 2000);
        Assert.True(reachedFirst);
        Assert.InRange(Math.Abs(ship.X - 70.5) + Math.Abs(ship.Y - 60.5), 0, 1.0);
        Assert.True(Sea.RunUntil(sim, () => ship.Orders.Count == 0, 2000));
        Assert.InRange(Math.Abs(ship.X - 80.5) + Math.Abs(ship.Y - 88.5), 0, 1.0);
    }

    [Fact]
    public void MoveShip_MultipleShips_UseFormationTargets()
    {
        var sim = Sites.NewSim();
        var a = Sites.Ship(sim, 1);
        var b = Sea.Spawn(sim, 1, 64.5, 46.5);
        Sea.Ok(sim, 1, new MoveShipCommand([b.Id, a.Id], 80.5, 92.5));
        Assert.NotEqual((a.Orders[0].TargetX, a.Orders[0].TargetY), (b.Orders[0].TargetX, b.Orders[0].TargetY));
        Assert.True(Sea.RunUntil(sim, () => a.Orders.Count == 0 && b.Orders.Count == 0, 3000));
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        Assert.True(dx * dx + dy * dy > 1.0);
    }

    [Fact]
    public void Movement_IsDeterministic_AndSurvivesSaveLoad()
    {
        static GameSimulation Setup()
        {
            var sim = Sites.NewSim(5);
            var ship = Sites.Ship(sim, 1);
            Sea.Ok(sim, 1, new MoveShipCommand([ship.Id], 80.5, 88.5));
            sim.RunTicks(150);
            return sim;
        }

        var direct = Setup();
        var reloaded = Setup();
        var bytes = SaveGameSerializer.SerializeState(reloaded.State);
        reloaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(bytes));
        direct.RunTicks(300);
        reloaded.RunTicks(300);
        Assert.Equal(
            Convert.ToBase64String(SaveGameSerializer.SerializeStateJson(direct.State)),
            Convert.ToBase64String(SaveGameSerializer.SerializeStateJson(reloaded.State)));
    }

    [Fact]
    public void ShipUpkeep_IsChargedPerMinute_AndBooked()
    {
        var sim = Sites.NewSim();
        var def = sim.Content.GetShip("small_trading_ship");
        var player = sim.State.Players[1];
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(def.UpkeepPerMinute, player.Finance.Lifetime.ShipUpkeep, 6);
    }

    [Fact]
    public void ShipUpkeep_NeverPushesTreasuryBelowDebtLimit()
    {
        var sim = Sites.NewSim();
        var player = sim.State.Players[1];
        player.Treasury = sim.Content.Balance.DebtLimit + 1;
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(sim.Content.Balance.DebtLimit, player.Treasury);
    }

    /// <summary>A ship that slid off its path stood in front of a single rock for ever, heading straight at it. On this map that
    /// happened to the Free Trader after three minutes.</summary>
    [Fact]
    public void AShipStuckInFrontOfARockTakesANewPath()
    {
        var config = MatchConfigs.QuickPlay("Tester", 7).Calm();
        config.MapId = "proc_isles_g6_fair_rc_2_3800_a_mm";
        var sim = MatchFactory.Create(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        var ship = sim.State.Ships.Values.First(s => s.OwnerId == 1);
        Assert.True(sim.ExecuteNow(1, new MoveShipCommand([ship.Id], 159.5, 165.5)).Success);
        (ship.X, ship.Y, ship.Rotation) = (117.5, 174.03, -Math.PI / 2);
        ship.PathRequested = false;
        ship.Path.Clear();
        ship.Path.AddRange([new TilePos(115, 174), new TilePos(117, 171), new TilePos(159, 165)]);
        ship.PathIndex = 1;
        Assert.False(WaterNavigation.For(sim).IsNavigable(new TilePos(117, 173)));
        for (var i = 0; i < SimTime.SecondsToTicks(90) && ship.Orders.Count > 0; i++) sim.Tick();
        Assert.Empty(ship.Orders);
        Assert.InRange(ship.X, 158, 161);
    }
}
