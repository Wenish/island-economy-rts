using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-069 combat against buildings (shared by player towers and pirate buildings).
/// <list type="bullet">
/// <item>A building is attackable while it has <see cref="BuildingDefinition.Defense"/>, is completed and no ruin.
/// Health = defense maxHealth − <see cref="BuildingState.Damage"/>.</item>
/// <item>At 0 health it becomes a ruin through the fire ruin logic (<see cref="FireRules.MakeRuin"/>) and
/// <see cref="SimEventType.BuildingDestroyed"/> is emitted.</item>
/// <item>Repair: pays the missing-health share of the defense repair cost (rounded up) up front and restores that
/// health evenly over the missing-health share of the repair time. Damage taken meanwhile stays.</item>
/// </list></summary>
public static class BuildingCombatRules
{
    public static bool IsAttackable(BuildingDefinition def, BuildingState b) =>
        def.Defense is not null && b.Construction == ConstructionState.Completed && !b.IsRuin;

    public static bool IsAttackable(GameSimulation sim, BuildingState b, out BuildingDefinition def)
    {
        def = sim.Content.FindBuilding(b.DefId)!;
        return def is not null && IsAttackable(def, b);
    }

    public static int MaxHealth(BuildingDefinition def) => def.Defense?.MaxHealth ?? 0;

    public static int Health(BuildingDefinition def, BuildingState b) => Math.Max(0, MaxHealth(def) - b.Damage);

    public static bool IsRepairing(BuildingState b) => b.RepairTicksRemaining > 0;

    /// <summary>Missing-health share of the repair cost, each amount rounded up.</summary>
    public static (int Coins, List<ResourceAmount> Goods) RepairCost(BuildingDefinition def, BuildingState b)
    {
        var full = def.Defense?.RepairCost ?? def.BuildCost;
        var missing = MissingShare(def, b);
        var goods = new List<ResourceAmount>();
        foreach (var g in full.Goods)
        {
            var amount = (int)Math.Ceiling(g.Amount * missing);
            if (amount > 0) goods.Add(new ResourceAmount { Resource = g.Resource, Amount = amount });
        }
        return ((int)Math.Ceiling(full.Coins * missing), goods);
    }

    public static int RepairTicks(BuildingDefinition def, BuildingState b)
    {
        var seconds = def.Defense is { RepairSeconds: > 0 } d ? d.RepairSeconds : def.BuildTimeSeconds;
        return Math.Max(1, (int)Math.Ceiling(SimTime.SecondsToTicks(seconds) * MissingShare(def, b)));
    }

    private static double MissingShare(BuildingDefinition def, BuildingState b)
    {
        var max = MaxHealth(def);
        return max <= 0 ? 0 : Math.Clamp((double)b.Damage / max, 0, 1);
    }

    /// <summary>Starts restoring the current damage (cost already paid by the caller).</summary>
    internal static void StartRepair(BuildingDefinition def, BuildingState b)
    {
        b.RepairHealth = b.Damage;
        b.RepairTotalTicks = RepairTicks(def, b);
        b.RepairTicksRemaining = b.RepairTotalTicks;
    }

    internal static void StepRepair(GameSimulation sim, BuildingState b)
    {
        if (b.RepairTicksRemaining <= 0) return;
        var total = Math.Max(1, b.RepairTotalTicks);
        var elapsed = Math.Clamp(total - b.RepairTicksRemaining, 0, total - 1);
        var amount = (int)((long)b.RepairHealth * (elapsed + 1) / total - (long)b.RepairHealth * elapsed / total);
        b.Damage = Math.Max(0, b.Damage - amount);
        if (--b.RepairTicksRemaining > 0) return;
        ClearRepair(b);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingRepaired, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
    }

    private static void ClearRepair(BuildingState b)
    {
        b.RepairHealth = 0;
        b.RepairTotalTicks = 0;
        b.RepairTicksRemaining = 0;
    }

    /// <summary>Applies ship fire. Returns true when the building has no health left (the caller destroys it once
    /// all shots of the tick are resolved).</summary>
    internal static bool ApplyDamage(GameSimulation sim, BuildingDefinition def, BuildingState b, int damage, ShipState attacker) =>
        ApplyDamage(sim, def, b, damage, attacker.OwnerId, attacker.Id);

    /// <summary>DD-071: the same for any attacker (ship or land unit; <paramref name="attackerId"/> is its entity id).</summary>
    internal static bool ApplyDamage(GameSimulation sim, BuildingDefinition def, BuildingState b, int damage, int attackerOwnerId, int attackerId)
    {
        var before = b.Damage;
        b.Damage = Math.Min(MaxHealth(def), b.Damage + damage);
        RecordPirateDamage(sim, b, attackerOwnerId, b.Damage - before);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingAttacked, b.OwnerId)
        {
            EntityId = b.Id,
            Value = attackerId,
            Message = damage.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        return Health(def, b) <= 0;
    }

    /// <summary>DD-069 bounty attribution: hit points a player took from a pirate crew's building.</summary>
    private static void RecordPirateDamage(GameSimulation sim, BuildingState b, int attackerOwnerId, int dealt)
    {
        if (dealt <= 0 || !SimConstants.IsPirate(b.OwnerId) || !sim.State.Players.ContainsKey(attackerOwnerId)) return;
        if (sim.State.FindPirateCrew(b.OwnerId) is not { } crew) return;
        crew.DamageByPlayer[attackerOwnerId] = crew.DamageByPlayer.GetValueOrDefault(attackerOwnerId) + dealt;
    }

    /// <summary>Turns a building without health into a ruin and drops every ship's and unit's explicit target on it.</summary>
    internal static void Destroy(GameSimulation sim, BuildingState b, int attackerShipId)
    {
        FireRules.MakeRuin(sim, b);
        b.Damage = 0;
        b.AttackCooldownTicks = 0;
        ClearRepair(b);
        foreach (var ship in sim.State.Ships.Values)
            if (ship.AttackTargetBuildingId == b.Id) ship.AttackTargetBuildingId = 0;
        foreach (var unit in sim.State.Units.Values)
            if (unit.AttackTargetBuildingId == b.Id) Land.LandCombatRules.DropTarget(sim, unit);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingDestroyed, b.OwnerId)
        {
            EntityId = b.Id,
            Value = attackerShipId,
            Message = b.DefId,
        });
        Natives.NativeConflictRules.OnBuildingDestroyed(sim, b, attackerShipId);
    }
}
