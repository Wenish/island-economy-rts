using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Production rules and UI queries (GDD §7.5–7.6).
/// Model: a completed building with a recipe advances <see cref="BuildingState.ProductionTicks"/> by one per
/// tick while it can produce; a cycle needs ceil(cycleTicks / efficiency) ticks. At the end of a cycle the
/// inputs are taken from <see cref="BuildingState.InputStorage"/> and the outputs go to
/// <see cref="BuildingState.OutputStorage"/> (carts collect them). Efficiency = min(1, matching natural
/// resource tiles / minTiles) (1 without a natural resource requirement). DD-011 harvest buildings (forester,
/// crop farms) instead send a walking worker per cycle (<see cref="HarvestRules"/>). Status priority: Disabled → NoRoad
/// → MissingFertility → MissingResource → Depleted (DD-056 finite mines) → OutputFull → MissingInput → Producing. While blocked, progress
/// is kept (not reset).</summary>
public static class ProductionRules
{
    /// <summary>DD-055: base cycles the rolling utilization averages over.</summary>
    public const int UtilizationCycles = 5;

    /// <summary>Ticks one cycle takes at the building's current efficiency (0 if it has no recipe).</summary>
    public static int CycleTicks(BuildingDefinition def, BuildingState b)
    {
        if (def.Recipe is null) return 0;
        var baseTicks = SimTime.SecondsToTicks(def.Recipe.CycleSeconds);
        if (def.Harvest is not null) return HarvestRules.CycleTicks(def, b, baseTicks);
        if (b.Efficiency <= 0) return baseTicks;
        return Math.Max(1, (int)Math.Ceiling(baseTicks / b.Efficiency - 1e-9));
    }

    /// <summary>Current cycle progress 0..1 for the building panel.</summary>
    public static double Progress(GameSimulation sim, BuildingState b)
    {
        var def = sim.Content.FindBuilding(b.DefId);
        if (def?.Recipe is null) return 0;
        var cycle = CycleTicks(def, b);
        return cycle <= 0 ? 0 : Math.Clamp((double)b.ProductionTicks / cycle, 0, 1);
    }

    /// <summary>Natural-resource efficiency (0..1) of a building at its current position.</summary>
    public static double ComputeEfficiency(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        if (def.Mining is not null)
            return MiningRules.FindTarget(sim, b.OwnerId, def, b.Origin, b.Rotation) is null ? 0 : 1;
        var req = def.NaturalResource;
        if (req is null) return 1.0;
        var nr = sim.Content.FindNaturalResource(req.Resource);
        if (nr is null) return 0;
        var (w, h) = EconomyUtil.Size(def, b);
        var count = sim.Grid.CountUsableResource(nr, b.Origin, w, h, req.Radius, b.Id);
        if (req.MinTiles <= 0) return count > 0 ? 1.0 : 0;
        return Math.Min(1.0, count / req.MinTiles);
    }

    public static bool HasFertility(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        if (def.RequiredFertility is null) return true;
        var island = sim.Map.GetIsland(b.Origin);
        return island is not null && ExplorationRules.IsExplored(sim, b.OwnerId, island.Id)
            && island.Fertilities.Contains(def.RequiredFertility);
    }

    /// <summary>Stored + reserved-incoming input of a resource.</summary>
    public static int Amount(SortedStringMap<int> map, string resource) => map.TryGetValue(resource, out var v) ? v : 0;

    internal static void Add(SortedStringMap<int> map, string resource, int delta)
    {
        var v = Amount(map, resource) + delta;
        if (v < 0) throw new InvalidOperationException($"Negative amount for {resource}.");
        if (v == 0) map.Remove(resource);
        else map[resource] = v;
    }
}

/// <summary>Pipeline step 3: production. Evaluates every completed building (ascending id), writes
/// <see cref="BuildingState.Status"/>, <see cref="BuildingState.Efficiency"/> and advances recipes
/// (see <see cref="ProductionRules"/>). Natural resource efficiency is recomputed only when the grid
/// layout changed (<see cref="World.GridIndex.LayoutVersion"/>).</summary>
public sealed class ProductionSystem : ISimulationSystem
{
    private int _efficiencyVersion = int.MinValue;
    private readonly List<BuildingState> _waiting = [];
    private readonly Dictionary<int, int> _occupied = [];
    private readonly List<BuildingState> _idleCarriers = [];
    private readonly Dictionary<int, List<BuildingState>> _carrierSources = [];
    private readonly List<BuildingState> _harvestWaiting = [];
    private readonly HashSet<int> _harvestReserved = [];
    // DD-069/DD-083: crew or tribe id → workers not yet handed out this tick.
    private readonly Dictionary<int, int> _factionWorkforce = [];
    // DD-083 curse: settlement id → drought production factor of its farms.
    private readonly Dictionary<int, double> _droughts = [];

