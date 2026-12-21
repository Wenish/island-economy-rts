using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 fence trips to the Free Trader (docs/design/PirateSystem.md, "Hehlerfahrt zum Freien Händler").
/// Trading uses the player trader transfers (<see cref="MaritimeRules.TransferToTrader"/>,
/// <see cref="MaritimeRules.TransferFromTrader"/>): trader prices, real stock and max stock; coins move between the
/// trader trade and the crew treasury only, goods between nest stock, ship cargo and trader stock only.
/// <list type="bullet">
/// <item>Reserve per good: the planned build-list items (<see cref="PirateNestSystem.NextPlannedCost"/>), a full repair
/// of a pirate ship and fence.safetyStock. Surplus: nest stock plus the ship's cargo above the reserve, as far as the
/// trader takes it (up to its max stock); valued at the trader's price for it.</item>
/// <item>Selling: the ship's cargo above the reserve (counting the nest stock). Buying: what the reserve misses
/// (after the nest stock and the cargo): the planned goods with any coins; ship repair goods only while a crew ship
/// is damaged and only with coins above the planned coins; safety stock is never bought. Limited by trader stock,
/// treasury and cargo space.</item>
/// <item>Shopping trip (<see cref="ShoppingNeed"/>): also without surplus when buying completes the planned item.</item>
/// </list>
/// Goods are handled by the trader's price (highest first), then resource id.</summary>
public static class PirateFenceRules
{
    /// <summary>What the crew keeps per good (see the class summary).</summary>
    public static SortedStringMap<int> Reserve(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor)
    {
        var reserve = new SortedStringMap<int>();
        if (PlannedCost(sim, crew, nest, kontor) is { } planned)
            foreach (var g in planned.Goods) reserve[g.Resource] = reserve.GetValueOrDefault(g.Resource) + g.Amount;
        var ship = sim.Content.GetShip(sim.Content.Pirates.Wave.PirateShipId);
        foreach (var g in (ship.RepairCost ?? ship.BuildCost).Goods) reserve[g.Resource] = reserve.GetValueOrDefault(g.Resource) + g.Amount;
        foreach (var g in sim.Content.Pirates.Fence.SafetyStock) reserve[g.Resource] = reserve.GetValueOrDefault(g.Resource) + g.Amount;
        return reserve;
    }

    public static CostDefinition? PlannedCost(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor) =>
        PirateNestSystem.NextPlannedCost(sim, crew, nest, kontor);

