using System.Diagnostics;
using System.Globalization;
using System.Text;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-12) balancing targets for a felt but fair threat: default Normal pirates, 4 Medium AIs on a
/// large map, natural activation; measured for an hour after the first wave arrived. Logs a per-crew timeline.</summary>
public class PirateBalanceTests(ITestOutputHelper output)
{
    private const string MapId = "proc_isles_g6_rand_ns_4_7_a_lh";

    /// <summary>Per-crew measurements in game minutes (-1 = never).</summary>
    internal sealed class CrewLog
    {
        public int CrewId;
        public double Arrival = -1, Founded = -1;
        public List<double> Stages = [];
        public int Raids, Plunders, Sunk, FenceTrips, Warnings, Aborts, HomeRaids, HomeWarnings;
        public Dictionary<int, int> RaidsByVictim = [];
        public List<(int Minute, int Treasury, int Stock)> Treasury = [];
        /// <summary>Revier size at founding and after every stage upgrade: islands and zone water tiles.</summary>
        public List<(int Islands, int Water)> Reviers = [];

        /// <summary>Game minutes per raid attempt (warning) since founding; -1 without nest or attempts.</summary>
        public double MinutesPerAttempt(double end) => Founded < 0 || Warnings == 0 ? -1 : (end - Founded) / Warnings;
    }

    internal sealed record Report(GameSimulation Sim, List<CrewLog> Crews, double FirstArrival,
        Dictionary<int, (bool Defeated, int Settlements, int Treasury)> Players)
    {
        public int MinPlayerTreasury { get; init; }
        /// <summary>Navigable water tiles of the map and tiles lying in two or more reviers at the end.</summary>
        public int MapWater { get; init; }
        public int ContestedWater { get; init; }
        public double EndMinute => Sim.State.Tick / (double)SimConstants.TicksPerMinute;
    }

