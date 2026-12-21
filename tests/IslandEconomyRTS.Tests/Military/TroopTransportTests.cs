using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-072: troop transport content, automatic embark point, boarding, full ship, landing on another island,
/// sinking with passengers and save continuation.</summary>
public class TroopTransportTests
{
    /// <summary>Units stand on west_isle's east side, a few tiles from the coast (water from x = 59).</summary>
    private const double UnitsX = 54.5;
    private const double UnitsY = 47.5;

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    private static ShipState Transport(GameSimulation sim, double x, double y, int owner = 1, string defId = "troop_transport") =>
        GameSimulation.CreateShip(sim.State, sim.Content.GetShip(defId), owner, x, y, 0);

    /// <summary>Open sea east of west_isle at least <paramref name="minDistance"/> tiles from the coast.</summary>
    private static (double X, double Y) OpenSea(GameSimulation sim, int minDistance)
    {
        var nav = WaterNavigation.For(sim);
        for (var x = 59 + minDistance; x < 100; x++)
        {
            var clear = true;
            for (var dx = -minDistance; dx <= 0 && clear; dx++)
                if (!nav.IsNavigable(new TilePos(x + dx, (int)UnitsY))) clear = false;
            if (clear) return (x + 0.5, UnitsY);
        }
        throw new InvalidOperationException("no open sea found");
    }

    /// <summary>A water tile without any land within <paramref name="radius"/> tiles (row-major scan).</summary>
    private static (double X, double Y) DeepSea(GameSimulation sim, int radius)
    {
        for (var y = radius; y < sim.Map.Height - radius; y++)
        for (var x = radius; x < sim.Map.Width - radius; x++)
        {
            var open = true;
            for (var dy = -radius; dy <= radius && open; dy++)
            for (var dx = -radius; dx <= radius && open; dx++)
                if (!sim.Map.IsNavigable(x + dx, y + dy)) open = false;
            if (open) return (x + 0.5, y + 0.5);
        }
        throw new InvalidOperationException("no deep sea found");
    }

    /// <summary>A passable tile a few tiles inland on sugar_isle.</summary>
    private static TilePos SugarTarget(GameSimulation sim)
    {
        var land = LandNavigation.For(sim);
        var westIsland = sim.Map.GetIslandIndex(new TilePos((int)UnitsX, (int)UnitsY));
        for (var x = 104; x < 125; x++)
        {
            var t = new TilePos(x + 4, (int)Sea.SugarApproachY);
            var coast = new TilePos(x, (int)Sea.SugarApproachY);
            if (sim.Map.InBounds(coast) && sim.Map.GetIslandIndex(coast) >= 0 && sim.Map.GetIslandIndex(coast) != westIsland
                && land.IsPassable(t, 1) && sim.Map.GetIslandIndex(t) == sim.Map.GetIslandIndex(coast))
                return t;
        }
        throw new InvalidOperationException("no sugar_isle target found");
    }

    private static List<UnitState> BoardAll(GameSimulation sim, ShipState ship, List<UnitState> units, double seconds = 90)
    {
        Sea.Ok(sim, 1, new EmbarkUnitsCommand(Troops.Ids(units), ship.Id));
        Assert.True(Sea.RunUntil(sim, () => units.All(u => u.EmbarkedShipId == ship.Id), Ticks(seconds)),
            "not boarded: " + string.Join(", ", units.Where(u => u.EmbarkedShipId == 0).Select(u => $"{u.Id}@{u.X:F1},{u.Y:F1} orders {u.Orders.Count}"))
            + $"; ship at {ship.X:F1},{ship.Y:F1} point {ship.EmbarkPoint}");
        return units;
    }

    [Fact]
    public void Content_DefinesTroopTransportAndUnitCapacities()
    {
        var c = TestUtil.Content;
        var t = c.GetShip("troop_transport");
        Assert.Equal((12, 100, 3.15, 15.0, 0), (t.UnitCapacity, t.MaxHealth, t.MaxSpeed, t.UpkeepPerMinute, t.MaxCannons));
        Assert.Equal(1200, t.BuildCost.Coins);
        Assert.Equal(("settlers", 200), (t.Unlock!.TierId, t.Unlock.MinResidents));
        Assert.Equal("small_shipyard", t.ShipyardBuildingId);
        Assert.Contains("troop_transport", c.GetBuilding("small_shipyard").BuildableShips);
        Assert.Equal(4, c.GetShip("small_warship").UnitCapacity);
        Assert.Equal(8, c.GetShip("large_warship").UnitCapacity);
        Assert.All(new[] { "small_trading_ship", "large_trading_ship", "pirate_ship", "pirate_settler_ship" },
            id => Assert.Equal(0, c.GetShip(id).UnitCapacity));
    }

