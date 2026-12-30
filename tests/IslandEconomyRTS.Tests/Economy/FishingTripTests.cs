using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-151: boats and rods of the fishers. They only read the match and are the same for everybody.</summary>
public class FishingTripTests(ITestOutputHelper output)
{
    /// <summary>The coast at <see cref="Eco.Fisherman"/> looks east.</summary>
    private const int East = 3;
    private const double Cycle = 80;

    private static (GameSimulation Sim, BuildingState Hut) Hut()
    {
        var sim = Eco.WithRoads();
        var hut = Eco.Build(sim, "fishermans_hut", Eco.Fisherman);
        sim.RunTicks(600);
        Assert.Equal(ProductionStatus.Producing, hut.Status);
        return (sim, hut);
    }

    private static BuildingState With(BuildingState b, int id, int ticks = 0, int owner = 1) =>
        new() { Id = id, DefId = b.DefId, OwnerId = owner, Origin = b.Origin, Rotation = b.Rotation, ProductionTicks = ticks, Status = ProductionStatus.Producing };

    [Fact]
    public void TwoOfThreeHuts_HaveABoat()
    {
        var boats = Enumerable.Range(1, 3000).Count(id => FishingTrips.HasBoat(new BuildingState { Id = id }));
        Assert.InRange(boats, 1900, 2100);
    }

    [Fact]
    public void EverybodySeesTheSame_AlsoAfterLoadingInTheMiddleOfACycle()
    {
        var (sim, hut) = Hut();
        var (other, same) = Hut();
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        for (var i = 0; i < 40; i++)
        {
            var expected = Look(sim, hut);
            Assert.Equal(expected, Look(other, same));
            Assert.Equal(expected, Look(loaded, loaded.State.Buildings[hut.Id]));
            foreach (var match in new[] { sim, other, loaded }) match.RunTicks(97);
        }

        static (FishingMoment?, FishingCast) Look(GameSimulation match, BuildingState b) =>
            (FishingTrips.Find(match, b, East) is { } trip ? FishingTrips.At(match, b, trip) : null,
                FishingTrips.Cast(FishingTrips.Seed(match, b), b.ProductionTicks / 20.0, Cycle));
    }

    [Fact]
    public void Seed_StaysForTheWholeCycle_AndChangesWithTheNext()
    {
        var (sim, hut) = Hut();
        var seeds = new List<ulong>();
        for (var i = 0; i < 4000; i++)
        {
            var before = hut.ProductionTicks;
            sim.RunTicks(1);
            var seed = FishingTrips.Seed(sim, hut);
            if (seeds.Count == 0 || hut.ProductionTicks < before) seeds.Add(seed);
            else if (hut.Status == ProductionStatus.Producing && before > 0) Assert.Equal(seeds[^1], seed);
        }
        Assert.True(seeds.Count >= 3);
        Assert.Equal(seeds.Count, seeds.Distinct().Count());
        // Pirates without rum advance every other tick only.
        var crew = -1;
        Assert.Equal(FishingTrips.Seed(sim, With(hut, 7, 10, crew)), FishingTrips.Seed(sim, With(hut, 7, 11, crew)));
    }

    private static bool StaysIn(GameSimulation sim, BuildingState b)
    {
        var (first, last) = FishingTrips.Cycle(sim, b);
        var (from, to) = (AtmosphereSchedule.MinutesAt(first), AtmosphereSchedule.MinutesAt(last));
        return AtmosphereSchedule.NightWithin(from, to) || AtmosphereSchedule.StormWithin(sim.State.Match.Seed, from, to);
    }

