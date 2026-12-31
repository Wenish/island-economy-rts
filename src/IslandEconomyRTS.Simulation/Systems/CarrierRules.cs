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
/// Goods are never lost or duplicated: a cancelled outbound trip releases both, a loaded carrier whose way home
/// is built over takes a new route (or, if it is cut off, hands the goods over directly), and goods of a
/// demolished processor go to the settlement inventory.</para></summary>
public static class CarrierRules
{
    /// <summary>Whole ticks per straight tile, the nearest to the speed in the balance data.</summary>
    public static int StepTicks(GameSimulation sim) =>
        Math.Max(1, (int)Math.Round(SimConstants.TicksPerSecond / sim.Content.Balance.CarrierSpeedTilesPerSecond, MidpointRounding.AwayFromZero));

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
        sim.Grid.IsWalkableGround(tile) && sim.Grid.TerritoryAt(tile) == settlement && !sim.Grid.BlocksWalker(tile, sim.Grid.TerritoryOwnerAt(tile));

    /// <summary>Preview / UI query: the source the carrier would use for <paramref name="resource"/> at this
    /// position (producer preferred, else a warehouse with settlement stock), or null. With
    /// <paramref name="requireStock"/> false a reachable producer counts even while it has nothing to hand over,
    /// so the UI can tell "waiting for goods" from "no source in reach".</summary>
    public static BuildingState? FindSource(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin,
        int rotation, string resource, bool requireStock = true)
    {
        var settlement = sim.Grid.TerritoryAt(origin);
        if (settlement == 0 || sim.Grid.TerritoryOwnerAt(origin) != playerId) return null;
        var result = Search(sim, playerId, settlement, def, origin, rotation, [resource], false, requireStock);
        return result?.Source;
    }

