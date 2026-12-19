using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

public enum PlayerKind
{
    Human,
    Ai,
}

public sealed class PlayerState
{
    public int Id { get; set; }
    public int SlotIndex { get; set; }
    public string Name { get; set; } = "";
    public PlayerKind Kind { get; set; }
    public string Color { get; set; } = "#FFFFFF";
    public int Team { get; set; }
    public ulong? SteamId { get; set; }
    public string? AiDifficultyId { get; set; }
    public int StartPositionIndex { get; set; }

    /// <summary>Coins (global per player). May be negative down to balance.debtLimit (recoverable debt).</summary>
    public int Treasury { get; set; }

    /// <summary>Fractional coins carried between finance intervals (taxes/upkeep are per-minute rates).</summary>
    public double CoinRemainder { get; set; }

    /// <summary>Tax rate in percent per tier id.</summary>
    public SortedStringMap<int> TaxRates { get; set; } = new();

    /// <summary>First survey tick by island id, retained when the ship leaves.</summary>
    public SortedStringMap<long> ExploredIslands { get; set; } = new();

    public FinanceLedger Finance { get; set; } = new();

    public bool IsDefeated { get; set; }

    /// <summary>Goods produced over the whole match (1 score point each, see <see cref="Systems.ScoreRules"/>).</summary>
    public long GoodsProduced { get; set; }

    public bool IsAi => Kind == PlayerKind.Ai;
}

/// <summary>Coin flows per category. Current window accumulates; on window end it becomes
/// <see cref="LastWindow"/> (shown as per-minute rates in the finance overview).</summary>
public sealed class FinanceLedger
{
    public long WindowStartTick { get; set; }
    public FinanceTotals CurrentWindow { get; set; } = new();
    public FinanceTotals LastWindow { get; set; } = new();
    public FinanceTotals Lifetime { get; set; } = new();
}

public sealed class FinanceTotals
{
    public double Taxes { get; set; }
    public double TradeIncome { get; set; }
    public double BuildingUpkeep { get; set; }
    public double ShipUpkeep { get; set; }
    public double TradeExpense { get; set; }
    public double Construction { get; set; }
    public double ShipConstruction { get; set; }

    public double Income => Taxes + TradeIncome;
    public double Expenses => BuildingUpkeep + ShipUpkeep + TradeExpense + Construction + ShipConstruction;
    public double Net => Income - Expenses;
    /// <summary>Recurring result without one-off construction costs (taxes + trade − upkeep).</summary>
    public double OperatingNet => Income - BuildingUpkeep - ShipUpkeep - TradeExpense;
}
