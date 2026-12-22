using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Pipeline step 4: carts and transport jobs (GDD §9.3–9.4).
/// <para>Carts: every completed warehouse (Trading Post / Marketplace) owns <c>cartCount</c> carts that rest
/// on its centre tile. Every job is a round trip from the cart's home warehouse along road paths
/// (<see cref="RoadPathfinder"/>):</para>
/// <list type="bullet">
/// <item>Pickup: home → producer (take output) → home (deposit into the settlement inventory).</item>
/// <item>Delivery: load at home from the inventory → processor (fill input storage) → home.</item>
/// </list>
/// <para>Reservations on creation: pickup reserves the producer's output (<c>OutgoingReserved</c>) and the
/// settlement capacity (<c>ReservedIn</c>); delivery takes the goods from the inventory immediately (the cart
/// carries them) and reserves the processor's input space (<c>IncomingReserved</c>). Idle carts look for work
/// every <c>balance.cartAssignIntervalTicks</c>: highest fill ratio wins (output fill for pickups, missing input
/// for deliveries), ties by ascending building id, only buildings touching the cart's road network.</para>
/// <para>Safe cancellation (checked whenever the grid changes): a job whose building disappeared or became
/// unreachable is cancelled and its reservations released. Goods on a cart are never lost or duplicated:
/// they are delivered, or brought home and put back into the settlement inventory (even above capacity).
/// If the cart cannot reach its home any more, or its home warehouse is gone, the cargo is put into the
/// settlement inventory immediately (carts of a removed warehouse are deleted; a stranded cart snaps
/// home).</para></summary>
public sealed class LogisticsSystem : ISimulationSystem
{
    private readonly RoadPathfinder _paths = new();
    private readonly List<int> _cartsToRemove = [];
    private readonly Dictionary<int, int> _cartCounts = [];
    private int _validatedVersion = int.MinValue;
    // Completed buildings with a recipe per settlement (building iteration = ascending id order), rebuilt when the
    // grid version changes (construction, demolish, upgrade and road changes all bump it). Derived cache only.
    private readonly Dictionary<int, List<BuildingState>> _producersBySettlement = [];
    private int _producersVersion = int.MinValue;
    private static readonly List<BuildingState> NoProducers = [];

    public string Name => "Logistics";

    public RoadPathfinder Paths => _paths;

    /// <summary>Validation only reacts to grid changes: a pass is forced after loading only if the state was saved
    /// with a grid change not yet processed (<see cref="GameState.LogisticsResyncPending"/>), so a loaded sim
    /// continues exactly like the original.</summary>
    public void Initialize(GameSimulation sim) =>
        _validatedVersion = sim.State.LogisticsResyncPending ? int.MinValue : sim.Grid.LayoutVersion;

    public void Update(GameSimulation sim)
    {
        if (_validatedVersion != sim.Grid.LayoutVersion)
        {
            SyncCarts(sim);
            ValidateJobsAndPaths(sim);
            _validatedVersion = sim.Grid.LayoutVersion;
            sim.State.LogisticsResyncPending = false;
        }

        var step = sim.Content.Balance.CartSpeedTilesPerSecond * SimConstants.FixedDeltaSeconds;
        var grid = sim.Grid.HasFastRoads ? sim.Grid : null;
        foreach (var cart in sim.State.Carts.Values)
        {
            if (cart.Activity == CartActivity.Idle) continue;
            if (Move(cart, step, grid)) OnArrived(sim, cart);
        }

        if (SimTime.IsDue(sim.State.Tick, Math.Max(1, sim.Content.Balance.CartAssignIntervalTicks)))
            AssignJobs(sim);
    }

    // ---------------- carts ----------------

