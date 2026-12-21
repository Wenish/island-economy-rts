using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-062: market carts (Anno 1602 Marktwagen).
/// <list type="bullet">
/// <item>Every completed, intact warehouse (Marketplace, Trading Post) can request one cart for balance.marketCart.cost.
/// The cart is lost with its cargo when that building is gone (demolished, burned down, settlement abandoned).</item>
/// <item>The player steers it like a ship. DD-074: it drives freely over the land of its island on
/// <see cref="LandNavigation"/> (radius <see cref="Radius"/>, own gates open): roads (own or foreign, also bridges) and
/// free grass, beach and forest; never water, rock, rivers without a bridge, lakes or buildings. Roads are preferred
/// through the path cost: roads move at the cart speed (paved roads and plazas faster, DD-058), open land at
/// offRoadSpeedFactor (forest additionally at <see cref="LandNavigation.ForestSpeedFactor"/>). The speed is that of
/// the tile under the cart; it turns at <see cref="TurnRateDegreesPerSecond"/> and slows down before the target.</item>
/// <item>Within tradeRange tiles of an own warehouse of the island it loads and unloads that settlement's inventory;
/// within range of a foreign warehouse it buys and sells through that settlement's trade menu (DD-061).</item>
/// </list></summary>
public static class MarketCartRules
{
    /// <summary>A move target on a blocked tile (e.g. a building) snaps to the nearest passable tile within this radius.</summary>
    public const int MoveTargetSnapRadius = LandNavigation.TargetSnapRadius;
    /// <summary>DD-074: navigation radius in tiles.</summary>
    public const double Radius = 0.4;
    public const double TurnRateDegreesPerSecond = 360;
    /// <summary>Within this distance of the final waypoint the cart slows down (speed ∝ distance).</summary>
    public const double ArrivalSlowdownDistance = 0.5;
    /// <summary>Slowest speed while arriving, as a fraction of the current speed.</summary>
    public const double ArrivalMinSpeedFactor = 0.25;
    /// <summary>A stopped cart brakes over at most this distance along its path.</summary>
    public const double StopDistance = 0.3;

    public static MarketCartDefinition Def(GameSimulation sim) => sim.Content.Balance.MarketCart;

    public static MarketCartState? CartOf(GameSimulation sim, int homeBuildingId)
    {
        foreach (var c in sim.State.MarketCarts.Values)
            if (c.HomeBuildingId == homeBuildingId) return c;
        return null;
    }

    /// <summary>A completed, intact Marketplace or Trading Post.</summary>
    public static bool IsActiveWarehouse(GameSimulation sim, BuildingState b, out BuildingDefinition def)
    {
        def = sim.Content.FindBuilding(b.DefId)!;
        return def is { IsWarehouse: true } && b.Construction == ConstructionState.Completed && !b.IsRuin;
    }

    public static int IslandIndex(GameSimulation sim, MarketCartState cart) => sim.Map.GetIslandIndex(cart.IslandId);

