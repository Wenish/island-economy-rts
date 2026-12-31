using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Per-tile placement result (DD-001). Tile-level rules only; footprint-level rules (coast,
/// fertility, unlocks, costs) are reported per item in <see cref="PlacementItem.Reason"/>.
/// Append new values at the end.</summary>
public enum PlacementTileStatus : byte
{
    Valid,
    OutOfBounds,
    Water,
    /// <summary>Rock or other unbuildable land.</summary>
    UnbuildableTerrain,
    /// <summary>Tile belongs to another island than the rest of the footprint, or to no island (reef).</summary>
    WrongIsland,
    OccupiedByBuilding,
    OccupiedByRoad,
    /// <summary>Overlaps an earlier item of the same batch (multi placement / road drag duplicates).</summary>
    OverlapsPlanned,
    /// <summary>Unclaimed tile (outside every territory).</summary>
    NotInTerritory,
    /// <summary>Claimed by another settlement (another player, or any claim when founding).</summary>
    ForeignTerritory,
    /// <summary>Road placement only: an own road already exists (valid, skipped, no cost).</summary>
    ExistingRoad,
    /// <summary>Road removal only: no own road on this tile.</summary>
    NoRoad,
    /// <summary>Planting only: a tree (natural or planted) or field already grows here.</summary>
    OccupiedByVegetation,
    /// <summary>Planting only: terrain does not suit the plant (fields need grass).</summary>
    UnsuitableTerrain,
    /// <summary>Vegetation clearing only: no own planted tree or field on this tile.</summary>
    NoVegetation,
    /// <summary>DD-015: beach is reserved for coastal buildings and Kai tiles (normal buildings and roads rejected).</summary>
    BeachReserved,
    /// <summary>DD-015: a Kai (quay) tile must be on beach.</summary>
    QuayNeedsBeach,
    /// <summary>DD-016: a bridge tile must be on a river.</summary>
    BridgeNeedsRiver,
    /// <summary>Water mill river row must sit on a straight river section (no curves).</summary>
    NeedsStraightRiver,
}

public readonly record struct PlacementTile(TilePos Pos, PlacementTileStatus Status, int ItemIndex)
{
    public bool IsValid => Status is PlacementTileStatus.Valid or PlacementTileStatus.ExistingRoad;
}

/// <summary>One placement item: a building footprint or a single road tile. Tiles of item i are
/// <c>Tiles[FirstTile .. FirstTile + TileCount)</c>.</summary>
public readonly record struct PlacementItem(TilePos Origin, int Rotation, CommandRejectReason Reason, int SettlementId, int FirstTile, int TileCount)
{
    public bool IsValid => Reason == CommandRejectReason.None;
}

/// <summary>Goods amount charged from (or refunded to) a settlement inventory or ship cargo (SettlementId 0).</summary>
public readonly record struct GoodAmount(int SettlementId, string Resource, int Amount);

/// <summary>Reusable result of a placement query. Create one per tool and pass it to every
/// <see cref="PlacementCheck"/> call; lists are cleared and refilled without reallocating.</summary>
public sealed class PlacementPreview
{
    public List<PlacementTile> Tiles { get; } = new(64);
    public List<PlacementItem> Items { get; } = new(16);

    /// <summary>Cost of all valid items (what executing the command would charge).</summary>
    public int TotalCoins { get; internal set; }
    public List<GoodAmount> TotalGoods { get; } = new(4);

    /// <summary>Cost if every item were placed (display, e.g. for an unaffordable drag).</summary>
    public int RequestedCoins { get; internal set; }
    public List<GoodAmount> RequestedGoods { get; } = new(4);

    /// <summary>Reason of the first invalid item (None if all valid). Detail is a constant hint or null.</summary>
    public CommandRejectReason PrimaryReason { get; internal set; }
    public string? Detail { get; internal set; }

    public int ValidCount { get; internal set; }
    public bool AllValid => Items.Count > 0 && ValidCount == Items.Count;
    public bool AnyValid => ValidCount > 0;

    /// <summary>Road placement: number of new road tiles (excludes existing own roads).</summary>
    public int NewTileCount { get; internal set; }
    /// <summary>DD-093: of <see cref="NewTileCount"/>, those that become a bridge.</summary>
    public int NewBridgeCount { get; internal set; }

    /// <summary>Building checks: true if the (first) footprint would be road-connected right away.</summary>
    public bool WouldBeConnected { get; internal set; }

    /// <summary>Natural resource tiles in range for the (first) footprint (-1 = building needs none).</summary>
    public int NaturalResourceTiles { get; internal set; }
    /// <summary>Effective natural resource tiles after sharing with neighbouring buildings.</summary>
    public double UsableResourceTiles { get; internal set; }
    /// <summary>DD-011 forester/crop farm: trees or fields of its crop in range, grown or growing (-1 = no harvest).</summary>
    public int HarvestTiles { get; internal set; }
    /// <summary>DD-011: of <see cref="HarvestTiles"/>, those grown/ripe right now.</summary>
    public int HarvestReadyTiles { get; internal set; }

    internal readonly HashSet<int> Claimed = [];

    public void Clear()
    {
        Tiles.Clear();
        Items.Clear();
        TotalGoods.Clear();
        RequestedGoods.Clear();
        Claimed.Clear();
        TotalCoins = 0;
        RequestedCoins = 0;
        PrimaryReason = CommandRejectReason.None;
        Detail = null;
        ValidCount = 0;
        NewTileCount = 0;
        NewBridgeCount = 0;
        WouldBeConnected = false;
        NaturalResourceTiles = -1;
        UsableResourceTiles = -1;
        HarvestTiles = -1;
        HarvestReadyTiles = -1;
    }

    internal static void AddGood(List<GoodAmount> list, int settlementId, string resource, int amount)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].SettlementId != settlementId || !string.Equals(list[i].Resource, resource, StringComparison.Ordinal)) continue;
            list[i] = list[i] with { Amount = list[i].Amount + amount };
            return;
        }
        list.Add(new GoodAmount(settlementId, resource, amount));
    }

    internal static int GetGood(List<GoodAmount> list, int settlementId, string resource)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i].SettlementId == settlementId && string.Equals(list[i].Resource, resource, StringComparison.Ordinal))
                return list[i].Amount;
        return 0;
    }

    internal void Fail(int itemIndex, CommandRejectReason reason, string? detail)
    {
        var item = Items[itemIndex];
        Items[itemIndex] = item with { Reason = reason };
        if (PrimaryReason == CommandRejectReason.None)
        {
            PrimaryReason = reason;
            Detail = detail;
        }
    }
}

