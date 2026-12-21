using System.Globalization;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 fights between crews (docs/design/PirateSystem.md, "Mehrere Piratencrews"): nobody is sunk. Hits of
/// one crew (ship or tower) on a ship of another crew stop at clash.healthFloorFraction of its max health; a ship that
/// reaches the floor surrenders: it is untouchable by pirates for clash.immunitySeconds and sails home for repairs, and
/// the winning ship (if a ship hit it) takes its cargo into its free space. Players are not bound by the floor.</summary>
public static class PirateClashRules
{
    /// <summary>True if the hit is one crew on another crew's ship.</summary>
    public static bool IsClash(int attackerOwnerId, int targetOwnerId) =>
        SimConstants.IsPirate(attackerOwnerId) && SimConstants.IsPirate(targetOwnerId) && attackerOwnerId != targetOwnerId;

    /// <summary>Lowest health another crew can bring the ship to (at least 1).</summary>
    public static int HealthFloor(GameSimulation sim, ShipState ship)
    {
        var max = sim.Content.FindShip(ship.DefId)?.MaxHealth ?? ship.Health;
        return Math.Max(1, (int)Math.Ceiling(max * sim.Content.Pirates.Clash.HealthFloorFraction));
    }

    /// <summary>The ship lost a clash: white flag, loot to <paramref name="winner"/> (null for a tower), home for
    /// repairs, notification of nearby players. Does nothing if the ship already surrendered.</summary>
    public static void Surrender(GameSimulation sim, ShipState loser, ShipState? winner, int winnerOwnerId)
    {
        var state = sim.State;
        if (loser.Health <= 0 || loser.IsSurrendered(state.Tick) || !state.Ships.ContainsKey(loser.Id)) return;
        var clash = sim.Content.Pirates.Clash;
        loser.SurrenderedUntilTick = state.Tick + SimTime.SecondsToTicks(clash.ImmunitySeconds);
        loser.AttackTargetShipId = 0;
        loser.AttackTargetBuildingId = 0;
        if (winner is not null && winner.Health > 0 && state.Ships.ContainsKey(winner.Id))
            PirateLootRules.TakeCargo(sim, winner, loser);
        PirateShipSystem.SendHome(sim, loser);
        Notify(sim, loser, winnerOwnerId);
    }

    /// <summary>PirateCrewClash to every player with a ship or building within clash.notifyRadius of the loser
    /// (ascending player id); each counts as a sighting of both crews.</summary>
    private static void Notify(GameSimulation sim, ShipState loser, int winnerOwnerId)
    {
        var state = sim.State;
        var radius = sim.Content.Pirates.Clash.NotifyRadius;
        var players = new SortedSet<int>();
        foreach (var s in state.Ships.Values)
        {
            if (s.Health <= 0 || !state.Players.ContainsKey(s.OwnerId) || players.Contains(s.OwnerId)) continue;
            var dx = s.X - loser.X;
            var dy = s.Y - loser.Y;
            if (dx * dx + dy * dy <= radius * radius) players.Add(s.OwnerId);
        }
        foreach (var b in state.Buildings.Values)
        {
            if (b.IsRuin || !state.Players.ContainsKey(b.OwnerId) || players.Contains(b.OwnerId)) continue;
            if (sim.Content.FindBuilding(b.DefId) is { } def && FleetRules.DistanceToFootprint(loser, b, def) <= radius) players.Add(b.OwnerId);
        }
        foreach (var player in players)
        {
            sim.Emit(new SimEvent(state.Tick, SimEventType.PirateCrewClash, player)
            {
                EntityId = loser.Id,
                Value = loser.OwnerId,
                Message = winnerOwnerId.ToString(CultureInfo.InvariantCulture),
            });
            PirateIntelRules.NoteSighting(sim, player, loser.OwnerId, loser.X, loser.Y);
            PirateIntelRules.NoteSighting(sim, player, winnerOwnerId, loser.X, loser.Y);
        }
    }
}