    public static CommandResult ValidateOwnCart(GameSimulation sim, int playerId, int cartId, out MarketCartState cart)
    {
        if (!sim.State.MarketCarts.TryGetValue(cartId, out cart!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"market cart {cartId}");
        if (cart.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner, $"market cart {cartId}");
        return CommandResult.Ok;
    }

    // ---- terrain ----

    /// <summary>A tile of island <paramref name="island"/> a cart of <paramref name="ownerId"/> may drive on.</summary>
    public static bool IsPassable(GameSimulation sim, TilePos p, int island, int ownerId) =>
        sim.Map.InBounds(p) && sim.Map.GetIslandIndex(p) == island && LandNavigation.For(sim).IsPassable(p, ownerId);

    /// <summary>Speed factor at a position: roads by their DD-058 speed, open land by offRoadSpeedFactor (forest
    /// additionally slowed like for all land movers).</summary>
    public static double SpeedFactor(GameSimulation sim, double x, double y)
    {
        var tile = LandNavigation.TileAt(x, y);
        var factor = LandNavigation.For(sim).StepCostFactor(tile);
        return sim.Map.InBounds(tile) && sim.Grid.HasRoad(tile) ? factor : factor * Def(sim).OffRoadSpeedFactor;
    }

    // ---- paths ----

    /// <summary>Smoothed path of the cart from its position to the centre of <paramref name="target"/> (a blocked target
    /// snaps to the nearest reachable tile within <see cref="MoveTargetSnapRadius"/>); the last waypoint is the
    /// destination. Empty when already there, null when unreachable. Land components never span islands.</summary>
    public static List<LandPoint>? FindPath(GameSimulation sim, MarketCartState cart, double toX, double toY)
    {
        var path = LandNavigation.For(sim).FindPath(cart.X, cart.Y, toX, toY, cart.OwnerId, Radius, Def(sim).OffRoadSpeedFactor);
        if (path is null) return null;
        var result = new List<LandPoint>(path.Count);
        foreach (var (x, y) in path) result.Add(new LandPoint(x, y));
        return result;
    }

    /// <summary>Where a requested cart appears: the first passable tile next to the building (road tiles first).</summary>
    public static TilePos? SpawnTile(GameSimulation sim, BuildingState home, BuildingDefinition def)
    {
        var island = sim.Map.GetIslandIndex(home.Origin);
        var adjacent = Footprint.AdjacentTiles(home.Origin, def.Footprint.Width, def.Footprint.Height, home.Rotation);
        foreach (var t in adjacent)
            if (sim.Grid.HasRoad(t) && IsPassable(sim, t, island, home.OwnerId)) return t;
        foreach (var t in adjacent)
            if (IsPassable(sim, t, island, home.OwnerId)) return t;
        return null;
    }

    // ---- trading places ----

    /// <summary>Chebyshev distance from the tile to the building's footprint (0 = on it).</summary>
    public static int DistanceToFootprint(TilePos p, BuildingState b, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var dx = Math.Max(0, Math.Max(b.Origin.X - p.X, p.X - (b.Origin.X + w - 1)));
        var dy = Math.Max(0, Math.Max(b.Origin.Y - p.Y, p.Y - (b.Origin.Y + h - 1)));
        return Math.Max(dx, dy);
    }

    /// <summary>The tile under the cart is within trade range of the building.</summary>
    public static bool InRange(GameSimulation sim, MarketCartState cart, BuildingState b, BuildingDefinition def) =>
        DistanceToFootprint(cart.Tile, b, def) <= Def(sim).TradeRange;

    /// <summary>The settlement of the lowest-id active warehouse on the cart's island within trade range that belongs to
    /// the cart's owner (<paramref name="own"/>) or to another player. Null if none.</summary>
    public static SettlementState? NearbySettlement(GameSimulation sim, MarketCartState cart, bool own)
    {
        var island = IslandIndex(sim, cart);
        foreach (var b in sim.State.Buildings.Values)
        {
            if ((b.OwnerId == cart.OwnerId) != own || !IsActiveWarehouse(sim, b, out var def)) continue;
            if (sim.Map.GetIslandIndex(b.Origin) != island || !InRange(sim, cart, b, def)) continue;
            if (sim.State.Settlements.TryGetValue(b.SettlementId, out var s)) return s;
        }
        return null;
    }

    // ---- cargo ----

    public static int FreeCargoSpace(GameSimulation sim, MarketCartState cart, string resource) =>
        Maritime.MaritimeRules.FreeCargoSpace(cart.Cargo, Def(sim).SlotCapacity, resource);

    public static void AddCargo(GameSimulation sim, MarketCartState cart, string resource, int amount) =>
        Maritime.MaritimeRules.AddCargo(cart.Cargo, Def(sim).SlotCapacity, resource, amount);

    public static void RemoveCargo(MarketCartState cart, string resource, int amount) =>
        Maritime.MaritimeRules.RemoveCargo(cart.Cargo, resource, amount);

    // ---- movement ----

    /// <summary>Creates a cart standing in the centre of <paramref name="tile"/> next to its home building, facing away
    /// from it.</summary>
    public static MarketCartState Create(GameSimulation sim, BuildingState home, TilePos tile)
    {
        var cart = new MarketCartState
        {
            Id = sim.State.AllocateEntityId(),
            OwnerId = home.OwnerId,
            HomeBuildingId = home.Id,
            SettlementId = home.SettlementId,
            IslandId = sim.Map.GetIsland(home.Origin)?.Id ?? "",
            X = tile.X + 0.5,
            Y = tile.Y + 0.5,
        };
        var def = sim.Content.GetBuilding(home.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, home.Rotation);
        cart.Rotation = HeadingDegrees(home.Origin.X + w * 0.5, home.Origin.Y + h * 0.5, cart.X, cart.Y);
        cart.Name = $"Market Cart {cart.Id}";
        for (var i = 0; i < Def(sim).CargoSlots; i++) cart.Cargo.Add(new CargoSlot());
        sim.State.MarketCarts[cart.Id] = cart;
        return cart;
    }

    /// <summary>Plans the drive to the centre of tile <paramref name="target"/>. Null (nothing changed) if it cannot be
    /// reached.</summary>
    public static List<LandPoint>? PlanMove(GameSimulation sim, MarketCartState cart, TilePos target) =>
        FindPath(sim, cart, target.X + 0.5, target.Y + 0.5);

    /// <summary>Follows <paramref name="path"/> (from <see cref="FindPath"/>) from the current position; an empty path
    /// leaves the cart idle.</summary>
    public static void StartMove(GameSimulation sim, MarketCartState cart, List<LandPoint> path)
    {
        cart.Waypoints.Clear();
        cart.WaypointIndex = 0;
        if (path.Count == 0)
        {
            cart.Activity = MarketCartActivity.Idle;
            return;
        }
        cart.Waypoints.Add(new LandPoint(cart.X, cart.Y));
        cart.Waypoints.AddRange(path);
        cart.WaypointIndex = 1;
        cart.CheckedLayoutVersion = sim.Grid.LayoutVersion;
        cart.Activity = MarketCartActivity.Moving;
    }

    /// <summary>Stops the cart: a moving cart brakes over at most <see cref="StopDistance"/> along its current segment.</summary>
    public static void Stop(MarketCartState cart)
    {
        if (cart.Activity != MarketCartActivity.Moving || cart.WaypointIndex >= cart.Waypoints.Count)
        {
            Arrive(cart);
            return;
        }
        var wp = cart.Waypoints[cart.WaypointIndex];
        var dx = wp.X - cart.X;
        var dy = wp.Y - cart.Y;
        var d = Math.Sqrt(dx * dx + dy * dy);
        var end = d <= StopDistance ? wp : new LandPoint(cart.X + dx / d * StopDistance, cart.Y + dy / d * StopDistance);
        cart.Waypoints.Clear();
        cart.Waypoints.Add(new LandPoint(cart.X, cart.Y));
        cart.Waypoints.Add(end);
        cart.WaypointIndex = 1;
    }

    /// <summary>Ends the drive where the cart is.</summary>
    public static void Arrive(MarketCartState cart)
    {
        cart.Waypoints.Clear();
        cart.WaypointIndex = 0;
        cart.Activity = MarketCartActivity.Idle;
    }

    /// <summary>Format ≤ 14 carts lost their tile path on load (unknown fields): a cart that was moving stands idle at
    /// its position.</summary>
    public static void MigrateLoaded(MarketCartState cart)
    {
        if (cart.Activity == MarketCartActivity.Moving && (cart.Waypoints.Count < 2 || cart.WaypointIndex < 1)) Arrive(cart);
    }

    /// <summary>Direction from a to b in degrees (0 = +X, 90 = +Y), in [0, 360).</summary>
    public static double HeadingDegrees(double ax, double ay, double bx, double by) =>
        NormalizeDegrees(Math.Atan2(by - ay, bx - ax) * 180.0 / Math.PI);

    public static double NormalizeDegrees(double deg)
    {
        deg %= 360.0;
        return deg < 0 ? deg + 360.0 : deg;
    }

    /// <summary>Signed smallest difference b − a in degrees, in (−180, 180].</summary>
    public static double DeltaDegrees(double a, double b)
    {
        var d = NormalizeDegrees(b - a);
        return d > 180.0 ? d - 360.0 : d;
    }
}

/// <summary>DD-062/DD-074: removes market carts whose home building is gone and drives the others along their paths.
/// Runs after logistics. Each tick a moving cart turns towards its next waypoint (at most
/// <see cref="MarketCartRules.TurnRateDegreesPerSecond"/>; it waits while facing more than 90° away and drives at half
/// speed beyond 45°), then moves straight towards it at the cart speed times the speed factor of its tile, slowing down
/// within <see cref="MarketCartRules.ArrivalSlowdownDistance"/> of the target. When the grid layout changed, the
/// remaining path is checked again (line of sight with the cart radius); a blocked path is planned again from the
/// current position, and if the target can no longer be reached the cart stops there.</summary>
public sealed class MarketCartSystem : ISimulationSystem
{
    private readonly List<int> _lost = [];

