using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Position of a processor's carrier for rendering (tile coordinates, tile centre = +0.5).</summary>
public sealed record CarrierWalker(double X, double Y, bool Returning, string? Resource, int SourceId);

/// <summary>DD-009 (GDD §9.5): every processor with <see cref="BuildingDefinition.FetchRadius"/> sends one
/// walking carrier to a producer in its square catchment and carries the input back. Without a producer
/// in reach the carrier fetches from a warehouse (Trading Post / marketplace) in reach, taking goods from the
/// settlement inventory on arrival. The carrier is independent of the recipe cycle: it only fills
/// <see cref="BuildingState.InputStorage"/>.
/// <para>Walking: buildable tiles of the same settlement without a building (roads are walkable), inside the
/// catchment square. A source is reached when the carrier stands next to one of its tiles. Reservations:
/// the producer's <c>OutgoingReserved</c> and the processor's <c>IncomingReserved</c> are set at dispatch.
/// Goods are never lost or duplicated: a cancelled outbound trip releases both, a blocked loaded carrier
/// waits in place, and goods of a demolished processor go to the settlement inventory.</para></summary>
public static class CarrierRules
{
    public static int StepTicks(GameSimulation sim) =>
        Math.Max(1, (int)Math.Ceiling(SimConstants.TicksPerSecond / sim.Content.Balance.CarrierSpeedTilesPerSecond - 1e-9));

    /// <summary>True if <paramref name="tile"/> is within the Chebyshev catchment of the footprint.</summary>
    public static bool InReach(BuildingDefinition def, TilePos origin, int rotation, TilePos tile)
    {
        if (def.FetchRadius <= 0) return false;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        return Gap(origin.X, origin.X + w - 1, tile.X, tile.X) <= def.FetchRadius
            && Gap(origin.Y, origin.Y + h - 1, tile.Y, tile.Y) <= def.FetchRadius;
    }

    private static int Gap(int aMin, int aMax, int bMin, int bMax) => Math.Max(0, Math.Max(bMin - aMax, aMin - bMax));

