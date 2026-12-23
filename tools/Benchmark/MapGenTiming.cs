using System.Diagnostics;
using System.Globalization;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

/// <summary>DD-016/DD-019: times the runtime archipelago generator (ProceduralMaps.TryCreate + content validation)
/// and optionally writes ASCII renderings (maps above 300 tiles downsampled to ≤ 250 columns). Usage:
/// Benchmark --mapgen [--count N] [--dump DIR] [--classes | --sizes | --id ID] [--ring] [--ai [--minutes M]].
/// Default: the lobby default classes (tl) for 1–4 players. --classes sweeps the 13 DD-019 class combinations (plus
/// the shared start j where the largest class is Huge) for 1/2/3/4/6/10 players. --sizes samples island counts
/// (auto, minimum, 40, 80) and reports per map side bucket (≤ 300, ≤ 600, ≤ 1000): median, p95, max, failures.
/// --ai: opt-in AI sweep (two Medium AIs per map on seeds 1..N, reports economy milestones).</summary>
internal static class MapGenTiming
{
    public static int Run(string[] args)
    {
        var count = 50;
        var minutes = 60;
        string? dump = null;
        string? single = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--count") count = int.Parse(args[++i], CultureInfo.InvariantCulture);
            else if (args[i] == "--dump") dump = args[++i];
            else if (args[i] == "--minutes") minutes = int.Parse(args[++i], CultureInfo.InvariantCulture);
            else if (args[i] == "--id") single = args[++i];
        }
        if (args.Contains("--ai")) return AiSweep(count, minutes);

        var specs = new List<IslesMapSpec>();
        if (single is not null)
        {
            if (!ProceduralMaps.TryParseIslesMapId(single, out IslesMapSpec spec)) { Console.WriteLine($"{single}: malformed id"); return 1; }
            specs.Add(spec);
        }
        else
        {
            var combos = new List<(IslandSizeClass Min, IslandSizeClass Max, bool Shared)>();
            if (args.Contains("--classes") || args.Contains("--sizes"))
            {
                for (var min = IslandSizeClass.Tiny; min <= IslandSizeClass.Huge; min++)
                for (var max = IslandSizeClass.Tiny; max <= IslandSizeClass.Huge; max++)
                foreach (var shared in new[] { false, true })
                    if (ProceduralMaps.IsValidIslesClasses(min, max, shared)) combos.Add((min, max, shared));
            }
            else combos.Add((ProceduralMaps.IslesDefaultMinClass, ProceduralMaps.IslesDefaultMaxClass, false));
            // --ring: only the fair 5–10 player rings (with --classes / --sizes for the class combinations).
            var ring = args.Contains("--ring");
            int[] players = ring ? [5, 6, 7, 8, 9, 10] : args.Contains("--classes") || args.Contains("--sizes") ? [1, 2, 3, 4, 6, 10] : [1, 2, 3, 4];
            foreach (var (minClass, maxClass, shared) in combos)
            foreach (var mode in ring ? new[] { IslesMode.Fair } : new[] { IslesMode.Fair, IslesMode.Random })
            foreach (var p in players)
            {
                var islandCounts = new List<int> { ProceduralMaps.IslesAutoIslands };
                if (args.Contains("--sizes"))
                {
                    var probe = new IslesMapSpec(mode, p, 1, ProceduralMaps.IslesAutoIslands, minClass, maxClass, shared);
                    islandCounts.Add(ProceduralMaps.MinIslands(probe));
                    islandCounts.Add(40);
                    islandCounts.Add(80);
                }
                foreach (var islands in islandCounts.Distinct())
                for (var seed = 1; seed <= count; seed++)
                {
                    var spec = new IslesMapSpec(mode, p, seed, islands, minClass, maxClass, shared);
                    var fold = ProceduralMaps.IslesFold(spec);
                    if (mode == IslesMode.Fair && islands != ProceduralMaps.IslesAutoIslands && fold <= 4 && islands % fold != 0)
                        spec = spec with { Islands = (islands + fold - 1) / fold * fold };
                    if (ProceduralMaps.IsValidIsles(spec, out _)) specs.Add(spec);
                }
            }
        }

