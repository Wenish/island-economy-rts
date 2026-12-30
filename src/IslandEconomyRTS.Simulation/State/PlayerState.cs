using System.Text.Json.Serialization;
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

    /// <summary>DD-145: highest simultaneous resident count at or above each tier across all islands.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedStringMap<int>? BuildingUnlockPeaks { get; set; }

    public FinanceLedger Finance { get; set; } = new();

    public bool IsDefeated { get; set; }
    /// <summary>DD-134 military victory: the player has owned a settlement, so losing the last one defeats them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HadSettlement { get; set; }

    /// <summary>Goods produced over the whole match (1 score point each, see <see cref="Systems.ScoreRules"/>).</summary>
    public long GoodsProduced { get; set; }

    /// <summary>DD-073: settlements this player took by capturing their Trading Post (score component "Siege").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ConqueredSettlements { get; set; }
    /// <summary>DD-077: settlements conquered per previous owner (player id → count); null until the first capture.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedDictionary<int, int>? ConqueredFrom { get; set; }
    /// <summary>DD-077: triumphal arches the player may own (one per defeated opponent it conquered a settlement from).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int TriumphalArchCredits { get; set; }

    /// <summary>DD-063: ticks the monument condition (balance.monumentUnlock) has held without a break.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long MonumentProgressTicks { get; set; }
    /// <summary>DD-063: the monument is buildable (stays true once reached).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MonumentUnlocked { get; set; }
    /// <summary>DD-063: active tax tolerance grants (palace, cathedral) in grant order; expired ones are removed
    /// every population interval.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<TaxToleranceState>? TaxTolerances { get; set; }

    /// <summary>DD-069: what the player knows about each pirate crew (crew id → intel); null until the first sighting.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedDictionary<int, PirateIntelState>? PirateIntel { get; set; }

    public bool IsAi => Kind == PlayerKind.Ai;
}

/// <summary>DD-063: one decaying tax tolerance bonus of a player.</summary>
public sealed class TaxToleranceState
{
    public string TierId { get; set; } = "";
    /// <summary>Happiness points cancelled at the start; decays linearly to 0.</summary>
    public double Happiness { get; set; }
    public long StartTick { get; set; }
    public long DurationTicks { get; set; }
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
    /// <summary>DD-071: land units, castles, walls and towers.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double MilitaryUpkeep { get; set; }

    public double Income => Taxes + TradeIncome;
    public double Expenses => BuildingUpkeep + ShipUpkeep + MilitaryUpkeep + TradeExpense + Construction + ShipConstruction;
    public double Net => Income - Expenses;
    /// <summary>Recurring result without one-off construction costs (taxes + trade − upkeep).</summary>
    public double OperatingNet => Income - BuildingUpkeep - ShipUpkeep - MilitaryUpkeep - TradeExpense;
}
