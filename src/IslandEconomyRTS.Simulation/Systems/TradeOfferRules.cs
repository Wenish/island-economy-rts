using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-061: the trade menu of a settlement and trading with it from a docked foreign ship.
/// <list type="bullet">
/// <item>Slots per Trading Post tier (balance.tradingPostTiers tradeOfferSlots), one offer per good.</item>
/// <item>Prices: default = neutral trader price (Sell offers: what players pay the trader, Buy offers: what the
/// trader pays); allowed range = tradeOfferMinPriceFactor × trader sell price … tradeOfferMaxPriceFactor × trader
/// buy price. Goods no trader lists cannot be offered.</item>
/// <item>A visitor buys from a Sell offer while the settlement stock stays at or above the limit, and sells to a
/// Buy offer while the stock stays at or below the limit. Neither side may go into debt for a trade; coins move
/// from the buyer (TradeExpense) to the seller (TradeIncome).</item>
/// </list></summary>
public static class TradeOfferRules
{
    public static int Slots(ContentDatabase content, SettlementState s) => TradingPostRules.CurrentTier(content, s).TradeOfferSlots;

    public static TradeOfferState? Find(SettlementState s, string resource)
    {
        foreach (var o in s.TradeOffers)
            if (o.Resource == resource) return o;
        return null;
    }

    /// <summary>The first neutral trader good (content order) for <paramref name="resource"/>, the price reference.</summary>
    public static TraderGoodDefinition? ReferenceGood(ContentDatabase content, string resource)
    {
        foreach (var t in content.Traders)
            foreach (var g in t.Goods)
                if (g.Resource == resource) return g;
        return null;
    }

    /// <summary>Allowed price range per unit, or false if the good has no trader reference price.</summary>
    public static bool TryPriceRange(ContentDatabase content, string resource, out int min, out int max)
    {
        min = max = 0;
        if (ReferenceGood(content, resource) is not { } g) return false;
        var bal = content.Balance;
        min = Math.Max(1, (int)Math.Floor(g.SellPrice * bal.TradeOfferMinPriceFactor + 1e-9));
        max = Math.Max(min, (int)Math.Ceiling(g.BuyPrice * bal.TradeOfferMaxPriceFactor - 1e-9));
        return true;
    }

    /// <summary>Default price of a new offer (the neutral trader's price in the same direction), 0 if untradable.</summary>
    public static int DefaultPrice(ContentDatabase content, string resource, TradeOfferMode mode) =>
        ReferenceGood(content, resource) is { } g ? (mode == TradeOfferMode.Sell ? g.BuyPrice : g.SellPrice) : 0;

    /// <summary>The settlement a ship is docked at if it belongs to another player.</summary>
    public static SettlementState? DockedForeignSettlement(GameSimulation sim, ShipState ship)
    {
        if (ship.DockedAtId == 0 || !sim.State.Settlements.TryGetValue(ship.DockedAtId, out var s)) return null;
        return s.OwnerId != ship.OwnerId ? s : null;
    }

    /// <summary>Units the settlement's offer still allows without looking at the visitor (Sell: stock above the
    /// limit and unreserved; Buy: room below the limit and free storage).</summary>
    public static int OfferRoom(SettlementState s, TradeOfferState offer) => offer.Mode == TradeOfferMode.Sell
        ? Math.Max(0, Math.Min(ConstructionRules.Available(s, offer.Resource), s.GetAmount(offer.Resource) - offer.LimitStock))
        : Math.Max(0, Math.Min(ConstructionRules.FreeCapacity(s, offer.Resource), offer.LimitStock - s.GetAmount(offer.Resource)));

    /// <summary>Largest amount the ship can trade with the offer now (all caps: offer room, cargo, both treasuries).</summary>
    public static int MaxAmount(GameSimulation sim, ShipState ship, ShipDefinition def, SettlementState s, TradeOfferState offer)
    {
        var room = OfferRoom(s, offer);
        var price = Math.Max(1, offer.Price);
        if (offer.Mode == TradeOfferMode.Sell)
        {
            var treasury = sim.State.Players.TryGetValue(ship.OwnerId, out var buyer) ? Math.Max(0, buyer.Treasury) : 0;
            return Math.Max(0, Math.Min(room, Math.Min(MaritimeRules.FreeCargoSpace(ship, def, offer.Resource), treasury / price)));
        }
        var coins = sim.State.Players.TryGetValue(s.OwnerId, out var owner) ? Math.Max(0, owner.Treasury) : 0;
        return Math.Max(0, Math.Min(room, Math.Min(ship.CargoAmount(offer.Resource), coins / price)));
    }

