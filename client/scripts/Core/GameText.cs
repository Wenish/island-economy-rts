using System.Text;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Player-facing texts for sim enums (English placeholder strings, localisation later).</summary>
public static class GameText
{
    public static string Reason(CommandRejectReason reason) => reason switch
    {
        CommandRejectReason.None => "",
        CommandRejectReason.UnknownPlayer => "Unknown player",
        CommandRejectReason.PlayerDefeated => "You have been defeated",
        CommandRejectReason.NotAuthorized => "Not allowed",
        CommandRejectReason.MatchEnded => "The match has ended",
        CommandRejectReason.InvalidArgument => "Invalid order",
        CommandRejectReason.NotFound => "Target no longer exists",
        CommandRejectReason.NotOwner => "That is not yours",
        CommandRejectReason.InsufficientResources => "Not enough goods",
        CommandRejectReason.InsufficientFunds => "Not enough coins",
        CommandRejectReason.InvalidPlacement => "Cannot build here",
        CommandRejectReason.NotInTerritory => "Outside your territory",
        CommandRejectReason.NoRoadConnection => "No road connection",
        CommandRejectReason.NotUnlocked => "Not unlocked yet",
        CommandRejectReason.CargoFull => "Cargo hold is full",
        CommandRejectReason.CargoEmpty => "Cargo hold is empty",
        CommandRejectReason.StorageFull => "Storage is full",
        CommandRejectReason.NotDocked => "Ship is not docked",
        CommandRejectReason.OutOfRange => "Too far away",
        CommandRejectReason.Unreachable => "Cannot be reached",
        CommandRejectReason.InvalidTarget => "Invalid target",
        CommandRejectReason.InvalidState => "Not possible right now",
        CommandRejectReason.LimitReached => "Limit reached",
        CommandRejectReason.MissingFertility => "Island lacks the required fertility",
        CommandRejectReason.MissingNaturalResource => "Required natural resource not in range",
        CommandRejectReason.NotCoastal => "Must be built at the coast",
        CommandRejectReason.DevOnly => "Development mode only",
        _ => reason.ToString(),
    };

    public static string TileStatus(PlacementTileStatus status) => status switch
    {
        PlacementTileStatus.Valid => "",
        PlacementTileStatus.OutOfBounds => "Outside the map",
        PlacementTileStatus.Water => "Water",
        PlacementTileStatus.UnbuildableTerrain => "Rocky ground",
        PlacementTileStatus.WrongIsland => "Spans more than one island",
        PlacementTileStatus.OccupiedByBuilding => "Occupied by a building",
        PlacementTileStatus.OccupiedByRoad => "Occupied by a road",
        PlacementTileStatus.OverlapsPlanned => "Overlaps another planned building",
        PlacementTileStatus.NotInTerritory => "Outside your territory",
        PlacementTileStatus.ForeignTerritory => "Claimed territory",
        PlacementTileStatus.ExistingRoad => "Road exists",
        PlacementTileStatus.NoRoad => "No road",
        _ => status.ToString(),
    };

    /// <summary>"Cannot build here (blocked tiles)" style message.</summary>
    public static string Rejection(CommandRejectReason reason, string? detail)
    {
        var text = Reason(reason);
        return string.IsNullOrEmpty(detail) ? text : $"{text} ({detail})";
    }

    public static string ResourceName(GameSimulation sim, string id) => sim.Content.FindResource(id)?.Name ?? id;

    /// <summary>Formats coins + goods, e.g. "500 coins, 10 Wood, 3 Tools".</summary>
    public static string Cost(GameSimulation sim, int coins, IReadOnlyList<GoodAmount> goods)
    {
        var sb = new StringBuilder();
        if (coins > 0) sb.Append(coins).Append(" coins");
        foreach (var g in goods)
        {
            if (g.Amount <= 0) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(g.Amount).Append(' ').Append(ResourceName(sim, g.Resource));
        }
        return sb.Length == 0 ? "free" : sb.ToString();
    }

    public static string Cost(GameSimulation sim, Simulation.Content.CostDefinition cost)
    {
        var sb = new StringBuilder();
        if (cost.Coins > 0) sb.Append(cost.Coins).Append(" coins");
        foreach (var g in cost.Goods)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(g.Amount).Append(' ').Append(ResourceName(sim, g.Resource));
        }
        return sb.Length == 0 ? "free" : sb.ToString();
    }
}