/// <summary>Placement rules shared by the client preview (called every frame) and the commands. Never
/// mutates state; allocation-free apart from growing the reusable <see cref="PlacementPreview"/>.</summary>
public static class PlacementCheck
{
    /// <summary>Max items per batch / road tiles per command.</summary>
    public const int MaxItems = GridShapes.MaxDragTiles;

    /// <summary>Single building footprint (see <see cref="CheckBuildings"/>).</summary>
    public static bool CheckBuilding(GameSimulation sim, int playerId, string buildingId, TilePos origin, int rotation, PlacementPreview result)
    {
        result.Clear();
        var def = sim.Content.FindBuilding(buildingId);
        if (!CheckDefinition(def, result)) return false;
        AddBuildingItem(sim, playerId, def!, origin, rotation, result);
        return result.AllValid;
    }

    /// <summary>Several footprints of the same building (rectangle drag), validated in order: later items
    /// see earlier ones as occupied (<see cref="PlacementTileStatus.OverlapsPlanned"/>) and costs
    /// accumulate. Returns true if at least one item is valid (partial success).</summary>
    public static bool CheckBuildings(GameSimulation sim, int playerId, string buildingId, IReadOnlyList<TilePos> origins, int rotation, PlacementPreview result)
    {
        result.Clear();
        var def = sim.Content.FindBuilding(buildingId);
        if (!CheckDefinition(def, result)) return false;
        var n = Math.Min(origins.Count, MaxItems);
        for (var i = 0; i < n; i++) AddBuildingItem(sim, playerId, def!, origins[i], rotation, result);
        if (origins.Count == 0) { result.PrimaryReason = CommandRejectReason.InvalidArgument; result.Detail = "no items"; }
        return result.AnyValid;
    }

    private static bool CheckDefinition(BuildingDefinition? def, PlacementPreview result)
    {
        if (def is null) { result.PrimaryReason = CommandRejectReason.NotFound; result.Detail = "unknown building"; return false; }
        if (def.FactionOnly is not null) { result.PrimaryReason = CommandRejectReason.InvalidTarget; result.Detail = "faction building"; return false; }
        if (!def.Placeable) { result.PrimaryReason = CommandRejectReason.InvalidTarget; result.Detail = "building cannot be placed directly"; return false; }
        return true;
    }

    /// <summary>DD-069: a pirate nest building (factionOnly, never placeable by players or the AI) for the crew
    /// <paramref name="ownerId"/>: the player tile, territory and resource rules without unlocks, paid from
    /// <paramref name="coins"/> (crew treasury) and the nest stock. DD-083: native villages use it too;
    /// <paramref name="free"/> skips the cost check (the start village is an endowment).</summary>
    internal static bool CheckFactionBuilding(GameSimulation sim, int ownerId, BuildingDefinition def, TilePos origin, int rotation,
        PlacementPreview result, int coins, bool free = false)
    {
        result.Clear();
        AddBuildingItem(sim, ownerId, def, origin, rotation, result, coins, free);
        return result.AllValid;
    }