    private static bool SourceInReach(GameSimulation sim, BuildingDefinition def, TilePos origin, int rotation, BuildingState source)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var (sw, sh) = EconomyUtil.Size(sim.Content.GetBuilding(source.DefId), source);
        return Gap(origin.X, origin.X + w - 1, source.Origin.X, source.Origin.X + sw - 1) <= def.FetchRadius
            && Gap(origin.Y, origin.Y + h - 1, source.Origin.Y, source.Origin.Y + sh - 1) <= def.FetchRadius;
    }

    private static bool Walkable(GameSimulation sim, int settlement, TilePos tile) =>
        sim.Map.IsBuildable(tile) && sim.Grid.TerritoryAt(tile) == settlement && sim.Grid.BuildingAt(tile) == 0;

    /// <summary>Preview / AI query: the source the carrier would use for <paramref name="resource"/> at this
    /// position (producer preferred, else a warehouse with settlement stock), or null.</summary>
    public static BuildingState? FindSource(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin,
        int rotation, string resource)
    {
        var settlement = sim.Grid.TerritoryAt(origin);
        if (settlement == 0 || sim.Grid.TerritoryOwnerAt(origin) != playerId) return null;
        var result = Search(sim, playerId, settlement, def, origin, rotation, [resource], false);
        return result?.Source;
    }

    private sealed record SearchResult(BuildingState Source, string Resource, List<TilePos>? Path);

    // BFS from the tiles next to the processor, bounded by the catchment square. Fixed neighbour order and
    // ascending wanted priority make the result deterministic. The processor footprint is always blocked
    // (it may not be in the grid yet during a preview).
    private static SearchResult? Search(GameSimulation sim, int playerId, int settlement, BuildingDefinition def,
        TilePos origin, int rotation, IReadOnlyList<string> wanted, bool withPath)
    {
        if (def.FetchRadius <= 0 || wanted.Count == 0) return null;
        var (width, height) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var stockSettlement = sim.State.Settlements.GetValueOrDefault(settlement);
        var producers = new (BuildingState Source, TilePos Node)?[wanted.Count];
        (BuildingState Source, TilePos Node)? warehouse = null;
        var checkedBuildings = new HashSet<int>();
        var previous = new Dictionary<TilePos, TilePos>();
        var queue = new Queue<TilePos>();
        foreach (var start in Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation))
            if (Walkable(sim, settlement, start) && previous.TryAdd(start, start)) queue.Enqueue(start);

        while (queue.TryDequeue(out var node) && producers[0] is null)
        {
            foreach (var delta in TilePos.Orthogonal)
            {
                var next = node.Offset(delta.X, delta.Y);
                if (next.X >= origin.X && next.X < origin.X + width && next.Y >= origin.Y && next.Y < origin.Y + height) continue;
                var id = sim.Grid.BuildingAt(next);
                if (id == 0)
                {
                    if (InReach(def, origin, rotation, next) && Walkable(sim, settlement, next) && previous.TryAdd(next, node))
                        queue.Enqueue(next);
                    continue;
                }
                if (!checkedBuildings.Add(id)) continue;
                var source = sim.State.Buildings[id];
                if (source.SettlementId != settlement || source.OwnerId != playerId || !source.Enabled ||
                    source.Construction != ConstructionState.Completed || !SourceInReach(sim, def, origin, rotation, source)) continue;
                var sdef = sim.Content.GetBuilding(source.DefId);
                if (sdef.IsWarehouse)
                {
                    warehouse ??= (source, node);
                    continue;
                }
                if (sdef.Recipe is null) continue;
                for (var i = 0; i < wanted.Count; i++)
                    if (producers[i] is null && Unreserved(sdef, source, wanted[i]) > 0) producers[i] = (source, node);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var pick = producers[i];
            if (pick is null && warehouse is not null && stockSettlement is not null &&
                ConstructionRules.Available(stockSettlement, wanted[i]) > 0) pick = warehouse;
            if (pick is not { } p) continue;
            List<TilePos>? path = null;
            if (withPath)
            {
                path = [];
                for (var t = p.Node; ; t = previous[t])
                {
                    path.Add(t);
                    if (previous[t] == t) break;
                }
                path.Reverse();
            }
            return new SearchResult(p.Source, wanted[i], path);
        }
        return null;
    }

    private static int Unreserved(BuildingDefinition sdef, BuildingState source, string resource)
    {
        var produces = false;
        foreach (var o in sdef.Recipe!.Outputs) produces |= o.Resource == resource;
        if (!produces) return 0;
        return ProductionRules.Amount(source.OutputStorage, resource) - ProductionRules.Amount(source.OutgoingReserved, resource);
    }

    private static int Missing(BuildingDefinition def, BuildingState b, string resource) =>
        def.InputCapacity - ProductionRules.Amount(b.InputStorage, resource) - ProductionRules.Amount(b.IncomingReserved, resource);

    /// <summary>Sends the carrier of an idle, enabled processor (called at most once per second).</summary>
    internal static void TryDispatch(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        if (b.CarrierPath is not null || !b.Enabled || def.Recipe is null) return;
        // Inputs by largest missing amount, ties by recipe order.
        var inputs = def.Recipe.Inputs;
        var wanted = new List<(string Resource, int Missing, int Order)>(inputs.Count);
        for (var i = 0; i < inputs.Count; i++)
        {
            var missing = Missing(def, b, inputs[i].Resource);
            if (missing > 0) wanted.Add((inputs[i].Resource, missing, i));
        }
        if (wanted.Count == 0) return;
        wanted.Sort(static (x, y) => x.Missing != y.Missing ? y.Missing.CompareTo(x.Missing) : x.Order.CompareTo(y.Order));
        var names = new List<string>(wanted.Count);
        foreach (var w in wanted) names.Add(w.Resource);

        var found = Search(sim, b.OwnerId, b.SettlementId, def, b.Origin, b.Rotation, names, true);
        if (found is null || found.Path is not { Count: > 0 } path) return;
        var res = found.Resource;
        var source = found.Source;
        var sdef = sim.Content.GetBuilding(source.DefId);
        var available = sdef.IsWarehouse
            ? ConstructionRules.Available(sim.State.Settlements[b.SettlementId], res)
            : Unreserved(sdef, source, res);
        var amount = Math.Min(Math.Min(Missing(def, b, res), sim.Content.Balance.CarrierCapacity), available);
        if (amount <= 0) return;
        if (!sdef.IsWarehouse) ProductionRules.Add(source.OutgoingReserved, res, amount);
        ProductionRules.Add(b.IncomingReserved, res, amount);
        b.CarrierSourceId = source.Id;
        b.CarrierResource = res;
        b.CarrierAmount = amount;
        b.CarrierPath = path;
        b.CarrierTicks = 0;
        b.CarrierReturning = false;
    }

    /// <summary>Advances the carrier by one tick (movement, arrival, cancellation).</summary>
    internal static void Step(GameSimulation sim, BuildingState b)
    {
        if (b.CarrierPath is not { Count: > 0 } path) return;
        var step = StepTicks(sim);
        var leg = path.Count * step;
        if (!b.CarrierReturning)
        {
            var valid = sim.State.Buildings.TryGetValue(b.CarrierSourceId, out var source) && source.Enabled &&
                        source.Construction == ConstructionState.Completed;
            for (var i = 0; i < path.Count && valid; i++) valid = Walkable(sim, b.SettlementId, path[i]);
            if (!valid)
            {
                CancelOutbound(sim, b);
                return;
            }
            if (++b.CarrierTicks >= leg) ArriveAtSource(sim, b, source!);
            return;
        }

        // Only the remaining route home matters; a loaded carrier waits until it is free again.
        var remaining = (leg - b.CarrierTicks + step - 1) / step;
        for (var i = 0; i < remaining && i < path.Count; i++)
        {
            if (Walkable(sim, b.SettlementId, path[i])) continue;
            if (b.CarrierAmount <= 0) Clear(b);
            return;
        }
        if (++b.CarrierTicks < leg) return;
        if (b.CarrierAmount > 0 && b.CarrierResource is { } res)
        {
            ProductionRules.Add(b.IncomingReserved, res, -b.CarrierAmount);
            ProductionRules.Add(b.InputStorage, res, b.CarrierAmount);
        }
        Clear(b);
    }

    private static void ArriveAtSource(GameSimulation sim, BuildingState b, BuildingState source)
    {
        var res = b.CarrierResource!;
        var planned = b.CarrierAmount;
        int taken;
        if (sim.Content.GetBuilding(source.DefId).IsWarehouse)
        {
            var settlement = sim.State.Settlements.GetValueOrDefault(b.SettlementId);
            taken = settlement is null ? 0 : Math.Min(planned, ConstructionRules.Available(settlement, res));
            if (taken > 0) ConstructionRules.RemoveFromInventory(settlement!, res, taken);
        }
        else
        {
            ProductionRules.Add(source.OutgoingReserved, res, -planned);
            taken = Math.Min(planned, ProductionRules.Amount(source.OutputStorage, res));
            if (taken > 0) ProductionRules.Add(source.OutputStorage, res, -taken);
        }
        if (taken < planned) ProductionRules.Add(b.IncomingReserved, res, taken - planned);
        b.CarrierAmount = taken;
        b.CarrierReturning = true;
        b.CarrierTicks = 0;
    }

    /// <summary>Releases the outbound reservations and turns the carrier around empty-handed.</summary>
    private static void CancelOutbound(GameSimulation sim, BuildingState b)
    {
        ReleaseOutbound(sim, b);
        if (b.CarrierResource is { } res) ProductionRules.Add(b.IncomingReserved, res, -b.CarrierAmount);
        var leg = b.CarrierPath!.Count * StepTicks(sim);
        b.CarrierTicks = leg - b.CarrierTicks;
        b.CarrierAmount = 0;
        b.CarrierSourceId = 0;
        b.CarrierReturning = true;
    }

    private static void ReleaseOutbound(GameSimulation sim, BuildingState b)
    {
        if (b.CarrierReturning || b.CarrierResource is not { } res || b.CarrierAmount <= 0) return;
        if (sim.State.Buildings.TryGetValue(b.CarrierSourceId, out var source) &&
            !sim.Content.GetBuilding(source.DefId).IsWarehouse)
            ProductionRules.Add(source.OutgoingReserved, res, -b.CarrierAmount);
    }

    private static void Clear(BuildingState b)
    {
        b.CarrierSourceId = 0;
        b.CarrierResource = null;
        b.CarrierAmount = 0;
        b.CarrierPath = null;
        b.CarrierTicks = 0;
        b.CarrierReturning = false;
    }

    /// <summary>Called when the processor is removed: outbound reservations are released, carried goods go to
    /// the settlement inventory (even above capacity, like cart cargo).</summary>
    public static void OnProcessorRemoved(GameSimulation sim, BuildingState b, SettlementState? settlement)
    {
        if (b.CarrierPath is null) return;
        ReleaseOutbound(sim, b);
        if (b.CarrierReturning && b.CarrierAmount > 0 && b.CarrierResource is { } res && settlement is not null)
            settlement.Inventory[res] = settlement.GetAmount(res) + b.CarrierAmount;
        Clear(b);
    }

    /// <summary>Current carrier position for the client, or null while the carrier is at home.</summary>
    public static CarrierWalker? GetCarrier(GameSimulation sim, BuildingState processor)
    {
        if (processor.CarrierPath is not { Count: > 0 } path) return null;
        var def = sim.Content.FindBuilding(processor.DefId);
        if (def is null) return null;
        var step = StepTicks(sim);
        var leg = path.Count * step;
        var outward = processor.CarrierReturning ? leg - processor.CarrierTicks : processor.CarrierTicks;
        var steps = Math.Clamp(outward, 0, leg) / (double)step;
        var index = Math.Min((int)steps, path.Count - 1);
        var end = path[index];
        var (w, h) = EconomyUtil.Size(def, processor);
        var start = index > 0 ? path[index - 1] : new TilePos(
            Math.Clamp(end.X, processor.Origin.X, processor.Origin.X + w - 1),
            Math.Clamp(end.Y, processor.Origin.Y, processor.Origin.Y + h - 1));
        var fraction = Math.Min(1, steps - index);
        return new CarrierWalker(start.X + 0.5 + (end.X - start.X) * fraction, start.Y + 0.5 + (end.Y - start.Y) * fraction,
            processor.CarrierReturning, processor.CarrierResource, processor.CarrierSourceId);
    }
}
