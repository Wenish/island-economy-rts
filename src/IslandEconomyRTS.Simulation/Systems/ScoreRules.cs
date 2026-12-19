using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

public readonly record struct PlayerScore(int Buildings, long Residents, long Goods)
{
    public long Total => Buildings + Residents + Goods;
}

/// <summary>Live ranking score, derived from state (never stored): completed buildings (one point per
/// <see cref="CoinsPerBuildingPoint"/> build coins, at least 1), residents (tier scorePerResident) and every produced good.</summary>
public static class ScoreRules
{
    public const int CoinsPerBuildingPoint = 50;

    public static int BuildingPoints(BuildingDefinition def) =>
        Math.Max(1, (def.BuildCost.Coins + CoinsPerBuildingPoint / 2) / CoinsPerBuildingPoint);

    /// <summary>Scores of all players in ascending player id order.</summary>
    public static SortedDictionary<int, PlayerScore> ComputeAll(GameSimulation sim)
    {
        var buildings = new Dictionary<int, int>();
        var residents = new Dictionary<int, long>();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null) continue;
            buildings[b.OwnerId] = buildings.GetValueOrDefault(b.OwnerId) + BuildingPoints(def);
            if (b.Residence is null) continue;
            var tier = sim.Content.FindTier(b.Residence.TierId);
            if (tier is not null) residents[b.OwnerId] = residents.GetValueOrDefault(b.OwnerId) + (long)b.Residence.Residents * tier.ScorePerResident;
        }

        var result = new SortedDictionary<int, PlayerScore>();
        foreach (var p in sim.State.Players.Values)
            result[p.Id] = new PlayerScore(buildings.GetValueOrDefault(p.Id), residents.GetValueOrDefault(p.Id), p.GoodsProduced);
        return result;
    }
}