    private static void AddBuildingItem(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin, int rotation, PlacementPreview result,
        int? factionCoins = null, bool free = false)
    {
        var map = sim.Map;
        var grid = sim.Grid;
        var rot = Footprint.NormalizeRotation(rotation);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rot);
        var itemIndex = result.Items.Count;
        var firstTile = result.Tiles.Count;
        var island = map.GetIslandIndex(origin);
        var settlementId = 0;
        var tileReason = CommandRejectReason.None;
        var coastal = false;
        var beach = false;
        var needsRiver = false;
        var first = itemIndex == 0;
        var ironMine = def.Mining is not null;
        // DD-106: a Marketplace may reach over the border onto unclaimed land.
        var allowUnclaimed = def.MinTerritoryTiles > 0 && OwnTerritoryTiles(sim, playerId, origin, w, h) >= def.MinTerritoryTiles;

        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = new TilePos(origin.X + x, origin.Y + y);
            var riverRow = def.RequiresRiver && Footprint.IsFrontRow(origin, def.Footprint.Width, def.Footprint.Height, rot, p);
            var status = riverRow
                ? TileStatusForRiverRow(sim, playerId, p, island, rot, allowUnclaimed, result, ref settlementId)
                : TileStatusForBuilding(sim, playerId, p, island, def.IsMountainSite, def.RequiresCoast || def.BeachAllowed, allowUnclaimed,
                    def.Gate && Footprint.IsPassage(origin, def.Footprint.Width, def.Footprint.Height, rot, p), result, ref settlementId);
            result.Tiles.Add(new PlacementTile(p, status, itemIndex));
            if (status is PlacementTileStatus.NotInTerritory or PlacementTileStatus.ForeignTerritory)
            {
                // Blocked tiles take precedence over territory as the primary reason.
                if (tileReason == CommandRejectReason.None) tileReason = CommandRejectReason.NotInTerritory;
            }
            else if (status != PlacementTileStatus.Valid)
            {
                tileReason = CommandRejectReason.InvalidPlacement;
                if (status == PlacementTileStatus.BeachReserved) beach = true;
                if (status == PlacementTileStatus.NeedsStraightRiver) needsRiver = true;
            }
            else if (map.IsCoastal(p))
            {
                coastal = true;
            }
        }
        result.Items.Add(new PlacementItem(origin, rot, CommandRejectReason.None, settlementId, firstTile, w * h));

        // Cost for display (requested) regardless of validity.
        result.RequestedCoins += def.BuildCost.Coins;
        foreach (var g in def.BuildCost.Goods) PlacementPreview.AddGood(result.RequestedGoods, settlementId, g.Resource, g.Amount);

        if (first && settlementId != 0)
        {
            result.WouldBeConnected = ironMine
                ? grid.IsMineConnected(origin, def, rot, playerId)
                : grid.IsFootprintConnected(origin, def.Footprint.Width, def.Footprint.Height, rot, playerId);
        }

        if (tileReason != CommandRejectReason.None)
        {
            result.Fail(itemIndex, tileReason, tileReason == CommandRejectReason.NotInTerritory ? "outside own territory"
                : beach ? "beach is reserved for coastal buildings, walls and towers"
                : needsRiver ? "must sit half on a straight river"
                : "blocked tiles");
            return;
        }

        if (def.RequiresCoast && !coastal) { result.Fail(itemIndex, CommandRejectReason.NotCoastal, "must touch the coast"); return; }
        if (def.RequiresLandAccess && !HasLandAccess(sim, playerId, origin, w, h))
        {
            result.Fail(itemIndex, CommandRejectReason.InvalidPlacement, "needs normal land next to it for a road");
            return;
        }

        if ((def.RequiredFertility is not null || def.Mining is not null) &&
            !ExplorationRules.IsExplored(sim, playerId, map.Definition.Islands[island].Id))
        {
            result.Fail(itemIndex, def.RequiredFertility is null ? CommandRejectReason.MissingNaturalResource :
                CommandRejectReason.MissingFertility, "survey this island first");
            return;
        }
        if (ironMine && MiningRules.FindTarget(sim, playerId, def, origin, rot) is null)
        {
            result.Fail(itemIndex, CommandRejectReason.MissingNaturalResource,
                def.Mining!.Deposit == DepositKind.Gold ? "must be on gold-bearing rock" : "must be on iron-bearing rock");
            return;
        }
        if (def.Mining is { } mining && MineRules.MountainAt(sim, origin) is { } mountain)
        {
            if (mining.Finite && MineRules.Remaining(sim, mountain) <= 0)
            {
                result.Fail(itemIndex, CommandRejectReason.MissingNaturalResource, "the mountain's ore is exhausted");
                return;
            }
            if (mining.MaxPerMountain > 0)
            {
                var mines = MineRules.CountMines(sim, mountain, mining.Deposit);
                for (var i = 0; i < itemIndex; i++)
                    if (result.Items[i].IsValid && MineRules.MountainAt(sim, result.Items[i].Origin)?.Key == mountain.Key) mines++;
                if (mines >= mining.MaxPerMountain)
                {
                    result.Fail(itemIndex, CommandRejectReason.LimitReached, $"at most {mining.MaxPerMountain} mines per mountain");
                    return;
                }
            }
        }

        if (def.IsMountainSite && !MiningRules.IsEntranceValid(sim, playerId, def, origin, rot))
        {
            var outside = false;
            foreach (var entrance in MiningRules.Entrances(origin, def, rot))
                if (map.IsBuildable(entrance) && grid.TerritoryAt(entrance) != settlementId) { outside = true; break; }
            result.Fail(itemIndex, outside ? CommandRejectReason.NotInTerritory : CommandRejectReason.InvalidPlacement,
                outside ? "entrance outside own territory" : "entrance must face open land or an own road");
            return;
        }

        if (def.RequiredFertility is not null && !map.IslandHasFertility(origin, def.RequiredFertility))
        {
            result.Fail(itemIndex, CommandRejectReason.MissingFertility, "island lacks the required fertility");
            return;
        }

        if (def.NaturalResource is { } nr)
        {
            var nrDef = sim.Content.FindNaturalResource(nr.Resource);
            var count = nrDef is null ? 0 : grid.CountNaturalResource(nrDef, origin, w, h, nr.Radius);
            if (first)
            {
                result.NaturalResourceTiles = count;
                result.UsableResourceTiles = nrDef is null ? 0 : grid.CountUsableResource(nrDef, origin, w, h, nr.Radius);
            }
            if (count <= 0) { result.Fail(itemIndex, CommandRejectReason.MissingNaturalResource, "no natural resource in range"); return; }
        }

        // DD-011: harvest buildings may stand without plants (the player plants trees/fields afterwards).
        if (def.Harvest is not null && first)
        {
            result.HarvestTiles = HarvestRules.CountTargets(sim, playerId, def, origin, rot, readyOnly: false);
            result.HarvestReadyTiles = HarvestRules.CountTargets(sim, playerId, def, origin, rot, readyOnly: true);
        }

        if (factionCoins is null && !ConstructionRules.IsUnlocked(sim, playerId, def))
        {
            result.Fail(itemIndex, CommandRejectReason.NotUnlocked,
                def.RequiresMonumentUnlock && !MonumentRules.IsMonumentUnlocked(sim, playerId) ? "needs happy citizens for longer" : "not enough residents");
            return;
        }

        if (def.MaxPerPlayer > 0)
        {
            var existing = MonumentRules.CountForPlayer(sim, playerId, def.Id);
            for (var i = 0; i < itemIndex; i++)
                if (result.Items[i].IsValid) existing++;
            if (existing >= def.MaxPerPlayer) { result.Fail(itemIndex, CommandRejectReason.LimitReached, "limit per player reached"); return; }
        }

        if (def.RequiresTriumphCredit)
        {
            var credits = sim.State.Players.TryGetValue(playerId, out var owner) ? owner.TriumphalArchCredits : 0;
            var existing = MonumentRules.CountForPlayer(sim, playerId, def.Id);
            for (var i = 0; i < itemIndex; i++)
                if (result.Items[i].IsValid) existing++;
            if (existing >= credits)
            {
                result.Fail(itemIndex, credits == 0 ? CommandRejectReason.NotUnlocked : CommandRejectReason.LimitReached,
                    $"defeat an opponent to unlock ({existing}/{credits})");
                return;
            }
        }

        if (def.MaxPerSettlement > 0)
        {
            var existing = ConstructionRules.CountBuildings(sim, settlementId, def.Id);
            for (var i = 0; i < itemIndex; i++)
                if (result.Items[i].IsValid && result.Items[i].SettlementId == settlementId) existing++;
            if (existing >= def.MaxPerSettlement) { result.Fail(itemIndex, CommandRejectReason.LimitReached, "limit per settlement reached"); return; }
        }

        if (!free && !CanAffordAdditional(sim, playerId, settlementId, def.BuildCost, result, out var costReason, factionCoins))
        {
            result.Fail(itemIndex, costReason, costReason == CommandRejectReason.InsufficientFunds ? "not enough coins" : "not enough goods");
            return;
        }

        // Valid: commit to totals and claim tiles for later items.
        result.ValidCount++;
        result.TotalCoins += def.BuildCost.Coins;
        foreach (var g in def.BuildCost.Goods) PlacementPreview.AddGood(result.TotalGoods, settlementId, g.Resource, g.Amount);
        for (var i = firstTile; i < firstTile + w * h; i++) result.Claimed.Add(map.Index(result.Tiles[i].Pos));
    }

    private static PlacementTileStatus TileStatusForRiverRow(GameSimulation sim, int playerId, TilePos p, int island, int rotation, bool allowUnclaimed, PlacementPreview result, ref int settlementId)
    {
        var map = sim.Map;
        if (!map.InBounds(p)) return PlacementTileStatus.OutOfBounds;
        var idx = map.Index(p);
        if (!IsStraightRiverTile(map, p, rotation)) return PlacementTileStatus.NeedsStraightRiver;
        if (island < 0 || map.GetIslandIndex(idx) != island) return PlacementTileStatus.WrongIsland;
        if (sim.Grid.BuildingAt(idx) != 0 || MiningRules.IsReservedEntrance(sim, p))
            return PlacementTileStatus.OccupiedByBuilding;
        if (sim.Grid.HasRoad(idx)) return PlacementTileStatus.OccupiedByRoad;
        if (result.Claimed.Contains(idx)) return PlacementTileStatus.OverlapsPlanned;
        return TerritoryStatus(sim, playerId, idx, ref settlementId, allowUnclaimed);
    }

    private static PlacementTileStatus TileStatusForBuilding(GameSimulation sim, int playerId, TilePos p, int island, bool mountainSite, bool coastAllowed, bool allowUnclaimed,
        bool passage, PlacementPreview result, ref int settlementId)
    {
        var map = sim.Map;
        if (!map.InBounds(p)) return PlacementTileStatus.OutOfBounds;
        var idx = map.Index(p);
        var terrain = map.GetTerrain(idx);
        if (TerrainInfo.IsWater(terrain)) return PlacementTileStatus.Water;
        if (mountainSite ? terrain != TerrainType.Rock : !TerrainInfo.IsBuildable(terrain))
            return PlacementTileStatus.UnbuildableTerrain;
        if (island < 0 || map.GetIslandIndex(idx) != island) return PlacementTileStatus.WrongIsland;
        // DD-015: beach only for coastal buildings (trading post, fisherman, shipyard), DD-158: and for walls, gates and towers.
        if (terrain == TerrainType.Beach && !coastAllowed) return PlacementTileStatus.BeachReserved;
        if (sim.Grid.BuildingAt(idx) != 0 || MiningRules.IsReservedEntrance(sim, p))
            return PlacementTileStatus.OccupiedByBuilding;
        // DD-161: a gate stands over an own road, which stays below it.
        if (sim.Grid.HasRoad(idx) && !(passage && sim.Grid.RoadOwner(p) == playerId)) return PlacementTileStatus.OccupiedByRoad;
        if (result.Claimed.Contains(idx)) return PlacementTileStatus.OverlapsPlanned;
        return TerritoryStatus(sim, playerId, idx, ref settlementId, allowUnclaimed);
    }

    private static int OwnTerritoryTiles(GameSimulation sim, int playerId, TilePos origin, int w, int h)
    {
        var n = 0;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            if (sim.Grid.TerritoryOwnerAt(new TilePos(origin.X + x, origin.Y + y)) == playerId) n++;
        return n;
    }

    private static PlacementTileStatus TerritoryStatus(GameSimulation sim, int playerId, int idx, ref int settlementId, bool allowUnclaimed = false)
    {
        var owner = sim.State.TerritorySettlement[idx];
        if (owner == 0) return allowUnclaimed ? PlacementTileStatus.Valid : PlacementTileStatus.NotInTerritory;
        if (!sim.State.Settlements.TryGetValue(owner, out var s) || s.OwnerId != playerId) return PlacementTileStatus.ForeignTerritory;
        if (settlementId == 0) settlementId = owner;
        else if (settlementId != owner) return PlacementTileStatus.ForeignTerritory;
        return PlacementTileStatus.Valid;
    }

    /// <summary>True if the player can pay <paramref name="cost"/> on top of the preview's current totals.</summary>
    private static bool CanAffordAdditional(GameSimulation sim, int playerId, int settlementId, CostDefinition cost, PlacementPreview result,
        out CommandRejectReason reason, int? factionCoins = null)
    {
        reason = CommandRejectReason.None;
        var treasury = factionCoins ?? sim.State.Players[playerId].Treasury;
        if (treasury < result.TotalCoins + cost.Coins) { reason = CommandRejectReason.InsufficientFunds; return false; }
        if (cost.Goods.Count == 0) return true;
        if (!sim.State.Settlements.TryGetValue(settlementId, out var s)) { reason = CommandRejectReason.InsufficientResources; return false; }
        foreach (var g in cost.Goods)
        {
            var already = PlacementPreview.GetGood(result.TotalGoods, settlementId, g.Resource);
            if (ConstructionRules.Available(s, g.Resource) < already + g.Amount) { reason = CommandRejectReason.InsufficientResources; return false; }
        }
        return true;
    }

    // ---- roads ----

    /// <summary>Road tiles (single tile, L drag, any list). Each tile is one item: own existing roads are
    /// valid with zero cost (<see cref="PlacementTileStatus.ExistingRoad"/>); duplicates are
    /// <see cref="PlacementTileStatus.OverlapsPlanned"/>; tiles beyond what the player can afford fail with
    /// InsufficientFunds/Resources. DD-058: a paved road or plaza on an own land road of another kind is a new
    /// (paid) tile that replaces it. DD-093: river tiles become the bridge of <paramref name="kind"/>
    /// (<see cref="RoadTypes.KindOn"/>) at the bridge's cost; the unlock is that of the drawn kind. Returns true if at least one new road tile is placeable.</summary>
    public static bool CheckRoads(GameSimulation sim, int playerId, IReadOnlyList<TilePos> tiles, PlacementPreview result,
        RoadKind kind = RoadKind.Road)
    {
        result.Clear();
        var unlocked = RoadTypes.IsUnlocked(sim, playerId, kind);
        var map = sim.Map;
        var n = Math.Min(tiles.Count, MaxItems);
        if (n == 0) { result.PrimaryReason = CommandRejectReason.InvalidArgument; result.Detail = "no tiles"; return false; }
        for (var i = 0; i < n; i++)
        {
            var p = tiles[i];
            var settlementId = 0;
            var tileKind = map.InBounds(p) ? RoadTypes.KindOn(map.GetTerrain(p), kind) : kind;
            var cost = RoadCost(sim.Content, tileKind);
            var status = RoadTileStatus(sim, playerId, p, tileKind, result, ref settlementId);
            result.Tiles.Add(new PlacementTile(p, status, i));
            result.Items.Add(new PlacementItem(p, 0, CommandRejectReason.None, settlementId, i, 1));
            if (status == PlacementTileStatus.ExistingRoad) { result.ValidCount++; continue; }
            if (status != PlacementTileStatus.Valid)
            {
                var reason = status is PlacementTileStatus.NotInTerritory or PlacementTileStatus.ForeignTerritory
                    ? CommandRejectReason.NotInTerritory : CommandRejectReason.InvalidPlacement;
                result.Fail(i, reason, reason == CommandRejectReason.NotInTerritory ? "outside own territory" : status switch
                {
                    PlacementTileStatus.BeachReserved => "beach needs a quay",
                    PlacementTileStatus.QuayNeedsBeach => "quay must be on beach",
                    PlacementTileStatus.BridgeNeedsRiver => "bridge must be on a river",
                    _ => "blocked tile",
                });
                continue;
            }
            result.RequestedCoins += cost.Coins;
            foreach (var g in cost.Goods) PlacementPreview.AddGood(result.RequestedGoods, settlementId, g.Resource, g.Amount);
            if (!unlocked)
            {
                result.Fail(i, CommandRejectReason.NotUnlocked, "not enough residents");
                continue;
            }
            if (!CanAffordAdditional(sim, playerId, settlementId, cost, result, out var costReason))
            {
                result.Fail(i, costReason, costReason == CommandRejectReason.InsufficientFunds ? "not enough coins" : "not enough goods");
                continue;
            }
            result.ValidCount++;
            result.NewTileCount++;
            if (RoadTypes.IsBridge(tileKind)) result.NewBridgeCount++;
            result.TotalCoins += cost.Coins;
            foreach (var g in cost.Goods) PlacementPreview.AddGood(result.TotalGoods, settlementId, g.Resource, g.Amount);
            result.Claimed.Add(map.Index(p));
        }
        return result.NewTileCount > 0;
    }

    /// <summary>Cost of one new tile of <paramref name="kind"/> (balance.roadCost / quayCost / bridgeCost / stoneBridgeCost,
    /// DD-015, DD-016, DD-093).</summary>
    public static CostDefinition RoadCost(ContentDatabase content, RoadKind kind) => kind switch
    {
        RoadKind.Quay => content.Balance.QuayCost,
        RoadKind.Bridge => content.Balance.BridgeCost,
        RoadKind.PavedBridge or RoadKind.PlazaBridge => content.Balance.StoneBridgeCost,
        _ => RoadTypes.Definition(content.Balance, kind)?.Cost ?? content.Balance.RoadCost,
    };

    /// <summary>Status of one road tile; <paramref name="kind"/> is already the kind for its terrain.</summary>
    private static PlacementTileStatus RoadTileStatus(GameSimulation sim, int playerId, TilePos p, RoadKind kind, PlacementPreview result, ref int settlementId)
    {
        var map = sim.Map;
        if (!map.InBounds(p)) return PlacementTileStatus.OutOfBounds;
        var idx = map.Index(p);
        var terrain = map.GetTerrain(idx);
        if (TerrainInfo.IsWater(terrain)) return PlacementTileStatus.Water;
        // DD-016: bridges only on rivers (checked before the buildable rule). Roads on rivers are bridges (DD-093).
        var river = TerrainInfo.IsRiver(terrain);
        if (!river && RoadTypes.IsBridge(kind) && !sim.Grid.HasRoad(idx))
            return TerrainInfo.IsBuildable(terrain) ? PlacementTileStatus.BridgeNeedsRiver : PlacementTileStatus.UnbuildableTerrain;
        if (!river && !TerrainInfo.IsBuildable(terrain)) return PlacementTileStatus.UnbuildableTerrain;
        if (map.GetIslandIndex(idx) < 0) return PlacementTileStatus.WrongIsland;
        // DD-161: roads run through own gates.
        if (sim.Grid.BuildingAt(idx) != 0 && sim.Grid.PassageGate(idx)?.OwnerId != playerId) return PlacementTileStatus.OccupiedByBuilding;
        if (result.Claimed.Contains(idx)) return PlacementTileStatus.OverlapsPlanned;
        if (sim.Grid.HasRoad(idx))
        {
            if (sim.Grid.RoadOwner(p) != playerId) return PlacementTileStatus.OccupiedByRoad;
            // DD-058: a paved road or plaza replaces another land road of the player (paying its full cost).
            // DD-093: their stone bridges replace other bridges the same way.
            if (RoadTypes.IsFast(kind) && sim.State.Roads.TryGetValue(idx, out var existing)
                && existing.Kind != kind && (RoadTypes.IsLand(kind) ? RoadTypes.IsLand(existing.Kind) : RoadTypes.IsBridge(existing.Kind) && river))
                return TerritoryStatus(sim, playerId, idx, ref settlementId);
            result.Claimed.Add(idx);
            settlementId = sim.State.TerritorySettlement[idx];
            return PlacementTileStatus.ExistingRoad;
        }
        // DD-015: normal roads stay off the beach; Kai tiles only on beach.
        if (RoadTypes.IsLand(kind) && terrain == TerrainType.Beach) return PlacementTileStatus.BeachReserved;
        if (kind == RoadKind.Quay && terrain != TerrainType.Beach) return PlacementTileStatus.QuayNeedsBeach;
        return TerritoryStatus(sim, playerId, idx, ref settlementId);
    }

    /// <summary>Road removal preview: own road tiles are valid, everything else is <see cref="PlacementTileStatus.NoRoad"/>.
    /// Returns true if at least one own road would be removed.</summary>
    public static bool CheckRemoveRoads(GameSimulation sim, int playerId, IReadOnlyList<TilePos> tiles, PlacementPreview result)
    {
        result.Clear();
        var n = Math.Min(tiles.Count, MaxItems);
        if (n == 0) { result.PrimaryReason = CommandRejectReason.InvalidArgument; result.Detail = "no tiles"; return false; }
        for (var i = 0; i < n; i++)
        {
            var p = tiles[i];
            var own = sim.Map.InBounds(p) && sim.Grid.RoadOwner(p) == playerId && !result.Claimed.Contains(sim.Map.Index(p));
            result.Tiles.Add(new PlacementTile(p, own ? PlacementTileStatus.Valid : PlacementTileStatus.NoRoad, i));
            result.Items.Add(new PlacementItem(p, 0, CommandRejectReason.None, own ? sim.Grid.TerritoryAt(p) : 0, i, 1));
            if (!own) { result.Fail(i, CommandRejectReason.NotFound, "no own road"); continue; }
            result.Claimed.Add(sim.Map.Index(p));
            result.ValidCount++;
        }
        return result.ValidCount > 0;
    }

    // ---- vegetation (DD-011) ----

    /// <summary>Cost of planting one tree (<paramref name="crop"/> null) or one field of <paramref name="crop"/>.</summary>
    public static CostDefinition PlantCost(ContentDatabase content, string? crop) =>
        crop is null ? content.Balance.TreePlantCost : content.FindCrop(crop)?.PlantCost ?? CostDefinition.Free;

    /// <summary>Planting trees (<paramref name="crop"/> null) or crop fields, one item per tile (like
    /// <see cref="CheckRoads"/>). A tile must be own territory, buildable land of an island, without building,
    /// road or vegetation (standing natural forest counts as vegetation). Trees grow on grass and cleared forest,
    /// never on beach (DD-020, beach is reserved for the coast like in DD-015); fields only on grass of a surveyed island with the crop's fertility and
    /// once the building that harvests them is unlocked (DD-121). Unaffordable tiles fail with
    /// InsufficientFunds/Resources. Returns true if at least one tile can be planted.</summary>
    public static bool CheckPlanting(GameSimulation sim, int playerId, IReadOnlyList<TilePos> tiles, string? crop, PlacementPreview result)
    {
        result.Clear();
        var n = Math.Min(tiles.Count, MaxItems);
        if (n == 0) { result.PrimaryReason = CommandRejectReason.InvalidArgument; result.Detail = "no tiles"; return false; }
        CropDefinition? cropDef = null;
        if (crop is not null && (cropDef = sim.Content.FindCrop(crop)) is null)
        {
            result.PrimaryReason = CommandRejectReason.NotFound;
            result.Detail = "unknown crop";
            return false;
        }
        var cost = PlantCost(sim.Content, crop);
        var unlocked = crop is null || ConstructionRules.IsCropUnlocked(sim, playerId, crop);
        var map = sim.Map;
        for (var i = 0; i < n; i++)
        {
            var p = tiles[i];
            var settlementId = 0;
            var status = PlantTileStatus(sim, playerId, p, cropDef is not null, result, ref settlementId);
            result.Tiles.Add(new PlacementTile(p, status, i));
            result.Items.Add(new PlacementItem(p, 0, CommandRejectReason.None, settlementId, i, 1));
            if (status != PlacementTileStatus.Valid)
            {
                var reason = status is PlacementTileStatus.NotInTerritory or PlacementTileStatus.ForeignTerritory
                    ? CommandRejectReason.NotInTerritory : CommandRejectReason.InvalidPlacement;
                result.Fail(i, reason, status switch
                {
                    PlacementTileStatus.NotInTerritory or PlacementTileStatus.ForeignTerritory => "outside own territory",
                    PlacementTileStatus.UnsuitableTerrain => "fields need grass",
                    PlacementTileStatus.BeachReserved => "no trees on the beach",
                    PlacementTileStatus.OccupiedByVegetation => "something already grows here",
                    _ => "blocked tile",
                });
                continue;
            }
            result.RequestedCoins += cost.Coins;
            foreach (var g in cost.Goods) PlacementPreview.AddGood(result.RequestedGoods, settlementId, g.Resource, g.Amount);
            if (cropDef is not null)
            {
                var island = map.GetIslandIndex(p);
                if (!ExplorationRules.IsExplored(sim, playerId, map.Definition.Islands[island].Id))
                {
                    result.Fail(i, CommandRejectReason.MissingFertility, "survey this island first");
                    continue;
                }
                if (!map.IslandHasFertility(p, cropDef.Fertility))
                {
                    result.Fail(i, CommandRejectReason.MissingFertility, "island lacks the required fertility");
                    continue;
                }
            }
            if (!unlocked)
            {
                result.Fail(i, CommandRejectReason.NotUnlocked, "not enough residents");
                continue;
            }
            if (!CanAffordAdditional(sim, playerId, settlementId, cost, result, out var costReason))
            {
                result.Fail(i, costReason, costReason == CommandRejectReason.InsufficientFunds ? "not enough coins" : "not enough goods");
                continue;
            }
            result.ValidCount++;
            result.NewTileCount++;
            result.TotalCoins += cost.Coins;
            foreach (var g in cost.Goods) PlacementPreview.AddGood(result.TotalGoods, settlementId, g.Resource, g.Amount);
            result.Claimed.Add(map.Index(p));
        }
        return result.ValidCount > 0;
    }

    private static PlacementTileStatus PlantTileStatus(GameSimulation sim, int playerId, TilePos p, bool field, PlacementPreview result, ref int settlementId)
    {
        var map = sim.Map;
        if (!map.InBounds(p)) return PlacementTileStatus.OutOfBounds;
        var idx = map.Index(p);
        var terrain = map.GetTerrain(idx);
        if (TerrainInfo.IsWater(terrain)) return PlacementTileStatus.Water;
        if (!TerrainInfo.IsBuildable(terrain)) return PlacementTileStatus.UnbuildableTerrain;
        if (map.GetIslandIndex(idx) < 0) return PlacementTileStatus.WrongIsland;
        if (sim.Grid.BuildingAt(idx) != 0 || MiningRules.IsReservedEntrance(sim, p)) return PlacementTileStatus.OccupiedByBuilding;
        if (sim.Grid.HasRoad(idx)) return PlacementTileStatus.OccupiedByRoad;
        if (result.Claimed.Contains(idx)) return PlacementTileStatus.OverlapsPlanned;
        if (sim.Grid.VegetationAt(idx) is not null || sim.Grid.IsStandingForest(idx)) return PlacementTileStatus.OccupiedByVegetation;
        if (field && sim.Grid.TerrainAt(idx) != TerrainType.Grass) return PlacementTileStatus.UnsuitableTerrain; // DD-014: cleared forest counts
        if (terrain == TerrainType.Beach) return PlacementTileStatus.BeachReserved; // DD-020: no trees on the beach
        return TerritoryStatus(sim, playerId, idx, ref settlementId);
    }

    /// <summary>Clearing vegetation (no refund): trees and fields planted by <paramref name="playerId"/>, and
    /// natural trees standing in the player's own territory (DD-012). Everything else is
    /// <see cref="PlacementTileStatus.NoVegetation"/>. Returns true if at least one tile would be cleared.</summary>
    public static bool CheckClearVegetation(GameSimulation sim, int playerId, IReadOnlyList<TilePos> tiles, PlacementPreview result)
    {
        result.Clear();
        var n = Math.Min(tiles.Count, MaxItems);
        if (n == 0) { result.PrimaryReason = CommandRejectReason.InvalidArgument; result.Detail = "no tiles"; return false; }
        for (var i = 0; i < n; i++)
        {
            var p = tiles[i];
            var ok = CanClearVegetation(sim, playerId, p) && !result.Claimed.Contains(sim.Map.Index(p));
            result.Tiles.Add(new PlacementTile(p, ok ? PlacementTileStatus.Valid : PlacementTileStatus.NoVegetation, i));
            result.Items.Add(new PlacementItem(p, 0, CommandRejectReason.None, ok ? sim.Grid.TerritoryAt(p) : 0, i, 1));
            if (!ok) { result.Fail(i, CommandRejectReason.NotFound, "no own tree, field or natural tree in your territory"); continue; }
            result.Claimed.Add(sim.Map.Index(p));
            result.ValidCount++;
        }
        return result.ValidCount > 0;
    }

    /// <summary>True if <paramref name="playerId"/> may clear the tree or field on this tile: own planted
    /// vegetation anywhere, or a natural tree (untouched forest or a felled, regrowing natural tree) inside the
    /// player's territory (DD-012).</summary>
    public static bool CanClearVegetation(GameSimulation sim, int playerId, TilePos p)
    {
        if (!sim.Map.InBounds(p)) return false;
        var idx = sim.Map.Index(p);
        var veg = sim.Grid.VegetationAt(idx);
        if (veg is { OwnerId: { } owner }) return owner == playerId;
        var natural = veg is { Kind: VegetationKind.Tree } || (veg is null && sim.Grid.IsStandingForest(idx));
        return natural && sim.Grid.TerritoryOwnerAt(p) == playerId;
    }

    /// <summary>DD-038: true if a tile orthogonally next to the w×h footprint at <paramref name="origin"/> is normal
    /// land of the footprint's island (grass or forest: buildable, not beach, not river) where a normal road can go:
    /// no building on it and no road, or a road of <paramref name="playerId"/>.</summary>
    public static bool HasLandAccess(GameSimulation sim, int playerId, TilePos origin, int w, int h)
    {
        var map = sim.Map;
        var island = map.GetIslandIndex(origin);
        foreach (var p in Footprint.AdjacentTiles(origin, w, h, 0))
        {
            if (!map.InBounds(p)) continue;
            var idx = map.Index(p);
            var terrain = map.GetTerrain(idx);
            if (!TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach) continue;
            if (map.GetIslandIndex(idx) != island || sim.Grid.BuildingAt(idx) != 0) continue;
            if (sim.Grid.HasRoad(idx) && sim.Grid.RoadOwner(p) != playerId) continue;
            return true;
        }
        return false;
    }

    /// <summary>True if <paramref name="p"/> is a river tile that runs straight along the front-row axis for
    /// <paramref name="rotation"/> (no perpendicular river neighbour, so not a curve or junction).</summary>
    public static bool IsStraightRiverTile(TileMap map, TilePos p, int rotation)
    {
        if (!map.InBounds(p) || !TerrainInfo.IsRiver(map.GetTerrain(p))) return false;
        var horizontal = Footprint.NormalizeRotation(rotation) % 2 == 0;
        var n1 = horizontal ? p.Offset(0, -1) : p.Offset(-1, 0);
        var n2 = horizontal ? p.Offset(0, 1) : p.Offset(1, 0);
        if (map.InBounds(n1) && TerrainInfo.IsRiver(map.GetTerrain(n1))) return false;
        if (map.InBounds(n2) && TerrainInfo.IsRiver(map.GetTerrain(n2))) return false;
        return true;
    }

    // ---- founding ----

    /// <summary>DD-021/DD-022: the Trading Post's quay lies at the sea. Its quay row (<see cref="Footprint.IsFrontRow"/>)
    /// may stand over the sea like a pier; at least one quay tile is free sea or every tile in front of the quay
    /// (<see cref="Footprint.FrontTiles"/>) is sea, and at least one front tile is sea for ships to dock. Sea means
    /// navigable water not covered by another pier (rivers and lakes never count).</summary>
    public static bool FacesWater(GameSimulation sim, TilePos origin, int rotation)
    {
        var def = sim.Content.SettlementCoreBuilding;
        var nav = WaterNavigation.For(sim);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var seaQuay = false;
        for (var y = 0; y < h && !seaQuay; y++)
        for (var x = 0; x < w; x++)
        {
            var p = origin.Offset(x, y);
            if (Footprint.IsFrontRow(origin, def.Footprint.Width, def.Footprint.Height, rotation, p) && nav.IsNavigable(p)) { seaQuay = true; break; }
        }
        var anyFront = false;
        var allFront = true;
        foreach (var t in Footprint.FrontTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation))
        {
            if (nav.IsNavigable(t)) anyFront = true;
            else allFront = false;
        }
        return anyFront && (seaQuay || allFront);
    }

    /// <summary>Island index a Trading Post at <paramref name="origin"/> belongs to: that of its back-row middle tile
    /// (the quay row may stand over the sea, DD-022); −1 if that tile is not on an island.</summary>
    public static int FoundingIslandIndex(GameSimulation sim, TilePos origin, int rotation)
    {
        var def = sim.Content.SettlementCoreBuilding;
        return sim.Map.GetIslandIndex(Footprint.BackCenter(origin, def.Footprint.Width, def.Footprint.Height, rotation));
    }

    /// <summary>First rotation (0–3) in which the Trading Post can be founded at <paramref name="origin"/>, or −1.
    /// The facing rule (DD-021) usually leaves one; at a headland the lowest valid rotation wins.</summary>
    public static int FoundingRotation(GameSimulation sim, int playerId, int shipId, TilePos origin, PlacementPreview scratch)
    {
        for (var r = 0; r < 4; r++)
            if (CheckFoundSettlement(sim, playerId, shipId, origin, r, scratch)) return r;
        return -1;
    }

    /// <summary>Trading Post placement for founding a settlement from a ship (3×3, DD-037). The building (back 2×3)
    /// stands on buildable land of one settleable island, unclaimed and free; each pier-row tile is beach (same checks)
    /// or free sea (DD-022); the footprint must touch the coast and lie within
    /// balance.foundSettlementMaxShipDistance of the ship; the quay front must face the water (<see cref="FacesWater"/>);
    /// the player may not already have a settlement on that island. Goods come from the ship's cargo (GoodAmount.SettlementId = 0), coins from the treasury.
    /// DD-109: checked in the order site, coins, goods, distance, so <see cref="CommandRejectReason.OutOfRange"/> means that only the distance is missing.</summary>
    public static bool CheckFoundSettlement(GameSimulation sim, int playerId, int shipId, TilePos origin, int rotation, PlacementPreview result) =>
        CheckFoundSettlement(sim, playerId, shipId, origin, rotation, result, sim.Content.SettlementCoreBuilding,
            sim.State.Players.TryGetValue(playerId, out var player) ? player.Treasury : 0);

    /// <summary>DD-069: the same rules for founding <paramref name="def"/> (a pirate nest Kontor with the Trading Post
    /// footprint) by owner <paramref name="playerId"/> (a crew id for pirates), who has <paramref name="coins"/>.</summary>
    internal static bool CheckFoundSettlement(GameSimulation sim, int playerId, int shipId, TilePos origin, int rotation, PlacementPreview result,
        BuildingDefinition def, int coins)
    {
        result.Clear();
        var map = sim.Map;
        var rot = Footprint.NormalizeRotation(rotation);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rot);
        var island = FoundingIslandIndex(sim, origin, rot);
        var nav = WaterNavigation.For(sim);
        var tileReason = CommandRejectReason.None;
        var pierOffBeach = false;
        var coastal = false;
        sim.State.Ships.TryGetValue(shipId, out var ship);

        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = new TilePos(origin.X + x, origin.Y + y);
            PlacementTileStatus status;
            if (!map.InBounds(p)) status = PlacementTileStatus.OutOfBounds;
            else
            {
                var idx = map.Index(p);
                var terrain = map.GetTerrain(idx);
                // DD-022/DD-037: the pier row stands on beach or over free sea; the building behind it on land.
                var pier = Footprint.IsFrontRow(origin, def.Footprint.Width, def.Footprint.Height, rot, p);
                if (pier && nav.IsNavigable(p)) status = PlacementTileStatus.Valid;
                else if (TerrainInfo.IsWater(terrain)) status = PlacementTileStatus.Water;
                else if (!TerrainInfo.IsBuildable(terrain)) status = PlacementTileStatus.UnbuildableTerrain;
                else if (pier && terrain != TerrainType.Beach) status = PlacementTileStatus.QuayNeedsBeach;
                else if (island < 0 || map.GetIslandIndex(idx) != island) status = PlacementTileStatus.WrongIsland;
                else if (sim.Grid.BuildingAt(idx) != 0 || MiningRules.IsReservedEntrance(sim, p))
                    status = PlacementTileStatus.OccupiedByBuilding;
                else if (sim.Grid.HasRoad(idx)) status = PlacementTileStatus.OccupiedByRoad;
                else if (sim.State.TerritorySettlement[idx] != 0) status = PlacementTileStatus.ForeignTerritory;
                else status = PlacementTileStatus.Valid;
            }
            result.Tiles.Add(new PlacementTile(p, status, 0));
            if (status == PlacementTileStatus.Valid)
            {
                if (map.IsCoastal(p) || TerrainInfo.IsWater(map.GetTerrain(p))) coastal = true;
            }
            else if (tileReason == CommandRejectReason.None)
            {
                tileReason = status == PlacementTileStatus.ForeignTerritory ? CommandRejectReason.NotInTerritory : CommandRejectReason.InvalidPlacement;
                if (status == PlacementTileStatus.QuayNeedsBeach) pierOffBeach = true;
            }
        }
        result.Items.Add(new PlacementItem(origin, rot, CommandRejectReason.None, 0, 0, w * h));
        result.RequestedCoins = def.BuildCost.Coins;
        foreach (var g in def.BuildCost.Goods) PlacementPreview.AddGood(result.RequestedGoods, 0, g.Resource, g.Amount);

        if (ship is null) { result.Fail(0, CommandRejectReason.NotFound, "ship not found"); return false; }
        if (ship.OwnerId != playerId) { result.Fail(0, CommandRejectReason.NotOwner, "not your ship"); return false; }
        if (tileReason != CommandRejectReason.None)
        {
            result.Fail(0, tileReason, tileReason == CommandRejectReason.NotInTerritory ? "tiles already claimed"
                : pierOffBeach ? "pier must be on beach or sea" : "blocked tiles");
            return false;
        }
        var isl = map.Islands[island];
        if (!isl.Settleable) { result.Fail(0, CommandRejectReason.InvalidTarget, "island cannot be settled"); return false; }
        foreach (var s in sim.State.Settlements.Values)
        {
            if (s.OwnerId == playerId && s.IslandId == isl.Id)
            {
                result.Fail(0, CommandRejectReason.LimitReached, "already settled on this island");
                return false;
            }
        }
        if (!coastal) { result.Fail(0, CommandRejectReason.NotCoastal, "must touch the coast"); return false; }
        if (!FacesWater(sim, origin, rot)) { result.Fail(0, CommandRejectReason.NotCoastal, "quay must face the water"); return false; }
        if (coins < def.BuildCost.Coins) { result.Fail(0, CommandRejectReason.InsufficientFunds, "not enough coins"); return false; }
        foreach (var g in def.BuildCost.Goods)
        {
            if (ship.CargoAmount(g.Resource) < g.Amount) { result.Fail(0, CommandRejectReason.InsufficientResources, "not enough goods in ship cargo"); return false; }
        }
        if (!InFoundingRange(sim, ship, origin, rot)) { result.Fail(0, CommandRejectReason.OutOfRange, "ship too far away"); return false; }
        result.ValidCount = 1;
        result.TotalCoins = def.BuildCost.Coins;
        foreach (var g in def.BuildCost.Goods) PlacementPreview.AddGood(result.TotalGoods, 0, g.Resource, g.Amount);
        return true;
    }

    /// <summary>True if the ship lies within balance.foundSettlementMaxShipDistance of the nearest tile centre of a Trading
    /// Post at <paramref name="origin"/>.</summary>
    public static bool InFoundingRange(GameSimulation sim, ShipState ship, TilePos origin, int rotation)
    {
        var footprint = sim.Content.SettlementCoreBuilding.Footprint;
        var (w, h) = Footprint.RotatedSize(footprint.Width, footprint.Height, Footprint.NormalizeRotation(rotation));
        var maxDist = sim.Content.Balance.FoundSettlementMaxShipDistance;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var dx = origin.X + x + 0.5 - ship.X;
            var dy = origin.Y + y + 0.5 - ship.Y;
            if (dx * dx + dy * dy <= maxDist * maxDist) return true;
        }
        return false;
    }

    /// <summary>DD-109: open water in front of the quay that the ship can sail to (middle of the quay first), or null.</summary>
    public static TilePos? FoundingApproach(GameSimulation sim, ShipState ship, TilePos origin, int rotation)
    {
        var nav = WaterNavigation.For(sim);
        var shipTile = WaterNavigation.TileAt(ship.X, ship.Y);
        var from = nav.NearestNavigable(shipTile, 3) ?? shipTile;
        var footprint = sim.Content.SettlementCoreBuilding.Footprint;
        var front = Footprint.FrontTiles(origin, footprint.Width, footprint.Height, rotation);
        var middle = front[front.Count / 2];
        if (nav.IsReachable(from, middle)) return middle;
        foreach (var t in front)
            if (nav.IsReachable(from, t)) return t;
        return null;
    }
}
