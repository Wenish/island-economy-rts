using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 white flag of player ships (docs/design/PirateSystem.md, "Weiße Flagge").
/// <list type="bullet">
/// <item>surrenderShip: allowed while a pirate ship that may fire at the ship (hostile, not on a peaceful fence trip)
/// is within its attack range + behaviour.surrenderRangeMargin. The ship stops, the nearest such pirate (then lowest
/// id) takes its cargo into its free space (<see cref="PirateLootRules.TakeCargo"/>), and pirates leave the ship alone
/// for behaviour.surrenderImmunitySeconds.</item>
/// <item>"Bei Piraten ergeben" (<see cref="ShipState.AutoSurrenders"/>, default on for ships without mounted
/// cannons): instead of the first broadside of a pirate ship, the ship surrenders to it. It keeps its orders, so trade
/// route ships continue their route.</item>
/// </list></summary>
public static class PirateSurrenderRules
{
    /// <summary>The pirate ship a surrender would go to (see the class summary), or null.</summary>
    public static ShipState? Captor(GameSimulation sim, ShipState ship)
    {
        if (ship.IsSurrendered(sim.State.Tick)) return null;
        var margin = sim.Content.Pirates.Behaviour.SurrenderRangeMargin;
        ShipState? best = null;
        var bestSq = double.MaxValue;
        foreach (var p in sim.State.Ships.Values)
        {
            if (!SimConstants.IsPirate(p.OwnerId) || p.Health <= 0 || p.MountedCannons <= 0 || p.PirateTask == PirateShipTask.FenceTrip) continue;
            if (sim.Content.FindShip(p.DefId) is not { AttackRange: > 0 } def || !DiplomacyRules.CanAttackShip(sim, p.OwnerId, ship)) continue;
            var dx = p.X - ship.X;
            var dy = p.Y - ship.Y;
            var dSq = dx * dx + dy * dy;
            var reach = def.AttackRange + margin;
            if (dSq > reach * reach || dSq >= bestSq) continue; // ascending id: the first of equal distance wins
            bestSq = dSq;
            best = p;
        }
        return best;
    }

    public static CommandResult CheckSurrender(GameSimulation sim, int playerId, int shipId, out ShipState ship, out ShipState captor)
    {
        captor = null!;
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, shipId, out ship, out _);
        if (!r.Success) return r;
        if (ship.Health <= 0) return CommandResult.Fail(CommandRejectReason.InvalidState, "ship is sunk");
        if (ship.IsSurrendered(sim.State.Tick)) return CommandResult.Fail(CommandRejectReason.InvalidState, "already surrendered");
        if (Captor(sim, ship) is not { } c) return CommandResult.Fail(CommandRejectReason.OutOfRange, "no hostile pirate ship nearby");
        captor = c;
        return CommandResult.Ok;
    }

    /// <summary>White flag: immunity, loot to <paramref name="captor"/>, event. <paramref name="manual"/> also stops
    /// the ship (a route ship's route is paused like after a stop command).</summary>
    public static void Surrender(GameSimulation sim, ShipState ship, ShipState captor, bool manual)
    {
        var state = sim.State;
        if (ship.Health <= 0 || ship.IsSurrendered(state.Tick) || !state.Ships.ContainsKey(ship.Id)) return;
        ship.SurrenderedUntilTick = state.Tick + SimTime.SecondsToTicks(sim.Content.Pirates.Behaviour.SurrenderImmunitySeconds);
        foreach (var other in state.Ships.Values)
            if (other.AttackTargetShipId == ship.Id && SimConstants.IsPirate(other.OwnerId)) other.AttackTargetShipId = 0;
        if (manual)
        {
            ship.AttackTargetShipId = 0;
            ship.AttackTargetBuildingId = 0;
            MaritimeRules.StopShip(ship, manual: true);
        }
        sim.Emit(new SimEvent(state.Tick, SimEventType.PirateShipSurrendered, ship.OwnerId)
        {
            EntityId = ship.Id,
            Value = captor.OwnerId,
            Message = manual ? "manual" : "auto",
        });
        if (captor.Health > 0 && state.Ships.ContainsKey(captor.Id)) PirateLootRules.TakeCargo(sim, captor, ship);
        PirateIntelRules.NoteSighting(sim, ship.OwnerId, captor.OwnerId);
    }

    /// <summary>True if the pirate's broadside at <paramref name="target"/> becomes an automatic surrender.</summary>
    public static bool SurrendersTo(GameSimulation sim, ShipState pirate, ShipState target) =>
        SimConstants.IsPirate(pirate.OwnerId) && sim.State.Players.ContainsKey(target.OwnerId)
        && target.AutoSurrenders && !target.IsSurrendered(sim.State.Tick);
}
