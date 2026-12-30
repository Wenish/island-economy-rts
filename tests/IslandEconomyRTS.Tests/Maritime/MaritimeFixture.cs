using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>Maritime test helpers on archipelago_01 (player 1 founds at <see cref="Sites.TradingPost"/>).</summary>
internal static class Sea
{
    /// <summary>Open water just west of sugar_isle's west coast.</summary>
    public const double SugarApproachX = 102.5;
    public const double SugarApproachY = 38.5;

    public static bool RunUntil(GameSimulation sim, Func<bool> condition, int maxTicks)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            if (condition()) return true;
            sim.Tick();
        }
        return condition();
    }

    /// <summary>DD-156: one tick to fire, then until every cannonball in the air has landed (the next shots take longer).</summary>
    public static void FireAndLand(GameSimulation sim)
    {
        sim.Tick();
        Assert.True(sim.State.Cannonballs.Count > 0, "nobody fired");
        Assert.True(RunUntil(sim, () => sim.State.Cannonballs.Count == 0, 40), "cannonballs did not land");
    }

    public static void Ok(GameSimulation sim, int player, IGameCommand cmd)
    {
        var r = sim.ExecuteNow(player, cmd);
        Assert.True(r.Success, $"{cmd.GetType().Name}: {r}");
    }

    public static ShipState Spawn(GameSimulation sim, int owner, double x, double y) =>
        GameSimulation.CreateShip(sim.State, sim.Content.GetShip("small_trading_ship"), owner, x, y, 0);

    public static int TraderId(GameSimulation sim) => sim.State.Traders.Keys.First();

    /// <summary>Docks the ship at a harbour through a MoveShip command and runs until it is docked.</summary>
    public static void Dock(GameSimulation sim, int player, ShipState ship, int harbourId, int maxTicks = 3000)
    {
        Ok(sim, player, new MoveShipCommand([ship.Id], 0, 0, harbourId));
        Assert.True(RunUntil(sim, () => ship.DockedAtId == harbourId, maxTicks), $"ship {ship.Id} did not dock at {harbourId} (at {ship.X:F1},{ship.Y:F1}, {ship.Activity})");
    }

    public static void MoveTo(GameSimulation sim, int player, ShipState ship, double x, double y, int maxTicks = 3000)
    {
        Ok(sim, player, new MoveShipCommand([ship.Id], x, y));
        Assert.True(RunUntil(sim, () => ship.Orders.Count == 0, maxTicks), $"ship {ship.Id} did not arrive (at {ship.X:F1},{ship.Y:F1})");
    }

    /// <summary>First valid Trading Post origin and rotation on sugar_isle's west coast for the ship (row-major scan).</summary>
    public static (TilePos Origin, int Rotation) SugarSite(GameSimulation sim, int player, ShipState ship)
    {
        var preview = new PlacementPreview();
        for (var y = 30; y <= 46; y++)
        for (var x = 104; x <= 110; x++)
            if (PlacementCheck.FoundingRotation(sim, player, ship.Id, new TilePos(x, y), preview) is var r and >= 0)
                return (new TilePos(x, y), r);
        throw new InvalidOperationException("no founding site found on sugar_isle");
    }

    /// <summary>Settlement A (west_isle) founded by the starting ship; the ship loads founding goods at A, sails to
    /// sugar_isle and founds settlement B there — all through commands.</summary>
    public static (SettlementState A, SettlementState B, ShipState Ship) TwoSettlements(GameSimulation sim)
    {
        var ship = Sites.Ship(sim, 1);
        Ok(sim, 1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation));
        var a = Sites.Settlement(sim, 1);
        Sites.ToLargeStorage(sim, a, ship); // DD-034: A at tier IV with the whole starting cargo
        Dock(sim, 1, ship, a.Id);
        Ok(sim, 1, new LoadCargoCommand(ship.Id, "wood", 20));
        Ok(sim, 1, new LoadCargoCommand(ship.Id, "tools", 5));
        MoveTo(sim, 1, ship, SugarApproachX, SugarApproachY);
        var (sugar, sugarRotation) = SugarSite(sim, 1, ship);
        Ok(sim, 1, new FoundSettlementCommand(ship.Id, sugar, sugarRotation));
        var b = sim.State.Settlements.Values.Single(s => s.OwnerId == 1 && s.Id != a.Id);
        return (a, b, ship);
    }

    public static long TotalGood(GameSimulation sim, string resource, int player = 1) =>
        sim.State.Settlements.Values.Where(s => s.OwnerId == player).Sum(s => (long)s.GetAmount(resource)) +
        sim.State.Ships.Values.Where(s => s.OwnerId == player).Sum(s => (long)s.CargoAmount(resource));
}
