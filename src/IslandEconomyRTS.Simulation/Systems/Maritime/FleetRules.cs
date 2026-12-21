using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-060: fleet limit, per-shipyard build times, load slowdown and repair costs.</summary>
public static class FleetRules
{
    /// <summary>balance.fleetLimitBase plus the bonus of every completed own harbour office, capped at fleetLimitMax.</summary>
    public static int FleetLimit(GameSimulation sim, int playerId)
    {
        var balance = sim.Content.Balance;
        var limit = balance.FleetLimitBase;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            if (sim.Content.FindBuilding(b.DefId) is { FleetLimitBonus: > 0 } def) limit += def.FleetLimitBonus;
        }
        return Math.Min(limit, balance.FleetLimitMax);
    }

    /// <summary>Own ships plus ship build orders queued in all own shipyards (repairs do not count).</summary>
    public static int FleetCount(GameSimulation sim, int playerId)
    {
        var n = 0;
        foreach (var s in sim.State.Ships.Values)
            if (s.OwnerId == playerId) n++;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Shipyard is null) continue;
            foreach (var o in b.Shipyard.Queue)
                if (o.Kind == ShipyardOrderKind.Build) n++;
        }
        return n;
    }

    public static double BuildTimeFactor(BuildingDefinition yard, string shipDefId) =>
        yard.ShipBuildTimeFactors.TryGetValue(shipDefId, out var f) ? f : 1.0;

    public static int BuildTicks(BuildingDefinition yard, ShipDefinition ship) =>
        SimTime.SecondsToTicks(ship.BuildTimeSeconds * BuildTimeFactor(yard, ship.Id));

    /// <summary>Share of the total cargo capacity in use (0..1).</summary>
    public static double LoadFraction(ShipState ship, ShipDefinition def)
    {
        var capacity = def.CargoSlots * def.SlotCapacity;
        if (capacity <= 0) return 0;
        var used = 0;
        foreach (var slot in ship.Cargo) used += slot.Amount;
        return Math.Clamp((double)used / capacity, 0, 1);
    }

    /// <summary>Max speed reduced linearly by the load (balance.shipFullLoadSlowdown when full).</summary>
    public static double MaxSpeed(GameSimulation sim, ShipState ship, ShipDefinition def) =>
        def.MaxSpeed * (1 - sim.Content.Balance.ShipFullLoadSlowdown * LoadFraction(ship, def));

    /// <summary>Euclidean distance from the ship to the nearest point of the building footprint, in tiles.</summary>
    public static double DistanceToFootprint(ShipState ship, BuildingState b, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var dx = Math.Max(Math.Max(b.Origin.X - ship.X, 0), ship.X - (b.Origin.X + w));
        var dy = Math.Max(Math.Max(b.Origin.Y - ship.Y, 0), ship.Y - (b.Origin.Y + h));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static bool InRepairRange(ShipState ship, ShipDefinition shipDef, BuildingState yard, BuildingDefinition yardDef) =>
        DistanceToFootprint(ship, yard, yardDef) <= shipDef.DockingRange;

    /// <summary>Missing-health share of the repair cost, each amount rounded up.</summary>
    public static (int Coins, List<ResourceAmount> Goods) RepairCost(ShipState ship, ShipDefinition def)
    {
        var full = def.RepairCost ?? def.BuildCost;
        var missing = Math.Clamp((double)(def.MaxHealth - ship.Health) / def.MaxHealth, 0, 1);
        var goods = new List<ResourceAmount>();
        foreach (var g in full.Goods)
        {
            var amount = (int)Math.Ceiling(g.Amount * missing);
            if (amount > 0) goods.Add(new ResourceAmount { Resource = g.Resource, Amount = amount });
        }
        return ((int)Math.Ceiling(full.Coins * missing), goods);
    }

    public static int RepairTicks(ShipState ship, ShipDefinition def, BuildingDefinition yard)
    {
        var missing = Math.Clamp((double)(def.MaxHealth - ship.Health) / def.MaxHealth, 0, 1);
        return Math.Max(1, (int)Math.Ceiling(BuildTicks(yard, def) * missing));
    }

    /// <summary>DD-061: a ship can be offered for sale or bought only while idle: no trade route, no orders, not
    /// loading or unloading, no repair queued and (DD-072) no land units aboard.</summary>
    public static bool IsIdleForSale(GameSimulation sim, ShipState ship) =>
        ship.TradeRouteId == 0 && ship.Orders.Count == 0 && !ship.RouteSuspendedByManualOrder && ship.EmbarkedCount == 0
        && ship.Activity is not (ShipActivity.Loading or ShipActivity.Unloading) && !RepairQueued(sim, ship.Id);

    /// <summary>True while a repair order for the ship is queued in any shipyard.</summary>
    public static bool RepairQueued(GameSimulation sim, int shipId)
    {
        foreach (var b in sim.State.Buildings.Values)
            if (b.Shipyard is not null)
                foreach (var o in b.Shipyard.Queue)
                    if (o.Kind == ShipyardOrderKind.Repair && o.ShipId == shipId) return true;
        return false;
    }
}