    /// <summary>Runs until <paramref name="minutesAfterArrival"/> game minutes after the first wave arrived (or
    /// <paramref name="maxMinutes"/>), polling every second; optionally with the pirate holdings audit.</summary>
    internal static Report Run(ulong seed, int minutesAfterArrival, int maxMinutes, ITestOutputHelper? log = null, PirateAudit? audit = null,
        string mapId = MapId, PirateMode mode = PirateMode.Normal)
    {
        var config = MatchConfigs.AiOnly(4, seed: seed);
        config.DisastersEnabled = false;
        config.MapId = mapId;
        config.PirateMode = mode;
        var sim = audit is null ? GameSimulation.CreateNew(TestUtil.Content, config)
            : GameSimulation.CreateNew(TestUtil.Content, config, audit.Wrap(SystemPipeline.CreateDefault()));
        // Nothing of the pirates exists before the first wave; the audit starts just before it is due.
        if (audit is not null) audit.Enabled = false;
        var activation = SimTime.SecondsToTicks(TestUtil.Content.Pirates.Activation.MinSeconds);
        var crews = sim.State.PirateCrews.ToDictionary(c => c.Id, c => new CrewLog { CrewId = c.Id });
        var fencing = new HashSet<int>();
        double firstArrival = -1;
        var watch = Stopwatch.StartNew();
        var minResidents = TestUtil.Content.Pirates.Activation.MinResidents;
        var minTreasury = int.MaxValue;
        bool Home(SimEvent e) => sim.State.Settlements.TryGetValue(e.EntityId, out var s) && PirateRaidRules.IsHomeIsland(sim, s);
        void NoteRevier(CrewLog c)
        {
            var crew = sim.State.PirateCrews.First(x => x.Id == c.CrewId);
            c.Reviers.Add((crew.RevierIslands?.Count ?? 0, PirateRevier.RevierWaterTiles(sim, crew)));
        }
        for (var second = 0; second < maxMinutes * 60; second++)
        {
            if (audit is { Enabled: false } && sim.State.Tick >= activation - SimConstants.TicksPerMinute
                && sim.State.Players.Keys.Any(id => PopulationRules.PlayerResidents(sim, id) >= minResidents - 30)) audit.Enabled = true;
            sim.RunTicks(SimConstants.TicksPerSecond);
            var minute = sim.State.Tick / (double)SimConstants.TicksPerMinute;
            foreach (var p in sim.State.Players.Values) minTreasury = Math.Min(minTreasury, p.Treasury);
            foreach (var e in sim.DrainEvents())
            {
                if (e.Type < SimEventType.PirateWaveArrived || !crews.TryGetValue((int)e.Value, out var c)) continue;
                switch (e.Type)
                {
                    case SimEventType.PirateWaveArrived when c.Arrival < 0: c.Arrival = minute; break;
                    case SimEventType.PirateNestFounded when c.Founded < 0:
                        c.Founded = minute;
                        NoteRevier(c);
                        break;
                    case SimEventType.PirateNestUpgraded:
                        c.Stages.Add(minute);
                        NoteRevier(c);
                        break;
                    case SimEventType.PirateRaid:
                        c.Raids++;
                        if (Home(e)) c.HomeRaids++;
                        c.RaidsByVictim[e.PlayerId] = c.RaidsByVictim.GetValueOrDefault(e.PlayerId) + 1;
                        break;
                    case SimEventType.PirateRaidWarning:
                        c.Warnings++;
                        if (Home(e)) c.HomeWarnings++;
                        break;
                    case SimEventType.PirateRaidAborted: c.Aborts++; break;
                    case SimEventType.PirateShipPlundered: c.Plunders++; break;
                    case SimEventType.PirateShipSunk: c.Sunk++; break;
                }
            }
            foreach (var ship in sim.State.Ships.Values)
            {
                if (!SimConstants.IsPirate(ship.OwnerId)) continue;
                if (ship.PirateTask == PirateShipTask.FenceTrip) { if (fencing.Add(ship.Id)) crews[ship.OwnerId].FenceTrips++; }
                else fencing.Remove(ship.Id);
            }
            if (firstArrival < 0 && crews.Values.Any(c => c.Arrival >= 0)) firstArrival = crews.Values.Where(c => c.Arrival >= 0).Min(c => c.Arrival);
            if (second % 600 == 599)
                foreach (var crew in sim.State.PirateCrews)
                {
                    var stock = PirateNestRules.NestSettlement(sim.State, crew) is { } nest ? nest.Inventory.Values.Sum() : 0;
                    crews[crew.Id].Treasury.Add(((int)Math.Round(minute), crew.Treasury, stock));
                }
            if (firstArrival >= 0 && minute >= firstArrival + minutesAfterArrival) break;
        }
        var players = sim.State.Players.Values.ToDictionary(p => p.Id,
            p => (p.IsDefeated, sim.State.Settlements.Values.Count(s => s.OwnerId == p.Id), p.Treasury));
        log?.WriteLine($"{sim.State.Tick / SimConstants.TicksPerMinute} game min in {watch.Elapsed.TotalSeconds:0} s real");
        if (log is not null)
        {
            var ctx = new PirateRaidRules.Context(sim);
            foreach (var crew in sim.State.PirateCrews.Where(c => c.HasRevier))
            {
                var inside = sim.State.Settlements.Values
                    .Where(s => sim.State.Players.ContainsKey(s.OwnerId) && PirateRevier.ContainsIsland(sim, crew, sim.Map.GetIslandIndex(s.IslandId)))
                    .Select(s =>
                    {
                        var tp = sim.State.Buildings[s.TradingPostBuildingId];
                        var d = Math.Sqrt(Math.Pow(tp.Origin.X - crew.RevierX, 2) + Math.Pow(tp.Origin.Y - crew.RevierY, 2));
                        return $"P{s.OwnerId}{(PirateRaidRules.IsHomeIsland(sim, s) ? "h" : "")}@{d:0}{(crew.ExploredIslands.ContainsKey(s.IslandId) ? "e" : "")}" +
                            $"{(PirateRaidRules.IsDefended(sim, s, ctx) ? "d" : "")}";
                    });
                log.WriteLine($"crew {crew.Id} revier islands [{string.Join(",", crew.RevierIslands ?? [])}] explored {crew.ExploredIslands.Count} " +
                    $"need {PirateRaidRules.NeedsResources(sim, crew)} settlements in revier (h home, e explored, d defended): {string.Join(" ", inside)}");
                var nest = PirateNestRules.NestSettlement(sim.State, crew);
                log.WriteLine($"crew {crew.Id} stock {string.Join(",", nest?.Inventory.Select(kv => $"{kv.Key}:{kv.Value}") ?? [])} buildings " +
                    string.Join(",", sim.State.Buildings.Values.Where(b => b.OwnerId == crew.Id && !b.IsRuin).GroupBy(b => b.DefId).Select(g => $"{g.Key}:{g.Count()}")) +
                    " ships " + string.Join(",", sim.State.Ships.Values.Where(s => s.OwnerId == crew.Id).Select(s => $"{s.DefId}/{s.Health:0}/{s.MountedCannons}c/{s.PirateTask}")));
            }
        }
        int mapWater = 0, contested = 0;
        for (var i = 0; i < sim.Map.Width * sim.Map.Height; i++)
        {
            if (!TerrainInfo.IsNavigable(sim.Map.GetTerrain(i))) continue;
            mapWater++;
            if (PirateRevier.IsContested(sim, sim.Map.PosOf(i))) contested++;
        }
        var report = new Report(sim, crews.Values.OrderByDescending(c => c.CrewId).ToList(), firstArrival, players)
        {
            MinPlayerTreasury = minTreasury == int.MaxValue ? 0 : minTreasury,
            MapWater = mapWater,
            ContestedWater = contested,
        };
        if (log is not null) foreach (var line in Describe(report)) log.WriteLine(line);
        return report;
    }

