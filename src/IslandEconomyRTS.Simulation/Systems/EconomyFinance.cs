using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

public enum FinanceCategory
{
    Taxes,
    TradeIncome,
    BuildingUpkeep,
    ShipUpkeep,
    TradeExpense,
    Construction,
    ShipConstruction,
    /// <summary>DD-071: land units, castles, walls and towers (warships stay in <see cref="ShipUpkeep"/>).</summary>
    MilitaryUpkeep,
}

/// <summary>Current per-minute rates for the finance overview / top bar (projection from current state;
/// trade = last finished report window).</summary>
public readonly record struct FinanceRates(double Taxes, double BuildingUpkeep, double ShipUpkeep, double TradeIncome, double TradeExpense,
    double MilitaryUpkeep = 0)
{
    public double Net => Taxes + TradeIncome - BuildingUpkeep - ShipUpkeep - TradeExpense - MilitaryUpkeep;
}

/// <summary>Finance rules (GDD §12, scope "Finance").
/// <list type="bullet">
/// <item>Taxes: per residence residents × tier taxPerResidentPerMinute × tax rate% (per tier, SetTaxRate).</item>
/// <item>Building upkeep: completed buildings, upkeepPerMinute; idle buildings (disabled, or a shipyard with an
/// empty queue) pay idleUpkeepPerMinute instead (DD-055, fallback × balance.disabledUpkeepFraction). Buildings
/// under construction cost nothing.</item>
/// <item>Ship upkeep is charged by the maritime ShipUpkeepSystem (WP-4); here it is only projected in
/// <see cref="GetRates"/>.</item>
/// <item>Booked every balance.financeIntervalSeconds with fractional coins carried in
/// <see cref="PlayerState.CoinRemainder"/>.</item>
/// <item>Debt: the treasury may go negative (recoverable debt, no bankruptcy) but never below
/// balance.debtLimit (recurring costs beyond it are waived). Construction, upgrades and purchases require
/// treasury ≥ price, so a negative treasury blocks them.</item>
/// <item>Ledger: <see cref="FinanceLedger.CurrentWindow"/> accumulates; every balance.financeReportWindowSeconds
/// it becomes <see cref="FinanceLedger.LastWindow"/> (per-minute values for the default 60 s window).</item>
/// </list>
/// Maritime/trade code books via <see cref="Book"/> (TradeIncome, TradeExpense, ShipConstruction).</summary>
public static class FinanceRules
{
    /// <summary>Books a coin flow (<paramref name="coins"/> ≥ 0; income categories add, others subtract) into the
    /// ledger and the treasury. Fractions are carried; the treasury is clamped at the debt limit.</summary>
    public static void Book(GameSimulation sim, int playerId, FinanceCategory category, double coins)
    {
        if (coins <= 0 || !sim.State.Players.TryGetValue(playerId, out var player)) return;
        Record(player.Finance.CurrentWindow, category, coins);
        Record(player.Finance.Lifetime, category, coins);
        var signed = category is FinanceCategory.Taxes or FinanceCategory.TradeIncome ? coins : -coins;
        var total = player.CoinRemainder + signed;
        var whole = Math.Floor(total);
        player.CoinRemainder = total - whole;
        var treasury = (long)player.Treasury + (long)whole;
        var limit = sim.Content.Balance.DebtLimit;
        if (treasury < limit)
        {
            treasury = limit;
            player.CoinRemainder = 0;
        }
        player.Treasury = (int)Math.Min(int.MaxValue, treasury);
    }

    private static void Record(FinanceTotals t, FinanceCategory category, double coins)
    {
        switch (category)
        {
            case FinanceCategory.Taxes: t.Taxes += coins; break;
            case FinanceCategory.TradeIncome: t.TradeIncome += coins; break;
            case FinanceCategory.BuildingUpkeep: t.BuildingUpkeep += coins; break;
            case FinanceCategory.ShipUpkeep: t.ShipUpkeep += coins; break;
            case FinanceCategory.TradeExpense: t.TradeExpense += coins; break;
            case FinanceCategory.Construction: t.Construction += coins; break;
            case FinanceCategory.ShipConstruction: t.ShipConstruction += coins; break;
            case FinanceCategory.MilitaryUpkeep: t.MilitaryUpkeep += coins; break;
        }
    }

