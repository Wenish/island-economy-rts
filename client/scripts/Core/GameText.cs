using System.Text;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Player-facing texts for sim enums (English placeholder strings, localisation later).</summary>
public static class GameText
{
    /// <summary>Readable map name for a map id: embedded map name, "Generated Isles (...)" for generated
    /// archipelagos, otherwise the id itself. Never generates a map.</summary>
    public static string MapName(Simulation.Content.ContentDatabase content, string mapId)
    {
        if (ProceduralMaps.TryParseIslesMapId(mapId, out IslesMapSpec spec))
            return ProceduralMaps.IslesMapName(spec);
        return content.Maps.FirstOrDefault(m => m.Id == mapId)?.Name ?? mapId;
    }

    public static string Survey(GameSimulation sim, int player, IslandDefinition island, TilePos? mountain = null)
    {
        var survey = IslandSurvey.For(sim, player, island);
        if (!survey.Explored) return $"{island.Name} is uncharted. {IslandSurvey.Hint}";
        var detail = mountain is { } peak
            ? sim.Map.DepositAt(peak) switch
            {
                DepositKind.Iron => "This mountain: stone and iron ore",
                DepositKind.Gold => "This mountain: stone and gold",
                _ => "This mountain: stone only",
            }
            : "Surveyed";
        return $"{island.Name}, {detail}\nFertility: {survey.CropNames}\nIron deposits: {survey.Iron}, gold deposits: {survey.Gold}";
    }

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

    /// <summary>Tile hint; <paramref name="terrain"/> refines "unbuildable" (a lake is not rocky ground).</summary>
    public static string TileStatus(PlacementTileStatus status, TerrainType? terrain = null) => status switch
    {
        PlacementTileStatus.UnbuildableTerrain when terrain == TerrainType.Lake => "Lake",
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
        PlacementTileStatus.OccupiedByVegetation => "Something already grows here",
        PlacementTileStatus.UnsuitableTerrain => "Fields need grass",
        PlacementTileStatus.NoVegetation => "No tree or field you can clear",
        PlacementTileStatus.BeachReserved => "The steep shore is only for coastal buildings, quays, walls and towers",
        PlacementTileStatus.QuayNeedsBeach => "Quays can only be built on the shore",
        PlacementTileStatus.BridgeNeedsRiver => "Bridges can only be built across rivers",
        PlacementTileStatus.NeedsStraightRiver => "Must sit on a straight river section",
        _ => status.ToString(),
    };

    /// <summary>"Cannot build here (blocked tiles)" style message. Details that only restate the reason (e.g.
    /// "Not enough coins (not enough coins)", "Must be built at the coast (must touch the coast)") are dropped.</summary>
    public static string Rejection(CommandRejectReason reason, string? detail)
    {
        var text = Reason(reason);
        if (string.IsNullOrEmpty(detail) || IsRedundant(reason, text, detail)) return text;
        if (text.Length == 0) return Capitalize(detail);
        return $"{text} ({detail})";
    }