    internal static IEnumerable<string> Describe(Report r)
    {
        static string M(double m) => m < 0 ? "-" : m.ToString("0.0", CultureInfo.InvariantCulture);
        static string Pct(int part, int whole) => whole == 0 ? "-" : (100.0 * part / whole).ToString("0.0", CultureInfo.InvariantCulture) + "%";
        yield return $"map {r.Sim.Map.Width}x{r.Sim.Map.Height}, {r.Sim.Map.Islands.Count} islands, water {r.MapWater}, " +
            $"contested {r.ContestedWater} ({Pct(r.ContestedWater, r.MapWater)}), min AI treasury {r.MinPlayerTreasury}, end {M(r.EndMinute)} min";
        yield return $"first arrival {M(r.FirstArrival)} min";
        yield return "crew | arrival | founded | stages | raids home (victims) | warn home/abort | min/attempt | plunders | sunk | fence trips | revier islands/water% per stage";
        foreach (var c in r.Crews)
        {
            var victims = string.Join(",", c.RaidsByVictim.OrderBy(v => v.Key).Select(v => $"P{v.Key}:{v.Value}"));
            var reviers = string.Join(" ", c.Reviers.Select(v => $"{v.Islands}/{Pct(v.Water, r.MapWater)}"));
            yield return $"{c.CrewId} | {M(c.Arrival)} | {M(c.Founded)} | {string.Join("/", c.Stages.Select(M))} | {c.Raids} {c.HomeRaids} ({victims}) | " +
                $"{c.Warnings} {c.HomeWarnings}/{c.Aborts} | {M(c.MinutesPerAttempt(r.EndMinute))} | {c.Plunders} | {c.Sunk} | {c.FenceTrips} | {reviers}";
            var sb = new StringBuilder("   treasury/stock:");
            foreach (var (minute, treasury, stock) in c.Treasury) sb.Append(CultureInfo.InvariantCulture, $" {minute}m {treasury}/{stock}");
            yield return sb.ToString();
        }
        yield return "players: " + string.Join(", ", r.Players.OrderBy(p => p.Key)
            .Select(p => $"P{p.Key} {(p.Value.Defeated ? "DEFEATED " : "")}{p.Value.Settlements} settl {p.Value.Treasury} coins"));
    }

