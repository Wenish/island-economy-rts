using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-165: residents and dogs in front of the houses. They only read the match and are the same for everybody.</summary>
public class StreetLifeTests(ITestOutputHelper output)
{
    private static readonly StreetMood Noon = new(13, false), Evening = new(18, false), Night = new(1, false), Rain = new(13, true);

    /// <summary>A town of blocks of four houses between roads, with a field and a tree here and there.</summary>
    private static GameSimulation Town(string tier = "citizens")
    {
        var sim = TestUtil.NewQuickPlay();
        var map = sim.Map;
        // The middle of the largest piece of open grass that is found first.
        const int Size = 26;
        var (x0, y0) = (-1, -1);
        for (var y = 0; y + Size < map.Height && x0 < 0; y++)
        for (var x = 0; x + Size < map.Width && x0 < 0; x++)
        {
            var good = 0;
            for (var i = 0; i < Size * Size; i++) if (map.GetTerrain(x + i % Size, y + i / Size) is TerrainType.Grass or TerrainType.Forest) good++;
            if (good >= Size * Size * 0.7) (x0, y0) = (x, y);
        }
        Assert.True(x0 >= 0, "no room for a town");
        sim.State.Buildings.Clear();
        var id = 1000;
        for (var y = y0; y < y0 + Size; y++)
        for (var x = x0; x < x0 + Size; x++)
        {
            var (bx, by) = ((x - x0) % 5, (y - y0) % 5);
            var i = map.Index(x, y);
            if (!TerrainInfo.IsBuildable(map.GetTerrain(i))) continue;
            if (bx == 0 || by == 0) sim.State.Roads[i] = new RoadState { Tile = new TilePos(x, y), OwnerId = 1 };
            else if (bx % 2 == 1 && by % 2 == 1 && Enumerable.Range(0, 4).All(k => TerrainInfo.IsBuildable(map.GetTerrain(x + k % 2, y + k / 2))))
            {
                if (id % 9 == 0) { sim.State.Vegetation[i] = new VegetationState { Tile = new TilePos(x, y), Kind = VegetationKind.Field, Crop = "grain" }; id++; continue; }
                var b = new BuildingState
                {
                    Id = id++, DefId = "citizen_residence", OwnerId = 1, Origin = new TilePos(x, y), Rotation = id % 4,
                    Residence = new ResidenceState { TierId = tier, Residents = 5, MaxResidents = 15 },
                };
                sim.State.Buildings.Add(b.Id, b);
            }
        }
        sim.Grid.Rebuild();
        return sim;
    }

    private static List<StreetScene> Scenes(GameSimulation sim, StreetMood mood, int slots, bool dogs = false) =>
        [.. from slot in Enumerable.Range(0, slots) from b in sim.State.Buildings.Values let s = StreetLife.Find(sim, b, slot, mood, dogs) where s is not null select s];

    private static string Look(GameSimulation sim, double ticks) => string.Join('\n',
        from b in sim.State.Buildings.Values
        from dog in new[] { false, true }
        let slot = StreetLife.SlotAt(b.Id, ticks)
        let scene = StreetLife.Find(sim, b, slot, StreetLife.MoodOf(sim.State.Match.Seed, b.Id, slot), dog)
        where scene is not null
        from i in Enumerable.Range(0, scene.Actors.Length)
        select $"{b.Id} {scene.Actors[i]} {StreetLife.At(scene, i, ticks)}");

    [Fact]
    public void EverybodySeesTheSame_AlsoAfterLoading()
    {
        var (sim, other) = (Town(), Town());
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        var seen = new HashSet<string>();
        for (var t = 0; t < 40; t++)
        {
            var ticks = 1000.5 + t * 731;
            var look = Look(sim, ticks);
            Assert.Equal(look, Look(loaded, ticks));
            seen.Add(look);
        }
        // Asked for in another order.
        for (var t = 39; t >= 0; t--) Assert.Contains(Look(other, 1000.5 + t * 731), seen);
        Assert.True(seen.Count > 35, $"{seen.Count} different moments");
    }

    [Fact]
    public void HousesDoNotRepeatThemselves()
    {
        var scenes = Scenes(Town(), Noon, 300).GroupBy(s => s.House).ToList();
        foreach (var house in scenes.Where(h => h.Count() > 20))
        {
            Assert.True(house.Select(s => string.Join(',', s.Actors.Select(a => a.Does))).Distinct().Count() >= 4, $"house {house.Key} always does the same");
            var gaps = house.Zip(house.Skip(1), (a, b) => b.Slot - a.Slot).Distinct().Count();
            Assert.True(gaps > 4, $"house {house.Key} has a rhythm");
        }
    }

    [Fact]
    public void AmountFollowsTheHourAndTheWeather()
    {
        var sim = Town();
        var houses = sim.State.Buildings.Count;
        double Out(StreetMood mood)
        {
            // Share of houses with somebody outside at any moment.
            var time = Scenes(sim, mood, 400).Sum(s => s.Length);
            return time / (400 * StreetLife.SlotSeconds * houses);
        }
        var (noon, evening, night, rain) = (Out(Noon), Out(Evening), Out(Night), Out(Rain));
        output.WriteLine($"{houses} houses, out: noon {noon:0.000}, evening {evening:0.000}, night {night:0.000}, rain {rain:0.000}");
        Assert.InRange(noon, 0.07, 0.12);
        Assert.InRange(evening, noon * 1.1, 0.15);
        Assert.InRange(night, 0.003, 0.015);
        Assert.InRange(rain, 0.002, 0.015);
    }

