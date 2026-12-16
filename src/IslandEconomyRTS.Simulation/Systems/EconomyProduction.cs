using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Production rules and UI queries (GDD §7.5–7.6).
/// Model: a completed building with a recipe advances <see cref="BuildingState.ProductionTicks"/> by one per
/// tick while it can produce; a cycle needs ceil(cycleTicks / efficiency) ticks. At the end of a cycle the
/// inputs are taken from <see cref="BuildingState.InputStorage"/> and the outputs go to
/// <see cref="BuildingState.OutputStorage"/> (carts collect them). Efficiency = min(1, matching natural
/// resource tiles / minTiles) (1 without a natural resource requirement). Status priority: Disabled → NoRoad
/// → MissingFertility → MissingResource → OutputFull → MissingInput → Producing. While blocked, progress
/// is kept (not reset).</summary>
public static class ProductionRules
{
    /// <summary>Ticks one cycle takes at the building's current efficiency (0 if it has no recipe).</summary>
    public static int CycleTicks(BuildingDefinition def, BuildingState b)
    {
        if (def.Recipe is null) return 0;
        var baseTicks = SimTime.SecondsToTicks(def.Recipe.CycleSeconds);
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
/// changed (<see cref="World.GridIndex.Version"/>).</summary>
public sealed class ProductionSystem : ISimulationSystem
{
    private int _efficiencyVersion = int.MinValue;

    public string Name => "Production";

    public void Initialize(GameSimulation sim) => _efficiencyVersion = int.MinValue;

    public void Update(GameSimulation sim)
    {
        var recomputeEfficiency = _efficiencyVersion != sim.Grid.Version;
        _efficiencyVersion = sim.Grid.Version;

        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Construction != ConstructionState.Completed)
            {
                b.Status = ProductionStatus.UnderConstruction;
                continue;
            }
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null) continue;
            if (recomputeEfficiency && def.Recipe is not null) b.Efficiency = ProductionRules.ComputeEfficiency(sim, def, b);
            b.Status = Evaluate(sim, def, b);
            if (b.Status != ProductionStatus.Producing) continue;

            b.ProductionTicks++;
            if (b.ProductionTicks < ProductionRules.CycleTicks(def, b)) continue;
            b.ProductionTicks = 0;
            var recipe = def.Recipe!;
            foreach (var input in recipe.Inputs) ProductionRules.Add(b.InputStorage, input.Resource, -input.Amount);
            foreach (var output in recipe.Outputs) ProductionRules.Add(b.OutputStorage, output.Resource, output.Amount);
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
        foreach (var output in recipe.Outputs)
            if (ProductionRules.Amount(b.OutputStorage, output.Resource) + output.Amount > def.OutputCapacity)
                return ProductionStatus.OutputFull;
        foreach (var input in recipe.Inputs)
            if (ProductionRules.Amount(b.InputStorage, input.Resource) < input.Amount)
                return ProductionStatus.MissingInput;
        return ProductionStatus.Producing;
    }
}
