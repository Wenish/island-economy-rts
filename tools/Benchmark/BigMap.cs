using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;

/// <summary>DD-019 WP-4: runtime cost of a large generated map with N Medium AIs. Usage:
/// Benchmark --bigmap &lt;mapId&gt; [--ais N] [--ticks N] [--seed N] [--units N per player, marching] [--difficulty id]. Reports match setup, tick avg/p95/max
/// (+ ticks over the 50 ms budget), per-system profile, GC bytes per tick, working set, save size, host snapshot
/// cost (state JSON + gzip, as sent every 5 ticks), replay checksum cost (SHA256 of the state JSON, every 40 ticks),
/// client rebuild cost (decode + GameSimulation.FromState) and water-navigation A* expansions per tick.</summary>
internal static class BigMap
{
    public static int Run(string[] args)
    {
        string? mapId = null;
        var ais = 10;
        var ticks = 12_000;
        ulong seed = 1;
        var units = 0;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--bigmap": mapId = args[++i]; break;
                case "--ais": ais = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--ticks": ticks = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seed": seed = ulong.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--units": units = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
            }
        }
        var savePath = Array.IndexOf(args, "--save") is var si and >= 0 ? args[si + 1] : null;
        var scenario = Array.IndexOf(args, "--scenario") is var sc and >= 0 ? args[sc + 1] : null;
        var buildings = Array.IndexOf(args, "--buildings") is var bi and >= 0 ? int.Parse(args[bi + 1], CultureInfo.InvariantCulture) : ScenarioCatalog.LateGameStandardBuildings;
        if (mapId is null) { Console.WriteLine("--bigmap <mapId> required"); return 1; }

        var content = ContentLoader.Default;
        var setup = Stopwatch.StartNew();
        GameState initial;
        if (savePath is not null)
        {
            initial = SaveGameSerializer.ReadFile(savePath, content, allowContentMismatch: true).State;
            mapId = Path.GetFileName(savePath);
        }
        else if (scenario is not null)
        {
            initial = ScenarioCatalog.Build(content, scenario, new ScenarioOptions { LateGameBuildings = buildings }).State;
            mapId = scenario;
        }
        else
        {
            var config = MatchConfigs.AiOnly(ais, seed: seed);
            config.MapId = mapId;
            var errors = MatchFactory.Validate(content, config);
            if (errors.Count > 0) { Console.WriteLine($"{mapId}: {string.Join("; ", errors)}"); return 1; }
            initial = MatchFactory.Create(content, config).State;
        }
        setup.Stop();
        var difficulty = Array.IndexOf(args, "--difficulty") is var di and >= 0 ? args[di + 1] : null;
        if (difficulty is not null)
            foreach (var ai in initial.AiStates.Values) ai.DifficultyId = ai.EffectiveDifficultyId = difficulty;
        // Same state and pipeline order, each system wrapped by a timer (benchmark-only; the sim never reads clocks).
        var wrapped = SystemPipeline.CreateDefault().Select(s => new ProfiledSystem(s)).ToList();
        var sim = GameSimulation.FromState(content, initial, wrapped.Cast<ISimulationSystem>().ToList());
        var nav = WaterNavigation.For(sim);
        var marches = units > 0 ? SpawnMarchingUnits(sim, units) : [];
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"bigmap {mapId}: {sim.Map.Width}x{sim.Map.Height}, {ais} {difficulty ?? "Medium"} AIs, seed {seed}, {ticks} ticks ({ticks / (double)SimConstants.TicksPerMinute:F1} game min), setup {setup.Elapsed.TotalMilliseconds:F0} ms"));
        if (units > 0) Console.WriteLine($"land units: {sim.State.Units.Count} on {marches.Count} home islands, marching between two far points every 30 game s");

        var samples = new double[ticks];
        var navPerTick = new long[ticks];
        var sw = new Stopwatch();
        var alloc0 = GC.GetAllocatedBytesForCurrentThread();
        var gc0 = GC.CollectionCount(0);
        var gc2 = GC.CollectionCount(2);
        for (var t = 0; t < ticks; t++)
        {
            if (t % (30 * SimConstants.TicksPerSecond) == 0)
                foreach (var (player, a, b) in marches)
                {
                    var ids = sim.State.Units.Values.Where(u => u.OwnerId == player).Select(u => u.Id).ToList();
                    var to = t / (30 * SimConstants.TicksPerSecond) % 2 == 0 ? b : a;
                    if (ids.Count > 0) sim.ExecuteNow(player, new MoveUnitsCommand(ids, to.X + 0.5, to.Y + 0.5));
                }
            var e0 = nav.Stats.ExpansionsTotal;
            sw.Restart();
            sim.Tick();
            sw.Stop();
            samples[t] = sw.Elapsed.TotalMilliseconds;
            navPerTick[t] = nav.Stats.ExpansionsTotal - e0;
            if (t % 200 == 0) sim.DrainEvents();
        }
        var allocPerTick = (GC.GetAllocatedBytesForCurrentThread() - alloc0) / ticks;
        var over = samples.Count(s => s > 1000.0 / SimConstants.TicksPerSecond);
        var maxTick = Array.IndexOf(samples, samples.Max());
        var sorted = (double[])samples.Clone();
        Array.Sort(sorted);
        var navSorted = (long[])navPerTick.Clone();
        Array.Sort(navSorted);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"tick ms: avg {sorted.Average():F3} | p95 {sorted[(int)(ticks * .95)]:F3} | p99 {sorted[(int)(ticks * .99)]:F2} | max {sorted[^1]:F2} (tick {maxTick}) | > 50 ms: {over}"));
        var spikes = Enumerable.Range(0, ticks).Where(t => samples[t] > 1000.0 / SimConstants.TicksPerSecond).Take(20)
            .Select(t => string.Create(CultureInfo.InvariantCulture, $"{t}:{samples[t]:F0}"));
        if (over > 0) Console.WriteLine($"  over-budget ticks (tick:ms): {string.Join(", ", spikes)}");
        var startTick = sim.State.Tick - ticks;
        Console.WriteLine("  avg ms by tick % 20: " + string.Join(" ", Enumerable.Range(0, 20).Select(m =>
            string.Create(CultureInfo.InvariantCulture, $"{m}:{Enumerable.Range(0, ticks).Where(t => (startTick + t + 1) % 20 == m).Select(t => samples[t]).DefaultIfEmpty().Average():F1}"))));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"GC: {allocPerTick} B/tick, gen0 {GC.CollectionCount(0) - gc0}, gen2 {GC.CollectionCount(2) - gc2}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"nav: {nav.Stats.RequestsTotal} requests, expansions/tick avg {navPerTick.Average():F0} | p99 {navSorted[(int)(ticks * .99)]} | max {navSorted[^1]}, failed {nav.Stats.FailedRequests}, cached {nav.Stats.CachedPaths}"));
        var s = sim.State;
        Console.WriteLine($"final state SHA256: {Convert.ToHexString(SHA256.HashData(SaveGameSerializer.SerializeStateJson(s)))[..16]} at tick {s.Tick}");
        Console.WriteLine($"state: {s.Units.Count} units, {s.Buildings.Values.Count(x => x.Construction != ConstructionState.Completed)} sites, {s.Buildings.Values.Count(x => x.FireTicks > 0)} fires, {s.TradeRoutes.Count} routes, islands built {s.Settlements.Values.Select(x => x.IslandId).Distinct().Count()}/{sim.Map.Islands.Count(x => x.Settleable)}");
        foreach (var p in s.Players.Values)
            Console.WriteLine($"  player {p.Id}: {s.Settlements.Values.Count(x => x.OwnerId == p.Id)} settlements, {s.Buildings.Values.Count(x => x.OwnerId == p.Id)} buildings, {s.Buildings.Values.Where(x => x.OwnerId == p.Id).Select(x => x.DefId).Distinct().Count()} types, {s.Ships.Values.Count(x => x.OwnerId == p.Id)} ships, {s.Buildings.Values.Where(x => x.OwnerId == p.Id).Sum(x => x.Residence?.Residents ?? 0)} residents");
        Console.WriteLine($"state: {s.Buildings.Count} buildings, {s.Roads.Count} roads, {s.Settlements.Count} settlements, {s.Ships.Count} ships, {s.Carts.Count} carts, {s.Vegetation.Count} vegetation");

        // Host costs per snapshot / checksum (median of 5).
        const int repeats = 5;
        double Time(Action a)
        {
            var times = new double[repeats];
            for (var i = 0; i < repeats; i++) { sw.Restart(); a(); sw.Stop(); times[i] = sw.Elapsed.TotalMilliseconds; }
            Array.Sort(times);
            return times[repeats / 2];
        }
        byte[] gz = [];
        byte[] json = [];
        var snapshotMs = Time(() => gz = SaveGameSerializer.SerializeState(s));
        var jsonMs = Time(() => json = SaveGameSerializer.SerializeStateJson(s));
        var checksumMs = Time(() => SHA256.HashData(SaveGameSerializer.SerializeStateJson(s)));
        var rebuildMs = Time(() => GameSimulation.FromState(content, SaveGameSerializer.DeserializeState(gz)));
        using var saveStream = new MemoryStream();
        var saveMs = Time(() =>
        {
            saveStream.SetLength(0);
            SaveGameSerializer.Write(saveStream, SaveGameSerializer.CreateHeader(s, "bench", DateTime.UnixEpoch), s);
        });
        var territoryJson = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(s.TerritorySettlement, new System.Text.Json.JsonSerializerOptions { Converters = { new RunLengthIntArrayConverter() } }).Length;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"snapshot: json {json.Length / 1024.0:F0} KiB (territory {territoryJson / 1024.0:F0} KiB), gzip {gz.Length / 1024.0:F0} KiB; serialize+gzip {snapshotMs:F1} ms (x4/s = {snapshotMs * 4 / 10:F1} % host CPU), json {jsonMs:F1} ms"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"checksum (SHA256 of state JSON) {checksumMs:F1} ms; client rebuild (gunzip + json + FromState) {rebuildMs:F1} ms; save file {saveStream.Length / 1024.0:F0} KiB in {saveMs:F1} ms"));

        // Worst-case water paths: every pair of start spawns on a fresh navigation (empty cache), one request each.
        var fresh = new WaterNavigation(sim.Map);
        var spawns = sim.Map.Definition.StartPositions.Select(p => p.ShipSpawn).ToList();
        var pathMs = new List<double>();
        long maxExp = 0;
        var maxCost = 1;
        for (var a = 0; a < spawns.Count; a++)
        for (var b = a + 1; b < spawns.Count; b++)
        {
            var e0 = fresh.Stats.ExpansionsTotal;
            sw.Restart();
            fresh.FindPath(spawns[a], spawns[b]);
            sw.Stop();
            pathMs.Add(sw.Elapsed.TotalMilliseconds);
            maxExp = Math.Max(maxExp, fresh.Stats.ExpansionsTotal - e0);
            maxCost = Math.Max(maxCost, WaterNavigation.RequestCost(spawns[a], spawns[b]));
        }
        if (pathMs.Count > 0)
        {
            pathMs.Sort();
            var perTick = Math.Clamp(WaterNavigation.RequestDistancePerTick / maxCost, 1, WaterNavigation.RequestsPerTick);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"nav spawn-to-spawn ({pathMs.Count} uncached paths): median {pathMs[pathMs.Count / 2]:F1} ms, max {pathMs[^1]:F1} ms, max {maxExp} expansions; per-tick budget admits {perTick} of the longest ({maxCost} tiles) = {pathMs[^1] * perTick:F0} ms worst case"));
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"memory: managed {GC.GetTotalMemory(false) / 1048576.0:F0} MiB, working set {Process.GetCurrentProcess().WorkingSet64 / 1048576.0:F0} MiB (peak {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576.0:F0})"));

        Console.WriteLine($"\nPer-system profile (ms over {ticks} ticks): system | avg | max | total | KiB/tick");
        foreach (var w in wrapped.OrderByDescending(w => w.TotalMs))
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {w.Name,-18} | {w.TotalMs / ticks,7:F3} | {w.MaxMs,7:F2} | {w.TotalMs,8:F1} | {w.AllocatedBytes / 1024.0 / ticks,7:F1}"));
        if (ProfiledSystem.Spikes.Count > 0) Console.WriteLine("\nSlow single runs:\n  " + string.Join("\n  ", ProfiledSystem.Spikes));
        GC.KeepAlive(sim);
        return 0;
    }

    /// <summary>Spawns <paramref name="count"/> infantry per player on its home island next to the land tile closest
    /// to the island's centre and returns that tile plus the farthest passable tile of the same land component.</summary>
    private static List<(int Player, TilePos A, TilePos B)> SpawnMarchingUnits(GameSimulation sim, int count)
    {
        var land = LandNavigation.For(sim);
        var result = new List<(int, TilePos, TilePos)>();
        var devMode = sim.State.Match.DevMode;
        sim.State.Match.DevMode = true;
        foreach (var player in sim.State.Players.Values)
        {
            var start = sim.Map.Definition.StartPositions.FirstOrDefault(s => s.Index == player.StartPositionIndex);
            if (start is null) { Console.WriteLine($"player {player.Id}: no start position {player.StartPositionIndex}"); continue; }
            var tiles = new List<TilePos>();
            for (var y = 0; y < sim.Map.Height; y++)
            for (var x = 0; x < sim.Map.Width; x++)
            {
                var p = new TilePos(x, y);
                if (sim.Map.GetIsland(p)?.Id == start.HomeIslandId && land.IsPassable(p, player.Id)) tiles.Add(p);
            }
            if (tiles.Count == 0) { Console.WriteLine($"player {player.Id}: no land on {start.HomeIslandId}"); continue; }
            double cx = tiles.Average(p => p.X), cy = tiles.Average(p => p.Y);
            var a = tiles.MinBy(p => (p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));
            var component = land.IslandComponentOf(a);
            var b = tiles.Where(p => land.IslandComponentOf(p) == component)
                .MaxBy(p => (p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));
            var spawned = sim.ExecuteNow(player.Id, new DevSpawnUnitsCommand(player.Id, "infantry", count, a.X + 0.5, a.Y + 0.5));
            if (!spawned.Success) { Console.WriteLine($"player {player.Id}: spawn rejected ({spawned})"); continue; }
            result.Add((player.Id, a, b));
        }
        sim.State.Match.DevMode = devMode;
        return result;
    }
}
