using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-100: words for the market rate of a good in the trade windows. Without recent trades the Free Trader's
/// prices stand in, always named as such.</summary>
public static class MarketText
{
    /// <summary>"Market 18", or the Free Trader's price in the direction of <paramref name="mode"/> ("Trader 25").</summary>
    public static string Short(GameSimulation sim, string resource, TradeOfferMode mode) =>
        MarketRules.Rate(sim, resource) is { } r ? $"Market {r.Price}"
        : TradeOfferRules.ReferenceGood(sim.Content, resource) is null ? ""
        : $"Trader {TradeOfferRules.DefaultPrice(sim.Content, resource, mode)}";

    /// <summary>Where the rate comes from, for tooltips: amount and age of the trades.</summary>
    public static string Source(GameSimulation sim, string resource) => MarketRules.Rate(sim, resource) is { } r
        ? $"Market rate {r.Price} coins per t, the average of the last {r.Amount} t traded. Last trade {Ago(sim, r.LastTick)} at {r.LastPrice}."
        : "No recent trades between Trading Posts, so there is no market rate yet.";

    /// <summary>The Free Trader's fixed prices at its island as a sentence.</summary>
    public static string Trader(GameSimulation sim, string resource) => TradeOfferRules.ReferenceGood(sim.Content, resource) is { } g
        ? $"The Free Trader sells for {g.BuyPrice} and buys for {g.SellPrice}." : "";

    /// <summary>What the Free Trader's ship (DD-066) accepts from an own offer, seen from the player.</summary>
    public static string ShipLimit(GameSimulation sim, string resource, TradeOfferMode mode) =>
        TradeOfferRules.ReferenceGood(sim.Content, resource) is not { } g ? ""
        : mode == TradeOfferMode.Sell ? $"The Free Trader's ship pays you up to {g.BuyPrice}."
        : $"The Free Trader's ship sells to you from {g.SellPrice}.";

    /// <summary>Whether the Free Trader's ship takes an offer at <paramref name="price"/> now, also looking at its store.</summary>
    public static (string Text, bool Accepted) Advice(GameSimulation sim, string resource, TradeOfferMode mode, int price)
    {
        if (TradeOfferRules.ReferenceGood(sim.Content, resource) is not { } g) return ("", true);
        var sell = mode == TradeOfferMode.Sell;
        if (sell && price > g.BuyPrice) return ($"Too high for the Free Trader's ship, it pays up to {g.BuyPrice}. Only other players can buy.", false);
        if (!sell && price < g.SellPrice) return ($"Too low for the Free Trader's ship, it wants at least {g.SellPrice}. Only other players can sell.", false);
        var amount = 0;
        foreach (var trader in sim.State.Traders.Values)
            if (MaritimeRules.TraderGood(sim, trader, resource) is { } good)
                amount += sell ? Math.Max(0, good.MaxStock - trader.Stock.GetOrDefault(resource)) : MaritimeRules.TraderSupply(trader, good);
        if (amount == 0)
            return (sell ? "The price suits the Free Trader's ship, but its store is full, so it buys nothing right now."
                : "The price suits the Free Trader's ship, but it has none left right now.", false);
        return sell
            ? ($"The Free Trader's ship buys at this price, up to {amount} t now." + (price < g.BuyPrice ? $" It would pay up to {g.BuyPrice}." : " This is the most it pays."), true)
            : ($"The Free Trader's ship sells to you at this price, up to {amount} t now." + (price > g.SellPrice ? $" It would sell from {g.SellPrice}." : " This is its lowest price."), true);
    }

    private static string Ago(GameSimulation sim, long tick)
    {
        var minutes = (sim.State.Tick - tick) / SimConstants.TicksPerMinute;
        return minutes < 1 ? "just now" : $"{minutes} min ago";
    }
}
