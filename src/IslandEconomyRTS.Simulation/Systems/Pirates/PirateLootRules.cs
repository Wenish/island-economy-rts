using System.Globalization;
using System.Text;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 goods transfers of pirate ships (docs/design/PirateSystem.md, "Überfall", "Weiße Flagge"). Goods
/// move exactly: whatever a ship takes leaves its source, nothing is created or lost. Order everywhere: highest trader
/// buy price first (<see cref="PirateNestRules.GoodValue"/>), then resource id.</summary>
public static class PirateLootRules
{
    /// <summary>White flag: moves the victim's cargo into the pirate's free space (valuable first) and stops the
    /// pirate firing at it. Sunk ships give nothing (they are removed with their cargo). Returns the amount taken.
    /// Player victims get PirateShipPlundered (a losing crew is told by PirateCrewClash instead).</summary>
    public static int TakeCargo(GameSimulation sim, ShipState pirate, ShipState victim)
    {
        if (pirate.AttackTargetShipId == victim.Id) pirate.AttackTargetShipId = 0;
        var pirateDef = sim.Content.FindShip(pirate.DefId);
        if (pirateDef is null || pirate.Health <= 0 || victim.Health <= 0) return 0;
        var goods = new SortedStringMap<int>();
        foreach (var slot in victim.Cargo)
            if (slot.Resource is { } res && slot.Amount > 0) goods[res] = goods.GetValueOrDefault(res) + slot.Amount;

        var taken = new List<(string Resource, int Amount)>();
        foreach (var (res, amount) in ByValue(sim.Content, goods))
        {
            var added = MaritimeRules.AddCargo(pirate, pirateDef, res, amount);
            if (added <= 0) continue;
            MaritimeRules.RemoveCargo(victim, res, added);
            taken.Add((res, added));
        }
        var total = taken.Sum(t => t.Amount);
        if (total > 0 && !SimConstants.IsPirate(victim.OwnerId))
        {
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateShipPlundered, victim.OwnerId)
            {
                EntityId = victim.Id,
                Value = pirate.OwnerId,
                Message = Summary(taken),
            });
        }
        return total;
    }

    /// <summary>Raid: takes floor(<paramref name="share"/> × available) of every good in the settlement's stock into the
    /// pirate's cargo, as far as it fits (valuable first). Returns what was taken.</summary>
    public static List<(string Resource, int Amount)> Plunder(GameSimulation sim, ShipState pirate, SettlementState settlement, double share)
    {
        var taken = new List<(string Resource, int Amount)>();
        var pirateDef = sim.Content.FindShip(pirate.DefId);
        if (pirateDef is null) return taken;
        var goods = new SortedStringMap<int>();
        foreach (var (res, _) in settlement.Inventory)
        {
            if (!MaritimeRules.IsGood(sim, res)) continue;
            var amount = (int)Math.Floor(ConstructionRules.Available(settlement, res) * share);
            if (amount > 0) goods[res] = amount;
        }
        foreach (var (res, amount) in ByValue(sim.Content, goods))
        {
            var added = MaritimeRules.AddCargo(pirate, pirateDef, res, amount);
            if (added <= 0) continue;
            ConstructionRules.RemoveFromInventory(settlement, res, added);
            taken.Add((res, added));
        }
        return taken;
    }

    /// <summary>Unloads the ship's cargo into the nest stock as far as its capacity allows; the rest stays aboard.
    /// Returns the amount unloaded.</summary>
    public static int Deliver(ShipState ship, SettlementState nest)
    {
        var goods = new SortedStringMap<int>();
        foreach (var slot in ship.Cargo)
            if (slot.Resource is { } res && slot.Amount > 0) goods[res] = goods.GetValueOrDefault(res) + slot.Amount;
        var total = 0;
        foreach (var (res, amount) in goods)
        {
            var added = ConstructionRules.AddToInventory(nest, res, amount);
            if (added <= 0) continue;
            MaritimeRules.RemoveCargo(ship, res, added);
            total += added;
        }
        return total;
    }

    /// <summary>True if part of the ship's cargo would fit into the nest stock.</summary>
    public static bool CanDeliver(ShipState ship, SettlementState nest)
    {
        foreach (var slot in ship.Cargo)
            if (slot.Resource is { } res && slot.Amount > 0 && ConstructionRules.FreeCapacity(nest, res) > 0) return true;
        return false;
    }

    private static List<(string Resource, int Amount)> ByValue(ContentDatabase content, SortedStringMap<int> goods)
    {
        var order = new List<(string Resource, int Amount, int Value)>();
        foreach (var (res, amount) in goods) order.Add((res, amount, PirateNestRules.GoodValue(content, res)));
        order.Sort(static (a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Resource, b.Resource));
        return order.ConvertAll(o => (o.Resource, o.Amount));
    }

    /// <summary>"res:amount,res:amount" in transfer order.</summary>
    public static string Summary(List<(string Resource, int Amount)> goods)
    {
        var sb = new StringBuilder();
        foreach (var (res, amount) in goods)
        {
            if (sb.Length > 0) sb.Append(',');
            sb.Append(res).Append(':').Append(amount.ToString(CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}