    /// <summary>Tax income per minute of a player at the current tax rates.</summary>
    public static double TaxesPerMinute(GameSimulation sim, int playerId)
    {
        sim.State.Players.TryGetValue(playerId, out var player);
        var defaultRate = sim.Content.Balance.TaxRate.DefaultPercent;
        var total = 0.0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Residence is null || b.Construction != ConstructionState.Completed) continue;
            var tier = sim.Content.FindTier(b.Residence.TierId);
            if (tier is null) continue;
            var rate = player is not null && player.TaxRates.TryGetValue(tier.Id, out var p) ? p : defaultRate;
            total += b.Residence.Residents * tier.TaxPerResidentPerMinute * rate / 100.0;
        }
        return total;
    }

    public static double BuildingUpkeepPerMinute(GameSimulation sim, int playerId)
    {
        var total = 0.0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Construction != ConstructionState.Completed || b.IsRuin) continue; // DD-049
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null || IsMilitaryBuilding(def)) continue;
            total += UpkeepPerMinute(sim, def, b);
        }
        return total;
    }

    /// <summary>DD-071: upkeep booked on the military line: castles, walls, gates and the player's towers.</summary>
    public static bool IsMilitaryBuilding(BuildingDefinition def) =>
        def.Category == BuildingCategory.Military || def.Defense is not null && def.FactionOnly is null && !def.IsWarehouse;

    /// <summary>DD-076: own completed intact towers (<see cref="MilitaryDefinition.TowerBuildingId"/>).</summary>
    public static int TowerCount(GameSimulation sim, int playerId)
    {
        var towerId = sim.Content.Military.TowerBuildingId;
        var n = 0;
        foreach (var b in sim.State.Buildings.Values)
            if (b.OwnerId == playerId && b.DefId == towerId && b.Construction == ConstructionState.Completed && !b.IsRuin) n++;
        return n;
    }

    /// <summary>DD-076: upkeep factor of every tower: 1 + step × (towers − free count) above the free count.</summary>
    public static double TowerUpkeepFactor(GameSimulation sim, int playerId)
    {
        var mil = sim.Content.Military;
        return 1 + mil.TowerUpkeepStepFraction * Math.Max(0, TowerCount(sim, playerId) - mil.TowerUpkeepFreeCount);
    }

    /// <summary>DD-071: military upkeep per minute: land units outside healing buildings plus military buildings
    /// (towers with the DD-076 factor).</summary>
    public static double MilitaryUpkeepPerMinute(GameSimulation sim, int playerId)
    {
        var total = 0.0;
        var towerId = sim.Content.Military.TowerBuildingId;
        var towerFactor = -1.0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null || !IsMilitaryBuilding(def)) continue;
            var upkeep = UpkeepPerMinute(sim, def, b);
            if (def.Id == towerId)
            {
                if (towerFactor < 0) towerFactor = TowerUpkeepFactor(sim, playerId);
                upkeep *= towerFactor;
            }
            total += upkeep;
        }
        foreach (var u in sim.State.Units.Values)
            if (u.OwnerId == playerId && u.HealingAtId == 0) total += sim.Content.FindUnit(u.DefId)?.UpkeepPerMinute ?? 0;
        return total;
    }

    /// <summary>DD-055: a building idles (pays only its idle upkeep) while disabled. A shipyard with an empty queue
    /// still pays full upkeep.</summary>
    public static bool IsIdle(BuildingState b) => !b.Enabled;

    /// <summary>DD-055: current upkeep of a completed building: full, or the idle upkeep (Anno "Ruhekosten",
    /// fallback upkeep × balance.disabledUpkeepFraction).</summary>
    public static double UpkeepPerMinute(GameSimulation sim, BuildingDefinition def, BuildingState b) =>
        !IsIdle(b) ? def.UpkeepPerMinute : IdleUpkeepPerMinute(sim, def);

    public static double IdleUpkeepPerMinute(GameSimulation sim, BuildingDefinition def) =>
        def.IdleUpkeepPerMinute ?? def.UpkeepPerMinute * sim.Content.Balance.DisabledUpkeepFraction;

    public static double ShipUpkeepPerMinute(GameSimulation sim, int playerId)
    {
        var total = 0.0;
        foreach (var s in sim.State.Ships.Values)
            if (s.OwnerId == playerId) total += sim.Content.FindShip(s.DefId)?.UpkeepPerMinute ?? 0;
        return total;
    }

    public static FinanceRates GetRates(GameSimulation sim, int playerId)
    {
        sim.State.Players.TryGetValue(playerId, out var player);
        var last = player?.Finance.LastWindow;
        var windowMinutes = sim.Content.Balance.FinanceReportWindowSeconds / 60.0;
        return new FinanceRates(
            TaxesPerMinute(sim, playerId),
            BuildingUpkeepPerMinute(sim, playerId),
            ShipUpkeepPerMinute(sim, playerId),
            last is null ? 0 : last.TradeIncome / windowMinutes,
            last is null ? 0 : last.TradeExpense / windowMinutes,
            MilitaryUpkeepPerMinute(sim, playerId));
    }
}

/// <summary>Pipeline step 6: finance (every balance.financeIntervalSeconds, players in ascending id).
/// Rules: <see cref="FinanceRules"/>.</summary>
public sealed class FinanceSystem : ISimulationSystem
{
    public string Name => "Finance";

    public void Update(GameSimulation sim)
    {
        var balance = sim.Content.Balance;
        var interval = SimTime.SecondsToTicks(balance.FinanceIntervalSeconds);
        if (!SimTime.IsDue(sim.State.Tick, interval)) return;
        var minutes = interval / (double)SimConstants.TicksPerMinute;
        var windowTicks = SimTime.SecondsToTicks(balance.FinanceReportWindowSeconds);

        foreach (var player in sim.State.Players.Values)
        {
            FinanceRules.Book(sim, player.Id, FinanceCategory.Taxes, FinanceRules.TaxesPerMinute(sim, player.Id) * minutes);
            FinanceRules.Book(sim, player.Id, FinanceCategory.BuildingUpkeep, FinanceRules.BuildingUpkeepPerMinute(sim, player.Id) * minutes);
            FinanceRules.Book(sim, player.Id, FinanceCategory.MilitaryUpkeep, FinanceRules.MilitaryUpkeepPerMinute(sim, player.Id) * minutes);

            var ledger = player.Finance;
            if (sim.State.Tick - ledger.WindowStartTick >= windowTicks)
            {
                ledger.LastWindow = ledger.CurrentWindow;
                ledger.CurrentWindow = new FinanceTotals();
                ledger.WindowStartTick = sim.State.Tick;
            }
        }
    }
}
