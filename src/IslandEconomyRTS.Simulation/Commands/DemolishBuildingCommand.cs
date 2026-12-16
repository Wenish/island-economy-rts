using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Demolishes an own building. Refund: a building still under construction refunds its full build
/// cost (cancel); a completed one refunds floor(balance.demolishRefundFraction × build cost). Goods stored in
/// the building (input/output) move to the island inventory. Goods beyond the inventory capacity are lost.
/// A shipyard's queued ship orders are refunded like <see cref="CancelShipBuildCommand"/>
/// (balance.shipBuildCancelRefundFraction of what was paid; goods capped by capacity).
/// The settlement core (Trading Post) cannot be demolished. Territory, storage capacity and road networks
/// are recomputed. Transport jobs referencing the building must be cancelled by the logistics system
/// (it sees the building id disappear).</summary>
[GameCommand("demolishBuilding")]
public sealed record DemolishBuildingCommand(int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var def = sim.Content.FindBuilding(b.DefId);
        if (def is null) return CommandResult.Fail(CommandRejectReason.NotFound, b.DefId);
        if (def.IsSettlementCore) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "the Trading Post cannot be demolished");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var b = sim.State.Buildings[BuildingId];
        var def = sim.Content.GetBuilding(b.DefId);
        sim.State.Settlements.TryGetValue(b.SettlementId, out var settlement);
        var fraction = b.Construction == ConstructionState.UnderConstruction ? 1.0 : sim.Content.Balance.DemolishRefundFraction;

        sim.Grid.RemoveBuilding(b);
        CarrierRules.OnProcessorRemoved(sim, b, settlement);
        if (settlement is not null)
        {
            ConstructionRules.RecomputeCapacity(sim, settlement);
            foreach (var (res, amount) in b.InputStorage) ConstructionRules.AddToInventory(settlement, res, amount);
            foreach (var (res, amount) in b.OutputStorage) ConstructionRules.AddToInventory(settlement, res, amount);
        }
        ConstructionRules.Refund(sim, playerId, settlement, def.BuildCost, fraction);
        if (b.Shipyard is { Queue.Count: > 0 })
        {
            var shipFraction = sim.Content.Balance.ShipBuildCancelRefundFraction;
            var player = sim.State.Players[playerId];
            foreach (var order in b.Shipyard.Queue)
            {
                Systems.Maritime.MaritimeRules.RefundShipConstruction(player, (int)Math.Floor(order.PaidCoins * shipFraction));
                if (settlement is null) continue;
                foreach (var g in order.PaidGoods)
                    ConstructionRules.AddToInventory(settlement, g.Resource, (int)Math.Floor(g.Amount * shipFraction));
            }
            b.Shipyard.Queue.Clear();
        }
        if (def.TerritoryRadius > 0) sim.Grid.RecomputeTerritory();

        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingDemolished, playerId) { EntityId = b.Id, Message = def.Id });
    }
}
