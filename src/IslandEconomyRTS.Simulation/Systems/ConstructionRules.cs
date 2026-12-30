using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Shared construction helpers used by commands and systems: inventory/cost handling, building
/// creation and completion, storage capacity, unlock counting. Only call mutating helpers from command
/// Execute or system Update.</summary>
public static class ConstructionRules
{
    /// <summary>Unreserved amount of a good in the settlement inventory.</summary>
    public static int Available(SettlementState s, string resource) =>
        Math.Max(0, s.GetAmount(resource) - s.ReservedOut.GetOrDefault(resource));

    /// <summary>Free capacity for a good (capacity minus stock and incoming reservations).</summary>
    public static int FreeCapacity(SettlementState s, string resource) =>
        Math.Max(0, s.Capacity - s.GetAmount(resource) - s.ReservedIn.GetOrDefault(resource));

    /// <summary>Adds up to <paramref name="amount"/> (capped by free capacity); returns the amount added.</summary>
    public static int AddToInventory(SettlementState s, string resource, int amount)
    {
        var add = Math.Min(amount, FreeCapacity(s, resource));
        if (add <= 0) return 0;
        s.Inventory[resource] = s.GetAmount(resource) + add;
        return add;
    }

    public static void RemoveFromInventory(SettlementState s, string resource, int amount)
    {
        var have = s.GetAmount(resource);
        if (amount > have) throw new InvalidOperationException($"Inventory underflow for {resource}: {have} < {amount}.");
        s.Inventory[resource] = have - amount;
    }

    /// <summary>Pays coins from the treasury and goods from the settlement inventory (validated before).</summary>
    public static void PayCost(GameSimulation sim, int playerId, SettlementState settlement, CostDefinition cost)
    {
        var player = sim.State.Players[playerId];
        player.Treasury -= cost.Coins;
        player.Finance.CurrentWindow.Construction += cost.Coins;
        player.Finance.Lifetime.Construction += cost.Coins;
        foreach (var g in cost.Goods) RemoveFromInventory(settlement, g.Resource, g.Amount);
    }

    /// <summary>Refunds floor(fraction × cost): coins to the treasury, goods to the inventory (capped by
    /// capacity; overflow is lost). Returns refunded coins.</summary>
    public static int Refund(GameSimulation sim, int playerId, SettlementState? settlement, CostDefinition cost, double fraction)
    {
        if (fraction <= 0) return 0;
        var coins = (int)Math.Floor(cost.Coins * fraction);
        var player = sim.State.Players[playerId];
        player.Treasury += coins;
        player.Finance.CurrentWindow.Construction -= coins;
        player.Finance.Lifetime.Construction -= coins;
        if (settlement is not null)
            foreach (var g in cost.Goods)
                AddToInventory(settlement, g.Resource, (int)Math.Floor(g.Amount * fraction));
        return coins;
    }

