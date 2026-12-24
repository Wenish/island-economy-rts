using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-061: adds or replaces the offer for a good in the trade menu of an own settlement. A new good needs a
/// free slot of the Trading Post tier; the limit lies within the settlement's capacity and the price within
/// <see cref="TradeOfferRules.TryPriceRange"/>. The offer's totals (DD-108) stay unless the direction changes.</summary>
[GameCommand("setTradeOffer")]
public sealed record SetTradeOfferCommand(int SettlementId, string Resource, TradeOfferMode Mode, int LimitStock, int Price) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Settlements.TryGetValue(SettlementId, out var s)) return CommandResult.Fail(CommandRejectReason.NotFound, $"settlement {SettlementId}");
        if (s.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (!Systems.Maritime.MaritimeRules.IsGood(sim, Resource)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"resource {Resource}");
        if (!Enum.IsDefined(Mode)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "mode");
        if (LimitStock < 0 || LimitStock > s.Capacity) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"limit must be in [0,{s.Capacity}]");
        if (!TradeOfferRules.TryPriceRange(sim.Content, Resource, out var min, out var max))
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"{Resource} cannot be traded");
        if (Price < min || Price > max) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"price must be in [{min},{max}]");
        if (TradeOfferRules.Find(s, Resource) is null && s.TradeOffers.Count >= TradeOfferRules.Slots(sim.Content, s))
            return CommandResult.Fail(CommandRejectReason.LimitReached, "no free trade slot (upgrade the Trading Post)");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var s = sim.State.Settlements[SettlementId];
        var offer = TradeOfferRules.Find(s, Resource);
        if (offer is null) s.TradeOffers.Add(offer = new TradeOfferState { Resource = Resource });
        if (offer.Mode != Mode) offer.Totals = null; // DD-108: sold and bought tons never mix
        offer.Mode = Mode;
        offer.LimitStock = LimitStock;
        offer.Price = Price;
    }
}

/// <summary>DD-061: removes the offer for a good from the trade menu of an own settlement.</summary>
[GameCommand("clearTradeOffer")]
public sealed record ClearTradeOfferCommand(int SettlementId, string Resource) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Settlements.TryGetValue(SettlementId, out var s)) return CommandResult.Fail(CommandRejectReason.NotFound, $"settlement {SettlementId}");
        if (s.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (TradeOfferRules.Find(s, Resource) is null) return CommandResult.Fail(CommandRejectReason.NotFound, $"no offer for {Resource}");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var s = sim.State.Settlements[SettlementId];
        s.TradeOffers.Remove(TradeOfferRules.Find(s, Resource)!);
    }
}

/// <summary>DD-061: buys goods from the Sell offer of the foreign settlement the ship is docked at. All or nothing:
/// the settlement's stock above its limit (unreserved), the cargo space and the buyer's treasury (no debt) must cover
/// the full amount. Coins go to the settlement's owner.</summary>
[GameCommand("buyFromSettlement")]
public sealed record BuyFromSettlementCommand(int ShipId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        TradeOfferRules.Check(sim, playerId, ShipId, Resource, Amount, TradeOfferMode.Sell, out _, out _, out _, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        TradeOfferRules.Check(sim, playerId, ShipId, Resource, Amount, TradeOfferMode.Sell, out var ship, out var def, out var s, out var offer);
        TradeOfferRules.Execute(sim, ship, def, s, offer, Amount);
    }
}

/// <summary>DD-061: sells goods to the Buy offer of the foreign settlement the ship is docked at. All or nothing: the
/// cargo, the room below the settlement's limit, its free storage and its owner's treasury (no debt) must cover the
/// full amount.</summary>
[GameCommand("sellToSettlement")]
public sealed record SellToSettlementCommand(int ShipId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        TradeOfferRules.Check(sim, playerId, ShipId, Resource, Amount, TradeOfferMode.Buy, out _, out _, out _, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        TradeOfferRules.Check(sim, playerId, ShipId, Resource, Amount, TradeOfferMode.Buy, out var ship, out var def, out var s, out var offer);
        TradeOfferRules.Execute(sim, ship, def, s, offer, Amount);
    }
}
