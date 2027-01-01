using System.Diagnostics;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-173: boats of the fishing huts give way to ships. Only the clock, the hut and the ships are moved here, as they are in a match.</summary>
public class FishingGiveWayTests(ITestOutputHelper output)
{
    /// <summary>The coast at <see cref="Eco.Fisherman"/> looks east.</summary>
    private const int East = 3;

    private sealed class Sea
    {
        public GameSimulation Sim = Eco.WithRoads();
        public BuildingState Hut;
        public FishingGiveWay Boats = new();
        private int _ships = 900000;

        public Sea(int id = 0)
        {
            Hut = Eco.Force(Sim, "fishermans_hut", Eco.Fisherman);
            if (id != 0)
            {
                Sim.State.Buildings.Remove(Hut.Id);
                Hut.Id = id;
                Sim.State.Buildings[id] = Hut;
                Sim.Grid.Rebuild();
            }
            Hut.Status = ProductionStatus.Producing;
            Sim.State.Ships.Clear();
            Boats.Add(Hut, East);
        }

        public double Cycle => ProductionRules.CycleTicks(Sim.Content.GetBuilding(Hut.DefId), Hut) / 20.0;
        public FishingTrip Trip => FishingTrips.Find(Sim, Hut, East)!;
        public FishingMoment Route => FishingTrips.At(Sim, Hut, Trip);

        public ShipState Ship(double x, double y, double rotation, double speed = 2.5, string def = "large_trading_ship")
        {
            var ship = new ShipState { Id = ++_ships, DefId = def, OwnerId = 1, X = x, Y = y, Rotation = rotation, Speed = speed, Health = 100 };
            Sim.State.Ships[ship.Id] = ship;
            return ship;
        }

        /// <summary>A ship that reaches a place in some seconds.</summary>
        public ShipState Through(double x, double y, double rotation, double seconds, double speed = 2.5) =>
            Ship(x - Math.Cos(rotation) * speed * seconds, y - Math.Sin(rotation) * speed * seconds, rotation, speed);

        public void Start(double seconds)
        {
            Hut.ProductionTicks = (int)(seconds * 20);
            Boats.Step(Sim);
        }

        public void Tick()
        {
            Sim.State.Tick++;
            Hut.ProductionTicks++;
            foreach (var s in Sim.State.Ships.Values)
                (s.X, s.Y) = (s.X + Math.Cos(s.Rotation) * s.Speed * 0.05, s.Y + Math.Sin(s.Rotation) * s.Speed * 0.05);
            Boats.Step(Sim);
        }

        public BoatOffset Offset => Boats.Get(Hut.Id, 1);

        /// <summary>First moment at which he fishes this far from the landing.</summary>
        public double Fishing(double away = 2.5)
        {
            var (trip, home) = (Trip, FishingTrips.Moored(Sim, Hut, East)!.Value);
            for (var t = 0.0; t < Cycle; t += 0.25)
                if (FishingTrips.At(trip, t, Cycle) is { Phase: FishingPhase.Fishing } m && m.Length > 14 && Math.Abs(m.X - home.X) + Math.Abs(m.Y - home.Y) > away) return t;
            return -1;
        }
    }

    private static IEnumerable<(Sea Sea, double From)> Seas(int count)
    {
        for (var (id, found) = (70001, 0); found < count; id++)
        {
            Assert.True(id < 71000);
            var sea = new Sea(id);
            if (sea.Fishing() is var from && from < 0) continue;
            found++;
            yield return (sea, from);
        }
    }

