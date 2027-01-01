using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-178: cats on the fields of crop farms. They only read the match and are the same for everybody.</summary>
public class FieldCatsTests(ITestOutputHelper output)
{
    private static readonly StreetMood Noon = new(13, false), Night = new(1, false), Rain = new(13, true);

    /// <summary>Crop farms in the middle of their fields, with a tree, a road and a gap here and there. All of them have a cat.</summary>
    private static GameSimulation Farms(string farm = "cotton_plantation")
    {
        var sim = TestUtil.NewQuickPlay();
        var map = sim.Map;
        var def = sim.Content.GetBuilding(farm);
        var (crop, size) = (def.Harvest!.Crop, 2 * def.Harvest.Radius + Math.Max(def.Footprint.Width, def.Footprint.Height));
        sim.State.Buildings.Clear();
        sim.State.Vegetation.Clear();
        var id = 1000;
        for (var y0 = 1; y0 + size < map.Height; y0 += size + 1)
        for (var x0 = 1; x0 + size < map.Width && sim.State.Buildings.Count < 24; x0 += size + 1)
        {
            if (!Enumerable.Range(0, size * size).All(i => TerrainInfo.IsBuildable(map.GetTerrain(x0 + i % size, y0 + i / size)))) continue;
            while (!FieldCats.HasCat(id)) id++;
            var b = new BuildingState { Id = id++, DefId = farm, OwnerId = 1, Origin = new TilePos(x0 + def.Harvest.Radius, y0 + def.Harvest.Radius), Rotation = id % 4 };
            sim.State.Buildings.Add(b.Id, b);
            for (var i = 0; i < size * size; i++)
            {
                var p = new TilePos(x0 + i % size, y0 + i / size);
                var n = StreetLife.Mix((ulong)(map.Index(p) + 7)) % 10;
                if (n == 0) sim.State.Roads[map.Index(p)] = new RoadState { Tile = p, OwnerId = 1 };
                else if (n > 2) sim.State.Vegetation[map.Index(p)] = new VegetationState { Tile = p, Kind = n == 3 ? VegetationKind.Tree : VegetationKind.Field, Crop = n == 3 ? null : crop };
            }
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            for (var i = 0; i < w * h; i++)
            {
                var at = map.Index(b.Origin.Offset(i % w, i / w));
                sim.State.Vegetation.Remove(at);
                sim.State.Roads.Remove(at);
            }
        }
        sim.Grid.Rebuild();
        Assert.True(sim.State.Buildings.Count >= 3, $"room for {sim.State.Buildings.Count} farms only");
        return sim;
    }

    private static List<CatTrip> Trips(GameSimulation sim, StreetMood mood, int slots) =>
        [.. from slot in Enumerable.Range(0, slots) from b in sim.State.Buildings.Values let t = FieldCats.Find(sim, b, slot, mood) where t is not null select t];

    /// <summary>Share of the time a cat is out.</summary>
    private static double Out(GameSimulation sim, StreetMood mood) =>
        Trips(sim, mood, 200).Sum(t => t.Length) / (200 * FieldCats.SlotSeconds * sim.State.Buildings.Count);

    [Theory]
    [InlineData("grain_farm"), InlineData("cotton_plantation"), InlineData("native_tobacco_field")]
    public void CatsAreRareAndOutForHalfOfTheTime(string farm)
    {
        Assert.InRange(Enumerable.Range(1, 6000).Count(FieldCats.HasCat), 900, 1100);
        var sim = Farms(farm);
        var (noon, night) = (Out(sim, Noon), Out(sim, Night));
        output.WriteLine($"{farm}: {sim.State.Buildings.Count} farms, out {noon:0.00} by day, {night:0.00} by night, trips of {Trips(sim, Noon, 50).Average(t => t.Length):0} s");
        Assert.InRange(noon, 0.40, 0.62);
        Assert.InRange(night, 0.10, noon * 0.6);
        Assert.Empty(Trips(sim, Rain, 100));
    }

