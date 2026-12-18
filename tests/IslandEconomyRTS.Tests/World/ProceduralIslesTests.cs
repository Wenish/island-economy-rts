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
        IslandSizeClass min = IslandSizeClass.Small, IslandSizeClass max = IslandSizeClass.Large, bool shared = false)
    {
        var id = ProceduralMaps.IslesMapId(mode, players, seed, min, max, shared);
        return ProceduralMaps.TryCreate(id) ?? throw new InvalidOperationException($"no map: {ProceduralMaps.IslesFailure(id)}");
    }

    [Fact]
    public void Id_round_trips_and_names_the_map()
    {
        var id = ProceduralMaps.IslesMapId(IslesMode.Random, 3, 4711);
        Assert.Equal("proc_isles_g3_rand_3_4711_sl", id);
        Assert.True(ProceduralMaps.TryParseIslesMapId(id, out var mode, out var players, out var seed));
        Assert.Equal((IslesMode.Random, 3, 4711), (mode, players, seed));
        Assert.Equal("proc_isles_g3_fair_2_1_sl", ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 1));
        Assert.Equal("proc_isles_g3_rand_4_9_mhj", ProceduralMaps.IslesMapId(IslesMode.Random, 4, 9, IslandSizeClass.Medium, IslandSizeClass.Huge, shared: true));
        Assert.Equal("Generated Isles (fair, 4 players, seed 999999, small–large islands)", ProceduralMaps.IslesMapName(IslesMode.Fair, 4, 999999));
        Assert.Equal("Generated Isles (random, 2 players, seed 5, large–huge islands, shared start)",
            ProceduralMaps.IslesMapName(IslesMode.Random, 2, 5, IslandSizeClass.Large, IslandSizeClass.Huge, shared: true));
        Assert.True(ProceduralMaps.IsProcedural(id));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 5, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 0));
        Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 1, IslandSizeClass.Large, IslandSizeClass.Medium));
        Assert.Throws<ArgumentException>(() => ProceduralMaps.IslesMapId(IslesMode.Fair, 2, 1, IslandSizeClass.Small, IslandSizeClass.Large, shared: true));
    }

    /// <summary>DD-018 lobby combinations: smallest s/m/l, largest m/l/h, smallest ≤ largest; <c>j</c> only with h.</summary>
    [Theory]
    [InlineData("sm", IslandSizeClass.Small, IslandSizeClass.Medium, false)]
    [InlineData("sl", IslandSizeClass.Small, IslandSizeClass.Large, false)]
    [InlineData("sh", IslandSizeClass.Small, IslandSizeClass.Huge, false)]
    [InlineData("mm", IslandSizeClass.Medium, IslandSizeClass.Medium, false)]
    [InlineData("ml", IslandSizeClass.Medium, IslandSizeClass.Large, false)]
    [InlineData("mh", IslandSizeClass.Medium, IslandSizeClass.Huge, false)]
    [InlineData("ll", IslandSizeClass.Large, IslandSizeClass.Large, false)]
    [InlineData("lh", IslandSizeClass.Large, IslandSizeClass.Huge, false)]
    [InlineData("shj", IslandSizeClass.Small, IslandSizeClass.Huge, true)]
    [InlineData("mhj", IslandSizeClass.Medium, IslandSizeClass.Huge, true)]
    [InlineData("lhj", IslandSizeClass.Large, IslandSizeClass.Huge, true)]
    public void Class_suffix_round_trips(string suffix, IslandSizeClass min, IslandSizeClass max, bool shared)
    {
        var id = ProceduralMaps.IslesMapId(IslesMode.Fair, 3, 321, min, max, shared);
        Assert.Equal($"proc_isles_g3_fair_3_321_{suffix}", id);
        Assert.True(ProceduralMaps.TryParseIslesMapId(id, out var mode, out var players, out var seed, out var pMin, out var pMax, out var pShared));
        Assert.Equal((IslesMode.Fair, 3, 321, min, max, shared), (mode, players, seed, pMin, pMax, pShared));
    }

    [Theory]
    [InlineData("proc_isles_g3_fair_1_5_sl")]
    [InlineData("proc_isles_g3_fair_5_5_sl")]
    [InlineData("proc_isles_g3_fair_2_0_sl")]
    [InlineData("proc_isles_g3_fair_2_007_sl")]
    [InlineData("proc_isles_g3_fair_2_1000000_sl")]
    [InlineData("proc_isles_g3_fair_2_+5_sl")]
    [InlineData("proc_isles_g3_fair_2_ 5_sl")]
    [InlineData("proc_isles_g3_fair_2_5x_sl")]
    [InlineData("proc_isles_g3_fair_2__sl")]
    [InlineData("proc_isles_g3_fair_22_5_sl")]
    [InlineData("proc_isles_g3_wild_2_5_sl")]
    [InlineData("proc_isles_g3_FAIR_2_5_sl")]
    [InlineData("proc_isles_g3_fair_2_5")] // DD-018: the class suffix is mandatory
    [InlineData("proc_isles_g3_fair_2_5_")]
    [InlineData("proc_isles_g3_fair_2_5_ss")]
    [InlineData("proc_isles_g3_fair_2_5_hh")]
    [InlineData("proc_isles_g3_fair_2_5_hs")]
    [InlineData("proc_isles_g3_fair_2_5_lm")]
    [InlineData("proc_isles_g3_fair_2_5_SL")]
    [InlineData("proc_isles_g3_fair_2_5_slx")]
    [InlineData("proc_isles_g3_fair_2_5_slj")] // joint start needs a huge continent
    [InlineData("proc_isles_g3_fair_2_5_shjj")]
    [InlineData("proc_isles_g3_fair_2_5_sl_")]
    [InlineData("proc_isles_g2_fair_2_5")] // DD-018 generator: old ids resolve to an unknown map
    [InlineData("proc_isles_g1_fair_2_5")]
    [InlineData("proc_isles_g3")]
    [InlineData("proc_isles_junk")]
    public void Malformed_ids_are_unknown_maps(string id)
    {
        Assert.False(ProceduralMaps.TryParseIslesMapId(id, out _, out _, out _));
        Assert.Null(ProceduralMaps.TryCreate(id));
        Assert.Null(TestUtil.Content.FindMap(id));
    }

    /// <summary>DD-018 WP-2: fair maps with a huge continent and shared (joint) starts generate.</summary>
    [Theory]
    [InlineData("proc_isles_g3_fair_2_5_sh")]
    [InlineData("proc_isles_g3_fair_4_5_lh")]
    [InlineData("proc_isles_g3_rand_3_5_mhj")]
    [InlineData("proc_isles_g3_fair_2_5_shj")]
    public void Continent_ids_generate(string id)
    {
        var def = ProceduralMaps.TryCreate(id);
        Assert.NotNull(def);
        Assert.Null(ProceduralMaps.IslesFailure(id));
        Assert.Equal(id, def.Id);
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
    [InlineData(IslesMode.Fair, 2, 1, IslandSizeClass.Small, IslandSizeClass.Large, false, "C67655E38762A71DD2654527D2160B3ECECEEC7A6C33B28918722967A1EA30EA")]
    [InlineData(IslesMode.Fair, 4, 42, IslandSizeClass.Large, IslandSizeClass.Large, false, "17A359841840812BF4A33B89D4095195F57B01C46B974367D54B97D024A6A334")]
    [InlineData(IslesMode.Random, 3, 999999, IslandSizeClass.Medium, IslandSizeClass.Huge, false, "AB5508AA11D838082BF60AC8435AF6FEB6AB1FD3BF4FADE50E874439110DFB45")]
    [InlineData(IslesMode.Fair, 4, 42, IslandSizeClass.Large, IslandSizeClass.Huge, false, "9D1772F0713DB3E961B26908D6F1E2B4042F2A3C4ACD091A3C612DE7CC98A7D1")]
    [InlineData(IslesMode.Fair, 2, 5, IslandSizeClass.Small, IslandSizeClass.Huge, true, "1B0D3C314CD654608D5674FEDB69F51233A98BB878376CE5196194B4E030460F")]
    [InlineData(IslesMode.Random, 4, 7, IslandSizeClass.Large, IslandSizeClass.Huge, true, "FFEC5575BAEA72CAEFC801D0CAE6D92BCBF469990C52BCC2E70EF6D1EFA2EAE9")]
    public void Generated_maps_match_golden_hashes(IslesMode mode, int players, int seed, IslandSizeClass min, IslandSizeClass max, bool shared, string expected) =>
        Assert.Equal(expected, Hash(Create(mode, players, seed, min, max, shared)));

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

    /// <summary>Validator, start promises (Large 1100–1800 / forest 150 / region 700; Medium when the largest class
    /// is Medium: 800–1099 / 110 / 500), DD-018 class ranges per island (islets 150–260), river counts, lake sizes
    /// (≥ 12, ≤ the island class maximum, none on Small islands), one water body for spawns and trader docks.</summary>
    internal static IEnumerable<string> CheckMap(MapDefinition def, int players)
    {
        foreach (var e in ContentValidator.ValidateMapDefinition(TestUtil.Content, def)) yield return e;
        Assert.True(ProceduralMaps.TryParseIslesMapId(def.Id, out var mapMode, out _, out _, out var minClass, out var maxClass, out var shared));
        var medium = maxClass == IslandSizeClass.Medium;
        // Lobed continents (fair or shared): 1–2 rivers per region, up to 4 regions.
        var lobed = maxClass == IslandSizeClass.Huge && (shared || mapMode == IslesMode.Fair);
        var map = TileMap.FromDefinition(def);
        if (def.StartPositions.Count != players) yield return $"{def.StartPositions.Count} starts";
        if (def.Islands.Count(i => i.Fertilities.Contains("sugarcane")) < players) yield return "too few sugarcane islands";

        for (var i = 0; i < map.Islands.Count; i++)
        {
            var island = map.Islands[i];
            var tiles = map.GetIslandTiles(i);
            var rivers = RiverComponents(map, tiles);
            var continent = lobed && island.Id is "great_holm" or "mainland_1";
            var maxRivers = continent ? 8 : RiverCarver.MaxRiversFor(tiles.Count, island.Settleable);
            if (rivers > maxRivers) yield return $"{island.Id}: {rivers} rivers on {tiles.Count} tiles";
            if (island.Id.StartsWith("trader_islet", StringComparison.Ordinal)) continue;
            var (lo, hi) = island.Id.StartsWith("islet_", StringComparison.Ordinal) ? (150, 260)
                : (IslandShapes.Spec(minClass).MinLand, IslandShapes.Spec(maxClass).MaxLand);
            if (tiles.Count < lo || tiles.Count > hi) yield return $"{island.Id}: land {tiles.Count} outside {minClass}–{maxClass}";
            var lake = tiles.Count(t => map.GetTerrain(t) == TerrainType.Lake);
            var cls = IslandShapes.ClassOf(tiles.Count);
            if (lake > 0 && cls == IslandSizeClass.Small) yield return $"{island.Id}: lake on a small island";
            if (lake > 0 && lake > Math.Max(1, maxRivers) * IslandPainter.LakesFor(cls).Max)
                yield return $"{island.Id}: {lake} lake tiles";
        }

        var (minLand, maxLand, minForest, minRegion) = medium ? (800, 1099, 110, 500) : (1100, 1800, 150, 700);
        foreach (var start in def.StartPositions)
        {
            var index = map.GetIslandIndex(start.HomeIslandId);
            var tiles = map.GetIslandTiles(index);
            var rivals = def.StartPositions.Where(o => o.Index != start.Index && o.HomeIslandId == start.HomeIslandId).ToList();
            if (rivals.Count > 0)
            {
                // Shared continent: the player's part = tiles nearer to the own spawn than to any rival spawn
                // (the generator's regions are sectors of the lobes; this Voronoi split is close to them).
                tiles = tiles.Where(t => rivals.All(o => t.DistanceSquared(o.ShipSpawn) > t.DistanceSquared(start.ShipSpawn))).ToList();
                maxLand = int.MaxValue;
            }
            if (tiles.Count < (rivals.Count > 0 ? 0.85 : 1.0) * minLand || tiles.Count > maxLand) yield return $"{start.HomeIslandId}: land {tiles.Count}";
            var forest = tiles.Count(t => map.GetTerrain(t) == TerrainType.Forest);
            // Shared continents: the spawn Voronoi split only approximates the generator's regions (which keep the
            // exact promises on the sketch), so the per-player checks allow 15 % slack there.
            var slack = rivals.Count > 0 ? 0.85 : 1.0;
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

    /// <summary>DD-018 class sweep: every lobby combination (8, plus the shared start on the 3 huge ones) × mode ×
    /// 2–4 players × 7 seeds validates and keeps the promises. Round lakes occur on Medium+ maps; largest class Huge
    /// always has a centre continent (neutral Great Holm, or the shared Mainland every player starts on).</summary>
    [Fact]
    public void Class_sweep_maps_are_valid_and_keep_their_guarantees()
    {
        var cases = new List<(IslesMode, int, int, IslandSizeClass, IslandSizeClass, bool)>();
        for (var min = IslandSizeClass.Small; min <= IslandSizeClass.Large; min++)
        for (var max = IslandSizeClass.Medium; max <= IslandSizeClass.Huge; max++)
        foreach (var shared in new[] { false, true })
        {
            if (!ProceduralMaps.IsValidIslesClasses(min, max, shared)) continue;
            foreach (var mode in new[] { IslesMode.Fair, IslesMode.Random })
            for (var players = 2; players <= 4; players++)
            for (var seed = 1; seed <= 7; seed++)
                cases.Add((mode, players, 1000 + seed, min, max, shared));
        }
        Assert.Equal((8 + 3) * 2 * 3 * 7, cases.Count);

        var errors = new ConcurrentBag<string>();
        var maxMs = new ConcurrentBag<double>();
        var lakeMaps = new ConcurrentBag<string>();
        var continents = new ConcurrentBag<string>();
        Parallel.ForEach(cases, c =>
        {
            var (mode, players, seed, min, max, shared) = c;
            var sw = Stopwatch.StartNew();
            var id = ProceduralMaps.IslesMapId(mode, players, seed, min, max, shared);
            var def = ProceduralMaps.TryCreate(id);
            maxMs.Add(sw.Elapsed.TotalMilliseconds);
            if (def is null) { errors.Add($"{id}: no map ({ProceduralMaps.IslesFailure(id)})"); return; }
            if (def.Width != IslesGenerator.MapSize(players, min, max)) errors.Add($"{id}: size {def.Width}");
            foreach (var e in CheckMap(def, players)) errors.Add($"{def.Id}: {e}");
            if (def.Rows.Any(r => r.Contains(RiverCarver.LakeChar))) lakeMaps.Add(id);
            var great = def.Islands.SingleOrDefault(i => i.Id == "great_holm");
            var mainland = def.Islands.SingleOrDefault(i => i.Id == "mainland_1");
            if ((great is not null) != (max == IslandSizeClass.Huge && !shared)) errors.Add($"{id}: neutral continent {great is not null}");
            if ((mainland is not null) != shared) errors.Add($"{id}: shared continent {mainland is not null}");
            if (shared && def.StartPositions.Any(sp => sp.HomeIslandId != "mainland_1")) errors.Add($"{id}: start off the mainland");
            if (great is not null || mainland is not null) continents.Add(id);
            var traders = def.Traders.Count;
            var expectTraders = mode == IslesMode.Fair && max == IslandSizeClass.Huge ? (players == 2 ? 2 : 4) : 1;
            if (traders != expectTraders) errors.Add($"{id}: {traders} traders");
        });
        Assert.True(errors.IsEmpty, string.Join("\n", errors.Take(20)));
        Assert.True(lakeMaps.Count >= cases.Count / 5, $"only {lakeMaps.Count}/{cases.Count} maps with a lake");
        Assert.Equal(6 * 2 * 3 * 7, continents.Count);
        Assert.True(maxMs.Max() < 3000, $"slowest map {maxMs.Max():F0} ms");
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
    [InlineData(2, 7, IslandSizeClass.Small, true)]
    [InlineData(3, 8, IslandSizeClass.Large, true)]
    [InlineData(4, 9, IslandSizeClass.Medium, true)]
    public void Fair_continent_maps_are_exactly_symmetric(int players, int seed, IslandSizeClass min, bool shared)
    {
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
    public void Random_shared_start_regions_keep_the_promises(int players, int seed, IslandSizeClass min)
    {
        var def = Create(IslesMode.Random, players, seed, min, IslandSizeClass.Huge, shared: true);
        Assert.Empty(CheckMap(def, players));
        Assert.All(def.StartPositions, sp => Assert.Equal("mainland_1", sp.HomeIslandId));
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
            var s = IslandShapes.Continent(lobes, fold, new SimRandom((ulong)seed, 9), (4400, 7000), out var failure);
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

    /// <summary>Largest class Huge (random maps): a neutral huge continent "Great Holm" near the map centre, start
    /// islands around it, the trader islet beside it.</summary>
    [Fact]
    public void Huge_maps_have_a_neutral_continent_at_the_centre()
    {
        var def = Create(IslesMode.Random, 4, 77, IslandSizeClass.Small, IslandSizeClass.Huge);
        var map = TileMap.FromDefinition(def);
        Assert.Equal(288, def.Width);
        var great = Assert.Single(def.Islands, i => i.Id == "great_holm");
        Assert.Equal(IslandRole.Resource, great.Role);
        Assert.Equal("Great Holm", great.Name);
        var tiles = map.GetIslandTiles(map.GetIslandIndex("great_holm"));
        Assert.InRange(tiles.Count, 4400, 7000);
        var cx = tiles.Average(t => t.X);
        var cy = tiles.Average(t => t.Y);
        Assert.InRange(cx, def.Width / 2.0 - 20, def.Width / 2.0 + 20);
        Assert.InRange(cy, def.Height / 2.0 - 20, def.Height / 2.0 + 20);
        Assert.DoesNotContain(def.StartPositions, s => s.HomeIslandId == "great_holm");
        Assert.All(def.Islands, i => Assert.True(map.IsLand(i.Anchor), $"{i.Id} anchor {i.Anchor} in water"));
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
