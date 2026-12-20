using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-057: growth time of planted vegetation by soil. Crop fields on brown soil (<see cref="SoilMap"/>) take
/// balance.brownSoilGrowthFactor times their growthSeconds; trees grow the same everywhere (as in Anno 1602, only
/// plantations care about the soil).</summary>
public static class SoilRules
{
    public static bool IsBrown(GameSimulation sim, int tileIndex) => SoilMap.For(sim.Map).IsBrown(tileIndex);

    /// <summary>Seconds a tree (<paramref name="crop"/> null) or a field of <paramref name="crop"/> on the tile needs
    /// from planting or harvest until it is grown/ripe.</summary>
    public static double GrowthSeconds(GameSimulation sim, int tileIndex, string? crop) =>
        GrowthSeconds(sim.Content, SoilMap.For(sim.Map), tileIndex, crop);

    public static double GrowthSeconds(ContentDatabase content, SoilMap soil, int tileIndex, string? crop)
    {
        if (crop is null) return content.Balance.TreeGrowthSeconds;
        var seconds = content.FindCrop(crop)?.GrowthSeconds ?? 0;
        return soil.IsBrown(tileIndex) ? seconds * content.Balance.BrownSoilGrowthFactor : seconds;
    }

    /// <summary>Average soil growth factor of the land tiles in a harvest area (1 for trees and without land): the
    /// planner's estimate of how long fields there take to regrow.</summary>
    public static double AreaGrowthFactor(GameSimulation sim, HarvestDefinition harvest, TilePos origin, int w, int h)
    {
        if (harvest.Target != HarvestTarget.Field) return 1;
        var soil = SoilMap.For(sim.Map);
        var map = sim.Map;
        var r = harvest.Radius;
        int eligible = 0, brown = 0;
        for (var y = origin.Y - r; y < origin.Y + h + r; y++)
        for (var x = origin.X - r; x < origin.X + w + r; x++)
        {
            if (!map.InBounds(x, y) || !SoilMap.CanBeBrown(map.GetTerrain(x, y))) continue;
            var dx = Math.Max(0, Math.Max(origin.X - x, x - (origin.X + w - 1)));
            var dy = Math.Max(0, Math.Max(origin.Y - y, y - (origin.Y + h - 1)));
            if (dx == 0 && dy == 0 || dx * dx + dy * dy > r * r) continue;
            eligible++;
            if (soil.IsBrown(map.Index(x, y))) brown++;
        }
        return eligible == 0 ? 1 : 1 + (sim.Content.Balance.BrownSoilGrowthFactor - 1) * brown / eligible;
    }
}