    [Fact]
    public void AShipOnItsWayThroughTheBoat_DoesNotTouchIt_AndTheBoatReturns()
    {
        var (closest, furthest) = (double.MaxValue, 0.0);
        foreach (var (sea, from) in Seas(12))
        {
            sea.Start(from);
            var at = sea.Route;
            var ship = sea.Through(at.X, at.Y, Math.PI / 2, 6);
            var (least, most) = (double.MaxValue, 0.0);
            for (var i = 0; i < 14 * 20; i++)
            {
                sea.Tick();
                var (route, o) = (sea.Route, sea.Offset);
                least = Math.Min(least, CannonballRules.DistanceToHull(sea.Sim, ship, route.X + o.X, route.Y + o.Y));
                most = Math.Max(most, Math.Sqrt(o.X * o.X + o.Y * o.Y));
            }
            output.WriteLine($"hut {sea.Hut.Id}: {least:0.00} from the hull, {most:0.00} aside");
            closest = Math.Min(closest, least);
            furthest = Math.Max(furthest, most);
            Assert.InRange(most, 0.1, FishingGiveWay.Most + 0.01);
            Assert.Equal(default, sea.Offset);
            Assert.Equal(0, sea.Boats.Busy);
        }
        Assert.True(closest > 0.17, $"{closest}");
        Assert.True(furthest > 1, $"{furthest}");
    }

    [Fact]
    public void AShipFarOff_OrSailingAway_ChangesNothing()
    {
        foreach (var (sea, from) in Seas(4))
        {
            sea.Start(from);
            var at = sea.Route;
            sea.Ship(at.X + 4, at.Y - 8, Math.PI / 2);
            sea.Ship(at.X, at.Y + 3.2, Math.PI / 2);
            sea.Ship(at.X + 9, at.Y, 0);
            for (var i = 0; i < 200; i++)
            {
                sea.Tick();
                Assert.Equal(default, sea.Offset);
            }
        }
    }

