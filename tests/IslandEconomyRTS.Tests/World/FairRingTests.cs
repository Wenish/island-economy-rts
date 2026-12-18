using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-019 fair maps for 5–10 players: rigid start clusters (start island or shared two-player continent
/// plus kit islands) copied onto a ring by quarter turns. Sampled seeds keep the suite lean.</summary>
public class FairRingTests
{
    private static MapDefinition Create(IslesMapSpec spec)
    {
        var id = ProceduralMaps.IslesMapId(spec);
        return ProceduralMaps.TryCreate(id) ?? throw new InvalidOperationException($"{id}: {ProceduralMaps.IslesFailure(id)}");
    }

    /// <summary>Tiles of an island (terrain, iron) plus extra marked points, translated to the origin; the smallest
    /// key over the four quarter turns, so quarter-turned copies share the key.</summary>
    private static string Signature(TileMap map, string islandId, params TilePos[] marks)
    {
        var tiles = map.GetIslandTiles(map.GetIslandIndex(islandId));
        string? best = null;
        for (var k = 0; k < 4; k++)
        {
            var pts = tiles.Select(t => (P: RingLayout.Turn(k, t.X, t.Y), C: $"{map.GetTerrain(t)}{(map.HasIron(t) ? "*" : "")}"))
                .Concat(marks.Select(m => (P: RingLayout.Turn(k, m.X, m.Y), C: "mark"))).ToList();
            var mx = pts.Min(p => p.P.X);
            var my = pts.Min(p => p.P.Y);
            var key = string.Join(";", pts.Select(p => $"{p.P.X - mx},{p.P.Y - my},{p.C}").Order(StringComparer.Ordinal));
            if (best is null || string.CompareOrdinal(key, best) < 0) best = key;
        }
        return best!;
    }

    /// <summary>Terrain histogram of the non-water tiles within <paramref name="r"/> of <paramref name="c"/>.</summary>
    private static string NearLand(TileMap map, TilePos c, int r)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (var y = c.Y - r; y <= c.Y + r; y++)
        for (var x = c.X - r; x <= c.X + r; x++)
        {
            var p = new TilePos(x, y);
            if (!map.InBounds(p) || p.DistanceSquared(c) > r * r || map.IsWater(p)) continue;
            var key = map.GetTerrain(p).ToString();
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        return string.Join(",", counts.Select(kv => $"{kv.Key}={kv.Value}"));
    }

    /// <summary>Octile water distances (×10, diagonal 14) from <paramref name="from"/>: close to the Euclidean
    /// route length in every direction, like ship navigation.</summary>
    private static int[] WaterDistances(TileMap map, TilePos from)
    {
        var dist = new int[map.TileCount];
        Array.Fill(dist, int.MaxValue);
        var queue = new PriorityQueue<TilePos, int>();
        dist[map.Index(from)] = 0;
        queue.Enqueue(from, 0);
        while (queue.TryDequeue(out var t, out var d))
        {
            if (d > dist[map.Index(t)]) continue;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                var n = t.Offset(dx, dy);
                if (!map.IsWater(n)) continue;
                var nd = d + (dx != 0 && dy != 0 ? 14 : 10);
                if (nd >= dist[map.Index(n)]) continue;
                dist[map.Index(n)] = nd;
                queue.Enqueue(n, nd);
            }
        }
        return dist;
    }

    private static double Distance(TilePos a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static (double X, double Y) Centroid(TileMap map, string islandId)
    {
        var tiles = map.GetIslandTiles(map.GetIslandIndex(islandId));
        return (tiles.Average(t => t.X), tiles.Average(t => t.Y));
    }

    /// <summary>Fair 5–10: tile-identical start islands and kits (quarter turns, iron and spawn included), equal
    /// neighbour spawn distances (±3), equal spawn distance to the centre trader (±3), identical land within the
    /// personal zone, water route to the centre trader within 8 %, harbours towards the centre.</summary>
    [Theory]
    [InlineData(5, 31, IslandSizeClass.Tiny, IslandSizeClass.Large, 0)]
    [InlineData(6, 32, IslandSizeClass.Small, IslandSizeClass.Medium, 0)]
    [InlineData(7, 33, IslandSizeClass.Tiny, IslandSizeClass.Huge, 0)]
    [InlineData(8, 34, IslandSizeClass.Tiny, IslandSizeClass.Large, 40)]
    [InlineData(9, 35, IslandSizeClass.Medium, IslandSizeClass.Large, 0)]
    [InlineData(10, 36, IslandSizeClass.Tiny, IslandSizeClass.Large, 0)]
    public void Fair_ring_starts_are_identical_and_equidistant(int players, int seed, IslandSizeClass min, IslandSizeClass max, int islands)
    {
        var spec = new IslesMapSpec(IslesMode.Fair, players, seed, islands, min, max);
        var def = Create(spec);
        Assert.Empty(ProceduralIslesTests.CheckMap(def, players));
        Assert.Equal(ProceduralMaps.EstimatedSide(spec), def.Width);
        var map = TileMap.FromDefinition(def);
        var starts = def.StartPositions.OrderBy(s => s.Index).ToList();
        Assert.Equal(players, starts.Count);
        Assert.Equal(Enumerable.Range(1, players).Select(i => $"start_{i}"), starts.Select(s => s.HomeIslandId));

        var home = Signature(map, starts[0].HomeIslandId, starts[0].ShipSpawn);
        var agri = Signature(map, "agri_1");
        var res = Signature(map, "res_1");
        for (var i = 1; i < players; i++)
        {
            Assert.Equal(home, Signature(map, starts[i].HomeIslandId, starts[i].ShipSpawn));
            Assert.Equal(agri, Signature(map, $"agri_{i + 1}"));
            Assert.Equal(res, Signature(map, $"res_{i + 1}"));
        }

        var neighbour = Enumerable.Range(0, players).Select(i => Math.Sqrt(starts[i].ShipSpawn.DistanceSquared(starts[(i + 1) % players].ShipSpawn))).ToList();
        Assert.True(neighbour.Max() - neighbour.Min() <= 3, $"neighbour spawns {string.Join(", ", neighbour.Select(d => d.ToString("F1")))}");
        var centre = Centroid(map, "trader_islet");
        var toTrader = starts.Select(s => Distance(s.ShipSpawn, centre)).ToList();
        Assert.True(toTrader.Max() - toTrader.Min() <= 3, $"spawn to trader {string.Join(", ", toTrader.Select(d => d.ToString("F1")))}");

        var near = NearLand(map, starts[0].ShipSpawn, IslesGenerator.RingNear);
        Assert.All(starts, s => Assert.Equal(near, NearLand(map, s.ShipSpawn, IslesGenerator.RingNear)));

        // Water routes to the centre trader: the detour over the unobstructed octile line differs by at most 8 %.
        var dock = def.Traders[0].Dock;
        var water = WaterDistances(map, dock);
        var detours = starts.Select(s =>
        {
            int dx = Math.Abs(s.ShipSpawn.X - dock.X), dy = Math.Abs(s.ShipSpawn.Y - dock.Y);
            var route = water[map.Index(s.ShipSpawn)];
            return route == int.MaxValue ? double.PositiveInfinity : route / (10.0 * Math.Max(dx, dy) + 4.0 * Math.Min(dx, dy));
        }).ToList();
        Assert.True(detours.Max() <= 1.08 * detours.Min(), $"water detours {string.Join(", ", detours.Select(d => d.ToString("F3")))}");

        // Harbours face the centre: the spawn lies towards the map centre from the home island (within ±60°).
        var mid = ((def.Width - 1) / 2.0, (def.Height - 1) / 2.0);
        foreach (var s in starts)
        {
            var c = Centroid(map, s.HomeIslandId);
            double ax = s.ShipSpawn.X - c.X, ay = s.ShipSpawn.Y - c.Y, bx = mid.Item1 - c.X, by = mid.Item2 - c.Y;
            Assert.True(ax * bx + ay * by >= 0.5 * Math.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by)), $"start {s.Index} harbour faces away");
        }
    }

    /// <summary>Shared fair start for even 6–10 players: p / 2 identical two-player continents (quarter turns), both
    /// regions of a continent exact 180° images (spawns, kits and nearby land identical for every player), the region
    /// promises, and the continents equally spaced on the ring.</summary>
    [Theory]
    [InlineData(6, 41, IslandSizeClass.Tiny)]
    [InlineData(8, 42, IslandSizeClass.Small)]
    [InlineData(10, 43, IslandSizeClass.Tiny)]
    public void Fair_shared_ring_continents_are_identical(int players, int seed, IslandSizeClass min)
    {
        var spec = new IslesMapSpec(IslesMode.Fair, players, seed, 0, min, IslandSizeClass.Huge, true);
        var def = Create(spec);
        Assert.Empty(ProceduralIslesTests.CheckMap(def, players));
        var map = TileMap.FromDefinition(def);
        var starts = def.StartPositions.OrderBy(s => s.Index).ToList();
        for (var i = 0; i < players; i++) Assert.Equal($"mainland_{i / 2 + 1}", starts[i].HomeIslandId);
        Assert.Equal(players / 2, def.Islands.Count(i => i.Id.StartsWith("mainland_", StringComparison.Ordinal)));

        var continent = Signature(map, "mainland_1", starts[0].ShipSpawn, starts[1].ShipSpawn);
        for (var g = 1; g < players / 2; g++)
            Assert.Equal(continent, Signature(map, $"mainland_{g + 1}", starts[2 * g].ShipSpawn, starts[2 * g + 1].ShipSpawn));
        var agri = Signature(map, "agri_1");
        for (var i = 2; i <= players; i++) Assert.Equal(agri, Signature(map, $"agri_{i}"));

        var near = NearLand(map, starts[0].ShipSpawn, IslesGenerator.RingNear);
        Assert.All(starts, s => Assert.Equal(near, NearLand(map, s.ShipSpawn, IslesGenerator.RingNear)));

        var pair = Enumerable.Range(0, players / 2).Select(g => Math.Sqrt(starts[2 * g].ShipSpawn.DistanceSquared(starts[2 * g + 1].ShipSpawn))).ToList();
        Assert.True(pair.Max() - pair.Min() <= 2, $"pair spawns {string.Join(", ", pair)}");
        var mid = ((def.Width - 1) / 2.0, (def.Height - 1) / 2.0);
        var centres = Enumerable.Range(1, players / 2).Select(g => Centroid(map, $"mainland_{g}")).ToList();
        var radii = centres.Select(c => Math.Sqrt((c.X - mid.Item1) * (c.X - mid.Item1) + (c.Y - mid.Item2) * (c.Y - mid.Item2))).ToList();
        Assert.True(radii.Max() - radii.Min() <= 3, $"continent radii {string.Join(", ", radii.Select(r => r.ToString("F1")))}");
    }

    /// <summary>Every fair 5–10 spec of the lobby class combinations is valid at auto and minimum island counts (fair +
    /// shared only for even counts) and fits the 1000-tile limit; a sampled set generates.</summary>
    [Fact]
    public void Fair_ring_specs_are_valid_and_sampled_ones_generate()
    {
        var sampled = new List<IslesMapSpec>();
        for (var min = IslandSizeClass.Tiny; min <= IslandSizeClass.Huge; min++)
        for (var max = IslandSizeClass.Tiny; max <= IslandSizeClass.Huge; max++)
        foreach (var shared in new[] { false, true })
        {
            if (!ProceduralMaps.IsValidIslesClasses(min, max, shared)) continue;
            for (var p = 5; p <= 10; p++)
            {
                var spec = new IslesMapSpec(IslesMode.Fair, p, 50 + p, 0, min, max, shared);
                var valid = ProceduralMaps.IsValidIsles(spec, out var reason);
                Assert.True(valid == !(shared && p % 2 == 1), $"{spec}: {reason}");
                if (!valid) continue;
                Assert.InRange(ProceduralMaps.EstimatedSide(spec), 160, ProceduralMaps.IslesMaxSide);
                Assert.True(ProceduralMaps.IsValidIsles(spec with { Islands = ProceduralMaps.MinIslands(spec) }, out reason), reason);
                if ((p + (int)min + (int)max) % 4 == 0) sampled.Add(p % 3 == 0 ? spec with { Islands = ProceduralMaps.MinIslands(spec) } : spec);
            }
        }
        Assert.True(sampled.Count >= 12, $"{sampled.Count} sampled");
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(sampled, spec =>
        {
            var id = ProceduralMaps.IslesMapId(spec);
            if (ProceduralMaps.TryCreate(id) is not { } def) { errors.Add($"{id}: {ProceduralMaps.IslesFailure(id)}"); return; }
            foreach (var e in ProceduralIslesTests.CheckMap(def, spec.Players)) errors.Add($"{id}: {e}");
        });
        Assert.True(errors.IsEmpty, string.Join("\n", errors.Take(20)));
    }
}
