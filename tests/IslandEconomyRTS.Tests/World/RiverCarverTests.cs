using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-016 river carver on a synthetic round island with an iron mountain and a plain mountain.</summary>
public class RiverCarverTests
{
    private const int W = 64, H = 64, Cx = 32, Cy = 32, R = 22;
    private static readonly TilePos Harbour = new(Cx + 16, Cy);
    private static readonly TilePos Iron = new(26, 22);

    private static (char[] Grid, bool[] Mask) Island()
    {
        var grid = new char[W * H];
        var mask = new bool[W * H];
        for (var y = 0; y < H; y++)
        for (var x = 0; x < W; x++)
        {
            var dx = x - Cx;
            var dy = y - Cy;
            var inside = dx * dx + dy * dy < R * R;
            mask[y * W + x] = inside;
            grid[y * W + x] = !inside ? '~' : (x + y) % 7 == 0 ? 'f' : 'g';
        }
        for (var y = 20; y <= 23; y++)
        for (var x = 24; x <= 29; x++)
            grid[y * W + x] = 'r'; // iron mountain (marker at Iron)
        for (var y = 38; y <= 41; y++)
        for (var x = 20; x <= 24; x++)
            grid[y * W + x] = 'r'; // plain mountain (river sources prefer its foot)
        return (grid, mask);
    }

    private static RiverCarveOptions Options(int min = 1, int max = 3) => new()
    {
        MinRivers = min,
        MaxRivers = max,
        IronMarkers = [Iron],
        KeepClear = [(Harbour, 8)],
    };

    private static (char[] Grid, bool[] Mask, IReadOnlyList<int[]> Rivers) Carve(ulong seed, RiverCarveOptions? o = null)
    {
        var (grid, mask) = Island();
        var rivers = RiverCarver.Carve(grid, W, H, i => mask[i], o ?? Options(), new SimRandom(seed, stream: 1));
        return (grid, mask, rivers);
    }

    private static TilePos Pos(int i) => new(i % W, i / W);

    private static bool TouchesSea(bool[] mask, int i) =>
        TilePos.Orthogonal.Any(d => !mask[(i / W + d.Y) * W + i % W + d.X]);

    [Theory]
    [InlineData(100, true, 0)]
    [InlineData(149, true, 0)]
    [InlineData(150, true, 1)]
    [InlineData(499, true, 1)]
    [InlineData(500, true, 2)]
    [InlineData(1199, true, 2)]
    [InlineData(1200, true, 3)]
    [InlineData(5000, false, 0)]
    public void Max_rivers_follow_the_island_size_classes(int land, bool settleable, int expected) =>
        Assert.Equal(expected, RiverCarver.MaxRiversFor(land, settleable));

    [Fact]
    public void No_rivers_when_max_is_zero()
    {
        var (before, _) = Island();
        var (grid, _, rivers) = Carve(1, Options(min: 0, max: 0));
        Assert.Empty(rivers);
        Assert.Equal(before, grid);
    }

    [Fact]
    public void Carving_is_deterministic()
    {
        var a = Carve(7);
        var b = Carve(7);
        Assert.Equal(a.Grid, b.Grid);
        Assert.Equal(a.Rivers.Count, b.Rivers.Count);
        for (var i = 0; i < a.Rivers.Count; i++) Assert.Equal(a.Rivers[i], b.Rivers[i]);
    }

    [Fact]
    public void Rivers_run_from_the_interior_to_the_sea_one_tile_wide()
    {
        var total = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (grid, mask, rivers) = Carve(seed);
            Assert.InRange(rivers.Count, 1, 3);
            total += rivers.Count;
            Assert.Equal(rivers.Sum(r => r.Length), grid.Count(c => c == RiverCarver.RiverChar));
            foreach (var river in rivers)
            {
                Assert.InRange(river.Length, 6, 48);
                Assert.False(TouchesSea(mask, river[0]), $"seed {seed}: source at the coast");
                Assert.True(TouchesSea(mask, river[^1]), $"seed {seed}: mouth {Pos(river[^1])} not at the sea");
                for (var k = 1; k < river.Length; k++) Assert.Equal(1, Pos(river[k]).ManhattanDistance(Pos(river[k - 1])));
                foreach (var i in river)
                {
                    var p = Pos(i);
                    Assert.True(mask[i]);
                    Assert.True(p.DistanceSquared(Harbour) > 64, $"seed {seed}: river {p} in the harbour zone");
                    Assert.All(TilePos.AllNeighbours, d => Assert.False(
                        grid[(p.Y + d.Y) * W + p.X + d.X] == 'r' && p.Y + d.Y <= 23 && p.Y + d.Y >= 20 && p.X + d.X <= 29 && p.X + d.X >= 24,
                        $"seed {seed}: river {p} next to the iron mountain"));
                }
            }
            for (var y = 0; y < H - 1; y++)
            for (var x = 0; x < W - 1; x++)
                Assert.False(new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.All(d => grid[(y + d.Item2) * W + x + d.Item1] == 'w'), $"seed {seed}: 2x2 river at {x},{y}");
        }
        Assert.True(total > 20, $"only {total} rivers in 20 seeds");
    }

    [Fact]
    public void Rivers_leave_no_slivers_and_keep_the_mine_faces_in_the_harbour_region()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (grid, mask, _) = Carve(seed);
            var comp = new int[W * H];
            Array.Fill(comp, -1);
            var sizes = new List<int>();
            for (var s = 0; s < W * H; s++)
            {
                if (!mask[s] || grid[s] is not ('g' or 'f') || comp[s] >= 0) continue;
                var stack = new Stack<int>([s]);
                comp[s] = sizes.Count;
                var size = 0;
                while (stack.TryPop(out var i))
                {
                    size++;
                    foreach (var d in TilePos.Orthogonal)
                    {
                        var j = (i / W + d.Y) * W + i % W + d.X;
                        if (comp[j] >= 0 || !mask[j] || grid[j] is not ('g' or 'f')) continue;
                        comp[j] = sizes.Count;
                        stack.Push(j);
                    }
                }
                sizes.Add(size);
            }
            Assert.All(sizes, size => Assert.True(size >= 60, $"seed {seed}: region of {size} tiles"));
            var harbour = comp[Harbour.Y * W + Harbour.X];
            Assert.True(sizes[harbour] >= 0.55 * sizes.Sum(), $"seed {seed}: harbour region too small");
            var faces = Enumerable.Range(0, W * H).Count(i => comp[i] == harbour && TilePos.Orthogonal.Any(d =>
            {
                var p = Pos(i).Offset(d.X, d.Y);
                return grid[p.Y * W + p.X] == 'r' && p.X is >= 24 and <= 29 && p.Y is >= 20 and <= 23;
            }));
            Assert.True(faces >= 3, $"seed {seed}: {faces} iron faces");
        }
    }

    [Fact]
    public void Island_without_room_gets_no_river()
    {
        // Tiny island: no tile is 4 tiles away from the sea.
        var grid = new char[W * H];
        Array.Fill(grid, '~');
        var mask = new bool[W * H];
        for (var y = 30; y < 36; y++)
        for (var x = 30; x < 36; x++)
        {
            grid[y * W + x] = 'g';
            mask[y * W + x] = true;
        }
        var rivers = RiverCarver.Carve(grid, W, H, i => mask[i], new RiverCarveOptions { MinRivers = 1, MaxRivers = 1 }, new SimRandom(1));
        Assert.Empty(rivers);
        Assert.DoesNotContain('w', grid);
    }
}