    [Fact]
    public void EverybodySeesTheSame_AlsoAfterLoadingAndWhileTheFieldsGrow()
    {
        var sim = Farms();
        var before = SaveGameSerializer.SerializeState(sim.State);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(before));
        foreach (var v in loaded.State.Vegetation.Values) v.ReadyTick = 5000 + v.Tile.X * 90;
        var moments = 0;
        foreach (var b in sim.State.Buildings.Values)
            for (var slot = 0L; slot < 30; slot++)
            {
                var trip = FieldCats.Find(sim, b, slot, Noon);
                Assert.Equal(trip, FieldCats.Find(loaded, loaded.State.Buildings[b.Id], slot, Noon));
                if (trip is not null) moments++;
            }
        Assert.True(moments > 30, $"{moments} trips");
        Assert.Equal(before, SaveGameSerializer.SerializeState(sim.State));
    }

    [Fact]
    public void AFieldElsewhereRarelyChangesTheWay()
    {
        var sim = Farms();
        var trips = Trips(sim, Noon, 30);
        // One more field per farm.
        foreach (var b in sim.State.Buildings.Values)
            for (var i = 0; i < 49; i++)
            {
                var p = b.Origin.Offset(i % 7 - 3, i / 7 - 3);
                if (!StreetLife.IsOpen(sim, p) || sim.Grid.HasRoad(sim.Map.Index(p))) continue;
                sim.State.Vegetation[sim.Map.Index(p)] = new VegetationState { Tile = p, Kind = VegetationKind.Field, Crop = "cotton" };
                break;
            }
        sim.Grid.Rebuild();
        var kept = trips.Count(t => t.Equals(FieldCats.Find(sim, sim.State.Buildings[t.Farm], t.Slot, Noon)));
        Assert.True(kept > trips.Count * 0.6, $"{kept} of {trips.Count} ways are the same");
    }

    [Theory]
    [InlineData("grain_farm"), InlineData("cotton_plantation")]
    public void CatsStayOnOpenGroundAndNeverJump(string farm)
    {
        var sim = Farms(farm);
        var (slept, sat, edges) = (0, 0, 0);
        var trips = Trips(sim, Noon, 25);
        foreach (var trip in trips)
        {
            Assert.True(trip.From >= 0 && trip.From + trip.Length <= FieldCats.SlotSeconds + 1e-6);
            CatMoment? before = null;
            var (sleeps, sits) = (false, false);
            var start = FieldCats.StartOf(trip.Farm, trip.Slot);
            for (var t = 0.0; t < FieldCats.SlotSeconds * 20; t += 1)
            {
                if (FieldCats.At(trip, start + t) is not { } now)
                {
                    Assert.True(before is null or { Presence: < 0.2 }, "vanished in the open");
                    before = null;
                    continue;
                }
                Assert.True(FieldCats.IsOpen(sim, new TilePos((int)Math.Floor(now.X), (int)Math.Floor(now.Y))), $"{now.X:0.00}, {now.Y:0.00} is not open");
                if (before is { } b)
                {
                    Assert.True(Math.Abs(now.X - b.X) + Math.Abs(now.Y - b.Y) < 0.04, $"jumps at {t}");
                    Assert.True(Math.Abs(Math.IEEERemainder(now.Yaw - b.Yaw, Math.Tau)) < 0.7, $"spins from {b.Yaw:0.00} to {now.Yaw:0.00} at {t}");
                    Assert.True(Math.Abs(now.Sleep - b.Sleep) < 0.1 && Math.Abs(now.Sit - b.Sit) < 0.15);
                }
                else Assert.True(now.Presence < 0.2, "came out of nowhere");
                if (now.Sleep > 0 || now.Sit > 0) Assert.Equal(0, now.Speed);
                (sleeps, sits) = (sleeps | now.Sleep >= 1, sits | now.Sit >= 1);
                before = now;
            }
            if (sleeps) slept++;
            if (sits) sat++;
            var (fx, fy) = (trip.Bed.X - Math.Floor(trip.Bed.X), trip.Bed.Y - Math.Floor(trip.Bed.Y));
            if (Math.Min(Math.Min(fx, 1 - fx), Math.Min(fy, 1 - fy)) < 0.02) edges++;
        }
        Assert.Equal((trips.Count, trips.Count), (slept, sat));
        Assert.True(edges > trips.Count * 0.9, $"{edges} of {trips.Count} sleep at the edge of a field");
    }

    [Fact]
    public void FarmsInTroubleOrWithoutFieldsHaveNoCat()
    {
        var sim = Farms();
        var trip = Trips(sim, Noon, 20)[0];
        var b = sim.State.Buildings[trip.Farm];
        bool Out() => FieldCats.Find(sim, b, trip.Slot, Noon) is not null;
        b.FireTicks = 5; Assert.False(Out()); b.FireTicks = 0;
        b.IsRuin = true; Assert.False(Out()); b.IsRuin = false;
        b.Construction = ConstructionState.UnderConstruction; Assert.False(Out()); b.Construction = ConstructionState.Completed;
        Assert.True(Out());
        sim.State.Vegetation.Clear();
        sim.Grid.Rebuild();
        Assert.False(Out());
    }

    /// <summary>A trip of the farmer straight to the bed of a cat that has just fallen asleep, or to the field furthest away from it.</summary>
    private static (GameSimulation Sim, CatTrip Trip, BuildingState Farm) Harvest(bool near)
    {
        var sim = Farms();
        var farm = sim.State.Buildings.Values.First();
        foreach (var slot in Enumerable.Range(1, 100))
        {
            if (FieldCats.Find(sim, farm, slot, Noon) is not { } trip) continue;
            foreach (var v in sim.State.Vegetation.Values) v.ReadyTick = long.MaxValue / 4;
            var targets = sim.State.Vegetation.Values.Where(v => v.Kind == VegetationKind.Field && HarvestRules.InArea(sim, 1, farm.Origin, 2, 2, 3, v.Tile))
                .OrderBy(v => Math.Pow(v.Tile.X + 0.5 - trip.Bed.X, 2) + Math.Pow(v.Tile.Y + 0.5 - trip.Bed.Y, 2)).ToList();
            var target = near ? targets[0] : targets[^1];
            target.ReadyTick = 0;
            if (HarvestRules.FindPath(sim, farm) is not { } path) continue;
            if (!near && path.Any(p => Math.Abs(p.X + 0.5 - trip.Bed.X) + Math.Abs(p.Y + 0.5 - trip.Bed.Y) < 2.5)) continue;
            (farm.HarvestPath, farm.ProductionTicks, farm.Status) = (path, 0, ProductionStatus.Producing);
            var asleep = 0;
            while (FieldCats.At(trip, FieldCats.StartOf(farm.Id, slot) + asleep) is not { Sleep: >= 1 }) asleep++;
            sim.State.Tick = (long)FieldCats.StartOf(farm.Id, slot) + asleep + 20;
            return (sim, trip, farm);
        }
        throw new InvalidOperationException("no fitting trip");
    }

    [Theory]
    [InlineData(1), InlineData(7), InlineData(33)]
    public void AFarmerWakesASleepingCat_AtTheSameTickHoweverOftenSomebodyLooks(int every)
    {
        var (sim, trip, farm) = Harvest(true);
        var farms = FieldCats.Neighbours(sim, trip, sim.State.Buildings.Values);
        Assert.Contains(farm.Id, farms);
        var length = 2 * HarvestRules.WalkTicks(farm.HarvestPath!) + 80;
        long? expected = null;
        CatMoment? before = null;
        var (walkedAgain, start) = (false, sim.State.Tick);
        for (var t = 0; t < 400; t++)
        {
            if (t < length)
            {
                farm.ProductionTicks = t;
                if (expected is null && HarvestRules.GetWorker(sim, farm) is { } worker && Math.Sqrt(Math.Pow(worker.X - trip.Bed.X, 2) + Math.Pow(worker.Y - trip.Bed.Y, 2)) < FieldCats.Shyness)
                    expected = sim.State.Tick;
            }
            else farm.Status = ProductionStatus.MissingResource;
            if (t % every == 0) trip.Listen(sim, farms);
            if (FieldCats.At(trip, sim.State.Tick) is not { } now) break; // at home again
            if (every == 1 && before is { } b) Assert.True(Math.Abs(now.X - b.X) + Math.Abs(now.Y - b.Y) < 0.04 && Math.Abs(now.Sleep - b.Sleep) < 0.1, $"jumps when it wakes at {t}");
            before = now;
            walkedAgain |= now.Speed > 0;
            sim.State.Tick++;
        }
        Assert.NotNull(expected);
        Assert.Equal(expected, trip.Woken?.Tick);
        Assert.True(walkedAgain, "it does not walk on");
        // An older state is loaded: it sleeps again.
        sim.State.Tick = start - 1;
        trip.Listen(sim, []);
        Assert.Null(trip.Woken);
    }

    [Fact]
    public void AFarmerFarAwayDoesNotWakeIt()
    {
        var (sim, trip, farm) = Harvest(false);
        var farms = FieldCats.Neighbours(sim, trip, sim.State.Buildings.Values);
        for (var t = 0; t < 2 * HarvestRules.WalkTicks(farm.HarvestPath!) + 80; t++)
        {
            farm.ProductionTicks = t;
            trip.Listen(sim, farms);
            sim.State.Tick++;
        }
        Assert.Null(trip.Woken);
    }
}
