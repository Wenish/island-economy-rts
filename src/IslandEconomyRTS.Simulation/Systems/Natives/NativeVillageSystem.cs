using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Systems.Natives;

/// <summary>DD-083 pipeline step after the pirate nests: the economy of every active village
/// (docs/design/NativeSystem.md, "Dorfwirtschaft", "Bauliste", "Krieger"). Tribes in list (id) order. Nothing comes
/// from nothing: goods only come out of the village workshops (production, workers, catchment, fields and trees use
/// the player rules; see <see cref="ProductionSystem"/>), residents consume them (<see cref="PopulationSystem"/>), and
/// the village pays everything from its stock (the settlement inventory). No coins, no taxes, no timer refills.
/// <list type="bullet">
/// <item>Once per second: <see cref="NativeTribeState.Workforce"/> (residents of the completed huts; the production
/// step hands them out to the workshops in ascending id), the throttles (village.throttles) and growth: while fewer
/// than maxHuts huts stand, none is under construction, every hut is full and its growth needs (food) are met,
/// <see cref="NativeTribeState.GrowthProgress"/> rises by <see cref="NativeVillageRules.GrowthPerSecond"/> (capped at 1).</item>
/// <item>Every village.stepSeconds: clear own ruins (not the chief hut), repair damaged buildings, then one build-list
/// action: entries in order, skipping those at their count or without a site (then the entry's alternative is tried);
/// the first unaffordable entry stops the list (the village waits). The last hut entry (count 0) only builds once
/// growth reached 1 and resets it. Stock below village.stockReserve is never spent. New buildings start as
/// construction sites (<see cref="NativeVillageLayout"/>).</item>
/// <item>Warriors: fallen ones are replaced up to warriors.start; once the village has maxHuts and its list waits
/// for nothing, it trains up to warriors.max. At most one per replacementSeconds; each costs the unit's goods and
/// residentsPerWarrior residents of the fullest hut. Dead warriors are never revived.</item>
/// <item>A relocating tribe keeps working; at each village step it tries the move first
/// (<see cref="NativeRelocationRules.TryMove"/>).</item>
/// </list></summary>
public sealed class NativeVillageSystem : ISimulationSystem
{
    private readonly List<BuildingState> _buildings = [];

    public string Name => "NativeVillages";

    public void Update(GameSimulation sim)
    {
        var state = sim.State;
        if (state.NativeTribes.Count == 0 || !SimTime.IsDue(state.Tick, SimConstants.TicksPerSecond)) return;
        var stepTicks = Math.Max(1, SimTime.SecondsToTicks(sim.Content.Natives.Village.StepSeconds));
        foreach (var tribe in state.NativeTribes)
        {
            if (tribe.Status == NativeTribeStatus.Destroyed) continue;
            if (tribe.Status == NativeTribeStatus.Relocating && state.Tick >= tribe.NextStepTick && NativeRelocationRules.TryMove(sim, tribe))
                tribe.NextStepTick = state.Tick;
            if (!state.Buildings.TryGetValue(tribe.ChiefHutBuildingId, out var chiefHut) || chiefHut.IsRuin) continue;
            if (NativeVillageRules.Village(state, tribe) is not { } village) continue;
            Collect(sim, village);
            Refresh(sim, tribe, village);
            Grow(sim, tribe);
            if (state.Tick < tribe.NextStepTick) continue;
            tribe.NextStepTick = state.Tick + stepTicks;
            Step(sim, tribe, village, chiefHut);
        }
    }

    private void Collect(GameSimulation sim, SettlementState village)
    {
        _buildings.Clear();
        foreach (var b in sim.State.Buildings.Values)
            if (b.SettlementId == village.Id) _buildings.Add(b);
    }

    // ---------------------------------------------------------------- once per second

    private void Refresh(GameSimulation sim, NativeTribeState tribe, SettlementState village)
    {
        var content = sim.Content;
        var workforce = 0;
        foreach (var b in _buildings)
            if (b.Residence is { } r && !b.IsRuin && b.Construction == ConstructionState.Completed) workforce += r.Residents;
        tribe.Workforce = workforce;

        foreach (var t in content.Natives.Village.Throttles)
        {
            var def = content.GetBuilding(t.Building);
            var on = true;
            foreach (var input in def.Recipe!.Inputs)
                if (ConstructionRules.Available(village, input.Resource) < t.InputReserve) on = false;
            foreach (var output in def.Recipe.Outputs)
                if (ConstructionRules.Available(village, output.Resource) >= t.OutputCap) on = false;
            foreach (var b in _buildings)
                if (b.DefId == def.Id && !b.IsRuin) b.Enabled = on;
        }
    }