        var db = ContentLoader.Default;
        var failures = 0;
        var all = new List<double>();
        var buckets = new SortedDictionary<int, (List<double> Times, int Failures)>();
        foreach (var group in specs.GroupBy(s => (s.Mode, s.Players, s.Islands, s.Min, s.Max, s.Shared)))
        {
            var times = new List<double>();
            var side = 0;
            foreach (var spec in group)
            {
                var id = ProceduralMaps.IslesMapId(spec);
                side = ProceduralMaps.EstimatedSide(spec);
                var bucket = side <= 300 ? 300 : side <= 600 ? 600 : 1000;
                if (!buckets.ContainsKey(bucket)) buckets[bucket] = ([], 0);
                var sw = Stopwatch.StartNew();
                var map = ProceduralMaps.TryCreate(id);
                sw.Stop();
                if (map is null)
                {
                    failures++;
                    buckets[bucket] = (buckets[bucket].Times, buckets[bucket].Failures + 1);
                    Console.WriteLine($"{id}: no map ({ProceduralMaps.IslesFailure(id)})");
                    continue;
                }
                times.Add(sw.Elapsed.TotalMilliseconds);
                buckets[bucket].Times.Add(sw.Elapsed.TotalMilliseconds);
                var errors = ContentValidator.ValidateMapDefinition(db, map);
                if (errors.Count > 0)
                {
                    failures++;
                    Console.WriteLine($"{id}: {string.Join("; ", errors.Take(3))}");
                }
                if (dump is not null && spec.Seed <= 3)
                {
                    Directory.CreateDirectory(dump);
                    File.WriteAllLines(Path.Combine(dump, id + ".txt"), Overview(map).Prepend($"{map.Name} {map.Width}x{map.Height}, {map.Islands.Count} islands"));
                }
            }
            if (times.Count == 0) continue;
            all.AddRange(times);
            times.Sort();
            var k = group.Key;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{k.Min}-{k.Max}{(k.Shared ? " j" : "  ")} {k.Mode,-6} {k.Players,2}p {(k.Islands == 0 ? "a" : k.Islands.ToString(CultureInfo.InvariantCulture)),2} side {side,4}: {times.Count} maps, median {times[times.Count / 2]:F1} ms, max {times[^1]:F1} ms"));
        }
        foreach (var (bucket, (times, fails)) in buckets)
        {
            if (times.Count == 0) { Console.WriteLine($"side <= {bucket}: 0 maps, {fails} failures"); continue; }
            times.Sort();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"side <= {bucket}: {times.Count} maps, median {times[times.Count / 2]:F1} ms, p95 {times[times.Count * 95 / 100]:F1} ms, max {times[^1]:F1} ms, failures {fails} ({100.0 * fails / (times.Count + fails):F1} %)"));
        }
        if (all.Count > 0)
        {
            all.Sort();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"All: {all.Count} maps, median {all[all.Count / 2]:F1} ms, p95 {all[all.Count * 95 / 100]:F1} ms, max {all[^1]:F1} ms"));
        }
        Console.WriteLine(failures == 0 ? "All generated maps validate." : $"{failures} invalid maps.");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>Rows of the map; sides above 300 downsampled to ≤ 250 columns (land beats shallow beats sea).</summary>
    private static IEnumerable<string> Overview(MapDefinition map)
    {
        if (map.Width <= 300) return map.Rows;
        var f = (map.Width + 249) / 250;
        static int Rank(char c) => c switch { '~' => 0, ':' => 1, '.' => 2, _ => 3 };
        var rows = new List<string>();
        for (var y = 0; y < map.Height; y += f)
        {
            var sb = new System.Text.StringBuilder();
            for (var x = 0; x < map.Width; x += f)
            {
                var best = '~';
                for (var dy = 0; dy < f && y + dy < map.Height; dy++)
                for (var dx = 0; dx < f && x + dx < map.Width; dx++)
                {
                    var c = map.Rows[y + dy][x + dx];
                    if (Rank(c) > Rank(best) || (Rank(c) == 3 && c == 'r')) best = c;
                }
                sb.Append(best);
            }
            rows.Add(sb.ToString());
        }
        return rows;
    }

    private static int AiSweep(int count, int minutes)
    {
        var db = ContentLoader.Default;
        var weak = 0;
        foreach (var mode in new[] { IslesMode.Fair, IslesMode.Random })
        for (var seed = 1; seed <= count; seed++)
        {
            var config = MatchConfigs.AiOnly(2, seed: 7);
            config.MapId = ProceduralMaps.IslesMapId(mode, 2, seed);
            var sim = MatchFactory.Create(db, config);
            var rejected = 0;
            for (var m = 0; m < minutes; m++)
            {
                sim.RunTicks(SimConstants.TicksPerMinute);
                rejected += sim.DrainEvents().Count(e => e.Type == SimEventType.CommandRejected);
            }
            foreach (var ai in sim.State.AiStates.Values)
            {
                var own = sim.State.Buildings.Values.Where(b => b.OwnerId == ai.PlayerId && b.Construction == ConstructionState.Completed).ToList();
                bool Has(string id) => own.Any(b => b.DefId == id);
                var residents = own.Where(b => b.Residence is not null).Sum(b => b.Residence!.Residents);
                var bridges = sim.State.Roads.Values.Count(r => r.OwnerId == ai.PlayerId && RoadTypes.IsBridge(r.Kind));
                var ok = ai.Phase == AiPhases.Develop && residents >= 100;
                if (!ok) weak++;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{config.MapId} AI {ai.PlayerId}: {ai.Phase} {own.Count} buildings, {residents} residents, quarry={Has("quarry")} iron_mine={Has("iron_mine")} bridges={bridges} rejected={rejected}{(ok ? "" : "  <-- weak")}"));
            }
        }
        Console.WriteLine($"{weak} weak AI runs after {minutes} min.");
        return weak == 0 ? 0 : 1;
    }
}
