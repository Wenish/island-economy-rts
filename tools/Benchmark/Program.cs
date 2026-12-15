using System.Diagnostics;
using System.Globalization;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;

// Usage: Benchmark [buildingCount ...] [--ticks N] [--ships N] [--routes N]
var counts = new List<int>();
var ticks = 1200;
var ships = 40;
var routes = 20;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--ticks": ticks = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--ships": ships = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--routes": routes = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        default: counts.Add(int.Parse(args[i], CultureInfo.InvariantCulture)); break;
    }
}
if (counts.Count == 0) counts.AddRange([500, 2000, 8000]);

var content = ContentLoader.Default;
Console.WriteLine($"Island Economy RTS simulation benchmark ({RuntimeInfoText()}), {ticks} ticks measured after 200 warm-up ticks");
Console.WriteLine("buildings | placed | map | setup s | tick avg ms | p95 ms | max ms | save KB (gzip) | carts | ships | routes");
foreach (var count in counts)
{
    var setup = Stopwatch.StartNew();
    var sim = ScenarioCatalog.Build(content, "performance", new ScenarioOptions { PerfBuildings = count, PerfShips = ships, PerfRoutes = routes });
    setup.Stop();
    sim.RunTicks(200);
    sim.DrainEvents();
    var samples = new double[ticks];
    var sw = new Stopwatch();
    for (var t = 0; t < ticks; t++)
    {
        sw.Restart();
        sim.Tick();
        sw.Stop();
        samples[t] = sw.Elapsed.TotalMilliseconds;
        if (t % 200 == 0) sim.DrainEvents();
    }
    Array.Sort(samples);
    var save = SaveGameSerializer.SerializeState(sim.State);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{count,9} | {sim.State.Buildings.Count,6} | {sim.Map.Width}x{sim.Map.Height} | {setup.Elapsed.TotalSeconds,7:F2} | {samples.Average(),11:F3} | {samples[(int)(ticks * 0.95)],6:F3} | {samples[^1],6:F2} | {save.Length / 1024.0,14:F1} | {sim.State.Carts.Count,5} | {sim.State.Ships.Count,5} | {sim.State.TradeRoutes.Count,6}"));
}
return 0;

static string RuntimeInfoText() =>
    $"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}, tick budget {1000.0 / SimConstants.TicksPerSecond:F0} ms";
