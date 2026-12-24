using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>DD-109, right after ship movement: a ship whose current order is <see cref="ShipOrderKind.FoundSettlement"/>
/// founds as soon as it is in range and then continues with its queued orders. The full rules are checked again there.
/// On the way only the site counts (once per second): coins and cargo may still change until arrival. A failed check
/// ends the order and notifies the owner. Not part of <see cref="ShipMovementSystem.Step"/>, which clients also run for
/// their ship prediction.</summary>
public sealed class FoundingVoyageSystem : ISimulationSystem
{
    private static readonly int SiteCheckTicks = SimTime.SecondsToTicks(1.0);
    private readonly PlacementPreview _preview = new();

    public string Name => "FoundingVoyages";

    public void Update(GameSimulation sim)
    {
        var siteCheck = sim.State.Tick % SiteCheckTicks == 0;
        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.Orders.Count == 0 || ship.Orders[0] is not { Kind: ShipOrderKind.FoundSettlement, Site: { } site } order) continue;
            var inRange = PlacementCheck.InFoundingRange(sim, ship, site, order.SiteRotation);
            if (!inRange && !siteCheck) continue;
            if (PlacementCheck.CheckFoundSettlement(sim, ship.OwnerId, ship.Id, site, order.SiteRotation, _preview))
            {
                ShipMovementSystem.CompleteOrder(sim, ship);
                FoundSettlementCommand.Found(sim, ship.OwnerId, ship, site, order.SiteRotation);
                continue;
            }
            var reason = _preview.PrimaryReason;
            if (!inRange && reason is CommandRejectReason.OutOfRange or CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources) continue;
            ShipMovementSystem.CompleteOrder(sim, ship);
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.Notification, ship.OwnerId)
            {
                EntityId = ship.Id, CommandType = nameof(FoundSettlementCommand), Reason = reason, Message = _preview.Detail,
            });
        }
    }
}
