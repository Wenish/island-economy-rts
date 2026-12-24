using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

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

    /// <summary>"Market 18", or both prices of the Free Trader ("Trader 12 to 25") where no direction is known.</summary>
    public static string Note(GameSimulation sim, string resource) =>
        MarketRules.Rate(sim, resource) is { } r ? $"Market {r.Price}"
        : TradeOfferRules.ReferenceGood(sim.Content, resource) is { } g ? $"Trader {g.SellPrice} to {g.BuyPrice}" : "";

    /// <summary>Where the rate comes from, for tooltips: amount and age of the trades.</summary>
    public static string Source(GameSimulation sim, string resource) => MarketRules.Rate(sim, resource) is { } r
        ? $"Market rate {r.Price} coins per t, the average of the last {r.Amount} t traded. Last trade {Ago(sim, r.LastTick)} at {r.LastPrice}."
        : "No recent trades between Trading Posts, so there is no market rate yet.";

    /// <summary>The Free Trader's fixed prices as a sentence.</summary>
    public static string Trader(GameSimulation sim, string resource) => TradeOfferRules.ReferenceGood(sim.Content, resource) is { } g
        ? $"The Free Trader sells for {g.BuyPrice} and buys for {g.SellPrice}." : "";

    /// <summary>Whether the Free Trader's ship (DD-066) takes an offer at <paramref name="price"/>.</summary>
    public static (string Text, bool Accepted) Advice(GameSimulation sim, string resource, TradeOfferMode mode, int price)
    {
        if (TradeOfferRules.ReferenceGood(sim.Content, resource) is not { } g) return ("", true);
        if (mode == TradeOfferMode.Sell)
            return price <= g.BuyPrice ? ("The Free Trader's ship also buys from you at this price.", true)
                : ($"Too high for the Free Trader's ship, it pays up to {g.BuyPrice}. Only other players can buy.", false);
        return price >= g.SellPrice ? ("The Free Trader's ship also sells to you at this price.", true)
            : ($"Too low for the Free Trader's ship, it wants at least {g.SellPrice}. Only other players can sell.", false);
    }

    private static string Ago(GameSimulation sim, long tick)
    {
        var minutes = (sim.State.Tick - tick) / SimConstants.TicksPerMinute;
        return minutes < 1 ? "just now" : $"{minutes} min ago";
    }
}
