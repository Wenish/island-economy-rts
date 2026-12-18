using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-016/DD-017 river carver on a synthetic round island with an iron mountain and a plain mountain.</summary>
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

    private static (char[] Grid, bool[] Mask, IReadOnlyList<CarvedRiver> Rivers) Carve(ulong seed, RiverCarveOptions? o = null)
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
    [InlineData(2999, true, 3)]
    [InlineData(3000, true, 5)]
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
        for (var i = 0; i < a.Rivers.Count; i++)
        {
            Assert.Equal(a.Rivers[i].Kind, b.Rivers[i].Kind);
            Assert.Equal(a.Rivers[i].Path, b.Rivers[i].Path);
            Assert.Equal(a.Rivers[i].Lake, b.Rivers[i].Lake);
        }
    }

    [Fact]
    public void Rivers_have_a_source_and_reach_the_sea_one_tile_wide()
    {
        var total = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (grid, mask, rivers) = Carve(seed);
            Assert.InRange(rivers.Count, 1, 3);
            total += rivers.Count;
            Assert.Equal(rivers.Sum(r => r.Path.Length), grid.Count(c => c == RiverCarver.RiverChar));
            Assert.Equal(rivers.Sum(r => r.Lake.Length), grid.Count(c => c == RiverCarver.LakeChar));
            foreach (var r in rivers)
            {
                var river = r.Path;
                Assert.InRange(river.Length, 6, r.Kind == RiverKind.Through ? 96 : 48);
                AssertSource(grid, mask, r, $"seed {seed}");
                Assert.True(TouchesSea(mask, river[^1]), $"seed {seed}: mouth {Pos(river[^1])} not at the sea");
                for (var k = 1; k < river.Length; k++) Assert.Equal(1, Pos(river[k]).ManhattanDistance(Pos(river[k - 1])));
                foreach (var i in river.Concat(r.Lake))
                {
                    var p = Pos(i);
                    Assert.True(mask[i]);
                    Assert.True(p.DistanceSquared(Harbour) > 64, $"seed {seed}: river {p} in the harbour zone");
                    Assert.False(NextToIron(grid, p), $"seed {seed}: river {p} next to the iron mountain");
                }
            }
            for (var y = 0; y < H - 1; y++)
            for (var x = 0; x < W - 1; x++)
                Assert.False(new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.All(d => grid[(y + d.Item2) * W + x + d.Item1] == 'w'), $"seed {seed}: 2x2 river at {x},{y}");
        }
        Assert.True(total > 20, $"only {total} rivers in 20 seeds");
    }

    private static bool NextToIron(char[] grid, TilePos p) => TilePos.AllNeighbours.Any(d =>
        grid[(p.Y + d.Y) * W + p.X + d.X] == 'r' && p.Y + d.Y is >= 20 and <= 23 && p.X + d.X is >= 24 and <= 29);

    private static bool IsPlainRock(char[] grid, TilePos p) => grid[p.Y * W + p.X] == 'r' && p.Y is >= 38 and <= 41 && p.X is >= 20 and <= 24;

    /// <summary>DD-017 source rule per kind: mountain head next to the plain mountain, lake head next to its
    /// compact lake (only the head touches it), through rivers start at the sea too.</summary>
    private static void AssertSource(char[] grid, bool[] mask, CarvedRiver r, string ctx)
    {
        var head = r.Path[0];
        var hp = Pos(head);
        switch (r.Kind)
        {
            case RiverKind.Mountain:
                Assert.Empty(r.Lake);
                Assert.False(TouchesSea(mask, head), $"{ctx}: mountain source at the coast");
                Assert.True(TilePos.Orthogonal.Any(d => IsPlainRock(grid, hp.Offset(d.X, d.Y))), $"{ctx}: mountain river at {hp} without a mountain");
                break;
            case RiverKind.Lake:
                Assert.InRange(r.Lake.Length, 3, 9);
                var lake = r.Lake.Select(Pos).ToHashSet();
                Assert.True(lake.Min(p => p.X) < lake.Max(p => p.X) && lake.Min(p => p.Y) < lake.Max(p => p.Y), $"{ctx}: straight lake");
                Assert.All(lake, p => Assert.False(TouchesSea(mask, p.Y * W + p.X), $"{ctx}: lake at the coast"));
                Assert.Equal(lake.Count, Flood(lake.First(), lake.Contains).Count); // one 4-connected pond
                Assert.True(TilePos.Orthogonal.Any(d => lake.Contains(hp.Offset(d.X, d.Y))), $"{ctx}: lake head {hp} not at the lake");
                foreach (var i in r.Path.Skip(1))
                    Assert.False(TilePos.Orthogonal.Any(d => lake.Contains(Pos(i).Offset(d.X, d.Y))), $"{ctx}: river {Pos(i)} runs along the lake");
                break;
            default:
                Assert.Empty(r.Lake);
                Assert.True(TouchesSea(mask, head), $"{ctx}: through river does not start at the sea");
                break;
        }
    }

    private static HashSet<TilePos> Flood(TilePos start, Func<TilePos, bool> inside)
    {
        var seen = new HashSet<TilePos> { start };
        var stack = new Stack<TilePos>([start]);
        while (stack.TryPop(out var t))
        foreach (var d in TilePos.Orthogonal)
        {
            var n = t.Offset(d.X, d.Y);
            if (inside(n) && seen.Add(n)) stack.Push(n);
        }
        return seen;
    }

    [Theory]
    [InlineData(RiverKind.Mountain)]
    [InlineData(RiverKind.Lake)]
    [InlineData(RiverKind.Through)]
    public void Forced_kind_carves_that_kind_with_its_source(RiverKind kind)
    {
        var carved = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var (grid, mask, rivers) = Carve(seed, Options() with { Kinds = [kind] });
            Assert.True(rivers.Count <= 1);
            foreach (var r in rivers)
            {
                Assert.Equal(kind, r.Kind);
                AssertSource(grid, mask, r, $"seed {seed}");
                Assert.True(TouchesSea(mask, r.Path[^1]));
                carved++;
            }
        }
        Assert.True(carved >= 5, $"{kind}: only {carved} of 10 seeds");
    }

    [Fact]
    public void Through_river_splits_the_island_into_two_usable_sides()
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var (grid, mask, rivers) = Carve(seed, Options() with { Kinds = [RiverKind.Through] });
            if (rivers.Count == 0) continue;
            var land = Enumerable.Range(0, W * H).Where(i => mask[i] && grid[i] is 'g' or 'f').Select(Pos).ToHashSet();
            var harbourSide = Flood(Harbour, land.Contains);
            Assert.True(harbourSide.Count >= 0.5 * land.Count, $"seed {seed}: harbour side {harbourSide.Count} of {land.Count}");
            Assert.True(harbourSide.Count < land.Count, $"seed {seed}: through river does not split the island");
            var far = Flood(land.First(p => !harbourSide.Contains(p)), land.Contains);
            Assert.True(far.Count >= Math.Max(60, 0.15 * land.Count), $"seed {seed}: far side {far.Count}");
        }
    }

    [Fact]
    public void Kinds_are_picked_by_weight_and_skip_what_does_not_fit()
    {
        var kinds = new HashSet<RiverKind>();
        for (ulong seed = 1; seed <= 30; seed++) kinds.UnionWith(Carve(seed).Rivers.Select(r => r.Kind));
        Assert.Equal(Enum.GetValues<RiverKind>().ToHashSet(), kinds);

        // Only mountain rivers wanted, but no plain mountain: nothing, no fallback to another kind.
        var (grid, mask) = Island();
        for (var i = 0; i < grid.Length; i++)
            if (grid[i] == 'r' && Pos(i).Y >= 38) grid[i] = 'g';
        var none = RiverCarver.Carve(grid, W, H, i => mask[i], Options() with { LakeWeight = 0, ThroughWeight = 0 }, new SimRandom(1));
        Assert.Empty(none);
        // Default weights fall back to lake or through rivers.
        var fallback = RiverCarver.Carve(grid, W, H, i => mask[i], Options(min: 2, max: 2), new SimRandom(1));
        Assert.NotEmpty(fallback);
        Assert.DoesNotContain(fallback, r => r.Kind == RiverKind.Mountain);
    }

    [Fact]
    public void Rivers_leave_no_slivers_and_keep_the_mine_faces_in_the_harbour_region()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (grid, mask, rivers) = Carve(seed);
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
            var share = rivers.Any(r => r.Kind == RiverKind.Through) ? 0.5 : 0.55;
            Assert.True(sizes[harbour] >= share * sizes.Sum(), $"seed {seed}: harbour region too small");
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

    /// <summary>DD-018 round lakes on a big round island (no mountains in the way): size in the requested range,
    /// one 4-component, every tile with ≥ 2 lake neighbours, bbox aspect ≤ 1.7, perimeter ≤ 1.3 × a square's,
    /// the lake centre keeps the coast margin, and a river leaves the lake to the sea.</summary>
    [Theory]
    [InlineData(12, 20)]
    [InlineData(18, 30)]
    [InlineData(25, 45)]
    public void Round_lakes_are_compact_and_sized(int min, int max)
    {
        const int w = 80, r = 34, c = 40;
        var carved = 0;
        for (var seed = 1UL; seed <= 40; seed++)
        {
            var grid = new char[w * w];
            var mask = new bool[w * w];
            for (var i = 0; i < grid.Length; i++)
            {
                int dx = i % w - c, dy = i / w - c;
                mask[i] = dx * dx + dy * dy < r * r;
                grid[i] = mask[i] ? 'g' : '~';
            }
            var o = new RiverCarveOptions
            {
                Kinds = [RiverKind.Lake],
                RoundLakes = true,
                LakeMinSize = min,
                LakeMaxSize = max,
                KeepClear = [(new TilePos(c + 26, c), 8)],
            };
            var rivers = RiverCarver.Carve(grid, w, w, i => mask[i], o, new SimRandom(seed, stream: 9));
            if (rivers.Count == 0) continue;
            carved++;
            var river = Assert.Single(rivers);
            Assert.Equal(RiverKind.Lake, river.Kind);
            var lake = river.Lake.ToHashSet();
            Assert.InRange(lake.Count, min, max);
            Assert.True(RiverCarver.CompactLake(lake, w), $"seed {seed}: lake not compact");
            Assert.All(lake, t => Assert.True(TilePos.Orthogonal.Count(d => lake.Contains(t + d.Y * w + d.X)) >= 2));
            var xs = lake.Select(t => t % w).ToList();
            var ys = lake.Select(t => t / w).ToList();
            int bw = xs.Max() - xs.Min() + 1, bh = ys.Max() - ys.Min() + 1;
            Assert.True(Math.Max(bw, bh) <= 1.7 * Math.Min(bw, bh), $"seed {seed}: aspect {bw}x{bh}");
            Assert.All(lake, t => Assert.Equal('l', grid[t]));
            Assert.Contains(river.Path, t => TilePos.Orthogonal.Any(d => lake.Contains(t + d.Y * w + d.X)));
            Assert.True(TouchesSeaAt(mask, river.Path[^1], w));
        }
        Assert.True(carved >= 30, $"only {carved}/40 round lakes carved");
    }

    private static bool TouchesSeaAt(bool[] mask, int i, int w) =>
        TilePos.Orthogonal.Any(d => !mask[(i / w + d.Y) * w + i % w + d.X]);

    [Fact]
    public void Round_lakes_need_room_from_the_coast()
    {
        // A round lake keeps LakeCoastMin tiles of land beyond its radius: with a margin of 9 a radius-9 disc
        // island has no lake centre at all.
        const int w = 30, r = 9, c = 15;
        var grid = new char[w * w];
        var mask = new bool[w * w];
        for (var i = 0; i < grid.Length; i++)
        {
            int dx = i % w - c, dy = i / w - c;
            mask[i] = dx * dx + dy * dy < r * r;
            grid[i] = mask[i] ? 'g' : '~';
        }
        var o = new RiverCarveOptions { Kinds = [RiverKind.Lake], RoundLakes = true, LakeMinSize = 12, LakeMaxSize = 20, LakeCoastMin = 9 };
        Assert.Empty(RiverCarver.Carve(grid, w, w, i => mask[i], o, new SimRandom(3, stream: 1)));
    }

    [Fact]
    public void Default_options_keep_grown_ponds()
    {
        // RoundLakes defaults to false (MapGen and the embedded Four Isles stay byte-identical).
        Assert.False(new RiverCarveOptions().RoundLakes);
        Assert.Equal((3, 9, 4), (new RiverCarveOptions().LakeMinSize, new RiverCarveOptions().LakeMaxSize, new RiverCarveOptions().LakeCoastMin));
    }
}