    public string Name => "Production";

    public void Initialize(GameSimulation sim) => _efficiencyVersion = int.MinValue;

    public void Update(GameSimulation sim)
    {
        var recomputeEfficiency = _efficiencyVersion != sim.Grid.LayoutVersion;
        _efficiencyVersion = sim.Grid.LayoutVersion;

        _waiting.Clear();
        _occupied.Clear();
        _idleCarriers.Clear();
        _harvestWaiting.Clear();
        _harvestReserved.Clear();
        var second = SimTime.IsDue(sim.State.Tick, SimConstants.TicksPerSecond);
        var dispatch = second;
        _factionWorkforce.Clear();
        foreach (var crew in sim.State.PirateCrews) _factionWorkforce[crew.Id] = crew.Workforce;
        foreach (var tribe in sim.State.NativeTribes) _factionWorkforce[tribe.Id] = tribe.Workforce;
        if (sim.State.NativeTribes.Count > 0) Natives.NativeConflictRules.CollectDroughts(sim, _droughts);
        else _droughts.Clear();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Construction != ConstructionState.Completed)
            {
                b.Status = ProductionStatus.UnderConstruction;
                continue;
            }
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null) continue;
            if (def.Recipe is not null) TrackUtilization(def, b, second);
            if (recomputeEfficiency && def.Recipe is not null) b.Efficiency = ProductionRules.ComputeEfficiency(sim, def, b);
            // DD-049: ruins do nothing; burning buildings produce nothing, but walkers already out keep their
            // reservations (and a carrier still walks home) so nothing is lost or double-booked.
            if (b.IsRuin)
            {
                b.Status = ProductionStatus.Ruin;
                continue;
            }
            if (b.FireTicks > 0)
            {
                b.Status = ProductionStatus.Burning;
                if (def.FetchRadius > 0) CarrierRules.Step(sim, b);
                if (b.HarvestPath is { Count: > 0 } burningTrip) _harvestReserved.Add(sim.Map.Index(burningTrip[^1]));
                if (b.QuarryId != 0) Reserve(b.QuarryId);
                continue;
            }
            var wasWaiting = b.Status == ProductionStatus.MissingResource;
            b.Status = Evaluate(sim, def, b);
            var slow = false;
            if (SimConstants.IsPirate(b.OwnerId) || SimConstants.IsNative(b.OwnerId)) b.Status = StaffFactionBuilding(sim, def, b, b.Status, out slow);
            else if (_droughts.Count > 0 && _droughts.TryGetValue(b.SettlementId, out var drought)
                && Natives.NativeConflictRules.IsFarm(sim.Content.Natives.Curse, def))
                slow = !Natives.NativeConflictRules.AdvancesOn(sim.State.Tick, drought);
            if (def.FetchRadius > 0)
            {
                CarrierRules.Step(sim, b);
                if (b.CarrierPath is null && b.Enabled) _idleCarriers.Add(b);
            }
            if (def.Harvest is not null)
            {
                HarvestRules.CheckTrip(sim, def, b);
                if (b.HarvestPath is { Count: > 0 } trip) _harvestReserved.Add(sim.Map.Index(trip[^1]));
                if (b.Status != ProductionStatus.Producing) continue;
                if (b.HarvestPath is null)
                {
                    b.Status = ProductionStatus.MissingResource;
                    // Search right after a trip ended or the building became ready, then once per second.
                    if (!wasWaiting || second) _harvestWaiting.Add(b);
                    continue;
                }
                if (!slow) AdvanceHarvest(sim, def, b);
            }
            else if (def.QuarryRange > 0)
            {
                var assigned = b.QuarryId;
                QuarryRules.CheckTrip(sim, def, b);
                if (assigned != 0 && b.QuarryId == 0) dispatch = true;
                if (b.Status != ProductionStatus.Producing) continue;
                if (b.QuarryPath is null)
                {
                    b.Status = ProductionStatus.MissingResource;
                    _waiting.Add(b);
                    if (!wasWaiting) dispatch = true;
                    continue;
                }
                Advance(sim, def, b);
                if (b.QuarryId != 0) Reserve(b.QuarryId);
                else if (assigned != 0) dispatch = true;
            }
            else if (b.Status == ProductionStatus.Producing && !slow) Advance(sim, def, b);
        }

        // Carriers (DD-009): idle processors look for a source once per second, in ascending id order.
        if (second && _idleCarriers.Count > 0)
        {
            CarrierRules.CollectSources(sim, _carrierSources);
            foreach (var b in _idleCarriers)
                CarrierRules.TryDispatch(sim, sim.Content.GetBuilding(b.DefId), b,
                    _carrierSources.TryGetValue(b.SettlementId, out var sources) ? sources : []);
        }

        // DD-011 workers pick targets in ascending building id; reserved tiles are never shared.
        // Foresters fell grown trees first and fall back to planting a sapling on a free tile in range.
        foreach (var b in _harvestWaiting)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            var planting = false;
            var path = HarvestRules.FindPath(sim, b, _harvestReserved);
            if (path is null && b.AutoPlant && CanAutoPlant(sim, def, b))
            {
                path = HarvestRules.FindPlantPath(sim, b, _harvestReserved, unclaimedFirst: SimConstants.IsNative(b.OwnerId));
                planting = path is not null;
            }
            if (path is null) continue;
            b.HarvestPath = path;
            b.HarvestPlanting = planting;
            b.ProductionTicks = 0;
            b.Status = ProductionStatus.Producing;
            _harvestReserved.Add(sim.Map.Index(path[^1]));
            AdvanceHarvest(sim, def, b);
        }

        // Route search is bounded to arrivals, released slots and one retry per second.
        if (!dispatch || _waiting.Count == 0) return;
        _waiting.Sort(static (a, b) =>
        {
            var order = a.LastQuarryDispatchTick.CompareTo(b.LastQuarryDispatchTick);
            return order != 0 ? order : a.Id.CompareTo(b.Id);
        });
        foreach (var b in _waiting)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            var quarry = QuarryRules.Search(sim, b.OwnerId, def, b.Origin, b.Rotation, true, _occupied, out var path);
            if (quarry is null) continue;
            b.QuarryId = quarry.Id;
            b.QuarryPath = path;
            b.QuarryTarget = quarry.Origin;
            b.LastQuarryDispatchTick = sim.State.Tick;
            b.Status = ProductionStatus.Producing;
            Reserve(quarry.Id);
            Advance(sim, def, b);
        }
    }

    private void Reserve(int id) => _occupied[id] = _occupied.GetValueOrDefault(id) + 1;

    /// <summary>Foresters with auto-plant plant trees (DD-080); DD-083 native field buildings plant fields of their
    /// crop, free, up to natives.json fieldsPerFieldBuilding in their range.</summary>
    private static bool CanAutoPlant(GameSimulation sim, BuildingDefinition def, BuildingState b) => def.Harvest switch
    {
        { Target: HarvestTarget.Tree } => true,
        { Target: HarvestTarget.Field } => SimConstants.IsNative(b.OwnerId)
            && HarvestRules.CountTargets(sim, b.OwnerId, def, b.Origin, b.Rotation, readyOnly: false) < sim.Content.Natives.Village.FieldsPerFieldBuilding,
        _ => false,
    };

    /// <summary>DD-069/DD-083 (players: DD-032 workers are display-only): a pirate or native building with workers
    /// needs them from its crew's <see cref="PirateCrewState.Workforce"/> or tribe's
    /// <see cref="NativeTribeState.Workforce"/>, handed out in ascending building id; enabled buildings keep their
    /// staff while blocked. Without rum (<see cref="PirateCrewState.RumShortage"/>) a crew's production advances only
    /// on even ticks (<paramref name="slow"/>).</summary>
    private ProductionStatus StaffFactionBuilding(GameSimulation sim, BuildingDefinition def, BuildingState b, ProductionStatus status, out bool slow)
    {
        slow = false;
        if (def.Recipe is null || status is ProductionStatus.Disabled or ProductionStatus.NoRoad) return status;
        if (def.Workers > 0)
        {
            var free = _factionWorkforce.GetValueOrDefault(b.OwnerId);
            if (free < def.Workers) return ProductionStatus.NoWorkers;
            _factionWorkforce[b.OwnerId] = free - def.Workers;
        }
        slow = sim.State.FindPirateCrew(b.OwnerId) is { RumShortage: true } && sim.State.Tick % 2 == 1;
        return status;
    }

    /// <summary>DD-055: counts the ticks the building ended producing (status of the previous tick) and once per
    /// second folds them into <see cref="BuildingState.Utilization"/> as an exponential average whose time constant
    /// is <see cref="ProductionRules.UtilizationCycles"/> base cycles.</summary>
    private static void TrackUtilization(BuildingDefinition def, BuildingState b, bool second)
    {
        if (b.Status == ProductionStatus.Producing) b.UtilizationTicks++;
        if (!second) return;
        var window = Math.Max(1.0, ProductionRules.UtilizationCycles * def.Recipe!.CycleSeconds);
        var sample = Math.Min(1.0, b.UtilizationTicks / (double)SimConstants.TicksPerSecond);
        var next = b.Utilization + (sample - b.Utilization) / window;
        b.Utilization = next < 1e-4 ? 0 : Math.Min(1.0, next);
        b.UtilizationTicks = 0;
    }

    private static void AdvanceHarvest(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        // DD-124: the plant stands until the worker is done with it.
        if (b.ProductionTicks == HarvestRules.WalkTicks(b.HarvestPath!) + HarvestRules.WorkTicks(def.Harvest!))
        {
            var ok = b.HarvestPlanting ? HarvestRules.Plant(sim, def, b) : HarvestRules.Fell(sim, def, b);
            if (!ok)
            {
                HarvestRules.Release(b);
                b.Status = ProductionStatus.MissingResource;
                return;
            }
        }
        Advance(sim, def, b);
    }

    private static void Advance(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        b.ProductionTicks++;
        if (b.ProductionTicks < ProductionRules.CycleTicks(def, b)) return;
        if (def.QuarryRange > 0) QuarryRules.Release(b);
        else if (def.Harvest is not null)
        {
            var wasPlanting = b.HarvestPlanting;
            HarvestRules.Release(b);
            if (wasPlanting) return;
        }
        else b.ProductionTicks = 0;
        var recipe = def.Recipe!;
        if (def.Mining is { Finite: true } && !MineRules.TryExtract(sim, def, b, recipe.Outputs.Sum(o => o.Amount)))
        {
            b.Status = ProductionStatus.Depleted;
            return;
        }
        foreach (var input in recipe.Inputs) ProductionRules.Add(b.InputStorage, input.Resource, -input.Amount);
        foreach (var output in recipe.Outputs)
        {
            ProductionRules.Add(b.OutputStorage, output.Resource, output.Amount);
            if (sim.State.Players.TryGetValue(b.OwnerId, out var owner)) owner.GoodsProduced += output.Amount;
        }
    }

    private static ProductionStatus Evaluate(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        if (!b.Enabled) return ProductionStatus.Disabled;
        if (def.RequiresRoad && !b.IsRoadConnected) return ProductionStatus.NoRoad;
        var recipe = def.Recipe;
        if (recipe is null) return ProductionStatus.Idle;
        if (!ProductionRules.HasFertility(sim, def, b)) return ProductionStatus.MissingFertility;
        if ((def.NaturalResource is not null || def.Mining is not null) && b.Efficiency <= 0) return ProductionStatus.MissingResource;
        if (def.Mining is { Finite: true } && MineRules.IsDepleted(sim, def, b)) return ProductionStatus.Depleted;
        foreach (var output in recipe.Outputs)
            if (ProductionRules.Amount(b.OutputStorage, output.Resource) + output.Amount > def.OutputCapacity)
                return ProductionStatus.OutputFull;
        foreach (var input in recipe.Inputs)
            if (ProductionRules.Amount(b.InputStorage, input.Resource) < input.Amount)
                return ProductionStatus.MissingInput;
        return ProductionStatus.Producing;
    }
}