    /// <summary>True if the carrier of a workshop placed there could walk to <paramref name="source"/>, finished or not (DD-130).</summary>
    public static bool Reaches(GameSimulation sim, BuildingDefinition def, TilePos origin, int rotation, BuildingState source)
    {
        var settlement = sim.Grid.TerritoryAt(origin);
        if (def.FetchRadius <= 0 || settlement == 0 || source.SettlementId != settlement || !SourceInReach(sim, def, origin, rotation, source)) return false;
        var (width, height) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        bool Inside(TilePos t) => t.X >= origin.X && t.X < origin.X + width && t.Y >= origin.Y && t.Y < origin.Y + height;
        var found = false;
        new FootPaths.Search(sim.Map).Run(Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation),
            t => !Inside(t) && Walkable(sim, settlement, t), (tile, _) => InReach(def, origin, rotation, tile), (node, _) =>
            {
                foreach (var delta in TilePos.Orthogonal)
                    if (sim.Grid.BuildingAt(node.Offset(delta.X, delta.Y)) == source.Id) return found = true;
                return false;
            }, Roads(sim));
        return found;
    }

    private sealed record SearchResult(BuildingState Source, string Resource, List<TilePos>? Path);

    // DD-010: cheapest walk (8 directions, no corner cutting) from the tiles next to the processor, bounded
    // by the catchment square. Fixed neighbour order, insertion-ordered ties and ascending wanted priority
    // keep the result deterministic. The processor footprint is always blocked (it may not be in the grid
    // yet during a preview).
    private static SearchResult? Search(GameSimulation sim, int playerId, int settlement, BuildingDefinition def,
        TilePos origin, int rotation, IReadOnlyList<string> wanted, bool withPath, bool requireStock = true)
    {
        if (def.FetchRadius <= 0 || wanted.Count == 0) return null;
        var (width, height) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var stockSettlement = sim.State.Settlements.GetValueOrDefault(settlement);
        var producers = new (BuildingState Source, TilePos Node)?[wanted.Count];
        (BuildingState Source, TilePos Node)? warehouse = null;
        var checkedBuildings = new HashSet<int>();
        bool Inside(TilePos t) => t.X >= origin.X && t.X < origin.X + width && t.Y >= origin.Y && t.Y < origin.Y + height;
        bool Walk(TilePos t) => !Inside(t) && Walkable(sim, settlement, t);
        var search = new FootPaths.Search(sim.Map);
        search.Run(Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation), Walk,
            (tile, _) => InReach(def, origin, rotation, tile), (node, _) =>
            {
                foreach (var delta in TilePos.Orthogonal)
                {
                    var next = node.Offset(delta.X, delta.Y);
                    if (Inside(next)) continue;
                    var id = sim.Grid.BuildingAt(next);
                    if (id == 0 || !checkedBuildings.Add(id) || !sim.State.Buildings.TryGetValue(id, out var source)) continue;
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
                        if (producers[i] is null && (Unreserved(sdef, source, wanted[i]) > 0 || !requireStock && Produces(sdef, wanted[i])))
                            producers[i] = (source, node);
                }
                return producers[0] is not null;
            }, Roads(sim));

        for (var i = 0; i < wanted.Count; i++)
        {
            var pick = producers[i];
            if (pick is null && warehouse is not null && stockSettlement is not null &&
                ConstructionRules.Available(stockSettlement, wanted[i]) > 0) pick = warehouse;
            if (pick is not { } p) continue;
            return new SearchResult(p.Source, wanted[i], withPath ? search.PathTo(p.Node) : null);
        }
        return null;
    }

    /// <summary>Ticks for one way of the carrier's trip.</summary>
    public static int WalkTicks(GameSimulation sim, List<TilePos> path) => FootPaths.Ticks(FootPaths.Cost(path, Roads(sim)), StepTicks(sim));

    /// <summary>DD-058: carriers walk faster along paved roads and plazas (null while none exist).</summary>
    private static GridIndex? Roads(GameSimulation sim) => sim.Grid.HasFastRoads ? sim.Grid : null;

    private static bool Produces(BuildingDefinition sdef, string resource)
    {
        foreach (var o in sdef.Recipe!.Outputs)
            if (o.Resource == resource) return true;
        return false;
    }

    private static int Unreserved(BuildingDefinition sdef, BuildingState source, string resource)
    {
        if (!Produces(sdef, resource)) return 0;
        return ProductionRules.Amount(source.OutputStorage, resource) - ProductionRules.Amount(source.OutgoingReserved, resource);
    }

    private static int Missing(BuildingDefinition def, BuildingState b, string resource) =>
        def.InputCapacity - ProductionRules.Amount(b.InputStorage, resource) - ProductionRules.Amount(b.IncomingReserved, resource);

    /// <summary>Completed, enabled producers and warehouses per settlement: every building <see cref="Search"/> may pick
    /// as a source. Valid while no building is added, removed, enabled, disabled or completed.</summary>
    internal static void CollectSources(GameSimulation sim, Dictionary<int, List<BuildingState>> into)
    {
        foreach (var list in into.Values) list.Clear();
        foreach (var source in sim.State.Buildings.Values)
        {
            if (!source.Enabled || source.Construction != ConstructionState.Completed) continue;
            var sdef = sim.Content.FindBuilding(source.DefId);
            if (sdef is null || !sdef.IsWarehouse && sdef.Recipe is null) continue;
            if (!into.TryGetValue(source.SettlementId, out var list)) into[source.SettlementId] = list = [];
            list.Add(source);
        }
    }

    /// <summary>False when no source in reach could hand over any wanted resource right now, so <see cref="Search"/>
    /// cannot find one either (it applies the same checks plus reachability).</summary>
    private static bool AnySourceInReach(GameSimulation sim, BuildingDefinition def, BuildingState b,
        IReadOnlyList<BuildingState> sources, List<string> wanted)
    {
        var stock = sim.State.Settlements.GetValueOrDefault(b.SettlementId);
        foreach (var source in sources)
        {
            if (source.OwnerId != b.OwnerId || source.Id == b.Id || !SourceInReach(sim, def, b.Origin, b.Rotation, source)) continue;
            var sdef = sim.Content.GetBuilding(source.DefId);
            foreach (var resource in wanted)
            {
                if (sdef.IsWarehouse ? stock is not null && ConstructionRules.Available(stock, resource) > 0
                        : Unreserved(sdef, source, resource) > 0)
                    return true;
            }
        }
        return false;
    }

    /// <summary>Sends the carrier of an idle, enabled processor (called at most once per second).
    /// <paramref name="sources"/> (from <see cref="CollectSources"/>) lets it skip the walk search when nothing in
    /// reach has stock.</summary>
    internal static void TryDispatch(GameSimulation sim, BuildingDefinition def, BuildingState b,
        IReadOnlyList<BuildingState>? sources = null)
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
        if (sources is not null && !AnySourceInReach(sim, def, b, sources, names)) return;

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
        var leg = WalkTicks(sim, path);
        bool Walk(TilePos t) => Walkable(sim, b.SettlementId, t);
        if (!b.CarrierReturning)
        {
            var valid = sim.State.Buildings.TryGetValue(b.CarrierSourceId, out var source) && source.Enabled &&
                        source.Construction == ConstructionState.Completed && FootPaths.PrefixValid(path, path.Count, Walk);
            if (!valid)
            {
                CancelOutbound(sim, b);
                return;
            }
            if (++b.CarrierTicks >= leg) ArriveAtSource(sim, b, source!);
            return;
        }

        // Only the remaining route home matters. A loaded carrier whose way home was built over walks a new
        // route from where it stands; if none exists it hands the goods over directly instead of waiting forever.
        var remaining = FootPaths.IndexAt(path, leg - b.CarrierTicks, step, Roads(sim)) + 1;
        if (!FootPaths.PrefixValid(path, remaining, Walk))
        {
            if (b.CarrierAmount <= 0)
            {
                Clear(b);
                return;
            }
            if (RouteHome(sim, b, path[remaining - 1]) is { } detour)
            {
                b.CarrierPath = detour;
                b.CarrierTicks = 0;
                return;
            }
            Deliver(b);
            return;
        }
        if (++b.CarrierTicks < leg) return;
        Deliver(b);
    }

    private static void Deliver(BuildingState b)
    {
        if (b.CarrierAmount > 0 && b.CarrierResource is { } res)
        {
            ProductionRules.Add(b.IncomingReserved, res, -b.CarrierAmount);
            ProductionRules.Add(b.InputStorage, res, b.CarrierAmount);
        }
        Clear(b);
    }

    /// <summary>New walk from the processor to the carrier's tile <paramref name="at"/> (or, if a building now
    /// stands there, to a walkable neighbour), bounded by the catchment. Stored outward like a dispatch path,
    /// so the returning carrier starts at its end. Null if the carrier is cut off.</summary>
    private static List<TilePos>? RouteHome(GameSimulation sim, BuildingState b, TilePos at)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        bool Walk(TilePos t) => Walkable(sim, b.SettlementId, t);
        var targets = new HashSet<TilePos>();
        if (Walk(at)) targets.Add(at);
        else
            foreach (var d in Neighbours)
                if (Walk(at.Offset(d.X, d.Y))) targets.Add(at.Offset(d.X, d.Y));
        if (targets.Count == 0) return null;

        TilePos? found = null;
        var search = new FootPaths.Search(sim.Map);
        search.Run(Footprint.AdjacentTiles(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation), Walk,
            (tile, _) => targets.Contains(tile) || InReach(def, b.Origin, b.Rotation, tile), (node, _) =>
            {
                if (!targets.Contains(node)) return false;
                found = node;
                return true;
            }, Roads(sim));
        return found is { } end ? search.PathTo(end) : null;
    }

    // Fixed order keeps the fallback target choice deterministic.
    private static readonly TilePos[] Neighbours =
        [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, 1), new(1, -1), new(-1, -1)];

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
        var leg = WalkTicks(sim, b.CarrierPath!);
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
    public static CarrierWalker? GetCarrier(GameSimulation sim, BuildingState processor, double behind = 0)
    {
        if (processor.CarrierPath is not { Count: > 0 } path) return null;
        var def = sim.Content.FindBuilding(processor.DefId);
        if (def is null) return null;
        var leg = WalkTicks(sim, path);
        // Just behind the turn the carrier is still on the last bit of its way out.
        var t = processor.CarrierTicks - behind;
        var outward = processor.CarrierReturning ? leg - Math.Abs(t) : t;
        var (w, h) = EconomyUtil.Size(def, processor);
        var (x, y) = FootPaths.Position(path, FootPaths.Exit(processor.Origin, w, h, path[0]),
            Math.Clamp(outward, 0, leg), StepTicks(sim), Roads(sim));
        return new CarrierWalker(x, y, processor.CarrierReturning && t >= 0, processor.CarrierResource, processor.CarrierSourceId);
    }
}
