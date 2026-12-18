using System.Diagnostics;
using System.Globalization;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

/// <summary>DD-016: times the runtime archipelago generator (ProceduralMaps.TryCreate + content validation) and
/// optionally writes ASCII renderings. Usage: Benchmark --mapgen [--count N] [--dump DIR] [--classes]
/// [--ai [--minutes M]] (opt-in AI sweep: two Medium AIs per map on seeds 1..N, reports economy milestones).
/// --classes sweeps every DD-018 lobby class combination (sm sl sh mm ml mh ll lh, plus the shared start j where
/// the largest class is Huge) instead of the default sl.</summary>
internal static class MapGenTiming
{
    public static int Run(string[] args)
    {
        var count = 50;
        var minutes = 60;
        string? dump = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--count") count = int.Parse(args[++i], CultureInfo.InvariantCulture);
            else if (args[i] == "--dump") dump = args[++i];
            else if (args[i] == "--minutes") minutes = int.Parse(args[++i], CultureInfo.InvariantCulture);
        }
        if (args.Contains("--ai")) return AiSweep(count, minutes);

        var db = ContentLoader.Default;
        var failures = 0;
        var combos = new List<(IslandSizeClass Min, IslandSizeClass Max, bool Shared)>();
        if (args.Contains("--classes"))
        {
            for (var min = IslandSizeClass.Small; min <= IslandSizeClass.Huge; min++)
            for (var max = IslandSizeClass.Small; max <= IslandSizeClass.Huge; max++)
            foreach (var shared in new[] { false, true })
                if (ProceduralMaps.IsValidIslesClasses(min, max, shared)) combos.Add((min, max, shared));
        }
        else
        {
            combos.Add((ProceduralMaps.IslesDefaultMinClass, ProceduralMaps.IslesDefaultMaxClass, false));
        }
        var all = new List<double>();
        foreach (var (minClass, maxClass, shared) in combos)
        foreach (var mode in new[] { IslesMode.Fair, IslesMode.Random })
        for (var players = ProceduralMaps.IslesMinPlayers; players <= ProceduralMaps.IslesMaxPlayers; players++)
        {
            var times = new List<double>();
            for (var seed = 1; seed <= count; seed++)
            {
                var id = ProceduralMaps.IslesMapId(mode, players, seed, minClass, maxClass, shared);
                var sw = Stopwatch.StartNew();
                var map = ProceduralMaps.TryCreate(id);
                sw.Stop();
                if (map is null)
                {
                    failures++;
                    Console.WriteLine($"{id}: no map ({ProceduralMaps.IslesFailure(id)})");
                    continue;
                }
                times.Add(sw.Elapsed.TotalMilliseconds);
                var errors = ContentValidator.ValidateMapDefinition(db, map);
                if (errors.Count > 0)
                {
                    failures++;
                    Console.WriteLine($"{id}: {string.Join("; ", errors.Take(3))}");
                }
                if (dump is not null && seed <= 3)
                {
                    Directory.CreateDirectory(dump);
                    File.WriteAllLines(Path.Combine(dump, id + ".txt"), map.Rows.Prepend($"{map.Name} {map.Width}x{map.Height}"));
                }
            }
            if (times.Count == 0) continue;
            all.AddRange(times);
            times.Sort();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{minClass}-{maxClass}{(shared ? " j" : "  ")} {mode,-6} {players}p: {times.Count} maps, median {times[times.Count / 2]:F1} ms, max {times[^1]:F1} ms"));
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
                var bridges = sim.State.Roads.Values.Count(r => r.OwnerId == ai.PlayerId && r.Kind == RoadKind.Bridge);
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
