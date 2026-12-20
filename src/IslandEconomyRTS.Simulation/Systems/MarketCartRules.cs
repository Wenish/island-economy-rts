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
/// <item>The player steers it like a ship. It drives over the land of its island: any road tile (own or foreign, also
/// bridges and quays) or free grass, beach and forest; never water, rock, rivers without a bridge, lakes or buildings.
/// Grid A* over the four orthogonal neighbours in fixed order, ties broken by insertion order. Roads are preferred
/// through the step cost: roads move at the cart speed (paved roads and plazas faster, the slower tile of a step
/// counts as in DD-058), open land at offRoadSpeedFactor.</item>
/// <item>Within tradeRange tiles of an own warehouse of the island it loads and unloads that settlement's inventory;
/// within range of a foreign warehouse it buys and sells through that settlement's trade menu (DD-061).</item>
/// </list></summary>
public static class MarketCartRules
{
    /// <summary>A move target on a blocked tile (e.g. a building) snaps to the nearest passable tile within this radius.</summary>
    public const int MoveTargetSnapRadius = 4;

    private const int MaxSpeedPercent = 250;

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

    /// <summary>A tile of island <paramref name="island"/> the cart may drive on.</summary>
    public static bool IsPassable(GameSimulation sim, TilePos p, int island)
    {
        if (!sim.Map.InBounds(p) || sim.Map.GetIslandIndex(p) != island) return false;
        var idx = sim.Map.Index(p);
        if (sim.Grid.HasRoad(idx)) return true;
        return sim.Grid.BuildingAt(idx) == 0 && TerrainInfo.IsBuildable(sim.Map.GetTerrain(idx));
    }

    /// <summary>Movement speed on the tile in percent of the cart speed.</summary>
    public static int SpeedPercent(GameSimulation sim, TilePos p)
    {
        if (sim.Grid.HasRoad(p)) return sim.Grid.RoadSpeedPercent(p);
        return Math.Max(1, (int)Math.Round(Def(sim).OffRoadSpeedFactor * 100));
    }

    /// <summary>Speed percent of the step between two neighbouring tiles (the slower tile counts).</summary>
    public static int StepPercent(GameSimulation sim, TilePos a, TilePos b) => Math.Min(SpeedPercent(sim, a), SpeedPercent(sim, b));

    // ---- paths ----

    /// <summary>Cheapest path from <paramref name="from"/> to <paramref name="to"/> (both included) over passable
    /// tiles of the island, or null. <paramref name="from"/> itself may be blocked (a building placed under the cart).</summary>
    public static List<TilePos>? FindPath(GameSimulation sim, TilePos from, TilePos to, int island)
    {
        if (from == to) return [from];
        if (!IsPassable(sim, to, island)) return null;
        var map = sim.Map;
        var start = map.Index(from);
        var goal = map.Index(to);
        var minStep = 10000 / MaxSpeedPercent;
        var g = new Dictionary<int, int> { [start] = 0 };
        var came = new Dictionary<int, int>();
        var closed = new HashSet<int>();
        var open = new PriorityQueue<int, (int F, int Seq)>();
        var seq = 0;
        open.Enqueue(start, (from.ManhattanDistance(to) * minStep, seq++));
        while (open.TryDequeue(out var cur, out _))
        {
            if (!closed.Add(cur)) continue;
            if (cur == goal) break;
            var cp = map.PosOf(cur);
            foreach (var d in TilePos.Orthogonal)
            {
                var np = cp.Offset(d.X, d.Y);
                if (!IsPassable(sim, np, island)) continue;
                var ni = map.Index(np);
                if (closed.Contains(ni)) continue;
                var cost = g[cur] + 10000 / StepPercent(sim, cp, np);
                if (g.TryGetValue(ni, out var old) && old <= cost) continue;
                g[ni] = cost;
                came[ni] = cur;
                open.Enqueue(ni, (cost + np.ManhattanDistance(to) * minStep, seq++));
            }
        }
        if (!came.ContainsKey(goal)) return null;
        var path = new List<TilePos>();
        for (var i = goal; i != start; i = came[i]) path.Add(map.PosOf(i));
        path.Add(from);
        path.Reverse();
        return path;
    }