    /// <summary>DD-070 balancing measurement over several large generated maps (slow, ~minutes in Release): set
    /// <c>ISLAND_PIRATE_BALANCE=1</c> (optionally <c>ISLAND_PIRATE_BALANCE_SEEDS=7,11,…</c>, <c>ISLAND_PIRATE_BALANCE_MODE=Off</c>
    /// for the AI baseline) and run with <c>-c Release --filter Pirate_balance_over_large_maps</c>. Without the variable it
    /// returns at once; the fast assertion version is
    /// <see cref="Pirates_are_a_felt_but_fair_threat_within_an_hour_of_the_first_wave"/>.</summary>
    [Fact]
    public void Pirate_balance_over_large_maps()
    {
        if (Environment.GetEnvironmentVariable("ISLAND_PIRATE_BALANCE") != "1") return;
        var seeds = (Environment.GetEnvironmentVariable("ISLAND_PIRATE_BALANCE_SEEDS") ?? "7,11,23,42,99")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => ulong.Parse(s, CultureInfo.InvariantCulture)).ToList();
        var mode = Enum.Parse<PirateMode>(Environment.GetEnvironmentVariable("ISLAND_PIRATE_BALANCE_MODE") ?? nameof(PirateMode.Normal));
        var failures = new List<string>();
        foreach (var seed in seeds)
        {
            var mapId = $"proc_isles_g6_rand_ns_4_{seed}_a_lh";
            output.WriteLine($"=== {mapId}");
            // Waves are staggered 20 min apart: 75 min after the first one leaves the third crew ~35 min with a nest.
            var r = Run(seed, minutesAfterArrival: 75, maxMinutes: 150, output, mapId: mapId, mode: mode);
            foreach (var c in r.Crews.Where(_ => mode != PirateMode.Off))
            {
                if (c.Founded < 0) failures.Add($"{mapId}: crew {c.CrewId} founded no nest");
                else if (c.Raids + c.Plunders == 0) failures.Add($"{mapId}: crew {c.CrewId} never raided or plundered");
                else if (c.Warnings == 0) output.WriteLine($"note {mapId}: crew {c.CrewId} attempted no island raid (all revier targets defended?)");
                if (c.HomeRaids * 2 > Math.Max(1, c.Raids)) failures.Add($"{mapId}: crew {c.CrewId} raided mostly home islands");
            }
            foreach (var p in r.Players.Where(p => p.Value.Defeated || p.Value.Treasury <= 0))
                failures.Add($"{mapId}: player {p.Key} defeated or bankrupt");
        }
        foreach (var f in failures) output.WriteLine("TARGET MISSED " + f);
        Assert.Empty(failures);
    }

    [Fact]
    public void Threat_counts_raidable_colonies_their_owners_and_sea_lanes_in_the_revier()
    {
        const double r = 60;
        var targets = new List<(double X, double Y, int Owner, bool Home)>
        {
            (10, 0, 1, true),   // home Trading Posts never count
            (20, 0, 1, false),
            (0, 30, 1, false),
            (0, -40, 2, false),
            (100, 0, 3, false), // outside
        };
        Assert.Equal(3 * PirateNestRules.ColonyThreat + 2 * PirateNestRules.OwnerThreat, PirateNestRules.Threat(0, 0, r, targets, []));

        var lanes = new List<(double AX, double AY, double BX, double BY)>
        {
            (-100, 40, 100, 40),  // passes 40 < 0.8 × 60 away
            (-100, 50, 100, 50),  // 50 > 48: outside
            (200, 0, 100, 0),     // ends 100 away
        };
        Assert.Equal(1, PirateNestRules.Threat(0, 0, r, [], lanes));
    }

    [Fact]
    public void Nest_sites_far_from_homes_are_ranked_by_threat_first()
    {
        var config = MatchConfigs.AiOnly(4, seed: 3);
        config.DisastersEnabled = false;
        config.MapId = MapId;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        sim.RunTicks(SimConstants.TicksPerMinute * 3); // the AIs found their home Trading Posts
        var p = sim.Content.Pirates;
        var targets = new List<(double X, double Y, int Owner, bool Home)>();
        var lanes = new List<(double AX, double AY, double BX, double BY)>();
        PirateNestRules.CollectTargetsAndLanes(sim, targets, lanes);
        Assert.NotEmpty(lanes);

        var threats = PirateNestRules.RankSites(sim, sim.State.PirateCrews[0])
            .Select(s => (Site: s, Centre: PirateNestRules.SiteCentre(sim, s)))
            .TakeWhile(s => PirateNestRules.HomeDistance(sim, s.Centre.X, s.Centre.Y) >= p.NestSite.MinDistanceFromHomes)
            .Select(s =>
            {
                // DD-070: the threat of the site's stage-I revier (sea zones), not of a circle.
                var zones = PirateRevier.Zones(sim);
                var revier = PirateRevier.Build(sim, s.Site.IslandIndex, s.Centre.X, s.Centre.Y, 0);
                var mask = new bool[zones.IslandCount];
                foreach (var i in revier) mask[i] = true;
                return PirateNestRules.Threat(zones, mask, targets, lanes);
            }).ToList();
        Assert.NotEmpty(threats);
        Assert.Equal(threats.OrderByDescending(t => t), threats);
        Assert.True(threats[0] > 0, "the best site covers no sea lane");
    }

    /// <summary>Also the WP-11 long-run audit: the crews found nests that produce, and pirates never gain coins or goods
    /// without a source (see <see cref="PirateAudit"/>).</summary>
    [Fact]
    public void Pirates_are_a_felt_but_fair_threat_within_an_hour_of_the_first_wave()
    {
        var audit = new PirateAudit(TestUtil.Content);
        var r = Run(seed: 11, minutesAfterArrival: 60, maxMinutes: 150, output, audit);
        var sim = r.Sim;
        output.WriteLine($"audit: {audit.Steps} system steps, pirate production {string.Join(", ", audit.Produced.Select(p => $"{p.Key} {p.Value}"))}, " +
            $"injected coins {audit.InjectedCoins}, coins from players {audit.CoinsFromPlayers}, fence sales {audit.FenceSaleCoins}, " +
            $"goods from players {audit.GoodsFromPlayers}, goods from traders {audit.GoodsFromTraders}");
        foreach (var v in audit.Violations.Take(10)) output.WriteLine("VIOLATION " + v);

        Assert.True(sim.State.PirateCrews.Count >= 2, $"expected 2+ crews on a {sim.Map.Width}² map");
        Assert.True(r.FirstArrival >= 0, "no pirate wave arrived");
        Assert.All(r.Crews, c => Assert.True(c.Founded >= 0, $"crew {c.CrewId} founded no nest"));
        Assert.All(r.Crews, c => Assert.True(c.Raids + c.Plunders > 0, $"crew {c.CrewId} never raided or plundered"));
        Assert.Contains(r.Crews, c => c.Stages.Count >= 1);
        // DD-070: reviers cover meaningful sea but not the map, grow per stage; home raids stay the exception.
        Assert.All(r.Crews.Where(c => c.Founded >= 0), c =>
        {
            var share = c.Reviers[0].Water / (double)r.MapWater;
            Assert.True(share is > 0.05 and < 0.3, $"crew {c.CrewId} stage I revier covers {share:P1} of the water");
            for (var i = 1; i < c.Reviers.Count; i++) Assert.True(c.Reviers[i].Water >= c.Reviers[i - 1].Water, $"crew {c.CrewId} revier shrank");
        });
        Assert.True(r.ContestedWater < r.MapWater / 4, $"contested {r.ContestedWater} of {r.MapWater} water tiles");
        Assert.True(r.Crews.Sum(c => c.HomeRaids) * 2 <= Math.Max(1, r.Crews.Sum(c => c.Raids)), "mostly home raids");
        Assert.All(r.Players, p => Assert.False(p.Value.Defeated, $"player {p.Key} defeated"));
        Assert.All(r.Players, p => Assert.True(p.Value.Settlements >= 1 && p.Value.Treasury > 0, $"player {p.Key} wiped or bankrupt"));

        Assert.Empty(audit.Violations);
        Assert.NotEmpty(audit.Produced);
        Assert.All(sim.State.PirateCrews.Where(c => c.NestBuildingId != 0), crew => Assert.Contains(sim.State.Buildings.Values,
            b => b.OwnerId == crew.Id && b.Construction == ConstructionState.Completed && sim.Content.GetBuilding(b.DefId).Recipe is not null));
        Assert.All(sim.State.AiStates.Values, ai => Assert.True(ai.CommandsRejected <= ai.CommandsIssued / 50 + 2,
            $"AI {ai.PlayerId}: {ai.CommandsRejected}/{ai.CommandsIssued} rejected"));
    }
}
