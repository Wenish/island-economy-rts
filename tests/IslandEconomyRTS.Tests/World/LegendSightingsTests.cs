using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-171: Bigfoot and the monster in the sea. They only read the match and are the same for everybody.</summary>
public class LegendSightingsTests(ITestOutputHelper output)
{
    private static readonly string[] Generated = ["proc_isles_g7_rand_ns_2_5_a_tl", "proc_isles_g7_rand_ns_4_77_20_th"];

    private static string Look(LegendSighting? s)
    {
        if (s is null) return "-";
        var moments = Enumerable.Range(0, 30).Select(i => LegendSightings.At(s, s.From + i * 17.3)?.ToString() ?? "gone");
        return $"{s.Who} {s.Slot} {s.From:R} {s.Seconds:R} {string.Join(' ', moments)}";
    }

    public static TheoryData<string> Maps => [.. Generated.Append("quickplay")];

    private static TileMap MapOf(string id) => id == "quickplay" ? TestUtil.NewQuickPlay().Map : TileMap.FromDefinition(ProceduralMaps.TryCreate(id)!);

    [Fact]
    public void EverybodySeesTheSame_AlsoAfterLoading()
    {
        var sim = TestUtil.NewQuickPlay();
        var before = SaveGameSerializer.SerializeState(sim.State);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(before));
        var (here, there) = (new LegendSightings(sim.Map, sim.State.Match.Seed), new LegendSightings(loaded.Map, loaded.State.Match.Seed));
        foreach (var who in Enum.GetValues<Legend>())
        {
            var seen = Enumerable.Range(0, 30).Select(slot => Look(here.Find(who, slot))).ToArray();
            Assert.DoesNotContain("-", seen);
            Assert.Equal(30, seen.Distinct().Count());
            // Asked for in another order, as by somebody who joins late.
            for (var slot = 29; slot >= 0; slot--)
            {
                Assert.Equal(seen[slot], Look(there.Find(who, slot)));
                Assert.Equal(LegendSightings.TakesPlace(sim, here.Find(who, slot)!), LegendSightings.TakesPlace(loaded, there.Find(who, slot)!));
            }
            Assert.NotEqual(seen[0], Look(new LegendSightings(sim.Map, sim.State.Match.Seed + 1).Find(who, 0)));
        }
        Assert.Equal(before, SaveGameSerializer.SerializeState(sim.State));
    }

    [Theory, MemberData(nameof(Maps))]
    public void OncePerDayForAShortTime(string id)
    {
        var map = MapOf(id);
        // The trees of the real game are somewhere else, but as uneven.
        var sightings = new LegendSightings(map, 42, (x, y, k) => (x + 0.2 + 0.6 * StreetLife.Unit((ulong)map.Index(x, y), k), y + 0.15 + 0.4 * k + 0.3 * StreetLife.Unit((ulong)map.Index(x, y), 5 + k)));
        foreach (var who in Enum.GetValues<Legend>())
        {
            var all = Enumerable.Range(0, 60).Select(slot => sightings.Find(who, slot)).OfType<LegendSighting>().ToList();
            Assert.Equal(60, all.Count);
            Assert.All(all, s =>
            {
                Assert.InRange(s.Seconds, 15, 25);
                Assert.True(s.From >= s.Slot * LegendSightings.SlotTicks && s.To <= (s.Slot + 1) * LegendSightings.SlotTicks);
                Assert.Null(sightings.Current(who, s.From - 1));
                Assert.NotNull(sightings.Current(who, s.From + 1));
                Assert.NotNull(sightings.Current(who, s.To - 1));
                Assert.Null(sightings.Current(who, s.To + 1));
            });
            var gaps = all.Zip(all.Skip(1), (a, b) => (b.From - a.From) / AtmosphereSchedule.TicksPerMinute).ToList();
            Assert.InRange(gaps.Average(), 36, 44);
            Assert.True(gaps.Min() < 20 && gaps.Max() > 60, $"regular: {gaps.Min()} to {gaps.Max()} min");
            // Everywhere on the map, not always in the same wood.
            var islands = all.Select(s => who == Legend.Bigfoot ? map.GetIslandIndex(map.Index(s.Tiles[0])) : (int)LegendSightings.At(s, s.From + 1)!.Value.X / 20).Distinct().Count();
            Assert.True(islands >= 3, $"only in {islands} places");
            output.WriteLine($"{id} {who}: {islands} islands or parts of the sea, {gaps.Min():0} to {gaps.Max():0} min apart, {all.Select(s => (Math.Round(LegendSightings.At(s, s.From + 1)!.Value.X / 20), Math.Round(LegendSightings.At(s, s.From + 1)!.Value.Y / 20))).Distinct().Count()} places");
        }
    }

    [Theory, MemberData(nameof(Maps))]
    public void TheyStayWhereTheyBelongAndNeverJump(string id)
    {
        var map = MapOf(id);
        var sightings = new LegendSightings(map, 7);
        foreach (var who in Enum.GetValues<Legend>())
            for (var slot = 0; slot < 40; slot++)
            {
                var s = sightings.Find(who, slot)!;
                LegendMoment? last = null;
                for (var ticks = s.From + 0.5; ticks < s.To; ticks += 0.5)
                {
                    var now = LegendSightings.At(s, ticks)!.Value;
                    var (x, y) = ((int)now.X, (int)now.Y);
                    Assert.Equal(1, now.DirX * now.DirX + now.DirY * now.DirY, 6);
                    if (who == Legend.Bigfoot) Assert.True(map.GetTerrain(x, y) == TerrainType.Forest && sightings.Trees(x, y) >= LegendSightings.DenseLeast - 3, $"{id}: Bigfoot in the open at {x},{y}");
                    else
                        for (var behind = 0.0; behind <= 3.0; behind += 0.5)
                            Assert.True(LegendSightings.At(s, ticks, behind) is { } part && map.GetTerrain((int)part.X, (int)part.Y) == TerrainType.Ocean, $"{id}: the monster is ashore at {x},{y}");
                    if (last is { } was)
                    {
                        Assert.InRange(Math.Sqrt((now.X - was.X) * (now.X - was.X) + (now.Y - was.Y) * (now.Y - was.Y)), 0.002, 0.03);
                        Assert.InRange(Math.Abs(now.Presence - was.Presence), 0, 0.03);
                    }
                    else Assert.InRange(now.Presence, 0, 0.05);
                    last = now;
                }
                Assert.InRange(last!.Value.Presence, 0, 0.05);
            }
    }

    [Fact]
    public void NobodyComesWhereTheWoodIsGone()
    {
        var sim = TestUtil.NewQuickPlay();
        var sightings = new LegendSightings(sim.Map, sim.State.Match.Seed);
        var s = sightings.Find(Legend.Bigfoot, 3)!;
        Assert.True(LegendSightings.TakesPlace(sim, s));
        var look = Look(s);
        var tile = s.Tiles[s.Tiles.Length / 2];
        sim.State.Roads[sim.Map.Index(tile)] = new RoadState { Tile = tile, OwnerId = 1 };
        sim.Grid.Rebuild();
        Assert.False(LegendSightings.TakesPlace(sim, s));
        // The way itself does not change, or he would jump while somebody builds.
        Assert.Equal(look, Look(new LegendSightings(sim.Map, sim.State.Match.Seed).Find(Legend.Bigfoot, 3)));
        Assert.NotEqual(3, sightings.Next(sim, Legend.Bigfoot, 3 * LegendSightings.SlotTicks)!.Slot);
        Assert.Equal(3, sightings.Next(sim, Legend.SeaMonster, 3 * LegendSightings.SlotTicks)!.Slot);
    }
}