    /// <summary>Capacity = Trading Post tier base (DD-034) + bonuses of completed storage buildings of the settlement.</summary>
    public static void RecomputeCapacity(GameSimulation sim, SettlementState settlement)
    {
        var cap = TradingPostRules.BaseCapacity(sim.Content, settlement);
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != settlement.Id || b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            cap += sim.Content.FindBuilding(b.DefId)?.StorageCapacityBonus ?? 0;
        }
        settlement.Capacity = cap;
    }

    /// <summary>Residents of the settlement living in residences of tier order ≥ the given tier's order.</summary>
    public static int ResidentsAtOrAbove(GameSimulation sim, int settlementId, string tierId)
    {
        var tier = sim.Content.FindTier(tierId);
        if (tier is null) return 0;
        var total = 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != settlementId || b.Residence is null) continue;
            var t = sim.Content.FindTier(b.Residence.TierId);
            if (t is not null && t.Order >= tier.Order) total += b.Residence.Residents;
        }
        return total;
    }

    /// <summary>Residents of tier order ≥ the given tier's order across all settlements of the player (classic
    /// unlock rule: a colony can build what the player's whole population has unlocked).</summary>
    public static int PlayerResidentsAtOrAbove(GameSimulation sim, int playerId, string tierId)
    {
        var tier = sim.Content.FindTier(tierId);
        return tier is null ? 0 : VictorySystem.ResidentsAtOrAbove(sim, playerId, tier);
    }

    // Record cumulative counts, never the sum of independent tier peaks (residents can advance).
    internal static void RecordBuildingUnlocks(GameSimulation sim, PlayerState player)
    {
        var peaks = player.BuildingUnlockPeaks ??= new();
        foreach (var tier in sim.Content.Tiers)
        {
            var count = VictorySystem.ResidentsAtOrAbove(sim, player.Id, tier);
            if (count > peaks.GetValueOrDefault(tier.Id)) peaks[tier.Id] = count;
        }
    }

    public static bool HasBuildingPopulation(GameSimulation sim, int playerId, UnlockRequirement u) =>
        (sim.State.Players.TryGetValue(playerId, out var player)
            && player.BuildingUnlockPeaks?.GetValueOrDefault(u.TierId) >= u.MinResidents)
        || PlayerResidentsAtOrAbove(sim, playerId, u.TierId) >= u.MinResidents;

    public static bool IsUnlocked(GameSimulation sim, int playerId, BuildingDefinition def) =>
        (def.Unlock is not { } u || HasBuildingPopulation(sim, playerId, u))
        && (!def.RequiresMonumentUnlock || MonumentRules.IsMonumentUnlocked(sim, playerId));

    /// <summary>DD-121: fields of a crop unlock together with the building that harvests them (no such building =
    /// unlocked).</summary>
    public static bool IsCropUnlocked(GameSimulation sim, int playerId, string cropId) =>
        sim.Content.FindCropFarm(cropId) is not { } farm || IsUnlocked(sim, playerId, farm);

    /// <summary>True if the player is unlocked and the given settlement itself meets the population requirement.</summary>
    public static bool IsUnlockedInSettlement(GameSimulation sim, int playerId, int settlementId, BuildingDefinition def) =>
        IsUnlocked(sim, playerId, def) &&
        (def.Unlock is not { } u || ResidentsAtOrAbove(sim, settlementId, u.TierId) >= u.MinResidents);

    public static int CountBuildings(GameSimulation sim, int settlementId, string defId)
    {
        var n = 0;
        foreach (var b in sim.State.Buildings.Values)
            if (b.SettlementId == settlementId && b.DefId == defId) n++;
        return n;
    }

    /// <summary>Creates and registers a building. Zero build time completes it immediately.</summary>
    public static BuildingState CreateBuilding(GameSimulation sim, BuildingDefinition def, int ownerId, int settlementId, TilePos origin, int rotation)
    {
        var buildTicks = SimTime.SecondsToTicks(def.BuildTimeSeconds);
        var b = new BuildingState
        {
            Id = sim.State.AllocateEntityId(),
            DefId = def.Id,
            OwnerId = ownerId,
            SettlementId = settlementId,
            Origin = origin,
            Rotation = Footprint.NormalizeRotation(rotation),
            PlacedTick = sim.State.Tick,
            Construction = buildTicks > 0 ? ConstructionState.UnderConstruction : ConstructionState.Completed,
            ConstructionTicksRemaining = buildTicks,
            Status = buildTicks > 0 ? ProductionStatus.UnderConstruction : ProductionStatus.Idle,
        };
        if (def.ResidenceTierId is not null)
        {
            var tier = sim.Content.GetTier(def.ResidenceTierId);
            b.Residence = new ResidenceState { TierId = tier.Id, MaxResidents = tier.MaxResidentsPerResidence, Happiness = tier.BaseHappiness };
        }
        if (def.BuildableShips.Count > 0) b.Shipyard = new ShipyardState();
        sim.Grid.AddBuilding(b);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingPlaced, ownerId) { EntityId = b.Id, Message = def.Id });
        if (b.Construction == ConstructionState.Completed) OnCompleted(sim, b, def, emit: false);
        return b;
    }

    /// <summary>Completion effects: residents move in, territory, storage capacity, networks, event.</summary>
    public static void OnCompleted(GameSimulation sim, BuildingState b, BuildingDefinition def, bool emit = true)
    {
        b.Construction = ConstructionState.Completed;
        b.ConstructionTicksRemaining = 0;
        b.Status = ProductionStatus.Idle;
        if (b.Residence is not null && b.Residence.Residents == 0)
            b.Residence.Residents = sim.Content.GetTier(b.Residence.TierId).InitialResidents;
        if (def.TerritoryRadius > 0) sim.Grid.RecomputeTerritory();
        if (def.StorageCapacityBonus != 0 && sim.State.Settlements.TryGetValue(b.SettlementId, out var s)) RecomputeCapacity(sim, s);
        sim.Grid.BuildingStateChanged();
        if (def.TaxTolerance is { } tolerance) MonumentRules.GrantTaxTolerance(sim, b.OwnerId, tolerance);
        if (emit) sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingCompleted, b.OwnerId) { EntityId = b.Id, Message = def.Id });
    }
}
