using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>Pipeline step 9: shipyard queues. Only the first order of a queue progresses, and only while the
/// shipyard is completed, enabled and (if it requires a road) road-connected. A finished ship spawns on the
/// nearest free water tile around the shipyard (no other ship within 1 tile); if none is free the order
/// waits at 0 remaining ticks and retries every tick.</summary>
public sealed class ShipyardSystem : ISimulationSystem
{
    /// <summary>Search radius (Chebyshev, tiles from the footprint centre) for a spawn tile.</summary>
    public const int SpawnSearchRadius = 10;

    public string Name => "Shipyards";

    public void Update(GameSimulation sim)
    {
        List<BuildingState>? ready = null;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Shipyard is null || b.Shipyard.Queue.Count == 0) continue;
            if (b.Construction != ConstructionState.Completed || !b.Enabled) continue;
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null || (def.RequiresRoad && !b.IsRoadConnected)) continue;
            var order = b.Shipyard.Queue[0];
            if (order.Kind == ShipyardOrderKind.Repair)
            {
                AdvanceRepair(sim, b, def, order);
                continue;
            }
            if (order.TicksRemaining > 0) order.TicksRemaining--;
            if (order.TicksRemaining == 0) (ready ??= []).Add(b);
        }
        if (ready is null) return;
        foreach (var b in ready) TrySpawn(sim, b);
    }

    /// <summary>DD-060: a repair progresses only while its ship stays in range; a lost ship drops the order.</summary>
    private static void AdvanceRepair(GameSimulation sim, BuildingState yard, Content.BuildingDefinition yardDef, ShipBuildOrder order)
    {
        if (!sim.State.Ships.TryGetValue(order.ShipId, out var ship) || ship.OwnerId != yard.OwnerId
            || sim.Content.FindShip(ship.DefId) is not { } shipDef)
        {
            yard.Shipyard!.Queue.RemoveAt(0);
            return;
        }
        if (!FleetRules.InRepairRange(ship, shipDef, yard, yardDef)) return;
        if (order.TicksRemaining > 0) order.TicksRemaining--;
        if (order.TicksRemaining > 0) return;
        ship.Health = shipDef.MaxHealth;
        yard.Shipyard!.Queue.RemoveAt(0);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipRepaired, yard.OwnerId) { EntityId = ship.Id, Value = yard.Id, Message = shipDef.Id });
    }

    private static void TrySpawn(GameSimulation sim, BuildingState yard)
    {
        var order = yard.Shipyard!.Queue[0];
        var shipDef = sim.Content.FindShip(order.ShipDefId);
        var def = sim.Content.FindBuilding(yard.DefId);
        if (shipDef is null || def is null) { yard.Shipyard.Queue.RemoveAt(0); return; }
        var (cx, cy) = Footprint.Center(yard.Origin, def.Footprint.Width, def.Footprint.Height, yard.Rotation);
        var spawn = FindSpawnTile(sim, cx, cy);
        if (spawn is null) return;
        var x = spawn.Value.X + 0.5;
        var y = spawn.Value.Y + 0.5;
        var ship = GameSimulation.CreateShip(sim.State, shipDef, yard.OwnerId, x, y, Math.Atan2(y - cy, x - cx));
        // DD-069: pirate ships leave the nest with the cannons of their build cost mounted.
        if (shipDef.FactionOnly is not null)
            foreach (var g in order.PaidGoods)
                if (g.Resource == NavalCombatSystem.CannonResourceId) ship.MountedCannons = Math.Min(shipDef.MaxCannons, ship.MountedCannons + g.Amount);
        yard.Shipyard.Queue.RemoveAt(0);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipBuilt, yard.OwnerId) { EntityId = ship.Id, Value = yard.Id, Message = shipDef.Id });
    }

    /// <summary>Nearest navigable tile to (cx, cy) without a ship within 1 tile; ties by row-major order.</summary>
    public static TilePos? FindSpawnTile(GameSimulation sim, double cx, double cy)
    {
        var nav = WaterNavigation.For(sim);
        var c = WaterNavigation.TileAt(cx, cy);
        TilePos? best = null;
        var bestD = double.MaxValue;
        for (var y = c.Y - SpawnSearchRadius; y <= c.Y + SpawnSearchRadius; y++)
        for (var x = c.X - SpawnSearchRadius; x <= c.X + SpawnSearchRadius; x++)
        {
            if (!nav.IsNavigable(x, y)) continue;
            var dx = x + 0.5 - cx;
            var dy = y + 0.5 - cy;
            var d = dx * dx + dy * dy;
            if (d >= bestD || Occupied(sim, x + 0.5, y + 0.5)) continue;
            bestD = d;
            best = new TilePos(x, y);
        }
        return best;
    }

    private static bool Occupied(GameSimulation sim, double x, double y)
    {
        foreach (var s in sim.State.Ships.Values)
        {
            var dx = s.X - x;
            var dy = s.Y - y;
            if (dx * dx + dy * dy < 1.0) return true;
        }
        return false;
    }
}
