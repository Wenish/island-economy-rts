using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Founds a settlement: places the Trading Post (settlement core) at <see cref="Origin"/> near the
/// ship, paying coins from the treasury and goods from the ship's cargo. Creates the settlement with its
/// island inventory, claims territory and moves the remaining cargo into the inventory (up to capacity;
/// the rest stays on the ship). Rules: <see cref="PlacementCheck.CheckFoundSettlement"/>.</summary>
[GameCommand("foundSettlement")]
public sealed record FoundSettlementCommand(int ShipId, TilePos Origin, int Rotation = 0) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var preview = new PlacementPreview();
        return PlacementCheck.CheckFoundSettlement(sim, playerId, ShipId, Origin, Rotation, preview)
            ? CommandResult.Ok
            : CommandResult.Fail(preview.PrimaryReason, preview.Detail);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var state = sim.State;
        var def = sim.Content.SettlementCoreBuilding;
        var ship = state.Ships[ShipId];
        var island = sim.Map.GetIsland(Origin)!;

        var settlement = new SettlementState
        {
            Id = state.AllocateEntityId(),
            OwnerId = playerId,
            IslandId = island.Id,
            Name = island.Name,
            FoundedTick = state.Tick,
            Capacity = sim.Content.Balance.BaseStorageCapacity,
        };
        state.Settlements[settlement.Id] = settlement;

        var player = state.Players[playerId];
        player.ExploredIslands.TryAdd(island.Id, state.Tick);
        player.Treasury -= def.BuildCost.Coins;
        player.Finance.CurrentWindow.Construction += def.BuildCost.Coins;
        player.Finance.Lifetime.Construction += def.BuildCost.Coins;
        foreach (var g in def.BuildCost.Goods) TakeFromCargo(ship, g.Resource, g.Amount);

        var tp = ConstructionRules.CreateBuilding(sim, def, playerId, settlement.Id, Origin, Rotation);
        settlement.TradingPostBuildingId = tp.Id;
        ConstructionRules.RecomputeCapacity(sim, settlement);

        foreach (var slot in ship.Cargo)
        {
            if (slot.Resource is null || slot.Amount <= 0) continue;
            slot.Amount -= ConstructionRules.AddToInventory(settlement, slot.Resource, slot.Amount);
            if (slot.Amount == 0) slot.Resource = null;
        }

        sim.Emit(new SimEvent(state.Tick, SimEventType.SettlementFounded, playerId) { EntityId = settlement.Id, Message = island.Id });
    }

    private static void TakeFromCargo(ShipState ship, string resource, int amount)
    {
        foreach (var slot in ship.Cargo)
        {
            if (amount <= 0) break;
            if (slot.Resource != resource) continue;
            var take = Math.Min(amount, slot.Amount);
            slot.Amount -= take;
            amount -= take;
            if (slot.Amount == 0) slot.Resource = null;
        }
        if (amount > 0) throw new InvalidOperationException("Cargo underflow while founding a settlement.");
    }
}
