using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Demolishes an own building. Refund: a building still under construction refunds its full build
/// cost (cancel); a completed one refunds floor(balance.demolishRefundFraction × build cost). Goods stored in
/// the building (input/output) move to the island inventory. Goods beyond the inventory capacity are lost.
/// A shipyard's queued ship orders are refunded like <see cref="CancelShipBuildCommand"/>
/// (balance.shipBuildCancelRefundFraction of what was paid; goods capped by capacity).
/// The settlement core (Trading Post) can only be demolished when no other building of its settlement exists
/// (DD-026); doing so abandons the island, see <see cref="AbandonSettlement"/>. Territory, storage capacity and
/// road networks are recomputed. Transport jobs referencing the building must be cancelled by the logistics
/// system (it sees the building id disappear). DD-049: demolishing a ruin is free and refunds and returns nothing.</summary>
[GameCommand("demolishBuilding")]
public sealed record DemolishBuildingCommand(int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var def = sim.Content.FindBuilding(b.DefId);
        if (def is null) return CommandResult.Fail(CommandRejectReason.NotFound, b.DefId);
        if (def.IsSettlementCore && HasOtherBuildings(sim, b))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "demolish all other buildings on this island first");
        return CommandResult.Ok;
    }

    /// <summary>True if the settlement of <paramref name="core"/> has any building besides it (including
    /// buildings under construction). Roads, quays, bridges and planted vegetation do not count.</summary>
    public static bool HasOtherBuildings(GameSimulation sim, BuildingState core)
    {
        foreach (var other in sim.State.Buildings.Values)
            if (other.Id != core.Id && other.SettlementId == core.SettlementId) return true;
        return false;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var b = sim.State.Buildings[BuildingId];
        var def = sim.Content.GetBuilding(b.DefId);
        sim.State.Settlements.TryGetValue(b.SettlementId, out var settlement);
        // A scenario or legacy save may receive demolition orders before its first tick.
        if ((b.Residence is not null || def.IsSettlementCore) && sim.State.Players[playerId].BuildingUnlockPeaks is null)
            ConstructionRules.RecordBuildingUnlocks(sim, sim.State.Players[playerId]);
        var fraction = b.Construction == ConstructionState.UnderConstruction ? 1.0 : sim.Content.Balance.DemolishRefundFraction;
        if (b.IsRuin) fraction = 0; // DD-049: clearing a ruin is free and returns nothing

        if (def.IsSettlementCore)
        {
            if (settlement is not null) AbandonSettlement(sim, settlement);
            sim.Grid.RemoveBuilding(b);
            // The island inventory is gone: only coins are refunded.
            ConstructionRules.Refund(sim, playerId, null, def.BuildCost, fraction);
            if (settlement is not null) sim.State.Settlements.Remove(settlement.Id);
            sim.Grid.RecomputeTerritory();
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingDemolished, playerId) { EntityId = b.Id, Message = def.Id });
            return;
        }

        sim.Grid.RemoveBuilding(b);
        CarrierRules.OnProcessorRemoved(sim, b, settlement);
        if (settlement is not null)
        {
            ConstructionRules.RecomputeCapacity(sim, settlement);
            if (b.IsRuin) b.InputStorage.Clear(); // DD-049: nothing is returned from a ruin
            if (b.IsRuin) b.OutputStorage.Clear();
            foreach (var (res, amount) in b.InputStorage) ConstructionRules.AddToInventory(settlement, res, amount);
            foreach (var (res, amount) in b.OutputStorage) ConstructionRules.AddToInventory(settlement, res, amount);
        }
        if (fraction > 0) ConstructionRules.Refund(sim, playerId, settlement, def.BuildCost, fraction);
        if (b.Shipyard is { Queue.Count: > 0 } && !b.IsRuin)
        {
            var shipFraction = sim.Content.Balance.ShipBuildCancelRefundFraction;
            var player = sim.State.Players[playerId];
            foreach (var order in b.Shipyard.Queue)
            {
                MaritimeRules.RefundShipConstruction(player, (int)Math.Floor(order.PaidCoins * shipFraction));
                if (settlement is null) continue;
                foreach (var g in order.PaidGoods)
                    ConstructionRules.AddToInventory(settlement, g.Resource, (int)Math.Floor(g.Amount * shipFraction));
            }
            b.Shipyard.Queue.Clear();
        }
        if (def.TerritoryRadius > 0) sim.Grid.RecomputeTerritory();

        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingDemolished, playerId) { EntityId = b.Id, Message = def.Id });
    }

    /// <summary>DD-026: clears everything that belongs to a settlement whose Trading Post is demolished (no other
    /// buildings exist, see <see cref="Validate"/>): its carts and transport jobs, its roads/quays/bridges and the
    /// owner's planted trees and fields inside its territory; ships docked there are released. The inventory is
    /// lost with the settlement. Trade routes keep the stop and report <see cref="RouteWarning.StopDemolished"/>;
    /// ships heading there drop the dock order when they arrive (harbour no longer available).</summary>
    internal static void AbandonSettlement(GameSimulation sim, SettlementState settlement)
    {
        var state = sim.State;
        var ids = new List<int>();

        foreach (var cart in state.Carts.Values)
            if (cart.SettlementId == settlement.Id) ids.Add(cart.Id);
        foreach (var id in ids) state.Carts.Remove(id);

        ids.Clear();
        foreach (var job in state.TransportJobs.Values)
            if (job.SettlementId == settlement.Id) ids.Add(job.Id);
        foreach (var id in ids) state.TransportJobs.Remove(id);

        foreach (var ship in state.Ships.Values)
        {
            if (ship.DockedAtId != settlement.Id) continue;
            MaritimeRules.Undock(ship);
            if (ship.Activity is ShipActivity.Docked or ShipActivity.Loading or ShipActivity.Unloading)
                ship.Activity = ship.Orders.Count > 0 ? ShipActivity.Moving : ShipActivity.Idle;
        }

        var roads = new List<TilePos>();
        foreach (var road in state.Roads.Values)
            if (road.SettlementId == settlement.Id) roads.Add(road.Tile);
        foreach (var tile in roads) sim.Grid.RemoveRoad(tile);

        ids.Clear();
        foreach (var (idx, veg) in state.Vegetation)
            if (veg.OwnerId == settlement.OwnerId && state.TerritorySettlement[idx] == settlement.Id) ids.Add(idx);
        foreach (var idx in ids) sim.Grid.RemoveVegetation(idx);
    }
}