    [Fact]
    public void Embark_ShipFarAtSea_SailsToAnEmbarkPointByItself_AndUnitsBoard()
    {
        var sim = Troops.NewSim();
        var (sx, sy) = OpenSea(sim, 10);
        var ship = Transport(sim, sx, sy);
        var units = Troops.Spawn(sim, "infantry", 4, UnitsX, UnitsY);
        var started = sim.State.Tick;
        Sea.Ok(sim, 1, new EmbarkUnitsCommand(Troops.Ids(units), ship.Id));
        Assert.NotNull(ship.EmbarkPoint);
        var point = ship.EmbarkPoint!.Value;
        Assert.True(UnitRules.Distance(sx, sy, point.X + 0.5, point.Y + 0.5) > 5, "embark point should be at the coast, not at the ship");
        Assert.All(units, u => Assert.Equal(ship.Id, u.BoardShipId));
        Assert.Equal(ShipOrderKind.Move, ship.Orders.Single().Kind);

        Assert.True(Sea.RunUntil(sim, () => units.All(u => u.EmbarkedShipId == ship.Id), Ticks(90)), $"ship at {ship.X:F1},{ship.Y:F1}");
        Assert.True(sim.State.Tick - started > Ticks(2), "the ship had to sail to the coast first");
        Assert.Equal(4, ship.EmbarkedCount);
        Assert.All(units, u => Assert.False(u.IsOnLand));
        Assert.All(units, u => Assert.False(LandCombatRules.IsTargetable(u)));
        Assert.True(UnitRules.Distance(ship.X, ship.Y, point.X + 0.5, point.Y + 0.5) <= EmbarkRules.ShipAtPointRadius);
        sim.Tick();
        Assert.Null(ship.EmbarkPoint); // nobody walks to the ship any more

        // Passengers travel with the ship and still cost upkeep.
        Sea.MoveTo(sim, 1, ship, sx, sy);
        Assert.All(units, u => Assert.Equal((ship.X, ship.Y), (u.X, u.Y)));
        Assert.True(sim.State.Units.ContainsKey(units[0].Id));
    }

    [Fact]
    public void Embark_ShipNearTheUnits_StaysWhereItIs()
    {
        var sim = Troops.NewSim();
        var ship = Transport(sim, 59.5, UnitsY);
        Assert.True(WaterNavigation.For(sim).IsNavigable(new TilePos(59, (int)UnitsY)));
        var units = Troops.Spawn(sim, "infantry", 2, UnitsX, UnitsY);
        Sea.Ok(sim, 1, new EmbarkUnitsCommand(Troops.Ids(units), ship.Id));
        var point = ship.EmbarkPoint!.Value;
        Assert.True(UnitRules.Distance(59.5, UnitsY, point.X + 0.5, point.Y + 0.5) <= EmbarkPlanner.NearShipRadius);
        BoardAll(sim, ship, units, 40);
    }