    public string Name => "MarketCarts";

    public void Update(GameSimulation sim)
    {
        if (sim.State.MarketCarts.Count == 0) return;
        _lost.Clear();
        foreach (var cart in sim.State.MarketCarts.Values)
            if (!sim.State.Buildings.TryGetValue(cart.HomeBuildingId, out var home) || home.OwnerId != cart.OwnerId
                || !MarketCartRules.IsActiveWarehouse(sim, home, out _))
                _lost.Add(cart.Id);
        foreach (var id in _lost)
        {
            var cart = sim.State.MarketCarts[id];
            sim.State.MarketCarts.Remove(id);
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.MarketCartLost, cart.OwnerId) { EntityId = id, Value = cart.HomeBuildingId });
        }

        foreach (var cart in sim.State.MarketCarts.Values)
            if (cart.Activity == MarketCartActivity.Moving) Advance(sim, cart);
    }

    private static void Advance(GameSimulation sim, MarketCartState cart)
    {
        const double dt = SimConstants.FixedDeltaSeconds;
        if (cart.WaypointIndex < 1 || cart.WaypointIndex >= cart.Waypoints.Count)
        {
            MarketCartRules.Arrive(cart);
            return;
        }
        if (cart.CheckedLayoutVersion != sim.Grid.LayoutVersion)
        {
            cart.CheckedLayoutVersion = sim.Grid.LayoutVersion;
            if (!PathClear(sim, cart) && !Replan(sim, cart)) return;
        }

        var wp = cart.Waypoints[cart.WaypointIndex];
        var dx = wp.X - cart.X;
        var dy = wp.Y - cart.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        var alignment = 1.0;
        if (dist > 1e-9)
        {
            var desired = MarketCartRules.HeadingDegrees(cart.X, cart.Y, wp.X, wp.Y);
            var diff = MarketCartRules.DeltaDegrees(cart.Rotation, desired);
            var maxTurn = MarketCartRules.TurnRateDegreesPerSecond * dt;
            cart.Rotation = MarketCartRules.NormalizeDegrees(cart.Rotation + Math.Clamp(diff, -maxTurn, maxTurn));
            var left = Math.Abs(MarketCartRules.DeltaDegrees(cart.Rotation, desired));
            alignment = left > 90 ? 0 : left > 45 ? 0.5 : 1.0;
        }

        var step = MarketCartRules.Def(sim).SpeedTilesPerSecond * MarketCartRules.SpeedFactor(sim, cart.X, cart.Y) * alignment * dt;
        var isFinal = cart.WaypointIndex == cart.Waypoints.Count - 1;
        if (isFinal && dist < MarketCartRules.ArrivalSlowdownDistance)
            step *= Math.Max(MarketCartRules.ArrivalMinSpeedFactor, dist / MarketCartRules.ArrivalSlowdownDistance);
        if (step <= 0) return;
        if (step >= dist)
        {
            cart.X = wp.X;
            cart.Y = wp.Y;
            cart.WaypointIndex++;
            if (isFinal) MarketCartRules.Arrive(cart);
            return;
        }
        cart.X += dx / dist * step;
        cart.Y += dy / dist * step;
    }

    /// <summary>The segments still ahead (from the start of the current one) are free for the cart's radius.</summary>
    private static bool PathClear(GameSimulation sim, MarketCartState cart)
    {
        var nav = LandNavigation.For(sim);
        for (var i = cart.WaypointIndex; i < cart.Waypoints.Count; i++)
        {
            var (a, b) = (cart.Waypoints[i - 1], cart.Waypoints[i]);
            if (!nav.LineOfSight(a.X, a.Y, b.X, b.Y, cart.OwnerId, MarketCartRules.Radius)) return false;
        }
        return true;
    }

    /// <summary>Plans again from the current position to the target; stops the cart there if it is unreachable.</summary>
    private static bool Replan(GameSimulation sim, MarketCartState cart)
    {
        var target = cart.Waypoints[^1];
        var path = MarketCartRules.FindPath(sim, cart, target.X, target.Y);
        if (path is null || path.Count == 0)
        {
            MarketCartRules.Arrive(cart);
            return false;
        }
        MarketCartRules.StartMove(sim, cart, path);
        return true;
    }
}
