using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>One place for a mine or quarry: footprint origin and rotation, see <see cref="Footprint"/>.</summary>
public readonly record struct MountainSite(TilePos Origin, int Rotation);

/// <summary>Places for mines and quarries that a mountain offers by its shape (DD-090): two rock tiles in a straight line with two
/// open tiles in front of them. Map generator, map tests and client checks count with the same rule.</summary>
public static class MountainSites
{
    /// <summary>Footprint of every mine and quarry (DD-082).</summary>
    public const int Width = 2, Depth = 1;

    /// <summary>Sites on <paramref name="rock"/> tiles facing one direction, none overlapping another. The tiles must be in a stable
    /// order; <paramref name="isRock"/> tells whether a tile belongs to the same mountain, <paramref name="isOpen"/> whether
    /// workers can stand on it.</summary>
    public static List<MountainSite> Facing(IReadOnlyCollection<TilePos> rock, int rotation, Func<TilePos, bool> isRock, Func<TilePos, bool> isOpen, HashSet<TilePos>? taken = null)
    {
        taken ??= [];
        var sites = new List<MountainSite>();
        // Along the face from its first tile on, so that a face of 4 tiles always gives 2 sites.
        var ordered = Footprint.NormalizeRotation(rotation) % 2 == 0 ? rock.OrderBy(t => t.Y).ThenBy(t => t.X) : rock.OrderBy(t => t.X).ThenBy(t => t.Y);
        foreach (var origin in ordered)
        {
            var tiles = Footprint.Tiles(origin, Width, Depth, rotation);
            if (!tiles.TrueForAll(t => isRock(t) && !taken.Contains(t))) continue;
            if (!Footprint.FrontTiles(origin, Width, Depth, rotation).TrueForAll(t => isOpen(t))) continue;
            foreach (var t in tiles) taken.Add(t);
            sites.Add(new MountainSite(origin, Footprint.NormalizeRotation(rotation)));
        }
        return sites;
    }

    /// <summary>Number of sites of a mountain that can be used at the same time, and the number on each side (rotation 0 to 3)
    /// counted for itself.</summary>
    public static (int Total, int[] PerSide) Count(IReadOnlyCollection<TilePos> rock, Func<TilePos, bool> isRock, Func<TilePos, bool> isOpen)
    {
        var perSide = new int[4];
        var taken = new HashSet<TilePos>();
        var total = 0;
        for (var rotation = 0; rotation < 4; rotation++)
        {
            perSide[rotation] = Facing(rock, rotation, isRock, isOpen).Count;
            total += Facing(rock, rotation, isRock, isOpen, taken).Count;
        }
        return (total, perSide);
    }
}
