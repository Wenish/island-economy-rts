using System.Diagnostics;
using System.Globalization;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.Systems;

// Usage:
//   Benchmark [buildingCount ...] [--ticks N] [--ships N] [--routes N] [--profile]
//   Benchmark --pacing [--minutes N] [--seed N]
// --profile prints per-system avg/max ms (wrapped pipeline) per scenario size.
// --pacing runs the headless pacing harness (AI vs AI + scripted human build order).
// --bigmap <mapId> [--ais N] [--ticks N] [--seed N] measures a (large) generated map with N Medium AIs (DD-019 WP-4).
// --mapgen [--count N] [--dump DIR] times the generated archipelago maps (DD-016) and dumps ASCII renderings.
if (args.Contains("--hybrid")) return Hybrid.Run();
if (args.Contains("--network-load")) return NetworkLoad.Run();
if (args.Contains("--latency")) return Latency.Run();
if (args.Contains("--pacing")) return Pacing.Run(args);
if (args.Contains("--mapgen")) return MapGenTiming.Run(args);
if (args.Contains("--bigmap")) return BigMap.Run(args);

var counts = new List<int>();
var ticks = 1200;
var ships = 40;
var routes = 20;
var profile = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--ticks": ticks = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--ships": ships = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--routes": routes = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--profile": profile = true; break;
        default: counts.Add(int.Parse(args[i], CultureInfo.InvariantCulture)); break;
    }
}
if (counts.Count == 0) counts.AddRange([500, 2000, 8000]);

var content = ContentLoader.Default;
Console.WriteLine($"Island Economy RTS simulation benchmark ({RuntimeInfoText()}), {ticks} ticks measured after 200 warm-up ticks");
Console.WriteLine("buildings | placed | map | setup s | tick avg ms | p95 ms | max ms | save KB (gzip) | carts | ships | routes");
var profiles = new List<(int Count, List<ProfiledSystem> Systems)>();
foreach (var count in counts)
{
    var setup = Stopwatch.StartNew();
    var sim = ScenarioCatalog.Build(content, "performance", new ScenarioOptions { PerfBuildings = count, PerfShips = ships, PerfRoutes = routes });
    setup.Stop();
    List<ProfiledSystem>? wrapped = null;
    if (profile)
    {
        // Same state, same pipeline order, each system wrapped by a timer (benchmark-only; the sim never reads clocks).
        wrapped = SystemPipeline.CreateDefault().Select(s => new ProfiledSystem(s)).ToList();
        sim = GameSimulation.FromState(content, sim.State, wrapped.Cast<ISimulationSystem>().ToList());
    }
    sim.RunTicks(200);
    sim.DrainEvents();
    wrapped?.ForEach(w => w.Reset());
    var samples = new double[ticks];
    var sw = new Stopwatch();
    var beforeTicks = GC.GetAllocatedBytesForCurrentThread();
    for (var t = 0; t < ticks; t++)
    {
        sw.Restart();
        sim.Tick();
        sw.Stop();
        samples[t] = sw.Elapsed.TotalMilliseconds;
        if (t % 200 == 0) sim.DrainEvents();
    }
    var tickBytes = (GC.GetAllocatedBytesForCurrentThread() - beforeTicks) / ticks;
    Array.Sort(samples);
    var save = SaveGameSerializer.SerializeState(sim.State);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{count,9} | {sim.State.Buildings.Count,6} | {sim.Map.Width}x{sim.Map.Height} | {setup.Elapsed.TotalSeconds,7:F2} | {samples.Average(),11:F3} | {samples[(int)(ticks * 0.95)],6:F3} | {samples[^1],6:F2} | {save.Length / 1024.0,14:F1} | {sim.State.Carts.Count,5} | {sim.State.Ships.Count,5} | {sim.State.TradeRoutes.Count,6}"));
    if (wrapped is not null)
    {
        profiles.Add((count, wrapped));
        const int repeats = 10;
        var beforeSave = GC.GetAllocatedBytesForCurrentThread();
        sw.Restart();
        for (var i = 0; i < repeats; i++) SaveGameSerializer.SerializeState(sim.State);
        sw.Stop();
        var saveBytes = (GC.GetAllocatedBytesForCurrentThread() - beforeSave) / repeats;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  {tickBytes} B/tick, snapshot body {sw.Elapsed.TotalMilliseconds / repeats:F2} ms and {saveBytes} B allocated per encode, {save.Length * 4 / 1024.0:F1} KiB/s at 4 snapshots/s per peer (estimated)"));
    }
}
foreach (var (count, systems) in profiles)
{
    Console.WriteLine($"\nPer-system profile, {count} buildings (ms over {ticks} ticks): system | avg | max | total");
    foreach (var s in systems.OrderByDescending(s => s.TotalMs))
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {s.Name,-14} | {s.TotalMs / ticks,7:F3} | {s.MaxMs,7:F2} | {s.TotalMs,8:F1}"));
}
return 0;

static string RuntimeInfoText() =>
    $"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}, tick budget {1000.0 / SimConstants.TicksPerSecond:F0} ms";

/// <summary>Benchmark-only timing wrapper around a pipeline system.</summary>
internal sealed class ProfiledSystem(ISimulationSystem inner) : ISimulationSystem
{
    private readonly Stopwatch _sw = new();
    /// <summary>Single system runs above this are listed after the table: they are what a player feels as a hitch.</summary>
    private const double SpikeMs = 8;
    public static readonly List<string> Spikes = [];
    public string Name => inner.Name;
    public double TotalMs { get; private set; }
    public double MaxMs { get; private set; }
    public long AllocatedBytes { get; private set; }
    public void Initialize(GameSimulation sim) => inner.Initialize(sim);
    public void Update(GameSimulation sim)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var (gc0, gc2) = (GC.CollectionCount(0), GC.CollectionCount(2));
        _sw.Restart();
        inner.Update(sim);
        _sw.Stop();
        AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
        var ms = _sw.Elapsed.TotalMilliseconds;
        TotalMs += ms;
        if (ms > MaxMs) MaxMs = ms;
        if (ms > SpikeMs)
            Spikes.Add($"tick {sim.State.Tick} {Name} {ms:0.0} ms, {GC.CollectionCount(0) - gc0}/{GC.CollectionCount(2) - gc2} collections (all/gen2)");
    }
    public void Reset() { TotalMs = 0; MaxMs = 0; AllocatedBytes = 0; Spikes.Clear(); }
}
