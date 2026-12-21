using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-070 (WP-2): natural reviers from sea zones, stage growth, overlap, nest site ladder and spawn fallback.</summary>
public class PirateRevierTests
{
    private const string LargeMap = "proc_isles_g5_rand_ns_4_7_a_lh";

    private static readonly Lazy<GameSimulation> Large = new(() => NewLarge());

    private static GameSimulation NewLarge()
    {
        var config = MatchConfigs.AiOnly(4, seed: 7).Calm();
        config.MapId = LargeMap;
        config.PirateMode = PirateMode.Normal;
        return GameSimulation.CreateNew(TestUtil.Content, config);
    }

    private static GameSimulation NewQuickPlay()
    {
        var config = MatchConfigs.QuickPlay("Tester", 42);
        config.DisastersEnabled = false;
        config.PirateMode = PirateMode.Normal;
        config.DevMode = true;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static GameSimulation Reload(GameSimulation sim, Action<GameState>? edit = null)
    {
        var state = SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State));
        edit?.Invoke(state);
        return GameSimulation.FromState(sim.Content, state);
    }

    private static IEnumerable<int> SettleableIslands(GameSimulation sim) =>
        Enumerable.Range(0, sim.Map.Islands.Count).Where(i => sim.Map.Islands[i].Settleable);

    /// <summary>A crew whose revier is built around <paramref name="island"/> (centre = island centre).</summary>
    private static PirateCrewState CrewAt(GameSimulation sim, PirateCrewState crew, int island)
    {
        (crew.RevierX, crew.RevierY) = PirateRevier.Zones(sim).IslandCentre(island);
        crew.HasRevier = true;
        PirateRevier.Recompute(sim, crew, island, announce: false);
        return crew;
    }

    [Fact]
    public void Revier_grows_from_the_nest_island_over_touching_zones_within_budget_and_reach()
    {
        var sim = Large.Value;
        var zones = PirateRevier.Zones(sim);
        var rv = sim.Content.Pirates.Revier;
        var grown = 0;
        foreach (var island in SettleableIslands(sim))
        {
            var (x, y) = zones.IslandCentre(island);
            var revier = PirateRevier.Build(sim, island, x, y, 0);
            Assert.Equal(island, revier[0]);
            Assert.Equal(revier.Count, revier.Distinct().Count());
            for (var k = 1; k < revier.Count; k++)
            {
                var added = revier[k];
                Assert.Contains(revier.Take(k), earlier => zones.Neighbours(earlier).Contains(added));
                var (cx, cy) = zones.IslandCentre(added);
                Assert.True(Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)) <= rv.StageMaxReach[0]);
            }
            if (revier.Count > 1) Assert.True(revier.Sum(zones.WaterTileCount) <= rv.WaterBudget);
            // A touching island that alone fits next to the nest island is never left out of an otherwise single revier.
            var fits = zones.Neighbours(island).ToArray().Any(n =>
            {
                var (cx, cy) = zones.IslandCentre(n);
                return Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)) <= rv.StageMaxReach[0]
                    && zones.WaterTileCount(island) + zones.WaterTileCount(n) <= rv.WaterBudget;
            });
            if (fits) Assert.True(revier.Count > 1);
            if (revier.Count > 1) grown++;
            Assert.Equal(revier, PirateRevier.Build(sim, island, x, y, 0)); // deterministic
        }
        Assert.True(grown > 0);
    }

    [Fact]
    public void Revier_grows_with_the_nest_stage()
    {
        var sim = Large.Value;
        var zones = PirateRevier.Zones(sim);
        var strictly = 0;
        foreach (var island in SettleableIslands(sim))
        {
            var (x, y) = zones.IslandCentre(island);
            var counts = Enumerable.Range(0, 3).Select(stage => PirateRevier.Build(sim, island, x, y, stage).Count).ToList();
            Assert.True(counts[0] <= counts[1] && counts[1] <= counts[2], $"island {island}: {string.Join("/", counts)}");
            if (counts[2] > counts[0]) strictly++;
        }
        Assert.True(strictly > 0);
    }

    [Fact]
    public void Tiles_are_in_the_revier_exactly_when_their_zone_island_is()
    {
        var sim = NewLarge();
        var zones = PirateRevier.Zones(sim);
        var island = SettleableIslands(sim).First(i => zones.Neighbours(i).Length > 0);
        var crew = CrewAt(sim, sim.State.PirateCrews[0], island);
        var islands = crew.RevierIslands!;
        var map = sim.Map;
        var inside = 0;
        for (var idx = 0; idx < map.TileCount; idx += 7)
        {
            var t = map.PosOf(idx);
            var zone = zones.ZoneAt(t);
            var expected = zone >= 0 && islands.Contains(zone);
            Assert.Equal(expected, PirateRevier.IsInRevier(sim, crew, t));
            Assert.Equal(expected, PirateRevier.IsInRevier(sim, crew, t.X + 0.7, t.Y + 0.2));
            if (expected) inside++;
        }
        Assert.True(inside > 0);
        Assert.All(map.IslandTileIndices(island).ToArray(), i => Assert.True(PirateRevier.IsInRevier(sim, crew, map.PosOf(i))));
        Assert.Equal(islands.Sum(zones.WaterTileCount), PirateRevier.RevierWaterTiles(sim, crew));
        var (minX, minY, maxX, maxY) = PirateRevier.Bounds(sim, crew)!.Value;
        foreach (var i in islands)
            foreach (var w in zones.WaterTiles(i).ToArray())
            {
                var p = map.PosOf(w);
                Assert.True(p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY);
            }

        // Without an island list (old state) the circle of revierRadius applies.
        crew.RevierIslands = null;
        var r = sim.Content.Pirates.RevierRadius;
        var centre = WaterNavigation.TileAt(crew.RevierX, crew.RevierY);
        Assert.True(PirateRevier.IsInRevier(sim, crew, centre));
        Assert.False(PirateRevier.IsInRevier(sim, crew, crew.RevierX + r + 2, crew.RevierY));
        crew.HasRevier = false;
        Assert.False(PirateRevier.IsInRevier(sim, crew, centre));
    }

    [Fact]
    public void Overlapping_reviers_make_contested_waters()
    {
        var sim = NewLarge();
        Assert.True(sim.State.PirateCrews.Count >= 2);
        var zones = PirateRevier.Zones(sim);
        var a = CrewAt(sim, sim.State.PirateCrews[0], SettleableIslands(sim).First(i =>
        {
            var (x, y) = zones.IslandCentre(i);
            return PirateRevier.Build(sim, i, x, y, 0).Count > 1;
        }));
        var bIsland = a.RevierIslands!.Skip(1).First();
        var b = CrewAt(sim, sim.State.PirateCrews[1], bIsland);
        var shared = a.RevierIslands!.Intersect(b.RevierIslands!).ToList();
        Assert.NotEmpty(shared);
        var contested = sim.Map.PosOf(zones.WaterTiles(shared[0])[0]);
        Assert.True(PirateRevier.IsContested(sim, contested));
        Assert.Equal(2, PirateRevier.CrewsAt(sim, contested));
        var onlyA = a.RevierIslands!.Except(b.RevierIslands!).FirstOrDefault(-1);
        if (onlyA >= 0 && zones.WaterTileCount(onlyA) > 0)
            Assert.False(PirateRevier.IsContested(sim, sim.Map.PosOf(zones.WaterTiles(onlyA)[0])));
    }

    [Fact]
    public void Patrol_tiles_are_revier_water_and_deterministic()
    {
        var sim = NewLarge();
        var crew = CrewAt(sim, sim.State.PirateCrews[0], SettleableIslands(sim).First());
        var r1 = new SimRandom(5);
        var r2 = new SimRandom(5);
        var islands = new HashSet<int>();
        for (var k = 0; k < 200; k++)
        {
            var t = PirateRevier.RandomPatrolTile(sim, crew, r1)!.Value;
            Assert.Equal(t, PirateRevier.RandomPatrolTile(sim, crew, r2));
            Assert.True(PirateRevier.IsInRevier(sim, crew, t));
            Assert.True(TerrainInfo.IsNavigable(sim.Map.GetTerrain(t)));
            islands.Add(PirateRevier.Zones(sim).ZoneAt(t));
        }
        if (crew.RevierIslands!.Count > 1) Assert.True(islands.Count > 1);
    }

    [Fact]
    public void Nest_sites_skip_other_crews_site_islands_and_prefer_islands_outside_their_reviers()
    {
        var sim = NewLarge();
        var first = sim.State.PirateCrews[0];
        var second = sim.State.PirateCrews[1];
        var before = PirateNestRules.RankSites(sim, second);
        var top = before[0];

        first.HasSite = true;
        CrewAt(sim, first, top.IslandIndex);
        var ranked = PirateNestRules.RankSites(sim, second);
        Assert.DoesNotContain(ranked, s => s.IslandIndex == top.IslandIndex);
        // Overlap is allowed: only the site island itself drops out, islands inside the first revier stay candidates.
        Assert.Equal(before.Count - 1, ranked.Count);

        var minHome = sim.Content.Pirates.NestSite.MinDistanceFromHomes;
        bool Preferred(PirateNestSite s)
        {
            var (x, y) = PirateNestRules.SiteCentre(sim, s);
            return PirateNestRules.HomeDistance(sim, x, y) >= minHome && !PirateRevier.ContainsIsland(sim, first, s.IslandIndex);
        }
        if (ranked.Any(Preferred)) Assert.True(Preferred(ranked[0]));
    }

    [Fact]
    public void Wave_spawns_in_open_sea_when_no_map_edge_is_found()
    {
        var sim = Large.Value;
        var site = PirateNestRules.RankSites(sim, sim.State.PirateCrews[0])[0];
        var nav = WaterNavigation.For(sim);
        var open = PirateNestRules.OpenSeaSpawn(sim, site.Water)!.Value;
        Assert.Equal(nav.ComponentOf(site.Water), nav.ComponentOf(open));
        Assert.Equal(-1, PirateRevier.Zones(sim).ZoneAt(open));
        Assert.Equal(PirateNestRules.EdgeSpawn(sim, site.Water) ?? open, PirateNestRules.SpawnPoint(sim, site.Water));
        Assert.Null(PirateNestRules.OpenSeaSpawn(sim, new TilePos(-5, -5)));
    }

    [Fact]
    public void Arriving_crew_gets_its_revier_and_saves_continue_identically()
    {
        var sim = NewQuickPlay();
        Sea.Ok(sim, 1, new DevSpawnPirateCrewCommand());
        sim.Tick();
        var crew = sim.State.PirateCrews[0];
        Assert.Equal(PirateCrewStatus.Active, crew.Status);
        Assert.Equal(PirateNoSiteReason.None, crew.NoSiteReason);
        var site = PirateRevier.NestIsland(sim, crew);
        Assert.Equal(site, crew.RevierIslands![0]);
        Assert.Equal(PirateRevier.Build(sim, site, crew.RevierX, crew.RevierY, 0), crew.RevierIslands);

        var loaded = Reload(sim);
        var old = Reload(sim, s => s.PirateCrews[0].RevierIslands = null); // a save from before DD-070
        Assert.Equal(crew.RevierIslands, loaded.State.PirateCrews[0].RevierIslands);
        Assert.Equal(crew.RevierIslands, old.State.PirateCrews[0].RevierIslands);
        sim.RunTicks(400);
        loaded.RunTicks(400);
        old.RunTicks(400);
        var json = SaveGameSerializer.SerializeStateJson(sim.State);
        Assert.Equal(json, SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Equal(json, SaveGameSerializer.SerializeStateJson(old.State));
    }

    [Fact]
    public void Defeat_clears_the_revier()
    {
        var sim = NewQuickPlay();
        Sea.Ok(sim, 1, new DevSpawnPirateCrewCommand());
        sim.Tick();
        var crew = sim.State.PirateCrews[0];
        foreach (var s in sim.State.Ships.Values.Where(s => s.OwnerId == crew.Id).ToList()) sim.State.Ships.Remove(s.Id);
        sim.Tick();
        Assert.False(crew.HasRevier);
        Assert.Null(crew.RevierIslands);
        Assert.False(PirateRevier.IsInRevier(sim, crew, new TilePos(10, 10)));
    }
}
