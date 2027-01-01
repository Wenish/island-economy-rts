using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-016/DD-166 river carver on a synthetic round island with an iron mountain and a plain mountain.</summary>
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
            Assert.Equal(rivers.Sum(r => r.Course.Count()), grid.Count(c => c == RiverCarver.RiverChar));
            Assert.Equal(rivers.Sum(r => r.Lake.Length), grid.Count(c => c == RiverCarver.LakeChar));
            foreach (var r in rivers)
            {
                var river = r.Path;
                Assert.InRange(river.Length, 6, 48);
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

    /// <summary>DD-166 source rule per kind: a mountain head lies beside the plain mountain, a lake head beside its lake (only
    /// the head touches it).</summary>
    private static void AssertSource(char[] grid, bool[] mask, CarvedRiver r, string ctx)
    {
        var head = r.Path[0];
        var hp = Pos(head);
        Assert.False(TouchesSea(mask, head), $"{ctx}: source {hp} at the coast");
        if (r.Kind == RiverKind.Mountain)
        {
            Assert.Empty(r.Lake);
            Assert.True(TilePos.Orthogonal.Any(d => IsPlainRock(grid, hp.Offset(d.X, d.Y))), $"{ctx}: mountain river at {hp} without a mountain");
            return;
        }
        Assert.InRange(r.Lake.Length, 12, 20);
        Assert.NotNull(r.Shape);
        Assert.True(LakeOutline.IsNatural(r.Lake.ToHashSet(), W), $"{ctx}: lake shape");
        var lake = r.Lake.Select(Pos).ToHashSet();
        Assert.All(lake, p => Assert.False(TouchesSea(mask, p.Y * W + p.X), $"{ctx}: lake at the coast"));
        foreach (var course in r.Arms.Prepend(r.Path))
        {
            var fork = r.Path.Contains(course[0]) ? false : TilePos.Orthogonal.Any(d => r.Path.Contains(course[0] + d.Y * W + d.X));
            Assert.True(fork || TilePos.Orthogonal.Any(d => lake.Contains(Pos(course[0]).Offset(d.X, d.Y))), $"{ctx}: head {Pos(course[0])} not at the lake");
            foreach (var i in course.Skip(1))
                Assert.False(TilePos.Orthogonal.Any(d => lake.Contains(Pos(i).Offset(d.X, d.Y))), $"{ctx}: river {Pos(i)} runs along the lake");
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

    /// <summary>DD-166: second outflows, forks and inflows occur, stay one tile wide, meet only where they branch off and keep the
    /// split rules (harbour side ≥ 50 % of the land, every other side ≥ 15 %).</summary>
    [Fact]
    public void Arms_and_inflows_follow_the_rules()
    {
        int outflows = 0, forks = 0, inflows = 0;
        for (ulong seed = 1; seed <= 120; seed++)
        {
            var o = Options() with { MaxMouths = 2, OutflowChance = seed % 2, ForkChance = 1, InflowChance = 1, MaxWaterTiles = 90 };
            var (grid, mask, rivers) = Carve(seed, o);
            Assert.InRange(rivers.Sum(r => r.Mouths), 0, 3);
            Assert.True(rivers.Sum(r => r.WaterTiles) <= 90, $"seed {seed}");
            foreach (var r in rivers)
            {
                AssertSource(grid, mask, r, $"seed {seed}");
                Assert.True(r.Mouths <= 2);
                Assert.Equal(r.Course.Count(), r.Course.Distinct().Count());
                foreach (var arm in r.Arms)
                {
                    Assert.True(TouchesSea(mask, arm[^1]), $"seed {seed}: arm does not reach the sea");
                    var at = Array.FindIndex(r.Path, t => Pos(t).ManhattanDistance(Pos(arm[0])) == 1);
                    if (at < 0) { outflows++; Assert.Equal(RiverKind.Lake, r.Kind); }
                    else { forks++; Assert.InRange(at, 3, r.Path.Length - 5); }
                }
                if (r.Inflow.Length > 0)
                {
                    inflows++;
                    Assert.True(TilePos.Orthogonal.Any(d => IsPlainRock(grid, Pos(r.Inflow[0]).Offset(d.X, d.Y))), $"seed {seed}: inflow without a mountain");
                    Assert.True(TilePos.Orthogonal.Any(d => r.Lake.Contains(r.Inflow[^1] + d.Y * W + d.X)), $"seed {seed}: inflow misses the lake");
                    Assert.DoesNotContain(r.Inflow, t => r.Path.Concat(r.Arms.SelectMany(a => a)).Any(k => Pos(k).ManhattanDistance(Pos(t)) == 1));
                    Assert.DoesNotContain(r.Inflow, t => TouchesSea(mask, t));
                }
            }
            if (rivers.All(r => r.Mouths == 1 && r.Inflow.Length == 0)) continue;
            var land = Enumerable.Range(0, W * H).Where(i => mask[i] && grid[i] is 'g' or 'f').Select(Pos).ToHashSet();
            var harbourSide = Flood(Harbour, land.Contains);
            Assert.True(harbourSide.Count >= 0.5 * land.Count, $"seed {seed}: harbour side {harbourSide.Count} of {land.Count}");
        }
        Assert.True(outflows >= 10 && forks >= 3 && inflows >= 5, $"outflows {outflows}, forks {forks}, inflows {inflows}");
    }

    [Fact]
    public void Water_limit_and_single_mouth_leave_arms_out()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            Assert.All(Carve(seed, Options() with { OutflowChance = 1, ForkChance = 1 }).Rivers, r => Assert.Equal(1, r.Mouths));
            Assert.True(Carve(seed, Options() with { MaxMouths = 3, OutflowChance = 1, ForkChance = 1, MaxWaterTiles = 30 }).Rivers.Sum(r => r.WaterTiles) <= 30);
        }
    }

    /// <summary>Shared start islands: an inflow never cuts building land off.</summary>
    [Fact]
    public void Kept_whole_islands_stay_whole()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var (grid, mask, rivers) = Carve(seed, Options(1, 1) with { MountainWeight = 0, InflowChance = 1, KeepWhole = true });
            if (rivers.All(r => r.Inflow.Length == 0)) continue;
            var land = Enumerable.Range(0, W * H).Where(i => mask[i] && grid[i] is 'g' or 'f').Select(Pos).ToHashSet();
            Assert.Equal(land.Count, Flood(Harbour, land.Contains).Count);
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
        var none = RiverCarver.Carve(grid, W, H, i => mask[i], Options() with { LakeWeight = 0 }, new SimRandom(1));
        Assert.Empty(none);
        // Default weights fall back to lake rivers.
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

    /// <summary>DD-166 lakes on a big round island: size in the requested range, a natural outline
    /// (<see cref="LakeOutline.IsNatural"/>), every basic shape of the size occurs, and a river leaves the lake to the sea.</summary>
    [Theory]
    [InlineData(12, 12)]
    [InlineData(12, 18)]
    [InlineData(18, 30)]
    [InlineData(28, 45)]
    public void Lakes_have_natural_shapes_and_the_requested_size(int min, int max)
    {
        const int w = 80, r = 34, c = 40;
        var carved = 0;
        var shapes = new HashSet<LakeShape>();
        var outlines = new HashSet<string>();
        for (var seed = 1UL; seed <= 60; seed++)
        {
            var (grid, mask) = Disc(w, r, c);
            var o = new RiverCarveOptions
            {
                Kinds = [RiverKind.Lake],
                LakeMinSize = min,
                LakeMaxSize = max,
                KeepClear = [(new TilePos(c + 26, c), 8)],
            };
            var rivers = RiverCarver.Carve(grid, w, w, i => mask[i], o, new SimRandom(seed, stream: 9));
            if (rivers.Count == 0) continue;
            carved++;
            var river = Assert.Single(rivers);
            var lake = river.Lake.ToHashSet();
            Assert.InRange(lake.Count, min, max);
            Assert.True(LakeOutline.IsNatural(lake, w), $"seed {seed}: outline");
            shapes.Add(river.Shape!.Value);
            outlines.Add(string.Join(",", river.Lake.Select(t => t - river.Lake[0])));
            Assert.All(lake, t => Assert.Equal('l', grid[t]));
            Assert.Contains(river.Path, t => TilePos.Orthogonal.Any(d => lake.Contains(t + d.Y * w + d.X)));
            Assert.True(TouchesSeaAt(mask, river.Path[^1], w));
        }
        Assert.True(carved >= 50, $"only {carved}/60 lakes carved");
        LakeShape[] expected = max < LakeOutline.BayFrom ? [LakeShape.Step, LakeShape.Bean]
            : min >= LakeOutline.BayFrom ? [LakeShape.Long, LakeShape.Bean, LakeShape.Basins, LakeShape.Angle] : [LakeShape.Step, LakeShape.Bean];
        Assert.Superset(expected.ToHashSet(), shapes);
        Assert.True(outlines.Count >= carved / 4, $"only {outlines.Count} different outlines in {carved} lakes");
    }

    [Theory]
    [InlineData(false, "xxxx", "xxxx", "xxxx")]
    [InlineData(false, ".xx.", "xxxx", "xxxx", ".xx.")] // nearly round
    [InlineData(false, "xxxxxx", "xxxxxx", "x.....")] // one tile wide
    [InlineData(false, "xx.xx", "xx.xx", "xxxxx", "xxxxx")] // bay only one tile wide
    [InlineData(false, "xxxxxxxx", "xxxxxxxx", "..xx....")] // too long
    [InlineData(false, "xx...", "xx...", "...xx", "...xx")] // two pieces
    [InlineData(true, "xxxx..", "xxxxxx", "..xxxx")]
    [InlineData(true, "xx....", "xx....", "xxxxxx", "xxxxxx")]
    public void Natural_outlines_are_neither_round_nor_square(bool expected, params string[] rows)
    {
        const int w = 20;
        var lake = new HashSet<int>();
        for (var y = 0; y < rows.Length; y++)
        for (var x = 0; x < rows[y].Length; x++)
            if (rows[y][x] == 'x') lake.Add((y + 5) * w + x + 5);
        Assert.Equal(expected, LakeOutline.IsNatural(lake, w));
    }

    private static (char[] Grid, bool[] Mask) Disc(int w, int r, int c)
    {
        var grid = new char[w * w];
        var mask = new bool[w * w];
        for (var i = 0; i < grid.Length; i++)
        {
            int dx = i % w - c, dy = i / w - c;
            mask[i] = dx * dx + dy * dy < r * r;
            grid[i] = mask[i] ? 'g' : '~';
        }
        return (grid, mask);
    }

    private static bool TouchesSeaAt(bool[] mask, int i, int w) =>
        TilePos.Orthogonal.Any(d => !mask[(i / w + d.Y) * w + i % w + d.X]);

    [Fact]
    public void Lakes_need_room_from_the_coast()
    {
        // With a margin of 9 tiles a disc island of radius 9 has no place for a lake.
        const int w = 30;
        var (grid, mask) = Disc(w, 9, 15);
        var o = new RiverCarveOptions { Kinds = [RiverKind.Lake], LakeCoastMin = 9 };
        Assert.Empty(RiverCarver.Carve(grid, w, w, i => mask[i], o, new SimRandom(3, stream: 1)));
    }
}
