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

    /// <summary>DD-061: the settlement's trade menu, at most one offer per good, in the order they were added.
    /// Saves before this field load with an empty menu.</summary>
    public List<TradeOfferState> TradeOffers { get; set; } = new();

    public int GetAmount(string resource) => Inventory.TryGetValue(resource, out var v) ? v : 0;
}

/// <summary>DD-061: direction of a trade offer, seen from the settlement. Append new values at the end.</summary>
public enum TradeOfferMode
{
    /// <summary>The settlement buys from visiting ships while its stock is below the limit.</summary>
    Buy,
    /// <summary>The settlement sells to visiting ships while its stock is above the limit.</summary>
    Sell,
}

/// <summary>DD-061: one entry of a settlement's trade menu.</summary>
public sealed class TradeOfferState
{
    public string Resource { get; set; } = "";
    public TradeOfferMode Mode { get; set; }
    /// <summary>Buy: stock the settlement buys up to. Sell: stock the settlement keeps.</summary>
    public int LimitStock { get; set; }
    /// <summary>Coins per unit.</summary>
    public int Price { get; set; }
}