    /// <summary>The target itself if passable, else the nearest passable tile of the island within
    /// <see cref="MoveTargetSnapRadius"/> (squared distance, then row-major order). Null if none.</summary>
    public static TilePos? SnapTarget(GameSimulation sim, TilePos target, int island)
    {
        if (IsPassable(sim, target, island)) return target;
        TilePos? best = null;
        var bestDist = int.MaxValue;
        for (var dy = -MoveTargetSnapRadius; dy <= MoveTargetSnapRadius; dy++)
        for (var dx = -MoveTargetSnapRadius; dx <= MoveTargetSnapRadius; dx++)
        {
            var p = target.Offset(dx, dy);
            var dist = dx * dx + dy * dy;
            if (dist >= bestDist || !IsPassable(sim, p, island)) continue;
            best = p;
            bestDist = dist;
        }
        return best;
    }

    /// <summary>Where a requested cart appears: the first passable tile next to the building (road tiles first).</summary>
    public static TilePos? SpawnTile(GameSimulation sim, BuildingState home, BuildingDefinition def)
    {
        var island = sim.Map.GetIslandIndex(home.Origin);
        var adjacent = Footprint.AdjacentTiles(home.Origin, def.Footprint.Width, def.Footprint.Height, home.Rotation);
        foreach (var t in adjacent)
            if (sim.Grid.HasRoad(t) && IsPassable(sim, t, island)) return t;
        foreach (var t in adjacent)
            if (IsPassable(sim, t, island)) return t;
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

    /// <summary>The cart is within trade range of the building.</summary>
    public static bool InRange(GameSimulation sim, MarketCartState cart, BuildingState b, BuildingDefinition def) =>
        DistanceToFootprint(cart.CurrentTile, b, def) <= Def(sim).TradeRange;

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

    /// <summary>Creates a cart standing on <paramref name="tile"/> next to its home building.</summary>
    public static MarketCartState Create(GameSimulation sim, BuildingState home, TilePos tile)
    {
        var cart = new MarketCartState
        {
            Id = sim.State.AllocateEntityId(),
            OwnerId = home.OwnerId,
            HomeBuildingId = home.Id,
            SettlementId = home.SettlementId,
            IslandId = sim.Map.GetIsland(home.Origin)?.Id ?? "",
            Tile = tile,
            Target = tile,
        };
        cart.Name = $"Market Cart {cart.Id}";
        for (var i = 0; i < Def(sim).CargoSlots; i++) cart.Cargo.Add(new CargoSlot());
        UpdatePosition(cart);
        sim.State.MarketCarts[cart.Id] = cart;
        return cart;
    }

    /// <summary>Plans the drive to <paramref name="target"/> (already snapped). A cart between two tiles first finishes
    /// its current step. Returns null (nothing changed) if the target cannot be reached.</summary>
    public static List<TilePos>? PlanMove(GameSimulation sim, MarketCartState cart, TilePos target)
    {
        var island = IslandIndex(sim, cart);
        var midStep = cart.Path.Count > 0 && cart.Progress > 0 && cart.CurrentTile != cart.NextTile;
        var from = midStep ? cart.NextTile : cart.CurrentTile;
        var path = FindPath(sim, from, target, island);
        if (path is null) return null;
        if (midStep) path.Insert(0, cart.CurrentTile);
        return path;
    }

    public static void StartMove(MarketCartState cart, List<TilePos> path, TilePos target)
    {
        var progress = path.Count > 1 && path[0] == cart.CurrentTile && path[1] == cart.NextTile ? cart.Progress : 0;
        cart.Tile = path[0];
        cart.Target = target;
        cart.Path.Clear();
        cart.PathIndex = 0;
        cart.Progress = 0;
        if (path.Count < 2)
        {
            cart.Activity = MarketCartActivity.Idle;
            UpdatePosition(cart);
            return;
        }
        cart.Path.AddRange(path);
        cart.Progress = progress;
        cart.Activity = MarketCartActivity.Moving;
        UpdatePosition(cart);
    }

    /// <summary>Stops the cart: one between two tiles finishes its current step first.</summary>
    public static void Stop(MarketCartState cart)
    {
        if (cart.Activity == MarketCartActivity.Moving && cart.Path.Count > 1 && cart.Progress > 0 && cart.CurrentTile != cart.NextTile)
        {
            var (a, b) = (cart.CurrentTile, cart.NextTile);
            var progress = cart.Progress;
            cart.Path.Clear();
            cart.Path.Add(a);
            cart.Path.Add(b);
            cart.PathIndex = 0;
            cart.Progress = progress;
            cart.Tile = a;
            cart.Target = b;
            return;
        }
        Arrive(cart, cart.CurrentTile);
    }

    public static void Arrive(MarketCartState cart, TilePos tile)
    {
        cart.Tile = tile;
        cart.Path.Clear();
        cart.PathIndex = 0;
        cart.Progress = 0;
        cart.Activity = MarketCartActivity.Idle;
        UpdatePosition(cart);
    }

    public static void UpdatePosition(MarketCartState cart)
    {
        var a = cart.CurrentTile;
        var b = cart.NextTile;
        cart.X = a.X + 0.5 + (b.X - a.X) * cart.Progress;
        cart.Y = a.Y + 0.5 + (b.Y - a.Y) * cart.Progress;
    }
}

/// <summary>DD-062: removes market carts whose home building is gone and drives the others along their paths. Runs
/// after logistics. A path blocked by a new building is planned again from the next tile; if the target can no longer
/// be reached the cart stops there.</summary>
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

