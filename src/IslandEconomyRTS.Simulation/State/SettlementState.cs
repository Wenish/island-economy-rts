using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>A player's settlement on one island (founded by a Trading Post). Holds the island inventory.</summary>
public sealed class SettlementState
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public string IslandId { get; set; } = "";
    public string Name { get; set; } = "";
    public int TradingPostBuildingId { get; set; }
    public long FoundedTick { get; set; }

    /// <summary>Goods in the island inventory (resource id → amount). Never negative.</summary>
    public SortedStringMap<int> Inventory { get; set; } = new();

    /// <summary>Amounts reserved for outgoing transfers (jobs, ship loading, construction).</summary>
    public SortedStringMap<int> ReservedOut { get; set; } = new();

    /// <summary>Capacity reserved for incoming transfers.</summary>
    public SortedStringMap<int> ReservedIn { get; set; } = new();

    /// <summary>DD-034: Trading Post tier, 1-based (1 = Trading Post I). Saves before format 9 load as tier I.</summary>
    public int TradingPostTier { get; set; } = 1;

    /// <summary>Capacity per good (tier base + storage extensions). Recomputed when buildings or the tier change.</summary>
    public int Capacity { get; set; }

    /// <summary>DD-055: residences of this settlement do not upgrade while their upgrade costs goods.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BuildingMaterialLocked { get; set; }

    public int GetAmount(string resource) => Inventory.TryGetValue(resource, out var v) ? v : 0;
}