    [Fact]
    public void Embark_Rejections()
    {
        var sim = Troops.NewSim();
        var (sx, sy) = OpenSea(sim, 10);
        var units = Troops.Spawn(sim, "infantry", 2, UnitsX, UnitsY);
        var ids = Troops.Ids(units);
        var trader = Transport(sim, sx, sy, defId: "small_trading_ship");
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new EmbarkUnitsCommand(ids, trader.Id)).Reason);
        var foreign = Transport(sim, sx, sy + 2, owner: 2);
        Assert.Equal(CommandRejectReason.NotOwner, sim.Validate(1, new EmbarkUnitsCommand(ids, foreign.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.Validate(1, new EmbarkUnitsCommand(ids, 999_999)).Reason);
        var stranded = Transport(sim, 50.5, 48.5); // on land: no water body, no embark point
        Assert.Equal(CommandRejectReason.Unreachable, sim.Validate(1, new EmbarkUnitsCommand(ids, stranded.Id)).Reason);
        var enemyUnits = Troops.Spawn(sim, "infantry", 1, UnitsX, UnitsY + 3, owner: 2);
        var own = Transport(sim, sx, sy - 2);
        Assert.Equal(CommandRejectReason.NotOwner, sim.Validate(1, new EmbarkUnitsCommand(Troops.Ids(enemyUnits), own.Id)).Reason);
        Assert.Null(own.EmbarkPoint);
        Assert.Empty(own.Orders);
        Assert.All(units, u => Assert.Equal(0, u.BoardShipId));
    }

    [Fact]
    public void Embark_FullShip_RemainingUnitsStopWithEvent()
    {
        var sim = Troops.NewSim();
        var ship = Transport(sim, 59.5, UnitsY);
        var cavalry = Troops.Spawn(sim, "cavalry", 7, UnitsX, UnitsY); // 14 slots, 12 free
        Sea.Ok(sim, 1, new EmbarkUnitsCommand(Troops.Ids(cavalry), ship.Id));
        Assert.True(Sea.RunUntil(sim, () => ship.EmbarkedCount == 6 && cavalry.All(u => u.BoardShipId == 0), Ticks(60)),
            $"aboard {ship.EmbarkedCount}");
        Assert.Equal(12, EmbarkRules.UsedSlots(sim, ship));
        var left = cavalry.Single(u => u.IsOnLand);
        Assert.Empty(left.Orders);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.EmbarkShipFull && e.EntityId == ship.Id && e.PlayerId == 1);
        Assert.Equal(CommandRejectReason.LimitReached, sim.Validate(1, new EmbarkUnitsCommand([left.Id], ship.Id)).Reason);
    }

    [Fact]
    public void Embark_ShipOrderedElsewhere_WaitingUnitsStop()
    {
        var sim = Troops.NewSim();
        var (sx, sy) = OpenSea(sim, 10);
        var ship = Transport(sim, sx, sy);
        var units = Troops.Spawn(sim, "infantry", 3, UnitsX, UnitsY);
        Sea.Ok(sim, 1, new EmbarkUnitsCommand(Troops.Ids(units), ship.Id));
        sim.Tick();
        Sea.Ok(sim, 1, new MoveShipCommand([ship.Id], sx, sy + 6));
        Assert.Null(ship.EmbarkPoint);
        sim.Tick();
        Assert.All(units, u => Assert.Equal((0, 0, true), (u.BoardShipId, u.Orders.Count, u.IsOnLand)));
    }

    [Fact]
    public void Disembark_OnAnotherIsland_UnitsReachTheTarget()
    {
        var sim = Troops.NewSim();
        var ship = Transport(sim, 59.5, UnitsY);
        var units = BoardAll(sim, ship, Troops.Spawn(sim, "infantry", 3, UnitsX, UnitsY));
        var target = SugarTarget(sim);
        Sea.Ok(sim, 1, new DisembarkUnitsCommand(ship.Id, target.X + 0.5, target.Y + 0.5));
        Assert.NotNull(ship.DisembarkPoint);
        Assert.True(Sea.RunUntil(sim, () => units.All(u => u.IsOnLand && u.Orders.Count == 0), Ticks(180)),
            $"ship at {ship.X:F1},{ship.Y:F1}, aboard {ship.EmbarkedCount}, landing {ship.DisembarkPoint}");
        Assert.Equal(0, ship.EmbarkedCount);
        var sugar = sim.Map.GetIslandIndex(target);
        Assert.All(units, u =>
        {
            Assert.Equal(sugar, UnitRules.IslandIndex(sim, u));
            Assert.True(UnitRules.Distance(u.X, u.Y, target.X + 0.5, target.Y + 0.5) < 2.5, $"unit {u.Id} at {u.X:F1},{u.Y:F1}");
        });
    }

    [Fact]
    public void Disembark_Here_UnloadsOnTheNearestLand()
    {
        var sim = Troops.NewSim();
        var ship = Transport(sim, 59.5, UnitsY);
        var units = BoardAll(sim, ship, Troops.Spawn(sim, "musketeer", 2, UnitsX, UnitsY));
        Sea.Ok(sim, 1, new DisembarkUnitsCommand(ship.Id, ship.X, ship.Y, [units[0].Id]));
        Assert.True(Sea.RunUntil(sim, () => units[0].IsOnLand && units[0].Orders.Count == 0, Ticks(30)));
        Assert.False(units[1].IsOnLand);
        Assert.Equal([units[1].Id], ship.EmbarkedUnitIds!);
        Assert.True(LandNavigation.For(sim).IsPassable(units[0].Tile, 1));
        Assert.True(UnitRules.Distance(units[0].X, units[0].Y, ship.X, ship.Y) < 4);
    }

    [Fact]
    public void Disembark_Rejections()
    {
        var sim = Troops.NewSim();
        var (sx, sy) = OpenSea(sim, 10);
        var empty = Transport(sim, sx, sy);
        Assert.Equal(CommandRejectReason.InvalidState, sim.Validate(1, new DisembarkUnitsCommand(empty.Id, UnitsX, UnitsY)).Reason);
        var ship = Transport(sim, 59.5, UnitsY);
        var units = BoardAll(sim, ship, Troops.Spawn(sim, "infantry", 1, UnitsX, UnitsY));
        Assert.Equal(CommandRejectReason.NotOwner, sim.Validate(2, new DisembarkUnitsCommand(ship.Id, UnitsX, UnitsY)).Reason);
        var (farX, farY) = DeepSea(sim, EmbarkPlanner.LandingSnapRadius + 1);
        Assert.Equal(CommandRejectReason.Unreachable, sim.Validate(1, new DisembarkUnitsCommand(ship.Id, farX, farY)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.Validate(1, new DisembarkUnitsCommand(ship.Id, UnitsX, UnitsY, [999_999])).Reason);
        Assert.Equal(CommandRejectReason.OutOfRange, sim.Validate(1, new DisembarkUnitsCommand(ship.Id, -5, -5)).Reason);
        Assert.Single(ship.EmbarkedUnitIds!);
        Assert.False(units[0].IsOnLand);
    }

    [Fact]
    public void ShipSunk_KillsItsPassengers()
    {
        var sim = Troops.NewSim();
        Sea.Ok(sim, 1, new DeclareWarCommand(2));
        var ship = Transport(sim, 59.5, UnitsY);
        var units = BoardAll(sim, ship, Troops.Spawn(sim, "infantry", 3, UnitsX, UnitsY));
        var (sx, sy) = OpenSea(sim, 10);
        Sea.MoveTo(sim, 1, ship, sx, sy);
        var enemy = Transport(sim, sx + 2, sy, owner: 2, defId: "small_warship");
        enemy.MountedCannons = 8;
        ship.Health = 1;
        Assert.True(Sea.RunUntil(sim, () => !sim.State.Ships.ContainsKey(ship.Id), Ticks(20)));
        Assert.All(units, u => Assert.False(sim.State.Units.ContainsKey(u.Id)));
        Assert.All(units, u => Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitKilled && e.EntityId == u.Id && e.Value == enemy.Id));
    }

    [Fact]
    public void SaveContinuation_MidBoarding_MatchesDirectRun()
    {
        var sim = Troops.NewSim();
        var (sx, sy) = OpenSea(sim, 10);
        var ship = Transport(sim, sx, sy);
        var units = Troops.Spawn(sim, "infantry", 6, UnitsX, UnitsY);
        Sea.Ok(sim, 1, new EmbarkUnitsCommand(Troops.Ids(units), ship.Id));
        Assert.True(Sea.RunUntil(sim, () => ship.EmbarkedCount is > 0 and < 6, Ticks(90)), "boarding did not start");

        var loaded = Troops.Reload(sim);
        for (var i = 0; i < Ticks(30); i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.Equal(6, ship.EmbarkedCount);
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));
        Assert.Equal(ship.EmbarkedUnitIds, loaded.State.Ships[ship.Id].EmbarkedUnitIds);
        Assert.Equal((ship.X, ship.Y), (loaded.State.Ships[ship.Id].X, loaded.State.Ships[ship.Id].Y));
    }
}
