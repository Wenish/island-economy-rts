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
    /// <summary>DD-016: one tile wide river. Land for island assignment, but neither navigable nor buildable;
    /// roads cross only as a bridge (<see cref="RoadTypes.KindOn"/>). Map legend char <c>w</c> ("river").</summary>
    River = 6,
    /// <summary>DD-017: small inland lake a river flows out of. Land for island assignment, but not navigable, not
    /// buildable, not walkable and never bridged; no economic use. Map legend char <c>l</c> ("lake").</summary>
    Lake = 7,
}

public static class TerrainInfo
{
    public static bool IsWater(TerrainType t) => t is TerrainType.Ocean or TerrainType.ShallowWater;

    public static bool IsLand(TerrainType t) => !IsWater(t);

    /// <summary>DD-016: river tile (land, not buildable, bridges only).</summary>
    public static bool IsRiver(TerrainType t) => t == TerrainType.River;

    /// <summary>DD-017: inland lake tile (land, not buildable, no bridges).</summary>
    public static bool IsLake(TerrainType t) => t == TerrainType.Lake;

    /// <summary>Ships can sail here.</summary>
    public static bool IsNavigable(TerrainType t) => IsWater(t);

    /// <summary>Buildings and roads may be placed here (0.0.1: grass, beach and forest; building on forest
    /// clears its trees. Rock and water block). Provisional technical default, not a confirmed DD.</summary>
    public static bool IsBuildable(TerrainType t) => t is TerrainType.Grass or TerrainType.Beach or TerrainType.Forest;
}
