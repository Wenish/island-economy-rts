namespace IslandEconomyRTS.Simulation.World;

/// <summary>Terrain of a single tile. Values are persisted in maps by character legend, never by number.</summary>
public enum TerrainType : byte
{
    Ocean = 0,
    ShallowWater = 1,
    Beach = 2,
    Grass = 3,
    Forest = 4,
    Rock = 5,
}

public static class TerrainInfo
{
    public static bool IsWater(TerrainType t) => t is TerrainType.Ocean or TerrainType.ShallowWater;

    public static bool IsLand(TerrainType t) => !IsWater(t);

    /// <summary>Ships can sail here.</summary>
    public static bool IsNavigable(TerrainType t) => IsWater(t);

    /// <summary>Buildings and roads may be placed here (0.0.1: grass, beach and forest; building on forest
    /// clears its trees. Rock and water block). Provisional technical default, not a confirmed DD.</summary>
    public static bool IsBuildable(TerrainType t) => t is TerrainType.Grass or TerrainType.Beach or TerrainType.Forest;
}
