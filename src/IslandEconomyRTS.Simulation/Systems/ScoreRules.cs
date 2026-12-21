using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

public readonly record struct PlayerScore(int Buildings, long Residents, long Goods, long Money = 0, long Area = 0, long Siege = 0)
{
    public long Total => Buildings + Residents + Goods + Money + Area + Siege;
}

/// <summary>Live ranking score, derived from state (never stored): completed buildings (one point per
/// <see cref="CoinsPerBuildingPoint"/> build coins, at least 1), residents (tier scorePerResident), every produced good,
/// and (DD-063) one point per <see cref="CoinsPerMoneyPoint"/> coins in the treasury and per
/// <see cref="TilesPerAreaPoint"/> territory tiles of all the player's settlements, and (DD-073, "Siege")
/// <see cref="Land.SettlementTransfer.SiegePointsPerSettlement"/> per conquered settlement plus (DD-077) <see cref="BuildingDefinition.SiegePoints"/> per completed building.</summary>
public static class ScoreRules
{
    public const int CoinsPerBuildingPoint = 50;
    public const int CoinsPerMoneyPoint = 1000;
    public const int TilesPerAreaPoint = 100;

    public static int BuildingPoints(BuildingDefinition def) =>
        Math.Max(1, (def.BuildCost.Coins + CoinsPerBuildingPoint / 2) / CoinsPerBuildingPoint);

    public static long MoneyPoints(int treasury) => Math.Max(0, treasury) / CoinsPerMoneyPoint;

    /// <summary>Territory tiles of all the player's settlements.</summary>
    public static int TerritoryTiles(GameSimulation sim, int playerId)
    {
        var tiles = 0;
        foreach (var s in sim.State.Settlements.Values)
            if (s.OwnerId == playerId) tiles += sim.Grid.TerritoryTileCount(s.Id);
        return tiles;
    }

    /// <summary>Scores of all players in ascending player id order.</summary>
    public static SortedDictionary<int, PlayerScore> ComputeAll(GameSimulation sim)
    {
        var buildings = new Dictionary<int, int>();
        var residents = new Dictionary<int, long>();
        var siege = new Dictionary<int, long>();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null) continue;
            buildings[b.OwnerId] = buildings.GetValueOrDefault(b.OwnerId) + BuildingPoints(def);
            if (def.SiegePoints > 0) siege[b.OwnerId] = siege.GetValueOrDefault(b.OwnerId) + def.SiegePoints;
            if (b.Residence is null) continue;
            var tier = sim.Content.FindTier(b.Residence.TierId);
            if (tier is not null) residents[b.OwnerId] = residents.GetValueOrDefault(b.OwnerId) + (long)b.Residence.Residents * tier.ScorePerResident;
        }

        var result = new SortedDictionary<int, PlayerScore>();
        foreach (var p in sim.State.Players.Values)
            result[p.Id] = new PlayerScore(buildings.GetValueOrDefault(p.Id), residents.GetValueOrDefault(p.Id), p.GoodsProduced,
                MoneyPoints(p.Treasury), TerritoryTiles(sim, p.Id) / TilesPerAreaPoint,
                (long)p.ConqueredSettlements * Land.SettlementTransfer.SiegePointsPerSettlement + siege.GetValueOrDefault(p.Id));
        return result;
    }
}