    [Fact]
    public void EverybodySeesTheSame_AndALateJoinerAgreesWhenTheShipIsGone()
    {
        foreach (var (sea, from) in Seas(4))
        {
            var twin = new Sea(sea.Hut.Id);
            foreach (var s in new[] { sea, twin })
            {
                s.Start(from);
                var at = s.Route;
                s.Through(at.X + 0.2, at.Y, Math.PI / 2, 6);
            }
            FishingGiveWay? late = null;
            GameSimulation? loaded = null;
            var moved = false;
            for (var i = 0; i < 300; i++)
            {
                sea.Tick();
                twin.Tick();
                Assert.Equal(sea.Offset, twin.Offset);
                moved |= sea.Offset != default;
                if (i == 110)
                {
                    loaded = GameSimulation.FromState(sea.Sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sea.Sim.State)));
                    late = new FishingGiveWay();
                    late.Add(loaded.State.Buildings[sea.Hut.Id], East);
                }
                if (loaded is null) continue;
                var (from1, to1) = (sea.Sim.State, loaded.State);
                to1.Tick = from1.Tick;
                to1.Buildings[sea.Hut.Id].ProductionTicks = sea.Hut.ProductionTicks;
                foreach (var s in from1.Ships.Values) (to1.Ships[s.Id].X, to1.Ships[s.Id].Y) = (s.X, s.Y);
                late!.Step(loaded);
                if (i > 290) Assert.Equal(sea.Offset, late.Get(sea.Hut.Id, 1));
            }
            Assert.True(moved);
            Assert.Equal(default, sea.Offset);
        }
    }

    [Fact]
    public void ManyShips_NeverMakeItJumpOrPushItAshore_AndTheLandingStaysInPlace()
    {
        var random = new Random(5);
        var (fastest, hardest, busy, n) = (0.0, 0.0, 0, 0);
        for (var id = 70001; id <= 70030; id++)
        {
            var sea = new Sea(id);
            var front = FishingTrips.Axes(East).Front;
            sea.Start(0);
            BoatOffset last = default;
            for (var i = 1; i < sea.Cycle * 20; i++)
            {
                if (i % 40 == 1)
                {
                    sea.Sim.State.Ships.Clear();
                    for (var k = 0; k < 30; k++) sea.Ship(58 + random.NextDouble() * 12, 38 + random.NextDouble() * 16, random.NextDouble() * 6.28, random.NextDouble() * 3);
                }
                sea.Tick();
                var (at, o) = (sea.Route, sea.Offset);
                if (at.Phase is not (FishingPhase.Rowing or FishingPhase.Fishing)) Assert.Equal(default, o with { Rowed = 0 });
                fastest = Math.Max(fastest, Length(o.X - last.X, o.Y - last.Y) * 20);
                hardest = Math.Max(hardest, Length(o.SpeedX - last.SpeedX, o.SpeedY - last.SpeedY) * 20);
                var (hx, hy) = FishingGiveWay.Heading(at, o);
                if (o != default)
                {
                    busy++;
                    Assert.True(FishingTrips.HullFree(sea.Sim, sea.Hut.Origin, front, at.X + o.X, at.Y + o.Y, hx, hy), $"hut {id} ashore at {i}: {at} {o}");
                }
                n++;
                last = o;
            }
        }
        output.WriteLine($"{busy} of {n} ticks aside, at most {fastest:0.00} tiles/s and {hardest:0.00} tiles/s²");
        Assert.True(busy > n / 4);
        Assert.True(fastest < 1.5, $"{fastest}");

        static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
    }

    [Fact]
    public void Stepping_ChangesNothingInTheMatch_AndHappensOncePerTick()
    {
        var (sea, from) = Seas(1).First();
        sea.Start(from);
        var at = sea.Route;
        sea.Through(at.X, at.Y, Math.PI / 2, 4);
        for (var i = 0; i < 60; i++) sea.Tick();
        var (before, offset) = (SaveGameSerializer.SerializeStateJson(sea.Sim.State), sea.Offset);
        Assert.NotEqual(default, offset);
        for (var i = 0; i < 10; i++) sea.Boats.Step(sea.Sim);
        Assert.Equal(offset, sea.Offset);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sea.Sim.State));
        Assert.Equal((sea.Boats.Get(sea.Hut.Id, 0).X + offset.X) / 2, sea.Boats.Get(sea.Hut.Id, 0.5).X, 12);
        sea.Hut.Status = ProductionStatus.OutputFull;
        sea.Tick();
        Assert.Equal(default, sea.Offset);
        sea.Boats.Remove(sea.Hut.Id);
        Assert.Equal(default, sea.Boats.Get(sea.Hut.Id, 1));
    }

    /// <summary>300 huts and 200 ships around one island, far more than in a match.</summary>
    [Fact]
    public void Stepping_IsCheap_AndAllocatesNothing()
    {
        var sea = new Sea();
        var random = new Random(3);
        for (var i = 0; i < 300; i++)
        {
            var b = new BuildingState { Id = 80000 + i, DefId = "fishermans_hut", OwnerId = 1, Origin = i < 60 ? sea.Hut.Origin : new TilePos(random.Next(sea.Sim.Map.Width), random.Next(sea.Sim.Map.Height)), Status = ProductionStatus.Producing, ProductionTicks = random.Next(600) };
            sea.Sim.State.Buildings[b.Id] = b;
            sea.Boats.Add(b, East);
        }
        for (var i = 0; i < 200; i++) sea.Ship(random.NextDouble() * sea.Sim.Map.Width, random.NextDouble() * sea.Sim.Map.Height, random.NextDouble() * 6.28);
        sea.Boats.Step(sea.Sim);
        for (var i = 0; i < 100; i++) sea.Tick();
        // Routes are chosen once per production cycle and are not measured here.
        foreach (var b in sea.Sim.State.Buildings.Values) sea.Boats.Plan(sea.Sim, b, true);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 400; i++)
        {
            sea.Sim.State.Tick++;
            foreach (var s in sea.Sim.State.Ships.Values) s.X += 0.05;
            foreach (var b in sea.Sim.State.Buildings.Values)
                b.ProductionTicks++;
            sea.Boats.Step(sea.Sim);
        }
        var each = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 400;
        output.WriteLine($"{watch.Elapsed.TotalMilliseconds / 400:0.000} ms and {each} bytes per tick, {sea.Boats.Busy} boats aside");
        Assert.True(each < 1000, $"{each} bytes per tick");
    }
}