    /// <summary>DD-153, over four days. Only the clock of the hut moves, as it does in a match.</summary>
    [Theory]
    [InlineData(1.0), InlineData(0.45)]
    public void NoBoatIsOutAtNightOrInAStorm_AndNoneTurnsBack(double efficiency)
    {
        var (sim, hut) = Hut();
        hut.Efficiency = efficiency;
        var length = ProductionRules.CycleTicks(sim.Content.GetBuilding(hut.DefId), hut);
        int storms = 0, nights = 0, trips = 0, clear = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            sim.State.Match.Seed = seed;
            for (var start = 137L * (long)seed; start < 4 * AtmosphereSchedule.DayMinutes * AtmosphereSchedule.TicksPerMinute; start += length)
            {
                bool? stays = null;
                for (var ticks = 0; ticks < length; ticks += 40)
                {
                    (sim.State.Tick, hut.ProductionTicks) = (start + ticks, ticks);
                    Assert.Equal(stays ??= StaysIn(sim, hut), StaysIn(sim, hut));
                    var minutes = AtmosphereSchedule.MinutesAt(sim.State.Tick);
                    var (night, storm) = (AtmosphereSchedule.IsNight(AtmosphereSchedule.HourAt(minutes)), AtmosphereSchedule.WeatherAt(seed, minutes).Kind == Weather.Storm);
                    if (night) nights++;
                    if (storm) storms++;
                    Assert.False((night || storm) && !stays.Value, $"seed {seed}: out in the {(night ? "night" : "storm")} at minute {minutes:0.0}");
                }
                clear++;
                if (stays == false) trips++;
            }
        }
        output.WriteLine($"{trips} of {clear} cycles with a trip, {nights} looks at night, {storms} in a storm");
        Assert.True(nights > 0 && storms > 0);
        Assert.InRange(trips / (double)clear, 0.55, 0.85);
    }

    [Fact]
    public void Cycle_KeepsItsStart_AlsoAfterLoading()
    {
        var (sim, hut) = Hut();
        var cycle = FishingTrips.Cycle(sim, hut);
        while (hut.ProductionTicks > 0)
        {
            Assert.Equal(cycle, FishingTrips.Cycle(sim, hut));
            sim.RunTicks(1);
        }
        Assert.Equal(cycle.To, sim.State.Tick);
        sim.RunTicks(300);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(FishingTrips.Cycle(sim, hut), FishingTrips.Cycle(loaded, loaded.State.Buildings[hut.Id]));
    }

    [Fact]
    public void Looking_ChangesNothing()
    {
        var (sim, hut) = Hut();
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        for (var id = 1; id < 20; id++) FishingTrips.Find(sim, With(hut, id), East);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
    }

    [Fact]
    public void Trips_StayOnOpenWater_WithoutJumps_AndEndAtTheLanding()
    {
        var (sim, hut) = Hut();
        var ways = new HashSet<string>();
        for (var id = 1; id <= 60; id++)
        {
            var b = With(hut, id);
            var trip = FishingTrips.Find(sim, b, East);
            Assert.NotNull(trip);
            var home = FishingTrips.Moored(sim, b, East)!.Value;
            foreach (var cycle in new[] { Cycle, 200 })
            {
                var last = FishingTrips.At(trip, 0, cycle);
                Assert.Equal(FishingPhase.Ashore, last.Phase);
                Near(home, last);
                var phases = new HashSet<FishingPhase>();
                for (var t = 0.05; t < cycle; t += 0.05)
                {
                    var now = FishingTrips.At(trip, t, cycle);
                    phases.Add(now.Phase);
                    Assert.True(Distance(now, last) <= FishingTrips.Speed * 0.05 * 1.05, $"hut {id} jumps at {t}: {last} -> {now}");
                    Assert.True(now.DirX * last.DirX + now.DirY * last.DirY > 0.97, $"hut {id} turns too fast at {t}: {last} -> {now}");
                    var tile = new TilePos((int)Math.Floor(now.X), (int)Math.Floor(now.Y));
                    Assert.True(TerrainInfo.IsWater(sim.Map.GetTerrain(tile)) && sim.Grid.BuildingAt(tile) == 0);
                    last = now;
                }
                Assert.Equal(6, phases.Count);
                Assert.Equal(FishingPhase.Unloading, last.Phase);
                Near(home, last);
            }
            var there = FishingTrips.At(trip, 35, Cycle);
            ways.Add($"{there.X:0.0} {there.Y:0.0} {there.Phase}");
        }
        Assert.True(ways.Count > 50, $"only {ways.Count} different trips");

        static double Distance(FishingMoment a, FishingMoment b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        static void Near(FishingMoment a, FishingMoment b)
        {
            Assert.True(Distance(a, b) < 1e-6);
            Assert.True(a.DirX * b.DirX + a.DirY * b.DirY > 0.99);
        }
    }

    [Fact]
    public void Casts_FillTheTime_AndDifferBetweenHutsAndCycles()
    {
        var plans = new HashSet<string>();
        var counts = new HashSet<int>();
        for (var seed = 1UL; seed <= 100; seed++)
        {
            var (last, plan) = (FishingTrips.Cast(seed, 0, Cycle), "");
            for (var t = 0.0; t < Cycle; t += 0.05)
            {
                var now = FishingTrips.Cast(seed, t, Cycle);
                Assert.True(now.Index == last.Index || now.Index == last.Index + 1);
                Assert.True(now.At <= now.Length && now.Length > 3, $"{now}");
                if (now.Index != last.Index) plan += $"{t:0} ";
                last = now;
            }
            Assert.True(last.Fish);
            counts.Add(last.Index + 1);
            plans.Add(plan);
        }
        Assert.True(plans.Count > 95, $"only {plans.Count} different plans");
        Assert.All(counts, n => Assert.InRange(n, 3, 6));
        Assert.True(counts.Count >= 3);
    }

    [Fact]
    public void NoWater_NoTrip()
    {
        var (sim, hut) = Hut();
        Assert.Null(FishingTrips.Find(sim, hut, 1)); // looks inland
        Assert.Null(FishingTrips.Moored(sim, hut, 1));
        Assert.Null(FishingTrips.Find(sim, Eco.Force(sim, "forester", Eco.Forester), East));
    }

    [Fact]
    public void MostPlacesOnGeneratedCoasts_LeaveRoomForATrip()
    {
        var config = MatchConfigs.QuickPlay("Tester", 5).Calm();
        config.MapId = ProceduralMaps.IslesMapId(new IslesMapSpec(default, 2, 5));
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        var (all, found) = (0, 0);
        for (var y = 1; y < sim.Map.Height - 1; y++)
        for (var x = 1; x < sim.Map.Width - 1; x++)
        {
            if (sim.Map.GetTerrain(new TilePos(x, y)) != TerrainType.Beach) continue;
            var b = new BuildingState { Id = ++all, DefId = "fishermans_hut", OwnerId = 1, Origin = new TilePos(x, y) };
            var facing = Enumerable.Range(0, 4).FirstOrDefault(r => Footprint.FrontTiles(b.Origin, 1, 1, r).All(t => TerrainInfo.IsWater(sim.Map.GetTerrain(t))), -1);
            if (facing < 0) all--;
            else if (FishingTrips.Find(sim, b, facing) is not null) found++;
        }
        output.WriteLine($"{found} of {all}");
        Assert.True(all > 100 && found > 0.85 * all, $"{found} of {all}");
    }
}
