using System.Collections.Concurrent;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;
using Xunit;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-090: mountains of generated maps offer straight work faces for mines and quarries on every side.</summary>
public class MountainOutlineTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(0, 3, 7, 5, 7, 4, 1)]
    [InlineData(1, 5, 8, 6, 9, 6, 1)]
    [InlineData(2, 7, 11, 8, 12, 10, 2)]
    public void Outlines_have_the_size_and_sites_of_their_class(int size, int minWidth, int maxWidth, int minRows, int maxRows, int sites, int perSide)
    {
        for (var seed = 1; seed <= 300; seed++)
        {
            var tiles = MountainOutline.Draw((MountainSize)size, new SimRandom((ulong)seed, stream: 3));
            Assert.Equal(tiles, MountainOutline.Draw((MountainSize)size, new SimRandom((ulong)seed, stream: 3)));
            var rock = tiles.ToHashSet();
            Assert.Equal(tiles.Count, rock.Count);
            var (w, h) = (tiles.Max(t => t.X) - tiles.Min(t => t.X) + 1, tiles.Max(t => t.Y) - tiles.Min(t => t.Y) + 1);
            Assert.True(w >= minWidth && w <= maxWidth && h >= minRows && h <= maxRows || h >= minWidth && h <= maxWidth && w >= minRows && w <= maxRows, $"seed {seed}: {w}x{h}");
            Assert.True(tiles.Count < w * h, $"seed {seed}: a plain rectangle");
            var (total, sides) = MountainSites.Count(tiles, rock.Contains, t => !rock.Contains(t));
            Assert.True(total >= sites, $"seed {seed}: {total} sites");
            Assert.All(sides, n => Assert.True(n >= perSide, $"seed {seed}: sides {string.Join(",", sides)}"));
        }
    }

    [Fact]
    public void Site_counts_need_straight_rock_and_open_ground()
    {
        // 4x2 rock with one blocked tile in front of the lower face.
        var rock = Enumerable.Range(0, 8).Select(i => new TilePos(i % 4, i / 4)).ToHashSet();
        var blocked = new TilePos(1, 2);
        var (total, sides) = MountainSites.Count(rock, rock.Contains, t => !rock.Contains(t) && t != blocked);
        Assert.Equal([1, 1, 2, 1], sides); // rotation 0 faces +Y, 1 faces -X, 2 faces -Y, 3 faces +X
        Assert.Equal(3, total); // the end faces share their tiles with the long ones
    }

    /// <summary>Most large islands really carry a large massif: falling back to a smaller size stays the exception.</summary>
    [Fact]
    public void Large_islands_carry_large_massifs()
    {
        var found = new ConcurrentBag<(IslandSizeClass Class, int Tiles)>();
        Parallel.For(1, 31, seed =>
        {
            var def = ProceduralMaps.TryCreate(ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 1 + seed % 4, seed, Max: seed % 2 == 0 ? IslandSizeClass.Huge : IslandSizeClass.Large)))!;
            var map = TileMap.FromDefinition(def);
            for (var i = 0; i < map.Islands.Count; i++)
            {
                var tiles = map.GetIslandTiles(i);
                var rock = tiles.Where(t => map.GetTerrain(t) == TerrainType.Rock).ToHashSet();
                if (rock.Count == 0) continue;
                found.Add((IslandShapes.ClassOf(tiles.Count), Mountains(rock).Max(m => m.Count)));
            }
        });
        foreach (var g in found.GroupBy(f => f.Class).OrderBy(g => g.Key))
            output.WriteLine($"{g.Key}: {g.Count()} islands, largest mountain {g.Min(f => f.Tiles)} to {g.Max(f => f.Tiles)}, average {g.Average(f => f.Tiles):F0}");
        var large = found.Where(f => f.Class >= IslandSizeClass.Large).ToList();
        Assert.True(large.Count(f => f.Tiles >= 49) >= 0.8 * large.Count, $"{large.Count(f => f.Tiles >= 49)} of {large.Count}");
    }

    private static List<List<TilePos>> Mountains(HashSet<TilePos> rock)
    {
        var left = new HashSet<TilePos>(rock);
        var result = new List<List<TilePos>>();
        foreach (var start in rock.OrderBy(t => t.Y).ThenBy(t => t.X))
        {
            if (!left.Remove(start)) continue;
            var tiles = new List<TilePos> { start };
            for (var k = 0; k < tiles.Count; k++)
                foreach (var d in TilePos.Orthogonal)
                    if (tiles[k].Offset(d.X, d.Y) is var n && left.Remove(n)) tiles.Add(n);
            result.Add(tiles);
        }
        return result;
    }
}