    private void SyncCarts(GameSimulation sim)
    {
        var state = sim.State;
        _cartsToRemove.Clear();
        _cartCounts.Clear();
        foreach (var cart in state.Carts.Values)
        {
            if (!state.Buildings.TryGetValue(cart.HomeBuildingId, out var home) || home.Construction != ConstructionState.Completed
                || sim.Content.FindBuilding(home.DefId) is not { IsWarehouse: true })
            {
                _cartsToRemove.Add(cart.Id);
                continue;
            }
            _cartCounts[home.Id] = _cartCounts.GetValueOrDefault(home.Id) + 1;
        }
        foreach (var id in _cartsToRemove) RemoveCart(sim, state.Carts[id]);

        foreach (var b in state.Buildings.Values)
        {
            if (b.Construction != ConstructionState.Completed) continue;
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null || !def.IsWarehouse || def.CartCount <= 0) continue;
            var missing = def.CartCount - _cartCounts.GetValueOrDefault(b.Id);
            var home = EconomyUtil.CenterTile(def, b);
            for (var i = 0; i < missing; i++)
            {
                var cart = new CartState
                {
                    Id = state.AllocateEntityId(),
                    OwnerId = b.OwnerId,
                    SettlementId = b.SettlementId,
                    HomeBuildingId = b.Id,
                    HomeTile = home,
                };
                SetIdle(cart);
                state.Carts[cart.Id] = cart;
            }
        }
    }

    /// <summary>Home warehouse gone: finish or cancel its job without losing goods, then delete the cart.</summary>
    private static void RemoveCart(GameSimulation sim, CartState cart)
    {
        var settlement = sim.State.Settlements.GetValueOrDefault(cart.SettlementId);
        if (cart.JobId != 0 && sim.State.TransportJobs.TryGetValue(cart.JobId, out var job))
        {
            if (job.Kind == TransportJobKind.Pickup && job.Status == TransportJobStatus.Delivering)
                CompletePickupDeposit(sim, cart, job);
            else
                CancelJob(sim, cart, job);
        }
        if (settlement is not null && cart.CargoResource is not null && cart.CargoAmount > 0)
            ReturnCargo(settlement, cart);
        sim.State.Carts.Remove(cart.Id);
    }

    private static void SetIdle(CartState cart)
    {
        cart.Activity = CartActivity.Idle;
        cart.JobId = 0;
        cart.Path.Clear();
        cart.PathIndex = 0;
        cart.Progress = 0;
        cart.X = cart.HomeTile.X + 0.5;
        cart.Y = cart.HomeTile.Y + 0.5;
    }

    private static void SetPath(CartState cart, TilePos[] path)
    {
        cart.Path.Clear();
        cart.Path.AddRange(path);
        cart.PathIndex = 0;
        cart.Progress = 0;
        UpdatePosition(cart);
    }

    /// <summary>Advances along the path; returns true when the last tile is reached. DD-058: with
    /// <paramref name="grid"/> (paved roads exist) the current segment's speed scales the step: the slower of its
    /// two tiles counts, so a cart only speeds up between two paved or plaza tiles.</summary>
    private static bool Move(CartState cart, double step, World.GridIndex? grid)
    {
        if (cart.Path.Count == 0) return true;
        if (cart.PathIndex >= cart.Path.Count - 1)
        {
            cart.Progress = 0;
            UpdatePosition(cart);
            return true;
        }
        cart.Progress += grid is null ? step : step * SegmentFactor(grid, cart);
        while (cart.Progress >= 1.0 && cart.PathIndex < cart.Path.Count - 1)
        {
            cart.Progress -= 1.0;
            cart.PathIndex++;
        }
        var arrived = cart.PathIndex >= cart.Path.Count - 1;
        if (arrived) cart.Progress = 0;
        UpdatePosition(cart);
        return arrived;
    }

    private static double SegmentFactor(World.GridIndex grid, CartState cart)
    {
        var percent = Math.Min(grid.RoadSpeedPercent(cart.CurrentTile), grid.RoadSpeedPercent(cart.NextTile));
        return percent == 100 ? 1.0 : percent / 100.0;
    }

    private static void UpdatePosition(CartState cart)
    {
        var a = cart.CurrentTile;
        var b = cart.NextTile;
        cart.X = a.X + 0.5 + (b.X - a.X) * cart.Progress;
        cart.Y = a.Y + 0.5 + (b.Y - a.Y) * cart.Progress;
    }

    // ---------------- arrival ----------------

    private void OnArrived(GameSimulation sim, CartState cart)
    {
        var state = sim.State;
        var settlement = state.Settlements[cart.SettlementId];
        state.TransportJobs.TryGetValue(cart.JobId, out var job);

        switch (cart.Activity)
        {
            case CartActivity.ToSource when job is { Kind: TransportJobKind.Pickup }:
            {
                if (!state.Buildings.TryGetValue(job.SourceBuildingId, out var source))
                {
                    CancelJob(sim, cart, job);
                    GoHome(sim, cart);
                    return;
                }
                var taken = Math.Min(job.Amount, ProductionRules.Amount(source.OutputStorage, job.Resource));
                ProductionRules.Add(source.OutgoingReserved, job.Resource, -Math.Min(job.Amount, ProductionRules.Amount(source.OutgoingReserved, job.Resource)));
                if (taken > 0) ProductionRules.Add(source.OutputStorage, job.Resource, -taken);
                if (taken < job.Amount) ProductionRules.Add(settlement.ReservedIn, job.Resource, -(job.Amount - taken));
                job.Amount = taken;
                if (taken == 0)
                {
                    state.TransportJobs.Remove(job.Id);
                    cart.JobId = 0;
                    GoHome(sim, cart);
                    return;
                }
                cart.CargoResource = job.Resource;
                cart.CargoAmount = taken;
                job.Status = TransportJobStatus.Delivering;
                cart.Activity = CartActivity.ToDestination;
                var path = _paths.ToTile(sim, cart.OwnerId, cart.CurrentTile, cart.HomeTile);
                if (path is null)
                {
                    CompletePickupDeposit(sim, cart, job);
                    SetIdle(cart);
                }
                else SetPath(cart, path);
                return;
            }
            case CartActivity.ToDestination when job is { Kind: TransportJobKind.Pickup }:
                CompletePickupDeposit(sim, cart, job);
                SetIdle(cart);
                return;
            case CartActivity.ToDestination when job is { Kind: TransportJobKind.Delivery }:
            {
                // DD-049: a destination that burned down meanwhile gets nothing; the cart brings the cargo back.
                if (state.Buildings.TryGetValue(job.DestinationBuildingId, out var dest) && !dest.IsRuin)
                {
                    ProductionRules.Add(dest.IncomingReserved, job.Resource, -Math.Min(job.Amount, ProductionRules.Amount(dest.IncomingReserved, job.Resource)));
                    ProductionRules.Add(dest.InputStorage, job.Resource, cart.CargoAmount);
                    cart.CargoAmount = 0;
                    cart.CargoResource = null;
                }
                state.TransportJobs.Remove(job.Id);
                cart.JobId = 0;
                GoHome(sim, cart);
                return;
            }
            default:
                // Returning (or a job vanished): back home, put any cargo back into the inventory.
                if (job is not null) CancelJob(sim, cart, job);
                if (cart.CargoAmount > 0) ReturnCargo(settlement, cart);
                SetIdle(cart);
                return;
        }
    }

    private void GoHome(GameSimulation sim, CartState cart)
    {
        cart.Activity = CartActivity.Returning;
        var path = _paths.ToTile(sim, cart.OwnerId, cart.CurrentTile, cart.HomeTile);
        if (path is null)
        {
            if (cart.CargoAmount > 0) ReturnCargo(sim.State.Settlements[cart.SettlementId], cart);
            SetIdle(cart);
            return;
        }
        SetPath(cart, path);
    }

    private static void CompletePickupDeposit(GameSimulation sim, CartState cart, TransportJobState job)
    {
        var settlement = sim.State.Settlements[cart.SettlementId];
        ProductionRules.Add(settlement.ReservedIn, job.Resource, -Math.Min(job.Amount, ProductionRules.Amount(settlement.ReservedIn, job.Resource)));
        if (cart.CargoAmount > 0) ReturnCargo(settlement, cart);
        sim.State.TransportJobs.Remove(job.Id);
        cart.JobId = 0;
    }

    /// <summary>Puts the cart's cargo into the settlement inventory (no capacity cap: goods are never lost).</summary>
    private static void ReturnCargo(SettlementState settlement, CartState cart)
    {
        if (cart.CargoResource is not null && cart.CargoAmount > 0)
            settlement.Inventory[cart.CargoResource] = settlement.GetAmount(cart.CargoResource) + cart.CargoAmount;
        cart.CargoAmount = 0;
        cart.CargoResource = null;
    }

    /// <summary>Releases the job's reservations and removes it. Cargo stays on the cart.</summary>
    private static void CancelJob(GameSimulation sim, CartState cart, TransportJobState job)
    {
        var state = sim.State;
        var settlement = state.Settlements.GetValueOrDefault(job.SettlementId);
        if (job.Kind == TransportJobKind.Pickup)
        {
            if (job.Status == TransportJobStatus.PickingUp && state.Buildings.TryGetValue(job.SourceBuildingId, out var src))
                ProductionRules.Add(src.OutgoingReserved, job.Resource, -Math.Min(job.Amount, ProductionRules.Amount(src.OutgoingReserved, job.Resource)));
            if (settlement is not null)
                ProductionRules.Add(settlement.ReservedIn, job.Resource, -Math.Min(job.Amount, ProductionRules.Amount(settlement.ReservedIn, job.Resource)));
        }
        else if (state.Buildings.TryGetValue(job.DestinationBuildingId, out var dest))
        {
            ProductionRules.Add(dest.IncomingReserved, job.Resource, -Math.Min(job.Amount, ProductionRules.Amount(dest.IncomingReserved, job.Resource)));
        }
        job.Status = TransportJobStatus.Cancelled;
        state.TransportJobs.Remove(job.Id);
        cart.JobId = 0;
    }

    // ---------------- validation ----------------

    private void ValidateJobsAndPaths(GameSimulation sim)
    {
        var state = sim.State;
        foreach (var cart in state.Carts.Values)
        {
            if (cart.Activity == CartActivity.Idle) continue;
            state.TransportJobs.TryGetValue(cart.JobId, out var job);

            // Target building still there?
            if (job is not null)
            {
                var targetId = job.Kind == TransportJobKind.Pickup
                    ? (job.Status == TransportJobStatus.PickingUp ? job.SourceBuildingId : 0)
                    : job.DestinationBuildingId;
                // A road cut behind an approaching cart can leave the last path tiles
                // intact while separating the mine from the cart's home warehouse.
                if (targetId != 0 && (!state.Buildings.TryGetValue(targetId, out var target)
                    || (sim.Content.GetBuilding(target.DefId) is { Mining: not null } targetDef
                        && sim.Grid.MineRoadNetwork(target.Origin, targetDef, target.Rotation, target.OwnerId) != sim.Grid.NetworkAt(cart.HomeTile))))
                {
                    CancelJob(sim, cart, job);
                    RepathHome(sim, cart);
                    continue;
                }
            }
            else if (cart.Activity != CartActivity.Returning)
            {
                RepathHome(sim, cart);
                continue;
            }

            if (PathValid(sim, cart)) continue;
            var path = PathToTarget(sim, cart, job, RepathStart(cart));
            if (path is not null)
            {
                SetPath(cart, path);
                continue;
            }
            // Target unreachable.
            if (job is not null && !(job.Kind == TransportJobKind.Pickup && job.Status == TransportJobStatus.Delivering))
            {
                CancelJob(sim, cart, job);
                RepathHome(sim, cart);
            }
            else
            {
                // Heading home and home unreachable: deposit now, snap home.
                if (job is not null) CompletePickupDeposit(sim, cart, job);
                if (cart.CargoAmount > 0) ReturnCargo(state.Settlements[cart.SettlementId], cart);
                SetIdle(cart);
            }
        }
    }

    private void RepathHome(GameSimulation sim, CartState cart)
    {
        cart.Activity = CartActivity.Returning;
        var path = _paths.ToTile(sim, cart.OwnerId, RepathStart(cart), cart.HomeTile);
        if (path is null)
        {
            if (cart.CargoAmount > 0) ReturnCargo(sim.State.Settlements[cart.SettlementId], cart);
            SetIdle(cart);
            return;
        }
        SetPath(cart, path);
    }

    private static TilePos RepathStart(CartState cart) => cart.Progress >= 0.5 ? cart.NextTile : cart.CurrentTile;

    private TilePos[]? PathToTarget(GameSimulation sim, CartState cart, TransportJobState? job, TilePos start)
    {
        if (job is null || cart.Activity == CartActivity.Returning) return _paths.ToTile(sim, cart.OwnerId, start, cart.HomeTile);
        if (job.Kind == TransportJobKind.Pickup)
        {
            if (job.Status == TransportJobStatus.PickingUp)
                return sim.State.Buildings.TryGetValue(job.SourceBuildingId, out var src) ? _paths.ToBuilding(sim, cart.OwnerId, start, src) : null;
            return _paths.ToTile(sim, cart.OwnerId, start, cart.HomeTile);
        }
        return sim.State.Buildings.TryGetValue(job.DestinationBuildingId, out var dest) ? _paths.ToBuilding(sim, cart.OwnerId, start, dest) : null;
    }

    private static bool PathValid(GameSimulation sim, CartState cart)
    {
        for (var i = cart.PathIndex + 1; i < cart.Path.Count; i++)
        {
            var p = cart.Path[i];
            if (!sim.Map.InBounds(p) || !RoadPathfinder.IsNode(sim, sim.Map.Index(p), cart.OwnerId)) return false;
        }
        return true;
    }

    // ---------------- assignment ----------------

    private void AssignJobs(GameSimulation sim)
    {
        var state = sim.State;
        var cap = sim.Content.Balance.CartCapacity;
        if (_producersVersion != sim.Grid.LayoutVersion)
        {
            _producersVersion = sim.Grid.LayoutVersion;
            foreach (var list in _producersBySettlement.Values) list.Clear();
            foreach (var b in state.Buildings.Values)
            {
                if (b.Construction != ConstructionState.Completed || sim.Content.FindBuilding(b.DefId)?.Recipe is null) continue;
                if (!_producersBySettlement.TryGetValue(b.SettlementId, out var list)) _producersBySettlement[b.SettlementId] = list = [];
                list.Add(b);
            }
        }
        foreach (var cart in state.Carts.Values)
        {
            if (cart.Activity != CartActivity.Idle) continue;
            if (!state.Settlements.TryGetValue(cart.SettlementId, out var settlement)) continue;
            var homeNet = sim.Grid.NetworkAt(cart.HomeTile);
            if (homeNet <= 0) continue;

            BuildingState? best = null;
            string? bestRes = null;
            var bestKind = TransportJobKind.Pickup;
            var bestAmount = 0;
            var bestScore = 0.0;

            foreach (var b in _producersBySettlement.GetValueOrDefault(cart.SettlementId) ?? NoProducers)
            {
                var def = sim.Content.FindBuilding(b.DefId)!;
                if (def.Recipe is null) continue;
                var touched = false;
                var touches = false;

                foreach (var output in def.Recipe.Outputs)
                {
                    if (b.PickupBlocked) break; // DD-055
                    var res = output.Resource;
                    var unreserved = ProductionRules.Amount(b.OutputStorage, res) - ProductionRules.Amount(b.OutgoingReserved, res);
                    if (unreserved <= 0 || def.OutputCapacity <= 0) continue;
                    var amount = Math.Min(Math.Min(unreserved, cap), ConstructionRules.FreeCapacity(settlement, res));
                    if (amount <= 0) continue;
                    var score = (double)unreserved / def.OutputCapacity;
                    if (score <= bestScore) continue;
                    if (!touched) { touches = EconomyUtil.TouchesNetwork(sim, def, b, homeNet); touched = true; }
                    if (!touches) break;
                    (best, bestRes, bestKind, bestAmount, bestScore) = (b, res, TransportJobKind.Pickup, amount, score);
                }

                // DD-009: processors with a catchment fetch their inputs with their own carrier.
                if (!b.Enabled || b.FireTicks > 0 || def.InputCapacity <= 0 || def.FetchRadius > 0) continue;
                foreach (var input in def.Recipe.Inputs)
                {
                    var res = input.Resource;
                    var missing = def.InputCapacity - ProductionRules.Amount(b.InputStorage, res) - ProductionRules.Amount(b.IncomingReserved, res);
                    if (missing <= 0) continue;
                    var amount = Math.Min(Math.Min(missing, cap), ConstructionRules.Available(settlement, res));
                    if (amount <= 0) continue;
                    var score = (double)missing / def.InputCapacity;
                    if (score <= bestScore) continue;
                    if (!touched) { touches = EconomyUtil.TouchesNetwork(sim, def, b, homeNet); touched = true; }
                    if (!touches) break;
                    (best, bestRes, bestKind, bestAmount, bestScore) = (b, res, TransportJobKind.Delivery, amount, score);
                }
            }

            if (best is null || bestRes is null) continue;
            var path = _paths.ToBuilding(sim, cart.OwnerId, cart.HomeTile, best);
            if (path is null) continue;

            var job = new TransportJobState
            {
                Id = state.AllocateEntityId(),
                Kind = bestKind,
                SettlementId = settlement.Id,
                Resource = bestRes,
                Amount = bestAmount,
                CartId = cart.Id,
                Priority = (int)Math.Round(bestScore * 100),
                CreatedTick = state.Tick,
            };
            if (bestKind == TransportJobKind.Pickup)
            {
                job.SourceBuildingId = best.Id;
                job.DestinationBuildingId = cart.HomeBuildingId;
                job.Status = TransportJobStatus.PickingUp;
                ProductionRules.Add(best.OutgoingReserved, bestRes, bestAmount);
                ProductionRules.Add(settlement.ReservedIn, bestRes, bestAmount);
                cart.Activity = CartActivity.ToSource;
            }
            else
            {
                job.SourceBuildingId = cart.HomeBuildingId;
                job.DestinationBuildingId = best.Id;
                job.Status = TransportJobStatus.Delivering;
                ConstructionRules.RemoveFromInventory(settlement, bestRes, bestAmount);
                ProductionRules.Add(best.IncomingReserved, bestRes, bestAmount);
                cart.CargoResource = bestRes;
                cart.CargoAmount = bestAmount;
                cart.Activity = CartActivity.ToDestination;
            }
            state.TransportJobs[job.Id] = job;
            cart.JobId = job.Id;
            SetPath(cart, path);
        }
    }
}