        var step = MarketCartRules.Def(sim).SpeedTilesPerSecond * SimConstants.FixedDeltaSeconds;
        foreach (var cart in sim.State.MarketCarts.Values)
            if (cart.Activity == MarketCartActivity.Moving) Advance(sim, cart, step);
    }

    private static void Advance(GameSimulation sim, MarketCartState cart, double step)
    {
        if (cart.Path.Count < 2 || cart.PathIndex >= cart.Path.Count - 1)
        {
            MarketCartRules.Arrive(cart, cart.CurrentTile);
            return;
        }
        var island = MarketCartRules.IslandIndex(sim, cart);
        if (cart.Progress == 0 && !MarketCartRules.IsPassable(sim, cart.NextTile, island) && !Replan(sim, cart, island)) return;
        cart.Progress += step * MarketCartRules.StepPercent(sim, cart.CurrentTile, cart.NextTile) / 100.0;
        while (cart.Progress >= 1.0 && cart.PathIndex < cart.Path.Count - 1)
        {
            cart.Progress -= 1.0;
            cart.PathIndex++;
            if (cart.PathIndex >= cart.Path.Count - 1) break;
            if (!MarketCartRules.IsPassable(sim, cart.NextTile, island) && !Replan(sim, cart, island)) return;
        }
        if (cart.PathIndex >= cart.Path.Count - 1)
        {
            MarketCartRules.Arrive(cart, cart.Path[^1]);
            return;
        }
        MarketCartRules.UpdatePosition(cart);
    }

    /// <summary>Plans again from the current tile; stops the cart there if the target is unreachable.</summary>
    private static bool Replan(GameSimulation sim, MarketCartState cart, int island)
    {
        var here = cart.CurrentTile;
        var path = MarketCartRules.FindPath(sim, here, cart.Target, island);
        if (path is null || path.Count < 2)
        {
            MarketCartRules.Arrive(cart, here);
            return false;
        }
        cart.Tile = here;
        cart.Path.Clear();
        cart.Path.AddRange(path);
        cart.PathIndex = 0;
        cart.Progress = 0;
        return true;
    }
}
