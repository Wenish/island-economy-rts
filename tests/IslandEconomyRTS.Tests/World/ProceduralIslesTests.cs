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
        Assert.Equal("proc_isles_g7_rand_ns_3_4711_a_tl", id);
        Assert.True(ProceduralMaps.TryParseIslesMapId(id, out var mode, out var players, out var seed));
        Assert.Equal((IslesMode.Random, 3, 4711), (mode, players, seed));
        Assert.Equal("proc_isles_g7_fair_ns_4_1234_a_tl", ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Fair, 4, 1234)));
        Assert.Equal("proc_isles_g7_rand_ns_10_42_60_shj",
            ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 10, 42, 60, IslandSizeClass.Small, IslandSizeClass.Huge, true)));
        Assert.Equal("proc_isles_g7_rand_ns_1_9_a_tl", ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 1, 9)));
        Assert.Equal("Generated Isles (fair, 4 players, seed 999999, 20 (auto) islands, tiny to large, north/south climate)", ProceduralMaps.IslesMapName(IslesMode.Fair, 4, 999999));
        Assert.Equal("Generated Isles (random, 1 player, seed 5, 40 islands, large to huge, fair climate)",
            ProceduralMaps.IslesMapName(new IslesMapSpec(IslesMode.Random, 1, 5, 40, IslandSizeClass.Large, IslandSizeClass.Huge, Climate: ClimateMode.Fair)));
        Assert.Equal("proc_isles_g7_fair_rc_2_8_a_tl", ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Fair, 2, 8, Climate: ClimateMode.Random)));
        Assert.Equal("proc_isles_g7_rand_fc_2_8_a_thj",
            ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 2, 8, 0, IslandSizeClass.Tiny, IslandSizeClass.Huge, true, ClimateMode.Fair)));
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
            var climate = (ClimateMode)((players + islands + (int)min) % 3);
            var spec = new IslesMapSpec(mode, players, 321, islands, min, max, shared, climate);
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
        Assert.Equal($"proc_isles_g7_fair_ns_3_321_a_{suffix}", id);
        Assert.True(ProceduralMaps.TryParseIslesMapId(id, out var mode, out var players, out var seed, out var pMin, out var pMax, out var pShared));
        Assert.Equal((IslesMode.Fair, 3, 321, min, max, shared), (mode, players, seed, pMin, pMax, pShared));
    }

    [Theory]
    [InlineData("proc_isles_g7_fair_ns_1_5_a_tl")] // fair needs 2+ players (solo maps are random)
    [InlineData("proc_isles_g7_rand_ns_0_5_a_tl")]
    [InlineData("proc_isles_g7_rand_ns_11_5_a_tl")]
    [InlineData("proc_isles_g7_rand_ns_01_5_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_0_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_007_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_1000000_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_+5_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_ 5_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_5x_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2__a_tl")]
    [InlineData("proc_isles_g7_wild_ns_2_5_a_tl")]
    [InlineData("proc_isles_g7_FAIR_ns_2_5_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_5_tl")] // the island count is mandatory
    [InlineData("proc_isles_g7_fair_ns_2_5_A_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_5_08_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_5_5_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_5_81_tl")]
    [InlineData("proc_isles_g7_fair_ns_2_5_100_tl")]
    [InlineData("proc_isles_g7_fair_ns_4_5_10_tl")] // fair 4 players: a multiple of 4
    [InlineData("proc_isles_g7_fair_ns_2_5_7_tl")]
    [InlineData("proc_isles_g7_rand_ns_4_5_6_tl")] // below 3 islands per player
    [InlineData("proc_isles_g7_fair_ns_5_5_a_thj")] // fair shared start with odd 5–9 players
    [InlineData("proc_isles_g7_rand_ns_1_5_a_thj")] // a shared start needs 2+ players
    [InlineData("proc_isles_g7_fair_ns_2_5_a_")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_tt")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_hh")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_lt")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_TL")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_tlx")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_tlj")] // joint start needs huge islands
    [InlineData("proc_isles_g7_fair_ns_2_5_a_thjj")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_tl_")]
    [InlineData("proc_isles_g3_fair_2_5_sl")] // DD-019 generator: old ids resolve to an unknown map
    [InlineData("proc_isles_g3_fair_2_5_shj")]
    [InlineData("proc_isles_g2_fair_2_5")]
    [InlineData("proc_isles_g4")]
    [InlineData("proc_isles_g4_fair_2_5_a_tl")] // DD-039 generator g5: g4 ids (no climate) are unknown maps
    [InlineData("proc_isles_g4_rand_1_9_a_tl")]
    [InlineData("proc_isles_g5_fair_ns_2_5_a_tl")] // DD-090 generator g6: g5 ids (small ridges) are unknown maps
    [InlineData("proc_isles_g5_rand_ns_10_1_80_lh")]
    [InlineData("proc_isles_g6_fair_ns_2_5_a_tl")] // DD-166 generator g7: g6 ids (rivers without a source) are unknown maps
    [InlineData("proc_isles_g7_fair_2_5_a_tl")] // the climate token is mandatory
    [InlineData("proc_isles_g7_fair_xx_2_5_a_tl")]
    [InlineData("proc_isles_g7_fair_NS_2_5_a_tl")]
    [InlineData("proc_isles_g7_fair_ns_rc_2_5_a_tl")]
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
            sb.Append(i.Id).Append(i.Anchor).Append(string.Join(",", i.IronDeposits)).Append(string.Join(",", i.Fertilities))
                .Append(i.GoldDeposits.Count > 0 ? "|gold " + string.Join(",", i.GoldDeposits) : "").Append('\n');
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
    /// version in <see cref="ProceduralMaps.IslesPrefix"/>, because saves and guests regenerate maps by id. DD-044 gold
    /// deposits changed these hashes without a bump: terrain, iron, fertilities and starts stayed identical (the
    /// hashes without gold matched), and the content hash change already rejects older saves.</summary>
    [Theory]
    [InlineData("proc_isles_g7_fair_ns_2_1_a_tl", "DF968385A14D761D89BCC20F410E7DFC921E7AF467235B9823FFAE2147ACD643")]
    [InlineData("proc_isles_g7_fair_ns_4_42_a_th", "C9CD81DA11070CACCA16311F65F2DE540B45C86CE21B3F8811D0C234D5110EF2")]
    [InlineData("proc_isles_g7_rand_ns_3_999999_a_mh", "9E604E24319647DBE8B2B573DB968658FAD584ADD6BD91C2E19BBFECB57E2D0D")]
    [InlineData("proc_isles_g7_fair_ns_2_5_a_shj", "23BD81B4A6AA269AF08B3444A1098E9BBBB65C4F5E3862D60666A80151C7212B")]
    [InlineData("proc_isles_g7_rand_ns_4_7_a_lhj", "ED10D5E26C8BE6A787AC3F460EFF65A7195BDAD97EECAE48686D60BE13986A16")]
    [InlineData("proc_isles_g7_rand_ns_10_3_a_tl", "BD35E5E13FDE051DF8B87D9049EE6B2C5CDA9DB8F402C3639F748D22CC824C89")]
    [InlineData("proc_isles_g7_rand_ns_1_9_a_tl", "F09746C0163A634D1BABADBC9F87EFA0365AC9A7769B69BE6C0666C6E84B2EC2")]
    [InlineData("proc_isles_g7_fair_ns_6_11_a_tl", "8E8DA559DE3F6C19FEE71E498FDCF2ED0549C1E531B2092E63C1E3AF4ECA27C4")]
    [InlineData("proc_isles_g7_fair_ns_8_12_a_thj", "68B1CA485321D55F7A4BC448E1442065EDB5730E75FBAEA48AE893E38B8C9D93")]
    [InlineData("proc_isles_g7_fair_rc_4_42_a_th", "EFC580E56D4D367CDF031706B06D33CB3405EF184533734EA6000C285EDA7634")]
    [InlineData("proc_isles_g7_fair_fc_2_5_a_shj", "95EB98DC2C1FEEAE43CE0AA36B0B2E9FCEF052E13D47CF1C6EB29B486E3F2577")]
    [InlineData("proc_isles_g7_rand_rc_3_999999_a_mh", "9B73AA3B82531AC21E03CEA8F58FB8DBCB56734E467F28CAD8E028FB884D9421")]
    [InlineData("proc_isles_g7_rand_fc_4_7_a_lhj", "9A1D8F3D840AD3A8814A09A8BBBDBE81CE165819FCD8505EA84D990E4F5D7A05")]
    [InlineData("proc_isles_g7_fair_fc_6_11_a_tl", "1FFCCE30A408C5DDF580C2DB61F0FDFDD7CC861F17D2256B8B2C444A541AE06C")]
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
        var water = new ConcurrentBag<IslandWater>();
        Parallel.ForEach(cases, c =>
        {
            var (mode, players, seed) = c;
            var sw = Stopwatch.StartNew();
            var def = Create(new IslesMapSpec(mode, players, seed, Climate: (ClimateMode)(seed % 3)));
            maxMs.Add(sw.Elapsed.TotalMilliseconds);
            foreach (var e in CheckMap(def, players)) errors.Add($"{def.Id}: {e}");
            var islands = Water(TileMap.FromDefinition(def)).ToList();
            foreach (var i in islands) water.Add(i);
            if (islands.Any(i => i.Lakes > 0)) lakeMaps.Add(def.Id);
        });
        Assert.True(errors.IsEmpty, string.Join("\n", errors.Take(20)));
        Assert.True(lakeMaps.Count >= cases.Count / 2, $"only {lakeMaps.Count} maps with a lake");
        AssertWater(water);
        Assert.True(maxMs.Max() < 10000, $"slowest map {maxMs.Max():F0} ms");
    }

    /// <summary>Validator, DD-019 start promises (start class Large, or the largest class below Large, scaled;
    /// shared mainland regions the Large promise), class ranges per island, river counts and lake sizes per class, one water body for spawns and trader docks.</summary>
    internal static IEnumerable<string> CheckMap(MapDefinition def, int players)
    {
        foreach (var e in ContentValidator.ValidateMapDefinition(TestUtil.Content, def)) yield return e;
        Assert.True(ProceduralMaps.TryParseIslesMapId(def.Id, out IslesMapSpec spec));
        var map = TileMap.FromDefinition(def);
        if (def.StartPositions.Count != players) yield return $"{def.StartPositions.Count} starts";
        // DD-039: tobacco and spices (citizens) on every map; sugarcane on ≥ players islands, except north/south maps
        // with fewer northern islands, where then every non-start island with a northern crop carries sugarcane.
        foreach (var crop in new[] { "tobacco", "spices", "sugarcane" })
            if (!def.Islands.Any(i => i.Fertilities.Contains(crop))) yield return $"no {crop}";
        if (def.Islands.Count(i => i.Fertilities.Contains("sugarcane")) < players
            && (spec.Climate != ClimateMode.NorthSouth || def.Islands.Any(i => i.Role is not (IslandRole.Start or IslandRole.Neutral)
                && i.Fertilities.Any(f => f is "tobacco" or "grapes") && !i.Fertilities.Contains("sugarcane"))))
            yield return "too few sugarcane islands";
        var startClass = spec.Max < IslandSizeClass.Large ? spec.Max : IslandSizeClass.Large;
        var promise = StartPromise.For(startClass);

        for (var i = 0; i < map.Islands.Count; i++)
        {
            var island = map.Islands[i];
            var tiles = map.GetIslandTiles(i);
            if (island.Id.StartsWith("trader_islet", StringComparison.Ordinal)) continue;
            var rivers = RiversToTheSea(map, tiles);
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

            // Largest region of inland building land (grass/forest, rivers and rock cut it): mine and quarry sites (DD-090).
            var region = LargestRegion(map, tiles);
            if (region.Count < slack * minRegion) yield return $"{start.HomeIslandId}: building region {region.Count}";
            var open = region.ToHashSet();
            var rock = map.GetIslandTiles(index).Where(t => map.GetTerrain(t) == TerrainType.Rock).ToList();
            int Sites(bool iron) => MountainSites.Count(rock.Where(t => map.HasIron(t) == iron).ToList(),
                t => map.InBounds(t) && map.GetTerrain(t) == TerrainType.Rock && map.HasIron(t) == iron, open.Contains).Total;
            var (ironSites, quarrySites) = (Sites(iron: true), Sites(iron: false));
            if (ironSites < IslesGuarantees.MinIronSites) yield return $"{start.HomeIslandId}: iron sites {ironSites}";
            if (quarrySites < IslesGuarantees.MinQuarrySites) yield return $"{start.HomeIslandId}: quarry sites {quarrySites}";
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
                // DD-039: the climate modes rotate through the sweep.
                var spec = new IslesMapSpec(mode, players, 1000 + seed, 0, min, max, shared, (ClimateMode)((players + seed + (int)min + (int)max) % 3));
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

    /// <summary>Rivers and lakes of one island. Outflows: lakes by number of rivers to the sea, Forks: river tiles with three river
    /// neighbours, Inflows: rivers that end in a lake.</summary>
    private sealed record IslandWater(IslandSizeClass Class, int Land, int Tiles, int Rivers, int Lakes, int SingleOutflow, int MoreOutflows, int Forks, int Inflows);

    private static IEnumerable<IslandWater> Water(TileMap map)
    {
        var body = new Dictionary<TilePos, int>();
        for (var i = 0; i < map.Islands.Count; i++)
        {
            var tiles = map.GetIslandTiles(i);
            if (tiles.Count < IslandShapes.Spec(IslandSizeClass.Tiny).MinLand) continue;
            var isle = map.Islands[i].Id;
            if (isle.StartsWith("mainland_", StringComparison.Ordinal) || isle.StartsWith("trader_islet", StringComparison.Ordinal)) continue;
            var outflows = new Dictionary<int, int>();
            foreach (var t in tiles.Where(t => map.GetTerrain(t) == TerrainType.Lake && !body.ContainsKey(t)))
            {
                foreach (var l in Component(map, t)) body[l] = outflows.Count + 1;
                outflows[outflows.Count + 1] = 0;
            }
            int rivers = 0, forks = 0, inflows = 0;
            var seen = new HashSet<TilePos>();
            foreach (var t in tiles.Where(t => map.GetTerrain(t) == TerrainType.River))
            {
                if (seen.Contains(t)) continue;
                rivers++;
                var river = Component(map, t);
                seen.UnionWith(river);
                forks += river.Count(r => TilePos.Orthogonal.Count(d => river.Contains(r.Offset(d.X, d.Y))) > 2);
                var lakes = river.SelectMany(r => TilePos.Orthogonal.Select(d => r.Offset(d.X, d.Y))).Where(n => map.GetTerrain(n) == TerrainType.Lake).Select(n => body[n]).ToHashSet();
                if (!river.Any(r => TilePos.Orthogonal.Any(d => map.IsWater(r.Offset(d.X, d.Y))))) inflows++;
                else foreach (var l in lakes) outflows[l]++;
            }
            yield return new IslandWater(IslandShapes.ClassOf(tiles.Count), tiles.Count, tiles.Count(t => map.GetTerrain(t) is TerrainType.River or TerrainType.Lake),
                rivers, outflows.Count, outflows.Values.Count(n => n == 1), outflows.Values.Count(n => n > 1), forks, inflows);
        }
    }

    /// <summary>DD-166: rivers and lakes take hardly more building land than before, nearly every island has a river, and all kinds of
    /// river systems occur. Mountain → lake → sea only on large islands.</summary>
    private static void AssertWater(IReadOnlyCollection<IslandWater> islands)
    {
        foreach (var (cls, maxShare) in new[] { (IslandSizeClass.Tiny, 2.5), (IslandSizeClass.Small, 4.0), (IslandSizeClass.Medium, 3.8), (IslandSizeClass.Large, 3.2) })
        {
            var of = islands.Where(i => i.Class == cls).ToList();
            var share = 100.0 * of.Sum(i => i.Tiles) / of.Sum(i => i.Land);
            var withRiver = 100.0 * of.Count(i => i.Rivers > 0) / of.Count;
            Assert.True(share <= maxShare, $"{cls}: {share:F2} % water on {of.Count} islands");
            if (cls == IslandSizeClass.Tiny) Assert.InRange(withRiver, 30, 45);
            else Assert.True(withRiver >= 90, $"{cls}: {withRiver:F0} % of {of.Count} islands with a river");
            Assert.All(of, i => Assert.True(i.Tiles <= IslandPainter.MaxWaterShare(cls) * i.Land * 1.02, $"{cls}: {i.Tiles} water tiles on {i.Land}"));
        }
        var lakes = islands.Sum(i => i.Lakes);
        Assert.InRange((double)islands.Sum(i => i.SingleOutflow) / lakes, 0.6, 0.9);
        Assert.InRange((double)islands.Sum(i => i.MoreOutflows) / lakes, 0.1, 0.4);
        Assert.Contains(islands, i => i.Forks > 0);
        Assert.Contains(islands, i => i.Inflows > 0);
        Assert.DoesNotContain(islands, i => i.Inflows > 0 && i.Class < IslandSizeClass.Large);
    }

    private static HashSet<TilePos> Component(TileMap map, TilePos start)
    {
        var kind = map.GetTerrain(start);
        var seen = new HashSet<TilePos> { start };
        var stack = new Stack<TilePos>([start]);
        while (stack.TryPop(out var t))
        foreach (var d in TilePos.Orthogonal)
        {
            var n = t.Offset(d.X, d.Y);
            if (map.InBounds(n) && map.GetTerrain(n) == kind && seen.Add(n)) stack.Push(n);
        }
        return seen;
    }

    private static int RiversToTheSea(TileMap map, List<TilePos> tiles)
    {
        var seen = new HashSet<TilePos>();
        var count = 0;
        foreach (var s in tiles.Where(t => map.GetTerrain(t) == TerrainType.River))
        {
            if (seen.Contains(s)) continue;
            var river = Component(map, s);
            seen.UnionWith(river);
            if (river.Any(t => TilePos.Orthogonal.Any(d => map.IsWater(t.Offset(d.X, d.Y))))) count++;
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

    // ------------------------------------------------------------------ DD-039 climate modes

    private static MapDefinition Create(IslesMode mode, int players, int seed, ClimateMode climate,
        IslandSizeClass min = IslandSizeClass.Tiny, IslandSizeClass max = IslandSizeClass.Large, bool shared = false) =>
        Create(new IslesMapSpec(mode, players, seed, 0, min, max, shared, climate));

    private static readonly string[] NorthCrops = ["tobacco", "grapes", "sugarcane"];
    private static readonly string[] SouthCrops = ["cocoa", "cotton", "spices"];

    /// <summary>The climate runs on its own stream: same terrain, islands and starts in every mode, only the
    /// plantation fertilities differ; grain everywhere, nothing on trader islets; same id → same map.</summary>
    [Theory]
    [InlineData(IslesMode.Random, 4, 7)]
    [InlineData(IslesMode.Fair, 2, 9)]
    public void Climate_changes_only_plantation_fertilities_and_is_deterministic(IslesMode mode, int players, int seed)
    {
        var maps = new[] { ClimateMode.NorthSouth, ClimateMode.Random, ClimateMode.Fair }
            .Select(c => Create(mode, players, seed, c)).ToList();
        foreach (var m in maps)
        {
            Assert.Equal(maps[0].Rows, m.Rows);
            Assert.Equal(maps[0].Islands.Select(i => (i.Id, i.Anchor)), m.Islands.Select(i => (i.Id, i.Anchor)));
            Assert.Equal(maps[0].StartPositions.Select(s => s.ShipSpawn), m.StartPositions.Select(s => s.ShipSpawn));
            Assert.All(m.Islands, i => Assert.Equal(i.Role == IslandRole.Neutral, !i.Fertilities.Contains("grain")));
            Assert.All(m.Islands.Where(i => i.Role == IslandRole.Neutral), i => Assert.Empty(i.Fertilities));
            Assert.Equal(Hash(m), Hash(ProceduralMaps.TryCreate(m.Id)!));
        }
        string Ferts(MapDefinition m) => string.Join(";", m.Islands.Select(i => string.Join(",", i.Fertilities)));
        Assert.NotEqual(Ferts(maps[0]), Ferts(maps[1]));
        Assert.NotEqual(Ferts(maps[0]), Ferts(maps[2]));
    }

    /// <summary>North/south (DD-039): islands clearly in the northern half carry only tobacco/grapes/sugarcane,
    /// islands clearly in the southern half only cocoa/cotton/spices (12 tiles slack around the centre line, where the
    /// generator's sketch centre and the tile average may disagree); start islands one crop each.</summary>
    [Theory]
    [InlineData(IslesMode.Random, 1, 9)]
    [InlineData(IslesMode.Random, 4, 21)]
    [InlineData(IslesMode.Fair, 2, 3)]
    [InlineData(IslesMode.Fair, 4, 8)]
    [InlineData(IslesMode.Fair, 6, 11)]
    public void North_south_climate_follows_the_island_position(IslesMode mode, int players, int seed)
    {
        var def = Create(mode, players, seed, ClimateMode.NorthSouth);
        Assert.Empty(CheckMap(def, players));
        var map = TileMap.FromDefinition(def);
        var (north, south) = (0, 0);
        foreach (var island in def.Islands.Where(i => i.Role != IslandRole.Neutral))
        {
            var y = map.GetIslandTiles(map.GetIslandIndex(island.Id)).Average(t => t.Y);
            var plantation = island.Fertilities.Where(f => f != "grain").ToList();
            if (island.Role == IslandRole.Start && !island.Id.StartsWith("mainland_", StringComparison.Ordinal)) Assert.Single(plantation);
            if (y < def.Height / 2.0 - 12)
            {
                north++;
                Assert.All(plantation, f => Assert.Contains(f, NorthCrops));
            }
            else if (y > def.Height / 2.0 + 12)
            {
                south++;
                Assert.All(plantation, f => Assert.Contains(f, SouthCrops));
            }
        }
        Assert.True(north > 0 && south > 0, $"{north} north, {south} south islands");
    }

    /// <summary>Random climate (DD-039): no zones, all six crops occur and some island carries a crop of the other
    /// half.</summary>
    [Fact]
    public void Random_climate_ignores_the_zones()
    {
        var def = Create(IslesMode.Random, 4, 21, ClimateMode.Random);
        Assert.Empty(CheckMap(def, 4));
        var map = TileMap.FromDefinition(def);
        Assert.All(ProceduralMaps.PlantationCrops, c => Assert.Contains(def.Islands, i => i.Fertilities.Contains(c)));
        Assert.Contains(def.Islands.Where(i => i.Role != IslandRole.Neutral), island =>
        {
            var y = map.GetIslandTiles(map.GetIslandIndex(island.Id)).Average(t => t.Y);
            return y < def.Height / 2.0 - 12 ? island.Fertilities.Intersect(SouthCrops).Any()
                : y > def.Height / 2.0 + 12 && island.Fertilities.Intersect(NorthCrops).Any();
        });
    }

    /// <summary>Squared distance from every start's spawn to the nearest land tile of an island with that crop.</summary>
    private static Dictionary<string, int>[] NearestCrop(MapDefinition def)
    {
        var map = TileMap.FromDefinition(def);
        var starts = def.StartPositions.OrderBy(s => s.Index).ToList();
        var result = starts.Select(_ => new Dictionary<string, int>()).ToArray();
        foreach (var island in def.Islands.Where(i => i.Role != IslandRole.Neutral))
        {
            var tiles = map.GetIslandTiles(map.GetIslandIndex(island.Id));
            for (var p = 0; p < starts.Count; p++)
            {
                var d = tiles.Min(t => t.DistanceSquared(starts[p].ShipSpawn));
                foreach (var c in island.Fertilities.Where(f => f != "grain"))
                    result[p][c] = Math.Min(result[p].GetValueOrDefault(c, int.MaxValue), d);
            }
        }
        return result;
    }

    /// <summary>Fair climate on fair 2–4 layouts (DD-039): every player reaches every plantation crop, each at
    /// exactly the same distance; all start islands carry the same crop.</summary>
    [Theory]
    [InlineData(2, 5, IslandSizeClass.Large, false)]
    [InlineData(3, 6, IslandSizeClass.Large, false)]
    [InlineData(4, 7, IslandSizeClass.Large, false)]
    [InlineData(4, 9, IslandSizeClass.Huge, true)]
    public void Fair_climate_gives_every_player_every_crop_at_the_same_distance(int players, int seed, IslandSizeClass max, bool shared)
    {
        var def = Create(IslesMode.Fair, players, seed, ClimateMode.Fair, IslandSizeClass.Tiny, max, shared);
        Assert.Empty(CheckMap(def, players));
        var nearest = NearestCrop(def);
        foreach (var crop in ProceduralMaps.PlantationCrops)
        {
            Assert.All(nearest, n => Assert.True(n.ContainsKey(crop), crop));
            Assert.Single(nearest.Select(n => n[crop]).Distinct());
        }
        var startCrops = def.Islands.Where(i => i.Role == IslandRole.Start)
            .Select(i => string.Join(",", i.Fertilities)).Distinct().ToList();
        Assert.Single(startCrops);
    }

    /// <summary>Fair climate on the fair ring and on random layouts (DD-039): every player has every plantation crop
    /// on one of its few nearest islands (ring: inside its own start cluster; random: its Voronoi cell).</summary>
    [Theory]
    [InlineData(IslesMode.Fair, 6, 11, false)]
    [InlineData(IslesMode.Fair, 8, 12, true)]
    [InlineData(IslesMode.Random, 4, 21, false)]
    [InlineData(IslesMode.Random, 10, 4, false)]
    [InlineData(IslesMode.Random, 4, 7, true)]
    public void Fair_climate_puts_every_crop_near_every_player(IslesMode mode, int players, int seed, bool shared)
    {
        var def = Create(mode, players, seed, ClimateMode.Fair, IslandSizeClass.Tiny, shared ? IslandSizeClass.Huge : IslandSizeClass.Large, shared);
        Assert.Empty(CheckMap(def, players));
        var map = TileMap.FromDefinition(def);
        var others = def.Islands.Where(i => i.Role is not (IslandRole.Neutral or IslandRole.Start)).ToList();
        foreach (var start in def.StartPositions)
        {
            var near = others.OrderBy(i => map.GetIslandTiles(map.GetIslandIndex(i.Id)).Min(t => t.DistanceSquared(start.ShipSpawn)))
                .Take(6).SelectMany(i => i.Fertilities).ToHashSet();
            Assert.All(ProceduralMaps.PlantationCrops, c => Assert.True(near.Contains(c), $"start {start.Index}: no {c} nearby"));
        }
    }

    /// <summary>DD-044 gold: rare (one gold mountain per player on random maps, one rotation/cluster group on fair
    /// maps), always on a plain mountain (never sharing a mountain with iron, the TileMap would reject that), and on
    /// fair layouts every player's nearest gold is exactly as far from its ship spawn.</summary>
    [Theory]
    [InlineData(IslesMode.Fair, 2, 3, false)]
    [InlineData(IslesMode.Fair, 4, 8, false)]
    [InlineData(IslesMode.Fair, 3, 5, false)]
    [InlineData(IslesMode.Fair, 6, 11, false)]
    [InlineData(IslesMode.Fair, 8, 12, true)]
    [InlineData(IslesMode.Fair, 2, 5, true)]
    [InlineData(IslesMode.Random, 4, 21, false)]
    [InlineData(IslesMode.Random, 1, 9, false)]
    [InlineData(IslesMode.Random, 4, 7, true)]
    public void Gold_is_rare_on_plain_mountains_and_fair_maps_give_every_player_equal_access(IslesMode mode, int players, int seed, bool shared)
    {
        var def = Create(mode, players, seed, IslandSizeClass.Tiny, shared ? IslandSizeClass.Huge : IslandSizeClass.Large, shared);
        var map = TileMap.FromDefinition(def);
        var gold = def.Islands.SelectMany(i => i.GoldDeposits).ToList();
        Assert.NotEmpty(gold);
        Assert.InRange(gold.Count, 1, Math.Max(players, 4));
        Assert.All(gold, g =>
        {
            Assert.Equal(TerrainType.Rock, map.GetTerrain(g));
            Assert.True(map.HasGold(g));
            Assert.False(map.HasIron(g));
            Assert.Contains(TilePos.Orthogonal, d => map.IsBuildable(g.Offset(d.X, d.Y)) || map.GetTerrain(g.Offset(d.X, d.Y)) == TerrainType.Rock);
        });
        Assert.Contains(Enumerable.Range(0, map.TileCount).Select(map.PosOf), t => map.HasGold(t)
            && TilePos.Orthogonal.Any(d => map.IsBuildable(t.Offset(d.X, d.Y))));
        if (mode == IslesMode.Fair)
        {
            var nearest = def.StartPositions.Select(s => gold.Min(g => g.DistanceSquared(s.ShipSpawn))).Distinct().ToList();
            Assert.True(nearest.Count == 1, $"nearest gold per player differs: {string.Join(",", nearest)}");
        }
        else
        {
            Assert.Equal(players, gold.Count);
        }
        Assert.Equal(gold, Create(mode, players, seed, IslandSizeClass.Tiny, shared ? IslandSizeClass.Huge : IslandSizeClass.Large, shared)
            .Islands.SelectMany(i => i.GoldDeposits));
    }

    [Fact]
    public void Performance_grid_has_a_single_gold_mountain()
    {
        var map = TileMap.FromDefinition(ProceduralMaps.TryCreate(ProceduralMaps.PerfMapId(3))!);
        var gold = map.Islands.SelectMany(i => i.GoldDeposits).ToList();
        Assert.Equal(ProceduralMaps.PerfIslandCorner(0, 0).Offset(18, 17), Assert.Single(gold));
        Assert.Single(map.GoldDeposits(ProceduralMaps.PerfIslandId(0, 0)));
        Assert.True(map.HasGold(gold[0]));
        Assert.False(map.HasIron(gold[0]));
    }

    [Fact]
    public void Performance_grid_islands_carry_every_fertility()
    {
        var def = ProceduralMaps.TryCreate(ProceduralMaps.PerfMapId(2))!;
        Assert.All(def.Islands.Where(i => i.Settleable), i =>
            Assert.Equal(TestUtil.Content.Fertilities.Select(f => f.Id).Order(), i.Fertilities.Order()));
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
