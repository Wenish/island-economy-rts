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
    public static int MaxAmount(GameSimulation sim, ShipState ship, ShipDefinition def, SettlementState s, TradeOfferState offer) =>
        MaxAmount(sim, ship.OwnerId, MaritimeRules.FreeCargoSpace(ship, def, offer.Resource), ship.CargoAmount(offer.Resource), s, offer);

    /// <summary>Largest amount any visitor (ship or DD-062 market cart) of <paramref name="visitorOwner"/> with the
    /// given free cargo space and cargo of the offer's good can trade with the offer now.</summary>
    public static int MaxAmount(GameSimulation sim, int visitorOwner, int freeCargo, int cargoAmount, SettlementState s, TradeOfferState offer)
    {
        var room = OfferRoom(s, offer);
        var price = Math.Max(1, offer.Price);
        if (offer.Mode == TradeOfferMode.Sell)
        {
            var treasury = sim.State.Players.TryGetValue(visitorOwner, out var buyer) ? Math.Max(0, buyer.Treasury) : 0;
            return Math.Max(0, Math.Min(room, Math.Min(freeCargo, treasury / price)));
        }
        var coins = sim.State.Players.TryGetValue(s.OwnerId, out var owner) ? Math.Max(0, owner.Treasury) : 0;
        return Math.Max(0, Math.Min(room, Math.Min(cargoAmount, coins / price)));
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
        return CheckOffer(sim, playerId, s, resource, amount, mode, MaritimeRules.FreeCargoSpace(ship, def, resource), ship.CargoAmount(resource), out offer);
    }

    /// <summary>The offer part of <see cref="Check"/> for any visitor (ship or DD-062 market cart) of
    /// <paramref name="playerId"/> at the foreign settlement <paramref name="s"/>, given the visitor's free cargo space
    /// and its cargo of <paramref name="resource"/>.</summary>
    public static CommandResult CheckOffer(GameSimulation sim, int playerId, SettlementState s, string resource, int amount, TradeOfferMode mode,
        int freeCargo, int cargoAmount, out TradeOfferState offer)
    {
        offer = null!;
        if (!DiplomacyRules.CanTrade(sim, playerId, s.OwnerId))
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, "no trade agreement");
        if (Find(s, resource) is not { } o || o.Mode != mode)
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, mode == TradeOfferMode.Sell ? $"settlement does not sell {resource}" : $"settlement does not buy {resource}");
        offer = o;
        var cost = (long)amount * o.Price;
        if (mode == TradeOfferMode.Sell)
        {
            if (s.GetAmount(resource) - o.LimitStock < amount) return CommandResult.Fail(CommandRejectReason.LimitReached, "above the settlement's sell limit");
            if (ConstructionRules.Available(s, resource) < amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, resource);
            if (freeCargo < amount) return CommandResult.Fail(CommandRejectReason.CargoFull);
            if (cost > sim.State.Players[playerId].Treasury) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        }
        else
        {
            if (cargoAmount < amount) return CommandResult.Fail(CommandRejectReason.CargoEmpty, resource);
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
        TradeOfferMode mode, int want, out RouteWarning? limit) =>
        TradeUpTo(sim, ship.OwnerId, ship.Id, ship.Cargo, def.SlotCapacity, s, resource, mode, want, out limit);

    /// <summary><see cref="TradeUpTo(GameSimulation, ShipState, ShipDefinition, SettlementState, string, TradeOfferMode, int, out RouteWarning?)"/>
    /// for any visitor (ship or DD-062 market cart) given its cargo slots.</summary>
    public static int TradeUpTo(GameSimulation sim, int visitorOwner, int visitorId, List<CargoSlot> cargo, int slotCapacity,
        SettlementState s, string resource, TradeOfferMode mode, int want, out RouteWarning? limit)
    {
        limit = null;
        if (want <= 0) return 0;
        if (s.OwnerId == visitorOwner || !DiplomacyRules.CanTrade(sim, visitorOwner, s.OwnerId) || Find(s, resource) is not { } offer || offer.Mode != mode)
        {
            limit = RouteWarning.NoOffer;
            return 0;
        }
        var amount = want;
        RouteWarning? cut = null;
        var visitorBuys = mode == TradeOfferMode.Sell;
        Cap(OfferRoom(s, offer), visitorBuys ? RouteWarning.MissingGoods : RouteWarning.DestinationFull);
        Cap(visitorBuys ? MaritimeRules.FreeCargoSpace(cargo, slotCapacity, resource) : MaritimeRules.CargoAmount(cargo, resource),
            visitorBuys ? RouteWarning.CargoFull : RouteWarning.MissingGoods);
        var payer = visitorBuys ? visitorOwner : s.OwnerId;
        var coins = sim.State.Players.TryGetValue(payer, out var p) ? Math.Max(0, p.Treasury) : 0;
        Cap(coins / Math.Max(1, offer.Price), RouteWarning.InsufficientFunds);
        limit = cut;
        if (amount > 0)
        {
            if (visitorBuys) MaritimeRules.AddCargo(cargo, slotCapacity, resource, amount);
            else MaritimeRules.RemoveCargo(cargo, resource, amount);
            Settle(sim, visitorOwner, visitorId, s, offer, amount);
        }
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
        if (offer.Mode == TradeOfferMode.Sell) MaritimeRules.AddCargo(ship, def, offer.Resource, amount);
        else MaritimeRules.RemoveCargo(ship, offer.Resource, amount);
        Settle(sim, ship.OwnerId, ship.Id, s, offer, amount);
    }

    /// <summary>The settlement side of a checked trade with any visitor (the caller moves the visitor's cargo): goods
    /// into or out of the island inventory, coins from buyer to seller, events for both. <paramref name="visitorId"/>
    /// is the ship or DD-062 market cart id reported in <see cref="SimEventType.TradeExecuted"/>.</summary>
    public static void Settle(GameSimulation sim, int visitorOwner, int visitorId, SettlementState s, TradeOfferState offer, int amount)
    {
        var coins = amount * offer.Price;
        var visitorBuys = offer.Mode == TradeOfferMode.Sell;
        if (visitorBuys)
        {
            ConstructionRules.RemoveFromInventory(s, offer.Resource, amount);
            FinanceRules.Book(sim, visitorOwner, FinanceCategory.TradeExpense, coins);
            FinanceRules.Book(sim, s.OwnerId, FinanceCategory.TradeIncome, coins);
        }
        else
        {
            ConstructionRules.AddToInventory(s, offer.Resource, amount);
            FinanceRules.Book(sim, s.OwnerId, FinanceCategory.TradeExpense, coins);
            FinanceRules.Book(sim, visitorOwner, FinanceCategory.TradeIncome, coins);
        }
        RecordTrade(sim, offer, amount, visitorOwner);
        DiplomacyRules.RecordTrade(sim, visitorOwner, s.OwnerId, coins);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.TradeExecuted, visitorOwner)
        {
            EntityId = visitorId, Message = offer.Resource, Value = visitorBuys ? -amount : amount,
        });
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.SettlementTradeExecuted, s.OwnerId)
        {
            EntityId = s.Id, Message = offer.Resource, Value = visitorBuys ? amount : -amount,
        });
    }

    /// <summary>Counts an executed trade for the market rate (DD-100) and on the offer itself (DD-108).
    /// <paramref name="partnerId"/> is the visitor's owner, 0 for the Free Trader's ship.</summary>
    public static void RecordTrade(GameSimulation sim, TradeOfferState offer, int amount, int partnerId)
    {
        if (amount <= 0) return;
        MarketRules.Record(sim, offer.Resource, amount, offer.Price);
        var totals = offer.Totals ??= new TradeOfferTotals();
        totals.Amount += amount;
        totals.Coins += (long)amount * offer.Price;
        totals.LastTick = sim.State.Tick;
        totals.LastAmount = amount;
        totals.LastPartnerId = partnerId;
    }
}