    private static bool IsRedundant(CommandRejectReason reason, string text, string detail)
    {
        if (string.Equals(text, detail, StringComparison.OrdinalIgnoreCase)) return true;
        if (text.Contains(detail, StringComparison.OrdinalIgnoreCase) || detail.Contains(text, StringComparison.OrdinalIgnoreCase)) return true;
        // Constant sim hints that say the same thing as the reason in other words.
        return reason switch
        {
            CommandRejectReason.InsufficientFunds => detail.Contains("coins", StringComparison.OrdinalIgnoreCase),
            CommandRejectReason.InsufficientResources => detail is "not enough goods",
            CommandRejectReason.NotCoastal => detail.Contains("coast", StringComparison.OrdinalIgnoreCase),
            CommandRejectReason.MissingFertility => detail.Contains("fertility", StringComparison.OrdinalIgnoreCase),
            CommandRejectReason.MissingNaturalResource => detail.Contains("natural resource", StringComparison.OrdinalIgnoreCase),
            CommandRejectReason.NotInTerritory => detail.Contains("territory", StringComparison.OrdinalIgnoreCase),
            CommandRejectReason.LimitReached => detail.Contains("limit", StringComparison.OrdinalIgnoreCase),
            CommandRejectReason.CargoFull or CommandRejectReason.CargoEmpty => detail.StartsWith("cargo", StringComparison.OrdinalIgnoreCase),
            CommandRejectReason.NotOwner => detail.StartsWith("not your", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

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

    /// <summary>What the ship and its owner lack to found a settlement, e.g. "The ship is missing 3 Wood and 2 Tools.
    /// You are missing 40 coins."; empty if nothing is missing (DD-109).</summary>
    public static string MissingForFounding(GameSimulation sim, Simulation.State.ShipState ship)
    {
        var cost = sim.Content.SettlementCoreBuilding.BuildCost;
        var goods = new List<string>();
        foreach (var g in cost.Goods)
            if (g.Amount - ship.CargoAmount(g.Resource) is > 0 and var lack) goods.Add($"{lack} {ResourceName(sim, g.Resource)}");
        var parts = new List<string>();
        if (goods.Count > 0) parts.Add($"The ship is missing {UI.Panels.Sel.And(goods)}.");
        if (sim.State.Players.TryGetValue(ship.OwnerId, out var owner) && owner.Treasury < cost.Coins) parts.Add($"You are missing {cost.Coins - owner.Treasury} coins.");
        return string.Join(" ", parts);
    }

    public static string Status(Simulation.State.ProductionStatus status) => status switch
    {
        Simulation.State.ProductionStatus.Idle => "Idle",
        Simulation.State.ProductionStatus.Producing => "Producing",
        Simulation.State.ProductionStatus.MissingInput => "Waiting for input goods",
        Simulation.State.ProductionStatus.OutputFull => "Output storage full",
        Simulation.State.ProductionStatus.NoRoad => "No road connection to a warehouse",
        Simulation.State.ProductionStatus.MissingFertility => "Island lacks the required fertility",
        Simulation.State.ProductionStatus.MissingResource => "Natural resource missing in range",
        Simulation.State.ProductionStatus.Disabled => "Disabled",
        Simulation.State.ProductionStatus.UnderConstruction => "Under construction",
        Simulation.State.ProductionStatus.Burning => "On fire",
        Simulation.State.ProductionStatus.Ruin => "Burned down (ruin)",
        Simulation.State.ProductionStatus.Depleted => "Ore deposit exhausted",
        Simulation.State.ProductionStatus.NoWorkers => "No workers",
        _ => status.ToString(),
    };

    /// <summary>Like the activity, but says why the ship sails (DD-155).</summary>
    public static string Activity(Simulation.State.ShipState s) =>
        s.Activity != Simulation.State.ShipActivity.Moving || s.Orders.Count == 0 ? Activity(s.Activity) : s.Orders[0].Kind switch
        {
            Simulation.State.ShipOrderKind.AttackShip or Simulation.State.ShipOrderKind.AttackBuilding or Simulation.State.ShipOrderKind.Pursue => "Attacking",
            Simulation.State.ShipOrderKind.AttackMove => "On attack move",
            Simulation.State.ShipOrderKind.Patrol => "On patrol",
            Simulation.State.ShipOrderKind.ReturnToPost => "Returning",
            _ => Activity(s.Activity),
        };

    public static string Activity(Simulation.State.ShipActivity a) => a switch
    {
        Simulation.State.ShipActivity.Idle => "Idle",
        Simulation.State.ShipActivity.Moving => "Sailing",
        Simulation.State.ShipActivity.Docking => "Docking",
        Simulation.State.ShipActivity.Docked => "Docked",
        Simulation.State.ShipActivity.WaitingForDock => "Waiting for a free berth",
        Simulation.State.ShipActivity.Loading => "Loading",
        Simulation.State.ShipActivity.Unloading => "Unloading",
        _ => a.ToString(),
    };

    public static string Warning(Simulation.State.RouteWarning w) => w switch
    {
        Simulation.State.RouteWarning.MissingGoods => "Goods missing at a loading stop",
        Simulation.State.RouteWarning.DestinationFull => "Destination storage full",
        Simulation.State.RouteWarning.Unreachable => "A stop cannot be reached",
        Simulation.State.RouteWarning.StopDemolished => "A stop no longer exists",
        Simulation.State.RouteWarning.InvalidShip => "An assigned ship is invalid",
        Simulation.State.RouteWarning.NoShips => "No ships assigned",
        Simulation.State.RouteWarning.CargoFull => "Cargo hold full",
        Simulation.State.RouteWarning.InsufficientFunds => "Not enough coins to buy",
        Simulation.State.RouteWarning.NoOffer => "The foreign settlement has no matching offer",
        Simulation.State.RouteWarning.NoBarter => "The natives could not barter (war, no demand, no credit or no stock)",
        _ => w.ToString(),
    };

    /// <summary>Missing upgrade requirements as a list of lines (empty = can upgrade).</summary>
    public static IEnumerable<string> UpgradeBlockers(Simulation.Systems.UpgradeBlockers b)
    {
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.UnderConstruction)) yield return "Still under construction";
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.MaxTier)) yield return "Highest tier reached";
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.NotEnoughResidents)) yield return "Not enough residents";
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.LowHappiness)) yield return "Happiness too low";
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.NeedsUnmet)) yield return "Needs not met";
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.MissingGoods)) yield return "Missing building goods";
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.InsufficientFunds)) yield return "Not enough coins";
        if (b.HasFlag(Simulation.Systems.UpgradeBlockers.MaterialLocked)) yield return "Building material locked";
    }

    /// <summary>Display name of a harbour (own settlement name or trader name).</summary>
    public static string HarbourName(GameSimulation sim, int id)
    {
        if (sim.State.Settlements.TryGetValue(id, out var s)) return s.Name;
        if (sim.State.Traders.TryGetValue(id, out var t)) return TraderName(sim, t);
        if (sim.State.FindNativeTribe(id) is { } tribe) return tribe.Name;
        return "(gone)";
    }

    /// <summary>Trader display name. With several traders (generated maps with a huge continent have one per
    /// sector) the name of the trader's island is appended so they stay distinguishable.</summary>
    public static string TraderName(GameSimulation sim, Simulation.State.TraderState trader)
    {
        var name = sim.Content.FindTrader(trader.DefId)?.Name ?? "Trader";
        if (sim.State.Traders.Count < 2) return name;
        foreach (var p in sim.Map.Definition.Traders)
            if (p.Dock == trader.Dock && p.IslandId is { } islandId && sim.Map.GetIsland(islandId) is { } island)
                return $"{name} ({island.Name})";
        return name;
    }
}