    private void Grow(GameSimulation sim, NativeTribeState tribe)
    {
        var content = sim.Content;
        var hutId = content.Natives.Village.HutBuildingId;
        var threshold = content.Balance.NeedMetThreshold;
        var huts = 0;
        foreach (var b in _buildings)
        {
            if (b.DefId != hutId || b.IsRuin) continue;
            if (b.Construction != ConstructionState.Completed || b.Residence is not { } r) return;
            huts++;
            if (r.Residents < r.MaxResidents) return;
            foreach (var need in content.GetTier(r.TierId).Needs)
                if (need.RequiredForGrowth && (!r.NeedSatisfaction.TryGetValue(need.Target, out var met) || met < threshold)) return;
        }
        if (huts == 0 || huts >= content.Natives.Village.MaxHuts) return;
        var perSecond = NativeVillageRules.GrowthPerSecond(content.Natives.Growth, NativeVillageRules.LuxurySupply(sim, tribe));
        tribe.GrowthProgress = Math.Min(1.0, tribe.GrowthProgress + perSecond);
    }

    // ---------------------------------------------------------------- village step

    private void Step(GameSimulation sim, NativeTribeState tribe, SettlementState village, BuildingState chiefHut)
    {
        ClearRuins(sim, village, chiefHut);
        AbandonForeignPlants(sim, tribe, village);
        Collect(sim, village);
        RepairBuildings(sim, village);
        var (acted, blocked) = RunBuildList(sim, tribe, village, chiefHut);
        Collect(sim, village);
        ReplaceWarriors(sim, tribe, village, chiefHut, listIdle: !acted && blocked is null);
    }

    /// <summary>Removes the village's ruins (not the chief hut) so the build list can rebuild them.</summary>
    private void ClearRuins(GameSimulation sim, SettlementState village, BuildingState chiefHut)
    {
        var removed = false;
        foreach (var b in _buildings)
        {
            if (!b.IsRuin || b.Id == chiefHut.Id) continue;
            sim.Grid.RemoveBuilding(b);
            CarrierRules.OnProcessorRemoved(sim, b, village);
            b.InputStorage.Clear();
            b.OutputStorage.Clear();
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingDemolished, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
            removed = true;
        }
        if (removed) ConstructionRules.RecomputeCapacity(sim, village);
    }

    /// <summary>Trees and fields the village planted on land another settlement has claimed since are abandoned
    /// (removed), so they never block that owner's planting.</summary>
    private static void AbandonForeignPlants(GameSimulation sim, NativeTribeState tribe, SettlementState village)
    {
        List<int>? lost = null;
        foreach (var (idx, veg) in sim.State.Vegetation)
            if (veg.OwnerId == tribe.Id && sim.State.TerritorySettlement[idx] is var s && s != 0 && s != village.Id) (lost ??= []).Add(idx);
        if (lost is null) return;
        foreach (var idx in lost) sim.Grid.RemoveVegetation(idx);
    }

    /// <summary>Damaged attackable buildings (ascending id) start a repair paid from the stock; unaffordable ones wait.</summary>
    private void RepairBuildings(GameSimulation sim, SettlementState village)
    {
        foreach (var b in _buildings)
        {
            if (b.Damage <= 0 || BuildingCombatRules.IsRepairing(b) || !BuildingCombatRules.IsAttackable(sim, b, out var def)) continue;
            var (coins, goods) = BuildingCombatRules.RepairCost(def, b);
            var cost = new CostDefinition { Coins = coins, Goods = goods };
            if (!CanPay(sim, village, cost)) continue;
            Pay(village, cost);
            BuildingCombatRules.StartRepair(def, b);
        }
    }

    /// <summary>True if the stock covers <paramref name="cost"/> on top of village.stockReserve (natives have no coins).</summary>
    public static bool CanPay(GameSimulation sim, SettlementState village, CostDefinition cost)
    {
        if (cost.Coins > 0) return false;
        foreach (var g in cost.Goods)
            if (ConstructionRules.Available(village, g.Resource) < g.Amount + Reserve(sim, g.Resource)) return false;
        return true;
    }

    private static int Reserve(GameSimulation sim, string resource)
    {
        var n = 0;
        foreach (var r in sim.Content.Natives.Village.StockReserve)
            if (r.Resource == resource) n += r.Amount;
        return n;
    }

    private static void Pay(SettlementState village, CostDefinition cost)
    {
        foreach (var g in cost.Goods) ConstructionRules.RemoveFromInventory(village, g.Resource, g.Amount);
    }

    private int Count(string defId)
    {
        var n = 0;
        foreach (var b in _buildings)
            if (b.DefId == defId && !b.IsRuin) n++;
        return n;
    }

