using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Natives;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-083: delivers cloth or alcohol from an own ship or market cart next to the tribe's chief hut into the
/// village stock and credits the player with the tribe's good (NativeTradeRules). All or nothing: the cargo and the
/// village's barter demand must cover <see cref="Amount"/>. Rejected while at war with this tribe.</summary>
[GameCommand("deliverToNatives")]
public sealed record DeliverToNativesCommand(TradeVehicle Vehicle, int VehicleId, int TribeId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out NativeTribeState tribe, out SettlementState village,
        out List<CargoSlot> cargo, out int slotCapacity)
    {
        cargo = null!;
        slotCapacity = 0;
        var r = NativeTradeRules.CheckTribe(sim, playerId, TribeId, out tribe, out village, out var chiefHut);
        if (!r.Success) return r;
        r = NativeTradeRules.CheckVehicle(sim, playerId, Vehicle, VehicleId, tribe, chiefHut, out cargo, out slotCapacity);
        if (!r.Success) return r;
        return NativeTradeRules.CheckDelivery(sim, tribe, Resource ?? "", Amount, CargoAmount(cargo, Resource));
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var tribe, out var village, out var cargo, out _);
        NativeTradeRules.Deliver(sim, playerId, tribe, village, cargo, Resource, Amount);
    }

    internal static int CargoAmount(List<CargoSlot> cargo, string? resource)
    {
        var total = 0;
        foreach (var slot in cargo)
            if (slot.Resource == resource) total += slot.Amount;
        return total;
    }
}

/// <summary>DD-083: picks up the tribe's good from the village stock into an own ship or market cart next to the chief
/// hut. All or nothing: whole tons of barter credit, the village stock and the free cargo space must cover
/// <see cref="Amount"/>. Rejected while at war with this tribe.</summary>
[GameCommand("pickUpFromNatives")]
public sealed record PickUpFromNativesCommand(TradeVehicle Vehicle, int VehicleId, int TribeId, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out NativeTribeState tribe, out SettlementState village,
        out List<CargoSlot> cargo, out int slotCapacity)
    {
        cargo = null!;
        slotCapacity = 0;
        var r = NativeTradeRules.CheckTribe(sim, playerId, TribeId, out tribe, out village, out var chiefHut);
        if (!r.Success) return r;
        r = NativeTradeRules.CheckVehicle(sim, playerId, Vehicle, VehicleId, tribe, chiefHut, out cargo, out slotCapacity);
        if (!r.Success) return r;
        return NativeTradeRules.CheckPickup(sim, playerId, tribe, Amount,
            Systems.Maritime.MaritimeRules.FreeCargoSpace(cargo, slotCapacity, tribe.OfferResource));
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var tribe, out var village, out var cargo, out var slotCapacity);
        NativeTradeRules.PickUp(sim, playerId, tribe, village, cargo, slotCapacity, Amount);
    }
}

/// <summary>DD-083: asks a friendly tribe to move and pays natives.json relocation.cost from an own ship or market cart
/// next to the chief hut into the village stock (<see cref="NativeRelocationRules"/>). Needs the friendship tier
/// relocation.minFriendshipTier, no war with the tribe, the full cost in the cargo, room for it in the village storage
/// and a free site.</summary>
[GameCommand("requestNativeRelocation")]
public sealed record RequestNativeRelocationCommand(TradeVehicle Vehicle, int VehicleId, int TribeId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        NativeRelocationRules.CheckRequest(sim, playerId, TribeId, Vehicle, VehicleId, out _, out _, out _, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        NativeRelocationRules.CheckRequest(sim, playerId, TribeId, Vehicle, VehicleId, out var tribe, out var village, out var cargo, out var site);
        NativeRelocationRules.Request(sim, playerId, tribe, village, cargo, site);
    }
}
