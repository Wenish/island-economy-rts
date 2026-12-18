using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Ore under a mountain (DD-006/DD-044): orthogonally connected rock shares one deposit.</summary>
public enum DepositKind : byte
{
    None,
    Iron,
    Gold,
}

/// <summary>Raw map data as stored in Content/Maps/*.json. Terrain is a list of string rows (one char per
/// tile, row index = Y); <see cref="Legend"/> maps characters to <see cref="TerrainType"/>.</summary>
public sealed record MapDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required IReadOnlyDictionary<string, TerrainType> Legend { get; init; }
    public required IReadOnlyList<IslandDefinition> Islands { get; init; }
    public required IReadOnlyList<StartPositionDefinition> StartPositions { get; init; }
    public required IReadOnlyList<TraderPlacementDefinition> Traders { get; init; }
    public required IReadOnlyList<string> Rows { get; init; }
}

public enum IslandRole
{
    Start,
    Agricultural,
    Resource,
    Neutral,
}

public sealed record IslandResourceDefinition
{
    public required string Id { get; init; }
    /// <summary>Production multiplier hint for buildings using this resource (1.0 = normal).</summary>
    public double Richness { get; init; } = 1.0;
}

public sealed record IslandDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Any land tile of the island; island tiles are found by 4-connected flood fill from it.</summary>
    public required TilePos Anchor { get; init; }
    public required IslandRole Role { get; init; }
    public required bool Settleable { get; init; }
    public required IReadOnlyList<string> Fertilities { get; init; }
    /// <summary>One marker per iron-bearing mountain. Orthogonally connected rock shares its ore.</summary>
    public IReadOnlyList<TilePos> IronDeposits { get; init; } = [];
    /// <summary>One marker per gold-bearing mountain (rare, DD-044). A mountain holds iron, gold or neither.</summary>
    public IReadOnlyList<TilePos> GoldDeposits { get; init; } = [];
    public required IReadOnlyList<IslandResourceDefinition> Resources { get; init; }
}

public sealed record StartPositionDefinition
{
    public required int Index { get; init; }
    /// <summary>Water tile where the starting ship spawns.</summary>
    public required TilePos ShipSpawn { get; init; }
    public required double ShipRotationDegrees { get; init; }
    public required string HomeIslandId { get; init; }
}

public sealed record TraderPlacementDefinition
{
    public required string TraderId { get; init; }
    /// <summary>Water tile ships dock at.</summary>
    public required TilePos Dock { get; init; }
    public string? IslandId { get; init; }
}