    /// <summary>Checks a trade of <paramref name="amount"/> units between a ship of <paramref name="playerId"/> and the
    /// foreign settlement it is docked at. <paramref name="mode"/> is the offer's mode: Sell = the ship buys.</summary>
    public static CommandResult Check(GameSimulation sim, int playerId, int shipId, string resource, int amount, TradeOfferMode mode,
        out ShipState ship, out ShipDefinition def, out SettlementState settlement, out TradeOfferState offer)
    {
        settlement = null!;
        offer = null!;
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, shipId, out ship, out def);
        if (!r.Success) return r;
        if (!MaritimeRules.IsGood(sim, resource)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"resource {resource}");
        if (amount <= 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount must be > 0");
        if (ship.DockedAtId == 0 || !sim.State.Settlements.TryGetValue(ship.DockedAtId, out var s))
            return CommandResult.Fail(CommandRejectReason.NotDocked, "ship is not docked at a Trading Post");
        if (s.OwnerId == playerId) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "own settlement (load or unload instead)");
        settlement = s;
        if (Find(s, resource) is not { } o || o.Mode != mode)
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, mode == TradeOfferMode.Sell ? $"settlement does not sell {resource}" : $"settlement does not buy {resource}");
        offer = o;
        var cost = (long)amount * o.Price;
        if (mode == TradeOfferMode.Sell)
        {
            if (s.GetAmount(resource) - o.LimitStock < amount) return CommandResult.Fail(CommandRejectReason.LimitReached, "above the settlement's sell limit");
            if (ConstructionRules.Available(s, resource) < amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, resource);
            if (MaritimeRules.FreeCargoSpace(ship, def, resource) < amount) return CommandResult.Fail(CommandRejectReason.CargoFull);
            if (cost > sim.State.Players[playerId].Treasury) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        }
        else
        {
            if (ship.CargoAmount(resource) < amount) return CommandResult.Fail(CommandRejectReason.CargoEmpty, resource);
            if (o.LimitStock - s.GetAmount(resource) < amount) return CommandResult.Fail(CommandRejectReason.LimitReached, "above the settlement's buy limit");
            if (ConstructionRules.FreeCapacity(s, resource) < amount) return CommandResult.Fail(CommandRejectReason.StorageFull, resource);
            if (!sim.State.Players.TryGetValue(s.OwnerId, out var owner) || cost > owner.Treasury)
                return CommandResult.Fail(CommandRejectReason.InsufficientFunds, "the settlement's owner cannot pay");
        }
        return CommandResult.Ok;
    }

    /// <summary>Best-effort trade for trade routes: trades as much of <paramref name="want"/> as the offer, the ship's
    /// cargo and both treasuries allow (same rules as <see cref="Check"/>), and reports the cap that cut the amount
    /// (<see cref="RouteWarning.NoOffer"/> when there is no offer of <paramref name="mode"/> for the good).
    /// Returns the units traded.</summary>
    public static int TradeUpTo(GameSimulation sim, ShipState ship, ShipDefinition def, SettlementState s, string resource,
        TradeOfferMode mode, int want, out RouteWarning? limit)
    {
        limit = null;
        if (want <= 0) return 0;
        if (s.OwnerId == ship.OwnerId || Find(s, resource) is not { } offer || offer.Mode != mode)
        {
            limit = RouteWarning.NoOffer;
            return 0;
        }
        var amount = want;
        RouteWarning? cut = null;
        var shipBuys = mode == TradeOfferMode.Sell;
        Cap(OfferRoom(s, offer), shipBuys ? RouteWarning.MissingGoods : RouteWarning.DestinationFull);
        Cap(shipBuys ? MaritimeRules.FreeCargoSpace(ship, def, resource) : ship.CargoAmount(resource),
            shipBuys ? RouteWarning.CargoFull : RouteWarning.MissingGoods);
        var payer = shipBuys ? ship.OwnerId : s.OwnerId;
        var coins = sim.State.Players.TryGetValue(payer, out var p) ? Math.Max(0, p.Treasury) : 0;
        Cap(coins / Math.Max(1, offer.Price), RouteWarning.InsufficientFunds);
        limit = cut;
        if (amount > 0) Execute(sim, ship, def, s, offer, amount);
        return amount;

        void Cap(int max, RouteWarning reason)
        {
            if (max >= amount) return;
            amount = Math.Max(0, max);
            cut = reason;
        }
    }

    /// <summary>Executes a checked trade: goods between island and ship, coins from buyer to seller, events for both.</summary>
    public static void Execute(GameSimulation sim, ShipState ship, ShipDefinition def, SettlementState s, TradeOfferState offer, int amount)
    {
        var coins = amount * offer.Price;
        var shipBuys = offer.Mode == TradeOfferMode.Sell;
        if (shipBuys)
        {
            ConstructionRules.RemoveFromInventory(s, offer.Resource, amount);
            MaritimeRules.AddCargo(ship, def, offer.Resource, amount);
            FinanceRules.Book(sim, ship.OwnerId, FinanceCategory.TradeExpense, coins);
            FinanceRules.Book(sim, s.OwnerId, FinanceCategory.TradeIncome, coins);
        }
        else
        {
            MaritimeRules.RemoveCargo(ship, offer.Resource, amount);
            ConstructionRules.AddToInventory(s, offer.Resource, amount);
            FinanceRules.Book(sim, s.OwnerId, FinanceCategory.TradeExpense, coins);
            FinanceRules.Book(sim, ship.OwnerId, FinanceCategory.TradeIncome, coins);
        }
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.TradeExecuted, ship.OwnerId)
        {
            EntityId = ship.Id, Message = offer.Resource, Value = shipBuys ? -amount : amount,
        });
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.SettlementTradeExecuted, s.OwnerId)
        {
            EntityId = s.Id, Message = offer.Resource, Value = shipBuys ? amount : -amount,
        });
    }
}