    private bool HutUnderConstruction(string hutId)
    {
        foreach (var b in _buildings)
            if (b.DefId == hutId && b.Construction != ConstructionState.Completed) return true;
        return false;
    }

    /// <summary>The building of a build-list entry for this tribe (null: the offer has no processor).</summary>
    private static BuildingDefinition? Resolve(GameSimulation sim, NativeTribeState tribe, NativeBuildStepDefinition entry)
    {
        if (entry.Building is { } id) return sim.Content.GetBuilding(id);
        var offer = sim.Content.Natives.Offers.FirstOrDefault(o => o.Resource == tribe.OfferResource);
        if (offer is null) return null;
        var building = entry.OfferField ? offer.FieldBuildingId : offer.ProcessorBuildingId;
        return building is null ? null : sim.Content.GetBuilding(building);
    }

    /// <summary>Highest count any build-list entry asks for <paramref name="defId"/>.</summary>
    private static int ListedCount(GameSimulation sim, NativeTribeState tribe, string defId)
    {
        var max = 0;
        foreach (var entry in sim.Content.Natives.Village.BuildList)
            if (Resolve(sim, tribe, entry)?.Id == defId) max = Math.Max(max, entry.Count);
        return max;
    }

    /// <summary>One build-list action (see the class summary): whether something was built, and the cost the list
    /// waits for (null if none).</summary>
    private (bool Acted, CostDefinition? Blocked) RunBuildList(GameSimulation sim, NativeTribeState tribe, SettlementState village, BuildingState chiefHut)
    {
        var v = sim.Content.Natives.Village;
        foreach (var entry in v.BuildList)
        {
            if (Resolve(sim, tribe, entry) is not { } def) continue;
            var isHut = def.Id == v.HutBuildingId;
            var growth = isHut && entry.Count == 0;
            var target = isHut ? (growth ? v.MaxHuts : Math.Min(entry.Count, v.MaxHuts)) : entry.Count;
            var have = Count(def.Id);
            if (have >= target) continue;
            if (growth && (tribe.GrowthProgress < 1 || HutUnderConstruction(def.Id))) continue;
            if (!CanPay(sim, village, def.BuildCost)) return (false, def.BuildCost);
            if (NativeVillageLayout.TryBuild(sim, tribe, village, chiefHut, def, startVillage: false) is not null)
            {
                if (growth) tribe.GrowthProgress = 0;
                return (true, null);
            }
            if (entry.Alternative is not { } altId) continue;
            var alt = sim.Content.GetBuilding(altId);
            if (Count(alt.Id) >= ListedCount(sim, tribe, alt.Id) + (target - have)) continue;
            if (!CanPay(sim, village, alt.BuildCost)) return (false, alt.BuildCost);
            if (NativeVillageLayout.TryBuild(sim, tribe, village, chiefHut, alt, startVillage: false) is not null) return (true, null);
        }
        return (false, null);
    }

    // ---------------------------------------------------------------- warriors

    private void ReplaceWarriors(GameSimulation sim, NativeTribeState tribe, SettlementState village, BuildingState chiefHut, bool listIdle)
    {
        var state = sim.State;
        var w = sim.Content.Natives.Warriors;
        if (state.Tick < tribe.NextWarriorTick) return;
        var alive = 0;
        foreach (var u in state.Units.Values)
            if (u.OwnerId == tribe.Id && u.DefId == w.UnitId && u.Health > 0) alive++;
        var huts = 0;
        BuildingState? fullest = null;
        foreach (var b in _buildings)
        {
            if (b.Residence is not { } r || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
            huts++;
            if (fullest is null || r.Residents > fullest.Residence!.Residents) fullest = b;
        }
        var target = huts >= sim.Content.Natives.Village.MaxHuts && listIdle ? w.Max : w.Start;
        if (alive >= target || fullest is null || fullest.Residence!.Residents <= w.ResidentsPerWarrior) return;
        var unit = sim.Content.GetUnit(w.UnitId);
        if (!CanPay(sim, village, unit.Cost)) return;
        var hutDef = sim.Content.GetBuilding(chiefHut.DefId);
        if (UnitRules.GroundNextTo(sim, chiefHut, hutDef, tribe.Id) is not { } tile) return;
        Pay(village, unit.Cost);
        fullest.Residence.Residents -= w.ResidentsPerWarrior;
        tribe.Workforce -= w.ResidentsPerWarrior;
        GameSimulation.CreateUnit(state, unit, tribe.Id, tile.X + 0.5, tile.Y + 0.5, 0).Stance = UnitStance.Defensive;
        tribe.NextWarriorTick = state.Tick + SimTime.SecondsToTicks(w.ReplacementSeconds);
    }
}
