using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-016 runtime archipelago generator: ids, determinism, symmetry, validator, per-start guarantees.</summary>
public class ProceduralIslesTests
{
    private static MapDefinition Create(IslesMode mode, int players, int seed) =>
        ProceduralMaps.TryCreate(ProceduralMaps.IslesMapId(mode, players, seed)) ?? throw new InvalidOperationException("no map");

    [Fact]
    public void Id_round_trips_and_names_the_map()
    {
        var id = ProceduralMaps.IslesMapId(IslesMode.Random, 3, 4711);
        Assert.Equal("proc_isles_g2_rand_3_4711", id);
        Assert.True(ProceduralMaps.TryParseIslesMapId(id, out var mode, out var players, out var seed));
        Assert.Equal((IslesMode.Random, 3, 4711), (mode, players, seed));
        Assert.Equal("proc_isles_g2_fair_2_1", ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 1));
        Assert.Equal("Generated Isles (fair, 4 players, seed 999999)", ProceduralMaps.IslesMapName(IslesMode.Fair, 4, 999999));
        Assert.True(ProceduralMaps.IsProcedural(id));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 5, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 0));
    }

    [Theory]
    [InlineData("proc_isles_g2_fair_1_5")]
    [InlineData("proc_isles_g2_fair_5_5")]
    [InlineData("proc_isles_g2_fair_2_0")]
    [InlineData("proc_isles_g2_fair_2_007")]
    [InlineData("proc_isles_g2_fair_2_1000000")]
    [InlineData("proc_isles_g2_fair_2_+5")]
    [InlineData("proc_isles_g2_fair_2_ 5")]
    [InlineData("proc_isles_g2_fair_2_5x")]
    [InlineData("proc_isles_g2_fair_2_")]
    [InlineData("proc_isles_g2_fair_22_5")]
    [InlineData("proc_isles_g2_wild_2_5")]
    [InlineData("proc_isles_g1_fair_2_5")] // DD-016 generator: old ids resolve to an unknown map
    [InlineData("proc_isles_g3_fair_2_5")]
    [InlineData("proc_isles_g2_FAIR_2_5")]
    [InlineData("proc_isles_g2")]
    [InlineData("proc_isles_junk")]
    public void Malformed_ids_are_unknown_maps(string id)
    {
        Assert.False(ProceduralMaps.TryParseIslesMapId(id, out _, out _, out _));
        Assert.Null(ProceduralMaps.TryCreate(id));
        Assert.Null(TestUtil.Content.FindMap(id));
    }

    [Fact]
    public void FindMap_generates_once_and_caches()
    {
        var id = ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 77);
        var first = TestUtil.Content.FindMap(id);
        Assert.NotNull(first);
        Assert.Same(first, TestUtil.Content.FindMap(id));
        Assert.Equal(id, first.Id);
        Assert.Equal(ProceduralMaps.IslesMapName(IslesMode.Fair, 2, 77), first.Name);
    }

    private static string Hash(MapDefinition m)
    {
        var sb = new StringBuilder();
        foreach (var r in m.Rows) sb.Append(r).Append('\n');
        foreach (var i in m.Islands)
            sb.Append(i.Id).Append(i.Anchor).Append(string.Join(",", i.IronDeposits)).Append(string.Join(",", i.Fertilities)).Append('\n');
        foreach (var s in m.StartPositions) sb.Append(s.Index).Append(s.ShipSpawn).Append(s.ShipRotationDegrees).Append(s.HomeIslandId).Append('\n');
        foreach (var t in m.Traders) sb.Append(t.Dock).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    [Fact]
    public void Generation_is_deterministic()
    {
        foreach (var (mode, players, seed) in new[] { (IslesMode.Fair, 2, 9), (IslesMode.Random, 4, 123456) })
            Assert.Equal(Hash(Create(mode, players, seed)), Hash(Create(mode, players, seed)));
    }

    /// <summary>Golden hashes: any change to the generator output (on any platform) must bump the generator
    /// version in <see cref="ProceduralMaps.IslesPrefix"/>, because saves and guests regenerate maps by id.</summary>
    [Theory]
    [InlineData(IslesMode.Fair, 2, 1, "DCF5C670218AFA0EE88B395B3EBB0CAB12D2099293BC0130DD4DE8D2E5534F79")]
    [InlineData(IslesMode.Fair, 4, 42, "3DDD39ED6896581B62F77455C53724B0F1AAD3289EE4B8ACC6A65EF11ADC1426")]
    [InlineData(IslesMode.Random, 3, 999999, "E8C6AC31EF438DC09DBF1B5517130F1ECCE511B15E8D4442DEB31FA971AACC84")]
    public void Generated_maps_match_golden_hashes(IslesMode mode, int players, int seed, string expected) =>
        Assert.Equal(expected, Hash(Create(mode, players, seed)));

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 5)]
    [InlineData(4, 8)]
    public void Fair_maps_are_rotationally_symmetric_including_rivers(int players, int seed)
    {
        // First map from this seed on that has rivers (0 rivers per island is a valid roll).
        var def = Enumerable.Range(seed, 20).Select(s => Create(IslesMode.Fair, players, s))
            .First(d => d.Rows.Any(r => r.Contains(RiverCarver.RiverChar)));
        var map = TileMap.FromDefinition(def);
        var w = map.Width;
        Func<TilePos, TilePos> rot = players == 2
            ? p => new TilePos(w - 1 - p.X, w - 1 - p.Y)
            : p => new TilePos(w - 1 - p.Y, p.X);
        for (var i = 0; i < map.TileCount; i++)
        {
            var p = map.PosOf(i);
            Assert.Equal(map.GetTerrain(p), map.GetTerrain(rot(p)));
        }
        Assert.Equal(players, def.StartPositions.Count);
        var homes = def.StartPositions.OrderBy(s => s.Index).ToList();
        for (var k = 1; k < homes.Count; k++)
        {
            Assert.Equal(rot(homes[k - 1].ShipSpawn), homes[k].ShipSpawn);
            var a = map.GetIslandIndex(homes[k - 1].HomeIslandId);
            var b = map.GetIslandIndex(homes[k].HomeIslandId);
            Assert.All(map.GetIslandTiles(a), t => Assert.Equal(b, map.GetIslandIndex(rot(t))));
            Assert.Equal(map.IronDeposits(homes[k - 1].HomeIslandId).Select(rot), map.IronDeposits(homes[k].HomeIslandId));
        }
    }

    [Fact]
    public void Three_player_fair_map_turns_the_fourth_start_island_into_a_free_resource_island()
    {
        var def = Create(IslesMode.Fair, 3, 5);
        Assert.Equal(3, def.StartPositions.Count);
        Assert.Equal(3, def.Islands.Count(i => i.Role == IslandRole.Start));
        var free = Assert.Single(def.Islands, i => i.Id == "free_holm");
        Assert.Equal(IslandRole.Resource, free.Role);
        Assert.DoesNotContain(def.StartPositions, s => s.HomeIslandId == "free_holm");
    }

    /// <summary>Seed sweep (fast): every generated map validates, every start island keeps its promises
    /// (land, forest, iron mine faces, quarry rock, building land at the harbour), enough sugarcane islands,
    /// river counts within the size classes.</summary>
    [Fact]
    public void Seed_sweep_maps_are_valid_and_keep_their_guarantees()
    {
        const int seeds = 50;
        var cases = new List<(IslesMode, int, int)>();
        foreach (var mode in new[] { IslesMode.Fair, IslesMode.Random })
        for (var players = 2; players <= 4; players++)
        for (var seed = 1; seed <= seeds; seed++)
            cases.Add((mode, players, seed));

        var errors = new ConcurrentBag<string>();
        var maxMs = new ConcurrentBag<double>();
        var lakeMaps = new ConcurrentBag<string>();
        var throughMaps = new ConcurrentBag<string>();
        Parallel.ForEach(cases, c =>
        {
            var (mode, players, seed) = c;
            var sw = Stopwatch.StartNew();
            var def = Create(mode, players, seed);
            maxMs.Add(sw.Elapsed.TotalMilliseconds);
            foreach (var e in CheckMap(def, players)) errors.Add($"{def.Id}: {e}");
            var (lakes, through) = SourceKinds(TileMap.FromDefinition(def));
            if (lakes > 0) lakeMaps.Add(def.Id);
            if (through > 0) throughMaps.Add(def.Id);
        });
        Assert.True(errors.IsEmpty, string.Join("\n", errors.Take(20)));
        // DD-017: all three source kinds occur (mountain rivers are the default, lakes and through rivers too).
        Assert.True(lakeMaps.Count >= 30, $"only {lakeMaps.Count} maps with a lake");
        Assert.True(throughMaps.Count >= 30, $"only {throughMaps.Count} maps with a coast-to-coast river");
        Assert.True(maxMs.Max() < 2000, $"slowest map {maxMs.Max():F0} ms");
    }

    internal static IEnumerable<string> CheckMap(MapDefinition def, int players)
    {
        foreach (var e in ContentValidator.ValidateMapDefinition(TestUtil.Content, def)) yield return e;
        var map = TileMap.FromDefinition(def);
        if (def.StartPositions.Count != players) yield return $"{def.StartPositions.Count} starts";
        if (def.Islands.Count(i => i.Fertilities.Contains("sugarcane")) < players) yield return "too few sugarcane islands";

        for (var i = 0; i < map.Islands.Count; i++)
        {
            var island = map.Islands[i];
            var tiles = map.GetIslandTiles(i);
            var rivers = RiverComponents(map, tiles);
            if (rivers > RiverCarver.MaxRiversFor(tiles.Count, island.Settleable)) yield return $"{island.Id}: {rivers} rivers on {tiles.Count} tiles";
        }

        foreach (var start in def.StartPositions)
        {
            var index = map.GetIslandIndex(start.HomeIslandId);
            var tiles = map.GetIslandTiles(index);
            if (tiles.Count is < 1100 or > 1800) yield return $"{start.HomeIslandId}: land {tiles.Count}";
            var forest = tiles.Count(t => map.GetTerrain(t) == TerrainType.Forest);
            if (forest < 150) yield return $"{start.HomeIslandId}: forest {forest}";
            if (map.IronDeposits(start.HomeIslandId).Count == 0) yield return $"{start.HomeIslandId}: no iron";

            // Largest region of inland building land (grass/forest, rivers and rock cut it): mine and quarry faces.
            var region = LargestRegion(map, tiles);
            if (region.Count < 700) yield return $"{start.HomeIslandId}: building region {region.Count}";
            var ironFaces = region.Count(t => TilePos.Orthogonal.Any(d => map.HasIron(t.Offset(d.X, d.Y))));
            var quarryFaces = region.Count(t => TilePos.Orthogonal.Any(d =>
                map.GetTerrain(t.Offset(d.X, d.Y)) == TerrainType.Rock && !map.HasIron(t.Offset(d.X, d.Y))));
            if (ironFaces < 3) yield return $"{start.HomeIslandId}: iron faces {ironFaces}";
            if (quarryFaces < 1) yield return $"{start.HomeIslandId}: no quarry face";
            if (!map.IsWater(start.ShipSpawn)) yield return $"start {start.Index}: spawn on land";
        }
    }

    /// <summary>Lake tiles and coast-to-coast rivers (both river ends at the water) on a map.</summary>
    private static (int Lakes, int Through) SourceKinds(TileMap map)
    {
        var lakes = 0;
        var through = 0;
        var seen = new HashSet<TilePos>();
        for (var i = 0; i < map.TileCount; i++)
        {
            if (map.GetTerrain(i) == TerrainType.Lake) lakes++;
            var s = map.PosOf(i);
            if (map.GetTerrain(i) != TerrainType.River || !seen.Add(s)) continue;
            var seaEnds = 0;
            var stack = new Stack<TilePos>([s]);
            while (stack.TryPop(out var t))
            {
                var river = 0;
                var water = false;
                foreach (var d in TilePos.Orthogonal)
                {
                    var n = t.Offset(d.X, d.Y);
                    if (map.IsWater(n)) water = true;
                    if (!map.InBounds(n) || map.GetTerrain(n) != TerrainType.River) continue;
                    river++;
                    if (seen.Add(n)) stack.Push(n);
                }
                if (river <= 1 && water) seaEnds++;
            }
            if (seaEnds >= 2) through++;
        }
        return (lakes, through);
    }

    private static int RiverComponents(TileMap map, List<TilePos> tiles)
    {
        var seen = new HashSet<TilePos>();
        var count = 0;
        foreach (var s in tiles.Where(t => map.GetTerrain(t) == TerrainType.River))
        {
            if (!seen.Add(s)) continue;
            count++;
            var stack = new Stack<TilePos>([s]);
            while (stack.TryPop(out var t))
            foreach (var d in TilePos.Orthogonal)
            {
                var n = t.Offset(d.X, d.Y);
                if (map.InBounds(n) && map.GetTerrain(n) == TerrainType.River && seen.Add(n)) stack.Push(n);
            }
        }
        return count;
    }

    private static List<TilePos> LargestRegion(TileMap map, List<TilePos> tiles)
    {
        static bool Inland(TileMap m, TilePos t) => m.GetTerrain(t) is TerrainType.Grass or TerrainType.Forest;
        var seen = new HashSet<TilePos>();
        var best = new List<TilePos>();
        foreach (var s in tiles)
        {
            if (!Inland(map, s) || !seen.Add(s)) continue;
            var region = new List<TilePos>();
            var stack = new Stack<TilePos>([s]);
            while (stack.TryPop(out var t))
            {
                region.Add(t);
                foreach (var d in TilePos.Orthogonal)
                {
                    var n = t.Offset(d.X, d.Y);
                    if (map.InBounds(n) && Inland(map, n) && seen.Add(n)) stack.Push(n);
                }
            }
            if (region.Count > best.Count) best = region;
        }
        return best;
    }

    [Fact]
    public void Painter_is_trig_free_value_noise_and_shapes_are_repeatable()
    {
        var a = IslandPainter.Shape(22, new SimRandom(5, stream: 3));
        var b = IslandPainter.Shape(22, new SimRandom(5, stream: 3));
        Assert.Equal(a.T, b.T);
        Assert.InRange(a.Land, 900, 2400);
        Assert.Equal('g', a.T[a.Cy * a.W + a.Cx]);
    }
}