    /// <summary>Nearest trader (Euclidean to its dock) in the ship's water component; ties go to the lower id.</summary>
    public static TraderState? NearestTrader(GameSimulation sim, ShipState ship)
    {
        var nav = WaterNavigation.For(sim);
        var here = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3);
        if (here is null) return null;
        var component = nav.ComponentOf(here.Value);
        TraderState? best = null;
        var bestSq = double.MaxValue;
        foreach (var trader in sim.State.Traders.Values)
        {
            if (sim.Content.FindTrader(trader.DefId) is null) continue;
            var dock = nav.NearestNavigable(trader.Dock, 3, component);
            if (dock is null) continue;
            var dx = trader.Dock.X + 0.5 - ship.X;
            var dy = trader.Dock.Y + 0.5 - ship.Y;
            var dSq = dx * dx + dy * dy;
            if (dSq >= bestSq) continue;
            bestSq = dSq;
            best = trader;
        }
        return best;
    }

    /// <summary>Surplus of one good: nest stock plus cargo above the reserve, as far as the trader takes it.</summary>
    private static int Sellable(SettlementState nest, ShipState ship, TraderState trader, TraderGoodDefinition good, SortedStringMap<int> reserve) =>
        good.SellPrice <= 0 ? 0 : Math.Min(MaritimeRules.TraderDemand(trader, good),
            Math.Max(0, ConstructionRules.Available(nest, good.Resource) + ship.CargoAmount(good.Resource) - reserve.GetValueOrDefault(good.Resource)));

    /// <summary>Value of the surplus of the nest stock plus the ship's cargo at the trader's prices.</summary>
    public static int SurplusValue(GameSimulation sim, SettlementState nest, ShipState ship, TraderState trader, SortedStringMap<int> reserve)
    {
        var value = 0;
        foreach (var good in Goods(sim, trader))
            value += Sellable(nest, ship, trader, good, reserve) * good.SellPrice;
        return value;
    }

    /// <summary>True if a shopping trip completes the planned build-list item: goods of it are missing (after the
    /// nest stock and cargo), the trader has some of them and the treasury pays the item's coins plus those goods.</summary>
    public static bool ShoppingNeed(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor, ShipState ship, TraderState trader)
    {
        if (PlannedCost(sim, crew, nest, kontor) is not { } planned) return false;
        var price = 0L;
        var available = false;
        foreach (var g in planned.Goods)
        {
            var missing = g.Amount - ConstructionRules.Available(nest, g.Resource) - ship.CargoAmount(g.Resource);
            if (missing <= 0) continue;
            if (MaritimeRules.TraderGood(sim, trader, g.Resource) is not { BuyPrice: > 0 } good) return false;
            if (MaritimeRules.TraderSupply(trader, good) > 0) available = true;
            price += (long)missing * good.BuyPrice;
        }
        return available && crew.Treasury >= planned.Coins + price;
    }

    /// <summary>Surplus already aboard (what a full ship could sell without loading).</summary>
    public static int SellableCargo(GameSimulation sim, SettlementState nest, ShipState ship, TraderState trader, SortedStringMap<int> reserve)
    {
        var n = 0;
        foreach (var good in Goods(sim, trader))
            n += Math.Min(ship.CargoAmount(good.Resource), Sellable(nest, ship, trader, good, reserve));
        return n;
    }

    /// <summary>Moves the surplus from the nest stock into the cargo (trader price first, as far as it fits and the
    /// trader takes it). Returns the amount loaded.</summary>
    public static int Load(GameSimulation sim, ShipState ship, SettlementState nest, TraderState trader, SortedStringMap<int> reserve)
    {
        var def = sim.Content.GetShip(ship.DefId);
        var total = 0;
        foreach (var good in Goods(sim, trader))
        {
            var res = good.Resource;
            var amount = Math.Min(ConstructionRules.Available(nest, res), Sellable(nest, ship, trader, good, reserve) - ship.CargoAmount(res));
            amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, def, res));
            if (amount <= 0) continue;
            ConstructionRules.RemoveFromInventory(nest, res, amount);
            MaritimeRules.AddCargo(ship, def, res, amount);
            total += amount;
        }
        return total;
    }

    /// <summary>Sells the cargo surplus to the trader and buys what the reserve misses (see the class summary).
    /// Returns (coins received, coins paid).</summary>
    public static (int Income, int Cost) Trade(GameSimulation sim, PirateCrewState crew, ShipState ship, TraderState trader,
        SettlementState nest, BuildingState kontor)
    {
        var def = sim.Content.GetShip(ship.DefId);
        var reserve = Reserve(sim, crew, nest, kontor);
        var income = 0;
        foreach (var good in Goods(sim, trader))
        {
            var amount = Math.Min(ship.CargoAmount(good.Resource), Sellable(nest, ship, trader, good, reserve));
            if (amount > 0) income += MaritimeRules.TransferToTrader(ship, trader, good, amount);
        }
        crew.Treasury += income;

        var planned = PlannedCost(sim, crew, nest, kontor);
        var cost = 0;
        if (planned is not null)
            foreach (var g in planned.Goods) cost += Buy(sim, crew, ship, def, trader, nest, g.Resource, g.Amount, 0);
        if (!HasDamagedShip(sim, crew)) return (income, cost);
        var keepCoins = planned?.Coins ?? 0;
        var pirateShip = sim.Content.GetShip(sim.Content.Pirates.Wave.PirateShipId);
        foreach (var g in (pirateShip.RepairCost ?? pirateShip.BuildCost).Goods)
            cost += Buy(sim, crew, ship, def, trader, nest, g.Resource, reserve.GetValueOrDefault(g.Resource), keepCoins);
        return (income, cost);
    }

    private static bool HasDamagedShip(GameSimulation sim, PirateCrewState crew)
    {
        foreach (var s in sim.State.Ships.Values)
            if (s.OwnerId == crew.Id && s.Health > 0 && sim.Content.FindShip(s.DefId) is { } d && s.Health < d.MaxHealth) return true;
        return false;
    }

    private static int Buy(GameSimulation sim, PirateCrewState crew, ShipState ship, ShipDefinition def, TraderState trader,
        SettlementState nest, string res, int target, int keepCoins)
    {
        if (MaritimeRules.TraderGood(sim, trader, res) is not { } good || good.BuyPrice <= 0) return 0;
        var missing = target - ConstructionRules.Available(nest, res) - ship.CargoAmount(res);
        var affordable = Math.Max(0, crew.Treasury - keepCoins) / good.BuyPrice;
        var amount = Math.Min(Math.Min(missing, MaritimeRules.TraderSupply(trader, good)), Math.Min(affordable, MaritimeRules.FreeCargoSpace(ship, def, res)));
        if (amount <= 0) return 0;
        var paid = MaritimeRules.TransferFromTrader(ship, def, trader, good, amount);
        crew.Treasury -= paid;
        return paid;
    }

    /// <summary>The trader's goods by its price for them (highest first), then resource id.</summary>
    private static List<TraderGoodDefinition> Goods(GameSimulation sim, TraderState trader)
    {
        var goods = new List<TraderGoodDefinition>(sim.Content.FindTrader(trader.DefId)?.Goods ?? []);
        goods.Sort(static (a, b) => a.SellPrice != b.SellPrice ? b.SellPrice.CompareTo(a.SellPrice) : string.CompareOrdinal(a.Resource, b.Resource));
        return goods;
    }
}