/// <summary>What a player knows about an island: what grows there and how many ore mountains it has. An uncharted
/// island gives away nothing but its name (DD-006).</summary>
/// <param name="Crops">Fertility name and the good whose icon stands for it.</param>
/// <param name="Towns">"Town (owner)" for every settlement of a player on the island (DD-123).</param>
public sealed record IslandSurvey(string Name, bool Explored, IReadOnlyList<(string Name, string Resource)> Crops, int Iron, int Gold, IReadOnlyList<string> Towns)
{
    /// <summary>How to chart an island.</summary>
    public static readonly string Hint = $"Sail within {ExplorationRules.SurveyRadius} tiles to survey it.";

    public string CropNames => Crops.Count == 0 ? "none" : string.Join(", ", Crops.Select(c => c.Name));

    /// <summary>Knowledge of <paramref name="player"/>. Player 0 is a spectator (DD-079), who sees every island.</summary>
    public static IslandSurvey For(GameSimulation sim, int player, IslandDefinition island)
    {
        if (player != 0 && !ExplorationRules.IsExplored(sim, player, island.Id)) return new IslandSurvey(island.Name, false, [], 0, 0, []);
        var crops = island.Fertilities.Select(id => (sim.Content.FindFertility(id)?.Name ?? id, CropResource(sim, id))).ToList();
        var gold = Simulation.Systems.Natives.NativeConflictRules.GoldRemoved(sim, island.Id) ? 0 : sim.Map.GoldDeposits(island.Id).Count;
        return new IslandSurvey(island.Name, true, crops, sim.Map.IronDeposits(island.Id).Count, gold, TownsOn(sim, island.Id));
    }

    /// <summary>"Town (owner)" for every settlement of a player on the island. Pirate nests and native villages are settlements
    /// too. They are left out: the island info must not give a hidden nest away.</summary>
    internal static IReadOnlyList<string> TownsOn(GameSimulation sim, string islandId)
    {
        var towns = new List<string>();
        foreach (var s in sim.State.Settlements.Values)
            if (s.IslandId == islandId && sim.State.Players.TryGetValue(s.OwnerId, out var owner)) towns.Add($"{s.Name} ({owner.Name})");
        return towns;
    }

    /// <summary>The good a fertility stands for (the icon of cotton is wool, of grapes alcohol).</summary>
    public static string CropResource(GameSimulation sim, string fertility) =>
        sim.Content.Crops.FirstOrDefault(c => c.Fertility == fertility)?.Resource ?? fertility;
}
