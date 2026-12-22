using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Natives;

/// <summary>DD-083 village economy queries (docs/design/NativeSystem.md, "Dorfwirtschaft"), shared by the village
/// system, barter and the client.
/// <list type="bullet">
/// <item>Consumption per minute of a good = residents of the completed huts × the tier's rate.</item>
/// <item>Own production per minute = Σ over the village's completed workshops making the good of
/// output × 60 / cycleSeconds × utilization (DD-055 rolling average), i.e. what they really make.</item>
/// <item>Barter demand of an accepted good = floor((consumption − own production) × growth.demandHorizonSeconds −
/// stock), at least 0, at most the free stock capacity.</item>
/// <item>Coverage of a luxury good = (own production × horizon + stock) / (consumption × horizon), 0..1 (the same
/// terms as the demand, so supplying the demand means full coverage). Luxury supply = product of the coverages of
/// growth.luxuryGoods; growth per second runs from 1 / slowHutIntervalSeconds (no luxury) to
/// 1 / fastHutIntervalSeconds (every luxury fully covered).</item>
/// </list></summary>
public static class NativeVillageRules
{
    public static SettlementState? Village(GameState state, NativeTribeState tribe) =>
        tribe.SettlementId != 0 ? state.Settlements.GetValueOrDefault(tribe.SettlementId) : null;

    /// <summary>Completed huts (no ruins) of the village in ascending id.</summary>
    public static IEnumerable<BuildingState> Huts(GameState state, SettlementState village)
    {
        foreach (var b in state.Buildings.Values)
            if (b.SettlementId == village.Id && b.Residence is not null && b.Construction == ConstructionState.Completed && !b.IsRuin)
                yield return b;
    }

    public static double ConsumptionPerMinute(GameSimulation sim, NativeTribeState tribe, string good)
    {
        if (Village(sim.State, tribe) is not { } village) return 0;
        var total = 0.0;
        foreach (var hut in Huts(sim.State, village))
        {
            var tier = sim.Content.GetTier(hut.Residence!.TierId);
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && need.Target == good) total += hut.Residence.Residents * need.ConsumptionPerResidentPerMinute;
        }
        return total;
    }

    public static double ProductionPerMinute(GameSimulation sim, NativeTribeState tribe, string good)
    {
        if (Village(sim.State, tribe) is not { } village) return 0;
        var total = 0.0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != village.Id || b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            if (sim.Content.FindBuilding(b.DefId)?.Recipe is not { CycleSeconds: > 0 } recipe) continue;
            foreach (var output in recipe.Outputs)
                if (output.Resource == good) total += output.Amount * 60.0 / recipe.CycleSeconds * b.Utilization;
        }
        return total;
    }

    /// <summary>Tons of <paramref name="good"/> the tribe takes in barter now (see the class summary); 0 for goods it
    /// does not accept.</summary>
    public static int Demand(GameSimulation sim, NativeTribeState tribe, string good)
    {
        var natives = sim.Content.Natives;
        if (!natives.Trade.AcceptedGoods.Contains(good) || Village(sim.State, tribe) is not { } village) return 0;
        var stock = ConstructionRules.Available(village, good);
        var minutes = natives.Growth.DemandHorizonSeconds / 60.0;
        var gap = (ConsumptionPerMinute(sim, tribe, good) - ProductionPerMinute(sim, tribe, good)) * minutes - stock;
        var room = Math.Max(0, village.Capacity - stock);
        return Math.Clamp((int)Math.Floor(gap + 1e-9), 0, room);
    }

    /// <summary>Share (0..1) of the consumption of <paramref name="good"/> over the demand horizon that own production
    /// plus stock cover: (production × horizon + stock) / (consumption × horizon); 1 without consumption.</summary>
    public static double Coverage(GameSimulation sim, NativeTribeState tribe, string good)
    {
        if (Village(sim.State, tribe) is not { } village) return 0;
        var minutes = sim.Content.Natives.Growth.DemandHorizonSeconds / 60.0;
        var need = ConsumptionPerMinute(sim, tribe, good) * minutes;
        if (need <= 0) return 1;
        var covered = ProductionPerMinute(sim, tribe, good) * minutes + ConstructionRules.Available(village, good);
        return Math.Clamp(covered / need, 0, 1);
    }

    /// <summary>Product of the <see cref="Coverage"/> of every luxury good: 1 when the village is fully supplied (own
    /// production plus traded stock), about ownLuxuryShare² on own production alone in a full village.</summary>
    public static double LuxurySupply(GameSimulation sim, NativeTribeState tribe)
    {
        var supply = 1.0;
        foreach (var good in sim.Content.Natives.Growth.LuxuryGoods) supply *= Coverage(sim, tribe, good);
        return supply;
    }

    /// <summary>Growth progress per second towards the next hut at <paramref name="luxurySupply"/> (0..1).</summary>
    public static double GrowthPerSecond(NativeGrowthDefinition growth, double luxurySupply)
    {
        var slow = 1.0 / growth.SlowHutIntervalSeconds;
        var fast = 1.0 / growth.FastHutIntervalSeconds;
        return slow + (fast - slow) * Math.Clamp(luxurySupply, 0, 1);
    }
}
