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
    private static MapDefinition Create(IslesMode mode, int players, int seed,
        IslandSizeClass min = IslandSizeClass.Tiny, IslandSizeClass max = IslandSizeClass.Large, bool shared = false, int islands = 0) =>
        Create(new IslesMapSpec(mode, players, seed, islands, min, max, shared));

    private static MapDefinition Create(IslesMapSpec spec)
    {
        var id = ProceduralMaps.IslesMapId(spec);
        return ProceduralMaps.TryCreate(id) ?? throw new InvalidOperationException($"no map: {ProceduralMaps.IslesFailure(id)}");
    }

    [Fact]
    public void Id_round_trips_and_names_the_map()
    {
        var id = ProceduralMaps.IslesMapId(IslesMode.Random, 3, 4711);
        Assert.Equal("proc_isles_g4_rand_3_4711_a_tl", id);
        Assert.True(ProceduralMaps.TryParseIslesMapId(id, out var mode, out var players, out var seed));
        Assert.Equal((IslesMode.Random, 3, 4711), (mode, players, seed));
        Assert.Equal("proc_isles_g4_fair_4_1234_a_tl", ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Fair, 4, 1234)));
        Assert.Equal("proc_isles_g4_rand_10_42_60_shj",
            ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 10, 42, 60, IslandSizeClass.Small, IslandSizeClass.Huge, true)));
        Assert.Equal("proc_isles_g4_rand_1_9_a_tl", ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 1, 9)));
        Assert.Equal("Generated Isles (fair, 4 players, seed 999999, 20 (auto) islands, tiny–large)", ProceduralMaps.IslesMapName(IslesMode.Fair, 4, 999999));
        Assert.Equal("Generated Isles (random, 1 player, seed 5, 40 islands, large–huge)",
            ProceduralMaps.IslesMapName(new IslesMapSpec(IslesMode.Random, 1, 5, 40, IslandSizeClass.Large, IslandSizeClass.Huge)));
        Assert.True(ProceduralMaps.IsProcedural(id));
        Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 1, 1));
        Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(IslesMode.Random, 11, 1));
        Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 0));
        Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 1, IslandSizeClass.Large, IslandSizeClass.Medium));
        Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 1, IslandSizeClass.Small, IslandSizeClass.Large, shared: true));
    }

    /// <summary>DD-019 id matrix: the 13 lobby class combinations (+ shared start with Huge) × islands {a, 6, 80} ×
    /// players {1, 2, 4, 5, 10}: every valid spec round-trips through its id.</summary>
    [Fact]
    public void Valid_specs_round_trip_through_their_ids()
    {
        var combos = 0;
        for (var min = IslandSizeClass.Tiny; min <= IslandSizeClass.Huge; min++)
        for (var max = IslandSizeClass.Tiny; max <= IslandSizeClass.Huge; max++)
            if (ProceduralMaps.IsValidIslesClasses(min, max)) combos++;
        Assert.Equal(13, combos);
        var valid = 0;
        for (var min = IslandSizeClass.Tiny; min <= IslandSizeClass.Huge; min++)
        for (var max = IslandSizeClass.Tiny; max <= IslandSizeClass.Huge; max++)
        foreach (var shared in new[] { false, true })
        foreach (var mode in new[] { IslesMode.Fair, IslesMode.Random })
        foreach (var islands in new[] { 0, 6, 80 })
        foreach (var players in new[] { 1, 2, 4, 5, 10 })
        {
            var spec = new IslesMapSpec(mode, players, 321, islands, min, max, shared);
            if (!ProceduralMaps.IsValidIsles(spec, out _))
            {
                Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(spec));
                continue;
            }
            valid++;
            var id = ProceduralMaps.IslesMapId(spec);
            Assert.True(ProceduralMaps.TryParseIslesMapId(id, out IslesMapSpec parsed), id);
            Assert.Equal(spec, parsed);
            Assert.InRange(ProceduralMaps.EstimatedSide(spec), 160, ProceduralMaps.IslesMaxSide);
        }
        Assert.True(valid > 200, $"{valid} valid specs");
    }

    [Theory]
    [InlineData("tl", IslandSizeClass.Tiny, IslandSizeClass.Large, false)]
    [InlineData("ts", IslandSizeClass.Tiny, IslandSizeClass.Small, false)]
    [InlineData("th", IslandSizeClass.Tiny, IslandSizeClass.Huge, false)]
    [InlineData("ss", IslandSizeClass.Small, IslandSizeClass.Small, false)]
    [InlineData("mm", IslandSizeClass.Medium, IslandSizeClass.Medium, false)]
    [InlineData("ll", IslandSizeClass.Large, IslandSizeClass.Large, false)]
    [InlineData("lh", IslandSizeClass.Large, IslandSizeClass.Huge, false)]
    [InlineData("thj", IslandSizeClass.Tiny, IslandSizeClass.Huge, true)]
    [InlineData("lhj", IslandSizeClass.Large, IslandSizeClass.Huge, true)]
    public void Class_suffix_round_trips(string suffix, IslandSizeClass min, IslandSizeClass max, bool shared)
    {
        var id = ProceduralMaps.IslesMapId(IslesMode.Fair, 3, 321, min, max, shared);
        Assert.Equal($"proc_isles_g4_fair_3_321_a_{suffix}", id);
        Assert.True(ProceduralMaps.TryParseIslesMapId(id, out var mode, out var players, out var seed, out var pMin, out var pMax, out var pShared));
        Assert.Equal((IslesMode.Fair, 3, 321, min, max, shared), (mode, players, seed, pMin, pMax, pShared));
    }

    [Theory]
    [InlineData("proc_isles_g4_fair_1_5_a_tl")] // fair needs 2+ players (solo maps are random)
    [InlineData("proc_isles_g4_rand_0_5_a_tl")]
    [InlineData("proc_isles_g4_rand_11_5_a_tl")]
    [InlineData("proc_isles_g4_rand_01_5_a_tl")]
    [InlineData("proc_isles_g4_fair_2_0_a_tl")]
    [InlineData("proc_isles_g4_fair_2_007_a_tl")]
    [InlineData("proc_isles_g4_fair_2_1000000_a_tl")]
    [InlineData("proc_isles_g4_fair_2_+5_a_tl")]
    [InlineData("proc_isles_g4_fair_2_ 5_a_tl")]
    [InlineData("proc_isles_g4_fair_2_5x_a_tl")]
    [InlineData("proc_isles_g4_fair_2__a_tl")]
    [InlineData("proc_isles_g4_wild_2_5_a_tl")]
    [InlineData("proc_isles_g4_FAIR_2_5_a_tl")]
    [InlineData("proc_isles_g4_fair_2_5_tl")] // the island count is mandatory
    [InlineData("proc_isles_g4_fair_2_5_A_tl")]
    [InlineData("proc_isles_g4_fair_2_5_08_tl")]
    [InlineData("proc_isles_g4_fair_2_5_5_tl")]
    [InlineData("proc_isles_g4_fair_2_5_81_tl")]
    [InlineData("proc_isles_g4_fair_2_5_100_tl")]
    [InlineData("proc_isles_g4_fair_4_5_10_tl")] // fair 4 players: a multiple of 4
    [InlineData("proc_isles_g4_fair_2_5_7_tl")]
    [InlineData("proc_isles_g4_rand_4_5_6_tl")] // below 3 islands per player
    [InlineData("proc_isles_g4_fair_5_5_a_thj")] // fair shared start with odd 5–9 players
    [InlineData("proc_isles_g4_rand_1_5_a_thj")] // a shared start needs 2+ players
    [InlineData("proc_isles_g4_fair_2_5_a_")]
    [InlineData("proc_isles_g4_fair_2_5_a_tt")]
    [InlineData("proc_isles_g4_fair_2_5_a_hh")]
    [InlineData("proc_isles_g4_fair_2_5_a_lt")]
    [InlineData("proc_isles_g4_fair_2_5_a_TL")]
    [InlineData("proc_isles_g4_fair_2_5_a_tlx")]
    [InlineData("proc_isles_g4_fair_2_5_a_tlj")] // joint start needs huge islands
    [InlineData("proc_isles_g4_fair_2_5_a_thjj")]
    [InlineData("proc_isles_g4_fair_2_5_a_tl_")]
    [InlineData("proc_isles_g3_fair_2_5_sl")] // DD-019 generator: old ids resolve to an unknown map
    [InlineData("proc_isles_g3_fair_2_5_shj")]
    [InlineData("proc_isles_g2_fair_2_5")]
    [InlineData("proc_isles_g4")]
    [InlineData("proc_isles_junk")]
    public void Malformed_ids_are_unknown_maps(string id)
    {
        Assert.False(ProceduralMaps.TryParseIslesMapId(id, out _, out _, out _));
        Assert.Null(ProceduralMaps.TryCreate(id));
        Assert.Null(TestUtil.Content.FindMap(id));
    }

    /// <summary>DD-019 §2–§3: auto island counts, minimum island counts and map sides from the island plan.</summary>
    [Fact]
    public void Island_counts_and_map_sides_follow_the_plan()
    {
        Assert.Equal(60, ProceduralMaps.AutoIslands(1));
        Assert.Equal(12, ProceduralMaps.AutoIslands(2));
        Assert.Equal(20, ProceduralMaps.AutoIslands(4));
        Assert.Equal(50, ProceduralMaps.AutoIslands(10));
        Assert.Equal(16, ProceduralMaps.ResolvedIslands(new IslesMapSpec(IslesMode.Fair, 3, 1))); // 15 rounded up to the fold 4
        Assert.Equal(6, ProceduralMaps.MinIslands(new IslesMapSpec(IslesMode.Random, 1, 1)));
        Assert.Equal(30, ProceduralMaps.MinIslands(new IslesMapSpec(IslesMode.Random, 10, 1)));
        Assert.Equal(12, ProceduralMaps.MinIslands(new IslesMapSpec(IslesMode.Fair, 3, 1)));
        Assert.Equal(23, ProceduralMaps.MinIslands(new IslesMapSpec(IslesMode.Random, 10, 1, 0, IslandSizeClass.Tiny, IslandSizeClass.Huge, true)));
        int Side(IslesMode mode, int p, int islands = 0, IslandSizeClass min = IslandSizeClass.Tiny, IslandSizeClass max = IslandSizeClass.Large) =>
            ProceduralMaps.EstimatedSide(new IslesMapSpec(mode, p, 1, islands, min, max));
        Assert.InRange(Side(IslesMode.Random, 2), 256, 352);
        Assert.InRange(Side(IslesMode.Random, 4), 352, 432);
        Assert.InRange(Side(IslesMode.Random, 10), 576, 672);
        Assert.InRange(Side(IslesMode.Random, 4, 80, IslandSizeClass.Large, IslandSizeClass.Huge), 900, 1000);
        Assert.True(Side(IslesMode.Random, 1) > Side(IslesMode.Random, 2), "solo maps are large (60 islands)");
        Assert.True(Side(IslesMode.Random, 4, 40) > Side(IslesMode.Random, 4, 20));
        Assert.True(Side(IslesMode.Random, 4, 20, IslandSizeClass.Tiny, IslandSizeClass.Huge) > Side(IslesMode.Random, 4, 20));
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
        // The validator's tile map is reused by GetTileMap.
        Assert.Same(TestUtil.Content.GetTileMap(id), TestUtil.Content.GetTileMap(id));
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
    [InlineData("proc_isles_g4_fair_2_1_a_tl", "7BA13B3369525072151B8FC1BAD29EA1E36C22876F020EA2617B309BBE7DC539")]
    [InlineData("proc_isles_g4_fair_4_42_a_th", "042397051BCEB3ADD580EBAF1CEEC3AAEFEAADFA8BAFFFAA7AEFF8B8DF263FA3")]
    [InlineData("proc_isles_g4_rand_3_999999_a_mh", "066D7C4E925452471504DE09008BFEE45F228D6AECE8E95698398019603DDFFC")]
    [InlineData("proc_isles_g4_fair_2_5_a_shj", "35790913FD7FC5033BDF79F8565523D150B62CEF36A4EC188D153C4877E02F09")]
    [InlineData("proc_isles_g4_rand_4_7_a_lhj", "75A0F4346FE38AAD851A596D67CC709C50D5C4C6E3D7E725BA1493FB9B1DD5E9")]
    [InlineData("proc_isles_g4_rand_10_3_a_tl", "3FB23EEED3279E9D28B28166C1B13479136EC92DDFE97B585AFEDDA2B6777AC6")]
    [InlineData("proc_isles_g4_rand_1_9_a_tl", "CF5E071F0373A76EE3133A4B8214F120238FD06FE3DB8C60DABEC00EB7C1139A")]
    [InlineData("proc_isles_g4_fair_6_11_a_tl", "9DC9888FDF42817ACF9F6DA06398039B56DE8D6EB13C459E9DC5B148307D96F6")]
    [InlineData("proc_isles_g4_fair_8_12_a_thj", "4785825C1BEE61FB7C07F1F7BDB55BA5B53630D550A1F41CD8C0A307F36C81FB")]
    public void Generated_maps_match_golden_hashes(string id, string expected)
    {
        var actual = Hash(ProceduralMaps.TryCreate(id) ?? throw new InvalidOperationException(ProceduralMaps.IslesFailure(id)));
        Assert.True(expected == actual, $"{id}: {actual}");
    }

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

    /// <summary>Seed sweep (lobby default tl): every generated map validates, every start island keeps its promises
    /// (land, forest, iron mine faces, quarry rock, building land at the harbour), enough sugarcane islands,
    /// river counts within the size classes. Fair 2–4 and random 1–4 players (20 seeds), random 6 and 10 (5 seeds).</summary>
    [Fact]
    public void Seed_sweep_maps_are_valid_and_keep_their_guarantees()
    {
        var cases = new List<(IslesMode, int, int)>();
        foreach (var mode in new[] { IslesMode.Fair, IslesMode.Random })
        for (var players = mode == IslesMode.Fair ? 2 : 1; players <= 4; players++)
        for (var seed = 1; seed <= 20; seed++)
            cases.Add((mode, players, seed));
        foreach (var players in new[] { 6, 10 })
        for (var seed = 1; seed <= 5; seed++)
            cases.Add((IslesMode.Random, players, seed));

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
        Assert.True(lakeMaps.Count >= cases.Count / 2, $"only {lakeMaps.Count} maps with a lake");
        Assert.True(throughMaps.Count >= cases.Count / 2, $"only {throughMaps.Count} maps with a coast-to-coast river");
        Assert.True(maxMs.Max() < 10000, $"slowest map {maxMs.Max():F0} ms");
    }

    /// <summary>Validator, DD-019 start promises (start class Large, or the largest class below Large, scaled;
    /// shared mainland regions the Large promise), class ranges per island, river counts and lake sizes per class (none
    /// on Tiny islands), one water body for spawns and trader docks.</summary>
    internal static IEnumerable<string> CheckMap(MapDefinition def, int players)
    {
        foreach (var e in ContentValidator.ValidateMapDefinition(TestUtil.Content, def)) yield return e;
        Assert.True(ProceduralMaps.TryParseIslesMapId(def.Id, out IslesMapSpec spec));
        var map = TileMap.FromDefinition(def);
        if (def.StartPositions.Count != players) yield return $"{def.StartPositions.Count} starts";
        if (def.Islands.Count(i => i.Fertilities.Contains("sugarcane")) < players) yield return "too few sugarcane islands";
        var startClass = spec.Max < IslandSizeClass.Large ? spec.Max : IslandSizeClass.Large;
        var promise = StartPromise.For(startClass);

        for (var i = 0; i < map.Islands.Count; i++)
        {
            var island = map.Islands[i];
            var tiles = map.GetIslandTiles(i);
            if (island.Id.StartsWith("trader_islet", StringComparison.Ordinal)) continue;
            var rivers = RiverComponents(map, tiles);
            var mainland = island.Id.StartsWith("mainland_", StringComparison.Ordinal);
            var continent = mainland || (island.Id.StartsWith("great_holm", StringComparison.Ordinal) && spec.Mode == IslesMode.Fair);
            var cls = IslandShapes.ClassOf(tiles.Count);
            var maxRivers = continent ? 8 : IslandPainter.RiversFor(cls).Max;
            if (rivers > maxRivers) yield return $"{island.Id}: {rivers} rivers on {tiles.Count} tiles";
            var (lo, hi) = island.Id.StartsWith("start_", StringComparison.Ordinal) || island.Id == "free_holm" ? (promise.MinLand, promise.MaxLand)
                : mainland ? (2 * StartPromise.Region.MinLand, 4 * 2750)
                : (IslandShapes.Spec(spec.Min).MinLand, IslandShapes.Spec(spec.Max).MaxLand);
            if (tiles.Count < lo || tiles.Count > hi) yield return $"{island.Id}: land {tiles.Count} outside {lo}–{hi}";
            if (island.Id.StartsWith("great_holm", StringComparison.Ordinal) && spec.Max != IslandSizeClass.Huge) yield return $"{island.Id}: huge island";
            var lake = tiles.Count(t => map.GetTerrain(t) == TerrainType.Lake);
            if (lake > 0 && cls == IslandSizeClass.Tiny) yield return $"{island.Id}: lake on a tiny island";
            if (lake > 0 && lake > Math.Max(1, maxRivers) * IslandPainter.LakesFor(cls).Max)
                yield return $"{island.Id}: {lake} lake tiles";
        }

        foreach (var start in def.StartPositions)
        {
            var index = map.GetIslandIndex(start.HomeIslandId);
            var tiles = map.GetIslandTiles(index);
            var rivals = def.StartPositions.Where(o => o.Index != start.Index && o.HomeIslandId == start.HomeIslandId).ToList();
            var (minLand, maxLand, minForest, minRegion) = (promise.MinLand, promise.MaxLand, promise.MinForest, promise.MinHarbourLand);
            if (rivals.Count > 0)
            {
                // Shared mainland: the player's part = tiles nearer to the own spawn than to any rival spawn
                // (the generator's regions are sectors of the lobes; this Voronoi split is close to them).
                tiles = tiles.Where(t => rivals.All(o => t.DistanceSquared(o.ShipSpawn) > t.DistanceSquared(start.ShipSpawn))).ToList();
                (minLand, maxLand, minForest, minRegion) = (StartPromise.Region.MinLand, int.MaxValue, StartPromise.Region.MinForest, StartPromise.Region.MinHarbourLand);
            }
            // Shared continents: the spawn Voronoi split only approximates the generator's regions (which keep the
            // exact promises on the sketch), so the per-player checks allow 15 % slack there.
            var slack = rivals.Count > 0 ? 0.85 : 1.0;
            if (tiles.Count < slack * minLand || tiles.Count > maxLand) yield return $"{start.HomeIslandId}: land {tiles.Count}";
            var forest = tiles.Count(t => map.GetTerrain(t) == TerrainType.Forest);
            if (forest < slack * minForest) yield return $"{start.HomeIslandId}: forest {forest}";
            if (map.IronDeposits(start.HomeIslandId).Count == 0) yield return $"{start.HomeIslandId}: no iron";
            foreach (var o in rivals)
                if (o.ShipSpawn.DistanceSquared(start.ShipSpawn) < 30 * 30) yield return $"start {start.Index}: spawn {o.Index} closer than 30";

            // Largest region of inland building land (grass/forest, rivers and rock cut it): mine and quarry faces.
            var region = LargestRegion(map, tiles);
            if (region.Count < slack * minRegion) yield return $"{start.HomeIslandId}: building region {region.Count}";
            var ironFaces = region.Count(t => TilePos.Orthogonal.Any(d => map.HasIron(t.Offset(d.X, d.Y))));
            var quarryFaces = region.Count(t => TilePos.Orthogonal.Any(d =>
                map.GetTerrain(t.Offset(d.X, d.Y)) == TerrainType.Rock && !map.HasIron(t.Offset(d.X, d.Y))));
            if (ironFaces < 3) yield return $"{start.HomeIslandId}: iron faces {ironFaces}";
            if (quarryFaces < 1) yield return $"{start.HomeIslandId}: no quarry face";
            if (!map.IsWater(start.ShipSpawn)) yield return $"start {start.Index}: spawn on land";
        }

        // Ships leave bays and fjords: every spawn and trader dock lies in the same 4-connected water body.
        var water = WaterBody(map, def.StartPositions[0].ShipSpawn);
        foreach (var p in def.StartPositions.Select(sp => sp.ShipSpawn).Concat(def.Traders.Select(t => t.Dock)))
            if (!water.Contains(p)) yield return $"{p}: not connected by water";
    }

    private static HashSet<TilePos> WaterBody(TileMap map, TilePos start)
    {
        var seen = new HashSet<TilePos> { start };
        var stack = new Stack<TilePos>([start]);
        while (stack.TryPop(out var t))
        foreach (var d in TilePos.Orthogonal)
        {
            var n = t.Offset(d.X, d.Y);
            if (map.InBounds(n) && map.IsWater(n) && seen.Add(n)) stack.Push(n);
        }
        return seen;
    }

    /// <summary>DD-019 class sweep: the 13 lobby combinations (plus the shared start on the 3 huge ones) × mode ×
    /// players (fair 2–4, random 1/2/3/4/6/10; shared 2+) × 2 seeds × islands {auto, minimum} validate and keep the
    /// promises. Largest class Huge always has a huge island (neutral or the shared mainlands).</summary>
    [Fact]
    public void Class_sweep_maps_are_valid_and_keep_their_guarantees()
    {
        var cases = new List<IslesMapSpec>();
        for (var min = IslandSizeClass.Tiny; min <= IslandSizeClass.Huge; min++)
        for (var max = IslandSizeClass.Tiny; max <= IslandSizeClass.Huge; max++)
        foreach (var shared in new[] { false, true })
        {
            if (!ProceduralMaps.IsValidIslesClasses(min, max, shared)) continue;
            foreach (var mode in new[] { IslesMode.Fair, IslesMode.Random })
            foreach (var players in mode == IslesMode.Fair ? new[] { 2, 3, 4 } : new[] { 1, 2, 3, 4, 6, 10 })
            for (var seed = 1; seed <= 2; seed++)
            {
                var spec = new IslesMapSpec(mode, players, 1000 + seed, 0, min, max, shared);
                if (!ProceduralMaps.IsValidIsles(spec, out _)) continue;
                cases.Add(spec);
                cases.Add(spec with { Islands = ProceduralMaps.MinIslands(spec), Seed = 2000 + seed });
            }
        }
        Assert.True(cases.Count > 450, $"{cases.Count} cases");

        var errors = new ConcurrentBag<string>();
        var lakeMaps = new ConcurrentBag<string>();
        Parallel.ForEach(cases, spec =>
        {
            var id = ProceduralMaps.IslesMapId(spec);
            var def = ProceduralMaps.TryCreate(id);
            if (def is null) { errors.Add($"{id}: no map ({ProceduralMaps.IslesFailure(id)})"); return; }
            if (def.Width != ProceduralMaps.EstimatedSide(spec) || def.Height != def.Width) errors.Add($"{id}: size {def.Width}x{def.Height}");
            foreach (var e in CheckMap(def, spec.Players)) errors.Add($"{def.Id}: {e}");
            if (def.Rows.Any(r => r.Contains(RiverCarver.LakeChar))) lakeMaps.Add(id);
            var huge = def.Islands.Count(i => i.Id.StartsWith("great_holm", StringComparison.Ordinal));
            var mainlands = def.Islands.Count(i => i.Id.StartsWith("mainland_", StringComparison.Ordinal));
            if (spec.Max == IslandSizeClass.Huge && huge + mainlands == 0) errors.Add($"{id}: no huge island");
            var expectMainlands = !spec.Shared ? 0 : spec.Mode == IslesMode.Fair ? 1 : ProceduralMaps.MainlandGroups(spec.Players);
            if (mainlands != expectMainlands) errors.Add($"{id}: {mainlands} mainlands");
            if (spec.Shared && def.StartPositions.Any(sp => !sp.HomeIslandId.StartsWith("mainland_", StringComparison.Ordinal))) errors.Add($"{id}: start off the mainland");
            if (spec.Shared && def.StartPositions.GroupBy(sp => sp.HomeIslandId).Any(g => g.Count() > 4)) errors.Add($"{id}: more than 4 players on a mainland");
            if (def.Islands.Count(i => i.Role != IslandRole.Neutral) > ProceduralMaps.ResolvedIslands(spec) + 1) errors.Add($"{id}: {def.Islands.Count} islands");
        });
        Assert.True(errors.IsEmpty, string.Join("\n", errors.Take(20)));
        Assert.True(lakeMaps.Count >= cases.Count / 3, $"only {lakeMaps.Count}/{cases.Count} maps with a lake");
    }

    private static Func<TilePos, TilePos> Rotation(MapDefinition def, int players)
    {
        var w = def.Width;
        return players == 2 ? p => new TilePos(w - 1 - p.X, w - 1 - p.Y) : p => new TilePos(w - 1 - p.Y, p.X);
    }

    /// <summary>DD-018 §6 fair maps with a huge continent (neutral or shared): the whole map including the continent,
    /// its rivers and lakes, iron deposits, spawns and the per-sector trader islets is exactly rotation-symmetric.</summary>
    [Theory]
    [InlineData(2, 5, IslandSizeClass.Small, false)]
    [InlineData(4, 6, IslandSizeClass.Medium, false)]
    [InlineData(2, 7, IslandSizeClass.Tiny, true)]
    [InlineData(3, 8, IslandSizeClass.Large, true)]
    [InlineData(4, 9, IslandSizeClass.Medium, true)]
    public void Fair_continent_maps_are_exactly_symmetric(int players, int seed, IslandSizeClass min, bool shared)
    {
        // Auto island counts give 0 huge islands per sector (round(0.07 · sector) = 0): a centre continent.
        var def = Create(IslesMode.Fair, players, seed, min, IslandSizeClass.Huge, shared);
        var map = TileMap.FromDefinition(def);
        var rot = Rotation(def, players);
        for (var i = 0; i < map.TileCount; i++)
        {
            var p = map.PosOf(i);
            Assert.Equal(map.GetTerrain(p), map.GetTerrain(rot(p)));
        }
        var continent = shared ? "mainland_1" : "great_holm";
        var ci = map.GetIslandIndex(continent);
        Assert.All(map.GetIslandTiles(ci), t => Assert.Equal(ci, map.GetIslandIndex(rot(t))));
        Assert.Contains(map.GetIslandTiles(ci), t => map.GetTerrain(t) == TerrainType.River);
        var iron = map.IronDeposits(continent).ToHashSet();
        Assert.All(iron, t => Assert.Contains(rot(t), iron));
        var docks = def.Traders.Select(t => t.Dock).ToHashSet();
        Assert.Equal(players == 2 ? 2 : 4, docks.Count);
        Assert.All(docks, d => Assert.Contains(rot(d), docks));
        var starts = def.StartPositions.OrderBy(sp => sp.Index).ToList();
        Assert.Equal(players, starts.Count);
        for (var k = 1; k < starts.Count; k++) Assert.Equal(rot(starts[k - 1].ShipSpawn), starts[k].ShipSpawn);
        if (shared)
        {
            Assert.All(starts, sp => Assert.Equal("mainland_1", sp.HomeIslandId));
            Assert.Equal(IslandRole.Start, def.Islands.Single(i => i.Id == "mainland_1").Role);
            // Three players on a fold-4 continent: the fourth sector stays a free shore, nobody else's start.
            if (players == 3) Assert.Equal(3, starts.Select(sp => sp.ShipSpawn).Distinct().Count());
        }
        else
        {
            Assert.DoesNotContain(starts, sp => sp.HomeIslandId == "great_holm");
        }
    }

    /// <summary>DD-018 §6 shared start on random maps: every player starts on the Mainland, each in its own region
    /// keeping the start promises (checked on the generator sketch), harbours ≥ 48 and spawns ≥ 30 apart.</summary>
    [Theory]
    [InlineData(2, 11, IslandSizeClass.Medium)]
    [InlineData(3, 12, IslandSizeClass.Small)]
    [InlineData(4, 13, IslandSizeClass.Large)]
    [InlineData(5, 14, IslandSizeClass.Tiny)]
    [InlineData(10, 15, IslandSizeClass.Tiny)]
    public void Random_shared_start_regions_keep_the_promises(int players, int seed, IslandSizeClass min)
    {
        var def = Create(IslesMode.Random, players, seed, min, IslandSizeClass.Huge, shared: true);
        Assert.Empty(CheckMap(def, players));
        // DD-019: ⌈players / 4⌉ mainlands, players split evenly (10 → 4, 3, 3; 5 → 3, 2) in start index order.
        var groups = ProceduralMaps.MainlandGroups(players);
        var homes = def.StartPositions.OrderBy(sp => sp.Index).GroupBy(sp => sp.HomeIslandId).Select(g => g.Count()).ToList();
        Assert.Equal(groups, homes.Count);
        Assert.Equal(players, homes.Sum());
        Assert.True(homes.Max() - homes.Min() <= 1 && homes.Max() <= 4, string.Join(",", homes));
        Assert.All(def.StartPositions, sp => Assert.StartsWith("mainland_", sp.HomeIslandId));
        Assert.DoesNotContain(def.Islands, i => i.Id.StartsWith("start_", StringComparison.Ordinal));
        var spawns = def.StartPositions.Select(sp => sp.ShipSpawn).ToList();
        for (var a = 0; a < spawns.Count; a++)
        for (var b = a + 1; b < spawns.Count; b++)
            Assert.True(spawns[a].DistanceSquared(spawns[b]) >= IslesGenerator.MinSpawnDistance * IslesGenerator.MinSpawnDistance);
    }

    /// <summary>Region promises and spacing on the continent sketch itself (the generator's own regions).</summary>
    [Theory]
    [InlineData(2, 2)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(2, 1)]
    [InlineData(4, 4)]
    public void Continent_regions_are_disjoint_and_cover_the_lobes(int lobes, int fold)
    {
        for (var seed = 1; seed <= 5; seed++)
        {
            var s = IslandShapes.Continent(lobes, fold, new SimRandom((ulong)seed, 9), (lobes * 2350, lobes * 2750), out var failure);
            Assert.True(s is not null, failure);
            Assert.Equal(lobes, s.Regions.Count);
            var owners = new int[s.T.Length];
            foreach (var r in s.Regions)
            {
                Assert.True(r.Contains(s, r.HarbourPoint.X, r.HarbourPoint.Y), "harbour in region");
                Assert.True(s.IsLand(r.HarbourPoint.Y * s.W + r.HarbourPoint.X), "harbour on land");
                for (var i = 0; i < owners.Length; i++)
                    if (r.Domain![i]) owners[i]++;
            }
            Assert.All(owners, o => Assert.True(o <= 1));
            for (var a = 0; a < lobes; a++)
            for (var b = a + 1; b < lobes; b++)
                Assert.True(s.Regions[a].HarbourPoint.DistanceSquared(s.Regions[b].HarbourPoint) >= 48 * 48, $"harbours {a}/{b}");
            if (fold > 1)
                for (var i = 0; i < s.T.Length; i++)
                    Assert.Equal(s.T[i], s.T[IslandShapes.RotIndex(s.W, fold, 1, i)]);
        }
    }

    /// <summary>DD-019 largest class Huge (random maps): several huge islands spread over the map (7 % of the neutral
    /// islands, at least one), none forced to the centre, start islands are Large.</summary>
    [Fact]
    public void Huge_islands_are_spread_over_random_maps()
    {
        var def = Create(IslesMode.Random, 4, 77, IslandSizeClass.Small, IslandSizeClass.Huge, islands: 60);
        var map = TileMap.FromDefinition(def);
        var huge = def.Islands.Where(i => i.Id.StartsWith("great_holm", StringComparison.Ordinal)).ToList();
        Assert.InRange(huge.Count, 3, 4);
        Assert.Equal("Great Holm", huge[0].Name);
        var centres = new List<(double X, double Y)>();
        foreach (var h in huge)
        {
            Assert.Equal(IslandRole.Resource, h.Role);
            var tiles = map.GetIslandTiles(map.GetIslandIndex(h.Id));
            Assert.InRange(tiles.Count, 4600, 6200);
            centres.Add((tiles.Average(t => t.X), tiles.Average(t => t.Y)));
        }
        // Spread: huge islands far apart from each other (best-candidate sampling).
        for (var a = 0; a < centres.Count; a++)
        for (var b = a + 1; b < centres.Count; b++)
        {
            var dx = centres[a].X - centres[b].X;
            var dy = centres[a].Y - centres[b].Y;
            Assert.True(dx * dx + dy * dy > 150.0 * 150.0, $"huge islands {a}/{b} too close");
        }
        Assert.DoesNotContain(def.StartPositions, s => s.HomeIslandId.StartsWith("great_holm", StringComparison.Ordinal));
        Assert.All(def.Islands, i => Assert.True(map.IsLand(i.Anchor), $"{i.Id} anchor {i.Anchor} in water"));
    }

    /// <summary>DD-019 solo maps: random, one start, auto 60 islands on a large map; several traders.</summary>
    [Fact]
    public void Solo_maps_have_one_start_and_many_islands()
    {
        var def = Create(IslesMode.Random, 1, 9);
        Assert.Empty(CheckMap(def, 1));
        Assert.Single(def.StartPositions);
        Assert.True(def.Islands.Count(i => i.Role != IslandRole.Neutral) >= 50, $"{def.Islands.Count} islands");
        Assert.True(def.Traders.Count >= 2, $"{def.Traders.Count} traders");
        Assert.Equal(ProceduralMaps.EstimatedSide(new IslesMapSpec(IslesMode.Random, 1, 9)), def.Width);
    }

    /// <summary>DD-019 random starts: pairwise ≥ 0.75 · side / √players apart, 10 distinct start names.</summary>
    [Theory]
    [InlineData(4, 21)]
    [InlineData(10, 22)]
    public void Random_starts_are_spread(int players, int seed)
    {
        var def = Create(IslesMode.Random, players, seed);
        Assert.Empty(CheckMap(def, players));
        var map = TileMap.FromDefinition(def);
        var homes = def.StartPositions.Select(sp => map.GetIslandTiles(map.GetIslandIndex(sp.HomeIslandId)))
            .Select(t => (X: t.Average(p => p.X), Y: t.Average(p => p.Y))).ToList();
        var min = 0.75 * def.Width / Math.Sqrt(players) - 12;
        for (var a = 0; a < homes.Count; a++)
        for (var b = a + 1; b < homes.Count; b++)
        {
            var dx = homes[a].X - homes[b].X;
            var dy = homes[a].Y - homes[b].Y;
            Assert.True(dx * dx + dy * dy >= min * min, $"starts {a}/{b} {Math.Sqrt(dx * dx + dy * dy):F0} < {min:F0}");
        }
        Assert.Equal(players, def.Islands.Where(i => i.Role == IslandRole.Start).Select(i => i.Name).Distinct().Count());
    }

    /// <summary>DD-019 placement grid: a cell admitting bound b admits it on every tile of the cell (exact check),
    /// picks are free and deterministic.</summary>
    [Fact]
    public void Placement_grid_cells_are_conservative()
    {
        const int side = 200;
        var grid = new PlacementGrid(side, 6, 7);
        var rng = new SimRandom(3, 4);
        for (var i = 0; i < 12; i++) grid.Add(2L * rng.Next(side), 2L * rng.Next(side) + (i % 2), rng.Next(3, 30));
        foreach (var b in new[] { 4, 10, 25 })
        {
            var checkedCells = 0;
            for (var cy = 0; cy < side / PlacementGrid.Cell; cy++)
            for (var cx = 0; cx < side / PlacementGrid.Cell; cx++)
            {
                var admits = true;
                for (var y = cy * PlacementGrid.Cell; y < (cy + 1) * PlacementGrid.Cell && admits; y++)
                for (var x = cx * PlacementGrid.Cell; x < (cx + 1) * PlacementGrid.Cell && admits; x++)
                    admits = grid.Free(x, y, b);
                if (admits) checkedCells++;
            }
            for (var k = 0; k < 20; k++)
            {
                var p = grid.Pick(b, new SimRandom((ulong)k, 1));
                if (p is null) break;
                Assert.True(grid.Free(p.Value.X, p.Value.Y, b), $"pick {p} for {b}");
                Assert.Equal(p, grid.Pick(b, new SimRandom((ulong)k, 1)));
            }
            // Conservative cells: whenever a cell admits b, some whole cell admits it exactly.
            if (grid.Any(b)) Assert.True(checkedCells > 0);
            Assert.Equal(grid.Any(b), grid.Pick(b, new SimRandom(9, 1)) is not null);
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
