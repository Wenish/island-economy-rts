using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-100: the current market rate of a good. <paramref name="Price"/> is the average in whole coins per unit,
/// <paramref name="Amount"/> the units it is based on, <paramref name="LastPrice"/> and <paramref name="LastTick"/>
/// describe the newest trade.</summary>
public readonly record struct MarketRate(int Price, int Amount, int LastPrice, long LastTick);

/// <summary>DD-100: market rate per good from trades that really happened at Trading Post offers (players, AI and the
/// Free Trader's ship): the average price of the last balance.marketRateTons units, weighted by amount, traded within
/// balance.marketRateMinutes. Deals at the trader island do not count, their price is fixed and known. The rate is
/// information only, no rule reads it.</summary>
public static class MarketRules
{
    /// <summary>Records a trade of <paramref name="amount"/> units at <paramref name="price"/> coins each and drops the
    /// trades the rate no longer needs.</summary>
    public static void Record(GameSimulation sim, string resource, int amount, int price)
    {
        if (amount <= 0) return;
        var now = sim.State.Tick;
        if (!sim.State.Market.TryGetValue(resource, out var trades)) sim.State.Market[resource] = trades = [];

        // Many small clicks at one price within a game minute are one entry.
        if (trades.Count > 0 && trades[^1] is var last && last.Price == price && last.Tick / SimConstants.TicksPerMinute == now / SimConstants.TicksPerMinute)
        {
            last.Amount += amount;
            last.Tick = now;
        }
        else trades.Add(new MarketTradeState { Tick = now, Amount = amount, Price = price });

        var oldest = OldestTick(sim);
        long total = 0;
        foreach (var t in trades) total += t.Amount;
        var drop = 0;
        while (drop < trades.Count - 1 && (trades[drop].Tick < oldest || total - trades[drop].Amount >= sim.Content.Balance.MarketRateTons))
            total -= trades[drop++].Amount;
        trades.RemoveRange(0, drop);
    }

    /// <summary>The current rate, or null when the good was not traded recently.</summary>
    public static MarketRate? Rate(GameSimulation sim, string resource)
    {
        if (!sim.State.Market.TryGetValue(resource, out var trades) || trades.Count == 0) return null;
        var oldest = OldestTick(sim);
        var left = sim.Content.Balance.MarketRateTons;
        long coins = 0;
        var amount = 0;
        for (var i = trades.Count - 1; i >= 0 && left > 0 && trades[i].Tick >= oldest; i--)
        {
            var counted = Math.Min(left, trades[i].Amount);
            coins += (long)counted * trades[i].Price;
            amount += counted;
            left -= counted;
        }
        if (amount == 0) return null;
        return new MarketRate((int)((2 * coins + amount) / (2L * amount)), amount, trades[^1].Price, trades[^1].Tick);
    }

    private static long OldestTick(GameSimulation sim) =>
        sim.State.Tick - SimTime.SecondsToTicks(sim.Content.Balance.MarketRateMinutes * 60);
}