    [Theory]
    [InlineData("pioneers"), InlineData("settlers"), InlineData("citizens"), InlineData("merchants"), InlineData("aristocrats"), InlineData("pirates"), InlineData("natives")]
    public void ScenesFitTheResidentsAndTheHour(string tier)
    {
        var sim = Town(tier);
        var (day, night, wet) = (Scenes(sim, Noon, 200), Scenes(sim, Night, 400), Scenes(sim, Rain, 400));
        Assert.All(day, s => Assert.Equal(StreetLife.PeopleOf(tier), s.People));
        Assert.True(day.SelectMany(s => s.Actors).Select(a => a.Does).Distinct().Count() >= 4);
        Assert.Contains(day, s => s.Actors.Any(a => a.Who == Who.Man));
        Assert.Contains(day, s => s.Actors.Any(a => a.Who == Who.Woman));
        Assert.Equal(tier != "pirates", day.Any(s => s.Actors.Any(a => a.Who == Who.Child)));
        Assert.NotEmpty(night);
        Assert.DoesNotContain(night.Concat(wet), s => s.Actors.Any(a => a.Who == Who.Child));
        if (tier is not ("pirates" or "natives")) Assert.All(night, s => Assert.Contains(s.Actors[0].Does, new[] { Pastime.Lantern, Pastime.Pipe, Pastime.Cigar, Pastime.Talk }));
        Assert.DoesNotContain(Scenes(sim, Night, 400, true), s => s.Actors.Any(a => a.Who == Who.Child));
        Assert.Empty(Scenes(sim, Rain, 400, true));
    }

    [Fact]
    public void NobodyLeavesTheOpenGroundOrJumps()
    {
        var sim = Town();
        var walkers = 0;
        foreach (var scene in Scenes(sim, Noon, 60).Concat(Scenes(sim, Evening, 60, true)))
        {
            Assert.InRange(scene.From, 0, StreetLife.SlotSeconds);
            Assert.True(scene.From + scene.Length <= StreetLife.SlotSeconds + 1e-6, $"{scene.Actors[0].Does} takes {scene.Length:0.0} s");
            var start = StreetLife.StartOf(scene.House, scene.Slot);
            for (var i = 0; i < scene.Actors.Length; i++)
            {
                StreetMoment? before = null;
                if (scene.Way is not null) walkers++;
                for (var t = 0.0; t < StreetLife.SlotSeconds * 20; t += 2)
                {
                    if (StreetLife.At(scene, i, start + t) is not { } now)
                    {
                        Assert.True(before is null or { Presence: < 0.25 }, "vanished in the open");
                        before = null;
                        continue;
                    }
                    var tile = new TilePos((int)Math.Floor(now.X), (int)Math.Floor(now.Y));
                    Assert.True(StreetLife.IsOpen(sim, tile), $"{scene.Actors[i].Does} at {now.X:0.00}, {now.Y:0.00} is not on open ground");
                    Assert.Equal(1, now.DirX * now.DirX + now.DirY * now.DirY, 6);
                    if (before is { } b)
                    {
                        var step = Math.Sqrt((now.X - b.X) * (now.X - b.X) + (now.Y - b.Y) * (now.Y - b.Y));
                        Assert.True(step < 0.35, $"{scene.Actors[i].Does} jumps {step:0.00} tiles");
                    }
                    else Assert.True(now.Presence < 0.25, "came out of nowhere");
                    before = now;
                }
            }
        }
        Assert.True(walkers > 20, $"{walkers} walkers");
    }

    [Fact]
    public void NobodyComesOutOfAHouseInTrouble()
    {
        var sim = Town();
        var (scene, b) = Scenes(sim, Noon, 50).Select(s => (s, sim.State.Buildings[s.House])).First();
        bool Out() => StreetLife.Find(sim, b, scene.Slot, Noon) is not null;
        Assert.True(Out());
        void Check(Action trouble, Action over)
        {
            trouble();
            Assert.False(Out());
            over();
            Assert.True(Out());
        }
        Check(() => b.FireTicks = 5, () => b.FireTicks = 0);
        Check(() => b.IsRuin = true, () => b.IsRuin = false);
        Check(() => b.Construction = ConstructionState.UnderConstruction, () => b.Construction = ConstructionState.Completed);
        Check(() => b.Residence!.Residents = 0, () => b.Residence!.Residents = 5);
        Check(() => b.Residence!.PlagueTicks = 5, () => b.Residence!.PlagueTicks = 0);
    }

    [Fact]
    public void AFewHousesHaveADogThatIsOutNowAndThen()
    {
        Assert.InRange(Enumerable.Range(1, 5000).Count(StreetLife.HasDog), 420, 580);
        var sim = Town();
        var dogs = Scenes(sim, Noon, 100, true);
        Assert.NotEmpty(dogs);
        Assert.All(dogs, s => Assert.Equal(Who.Dog, s.Actors[0].Who));
        Assert.Contains(dogs, s => s.Actors.Length == 1);
        Assert.Contains(dogs, s => s.Actors.Length == 2);
    }
}
