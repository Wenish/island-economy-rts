using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>Kind of tile vegetation (DD-011). Append only (saved by name).</summary>
public enum VegetationKind
{
    Tree,
    Field,
}

/// <summary>A tree or crop field on one tile (DD-011), keyed by tile index in <see cref="GameState.Vegetation"/>.
/// Growth is implicit: the plant is grown/ripe once <see cref="GameState.Tick"/> &gt;= <see cref="ReadyTick"/>;
/// nothing is updated per tick. Natural forest without an entry counts as a grown tree.</summary>
public sealed class VegetationState
{
    public TilePos Tile { get; set; }
    public VegetationKind Kind { get; set; }
    /// <summary>Crop id (crops.json) for fields; null for trees.</summary>
    public string? Crop { get; set; }
    /// <summary>Player who planted it; null for natural trees (felled natural forest regrowing).</summary>
    public int? OwnerId { get; set; }
    /// <summary>Tick at which the tree is grown / the field is ripe.</summary>
    public long ReadyTick { get; set; }

    public bool IsReady(long tick) => tick >= ReadyTick;
}
