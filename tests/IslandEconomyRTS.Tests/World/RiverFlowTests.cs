using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-166: the current runs without a gap from every source to every mouth.</summary>
public class RiverFlowTests
{
    private const int West = 0, East = 1, South = 3;

    private static TileMap Map(params string[] rows) => TileMap.FromDefinition(new MapDefinition
    {
        Id = "river_flow_test", Name = "t", Width = rows[0].Length, Height = rows.Length, Islands = [], StartPositions = [], Traders = [], Rows = rows,
        Legend = new Dictionary<string, TerrainType>
        {
            ["~"] = TerrainType.Ocean, ["."] = TerrainType.Beach, ["g"] = TerrainType.Grass, ["r"] = TerrainType.Rock, ["w"] = TerrainType.River, ["l"] = TerrainType.Lake,
        },
    });

    private static int Next(TileMap map, int tile, int side)
    {
        var (x, y) = (tile % map.Width + RiverFlow.Sides[side].Dx, tile / map.Width + RiverFlow.Sides[side].Dy);
        return map.InBounds(x, y) ? map.Index(x, y) : -1;
    }

    private static int Mask(RiverFlow flow, int tile, bool from) => Enumerable.Range(0, 4).Sum(s => (from ? flow.From(tile, s) : flow.To(tile, s)) ? 1 << s : 0);

    /// <summary>Every river tile has water that comes and goes, neighbours agree, distances grow, and the way down ends in the sea or a lake.</summary>
    private static int Check(TileMap map)
    {
        var flow = RiverFlow.For(map);
        var rivers = 0;
        for (var i = 0; i < map.TileCount; i++)
        {
            if (map.GetTerrain(i) != TerrainType.River) continue;
            rivers++;
            var at = $"{map.Id} ({i % map.Width},{i / map.Width})";
            Assert.True(flow.KindAt(i) == RiverFlow.Kind.River, at);
            Assert.True(Mask(flow, i, true) != 0 && Mask(flow, i, false) != 0, $"{at} has no way in or out");
            Assert.True((Mask(flow, i, true) & Mask(flow, i, false)) == 0, $"{at} runs back where it comes from");
            for (var s = 0; s < 4; s++)
            {
                var n = Next(map, i, s);
                if (n < 0) continue;
                var joined = flow.From(i, s) || flow.To(i, s);
                if (map.GetTerrain(n) == TerrainType.River)
                {
                    Assert.True(joined, $"{at} ignores its neighbour {s}");
                    Assert.True(flow.To(i, s) == flow.From(n, RiverFlow.Opposite(s)), $"{at} disagrees with its neighbour {s}");
                    if (flow.To(i, s)) Assert.True(flow.Distance(n) == (flow.Distance(i) + 1 & 255) && flow.ToMouth(n) >= flow.ToMouth(i) - 1, $"{at} distance");
                }
                else if (flow.From(i, s)) Assert.True(map.GetTerrain(n) is TerrainType.Lake or TerrainType.Rock, $"{at} comes out of {map.GetTerrain(n)}");
                else if (flow.To(i, s)) Assert.True(map.GetTerrain(n) is TerrainType.Lake || TerrainInfo.IsWater(map.GetTerrain(n)), $"{at} runs into {map.GetTerrain(n)}");
            }
            var (tile, steps) = (i, 0);
            while (map.GetTerrain(tile) == TerrainType.River)
            {
                tile = Next(map, tile, Enumerable.Range(0, 4).First(s => flow.To(tile, s)));
                Assert.True(++steps <= map.TileCount, $"{at} runs in a circle");
            }
            if (flow.StoneAt(i) is var (x, z)) Assert.Equal(i, map.Index((int)x, (int)z));
        }
        return rivers;
    }

    [Fact]
    public void Four_isles_flow_from_source_to_sea() => Assert.True(Check(TestUtil.Content.GetTileMap("archipelago_01")) > 40);

    [Theory]
    [InlineData("proc_isles_g7_rand_ns_3_4711_a_tl")]
    [InlineData("proc_isles_g7_rand_ns_2_5_a_tl")]
    [InlineData("proc_isles_g7_rand_ns_4_12_40_mh")]
    [InlineData("proc_isles_g7_rand_ns_10_1_80_lh")]
    public void Generated_maps_flow_from_source_to_sea(string id) =>
        Assert.True(Check(TileMap.FromDefinition(ProceduralMaps.TryCreate(id)!)) > 50);

    [Fact]
    public void A_river_from_a_lake_runs_to_the_sea_and_the_lake_begins_to_draw()
    {
        var map = Map("ggggg~", "gllgg~", "gllww~", "ggggg~");
        var flow = RiverFlow.For(map);
        Check(map);
        foreach (var x in new[] { 3, 4 }) Assert.True(flow.From(map.Index(x, 2), West) && flow.To(map.Index(x, 2), East));
        Assert.Equal([1, 2], new[] { flow.Distance(map.Index(3, 2)), flow.Distance(map.Index(4, 2)) });
        Assert.Equal((0, RiverFlow.Kind.Lake), (flow.Distance(map.Index(2, 2)), flow.KindAt(map.Index(2, 2))));
        Assert.True(flow.To(map.Index(2, 2), East));
        // The rapids go on into the sea.
        Assert.Equal((3, 0, RiverFlow.Kind.River), (flow.Distance(map.Index(5, 2)), flow.ToMouth(map.Index(5, 2)), flow.KindAt(map.Index(5, 2))));
        Assert.Equal(RiverFlow.Kind.None, flow.KindAt(map.Index(5, 1)));
    }

    [Fact]
    public void A_river_forks_into_two_mouths()
    {
        var map = Map("ggggggg", "grwwwwg", "gggwggg", "gggwggg", "~~~~~~~");
        // The right arm ends in the meadow on purpose: an end without sea counts as a source and runs into the river.
        var flow = RiverFlow.For(map);
        Assert.True(flow.From(map.Index(3, 1), East) && flow.To(map.Index(3, 1), South));
        map = Map("gggggg~", "grwwww~", "gggwgg~", "gggwgg~", "~~~~~~~");
        flow = RiverFlow.For(map);
        Check(map);
        var fork = map.Index(3, 1);
        Assert.Equal((1 << West, 1 << East | 1 << South), (Mask(flow, fork, true), Mask(flow, fork, false)));
    }

    [Fact]
    public void Two_springs_join_and_a_stream_feeds_its_lake()
    {
        var map = Map("grggrg", "gwwwwg", "ggwggg", "ggwggg", "~~~~~~");
        var flow = RiverFlow.For(map);
        var joint = map.Index(2, 1);
        Assert.Equal((1 << West | 1 << East, 1 << South), (Mask(flow, joint, true), Mask(flow, joint, false)));
        // From the mountain into the lake, out of it again and on to the sea.
        map = Map("rwwllggg~", "gggllwww~", "gggggggg~");
        flow = RiverFlow.For(map);
        Assert.True(flow.To(map.Index(1, 0), East) && flow.To(map.Index(2, 0), East) && flow.From(map.Index(3, 0), West));
        Assert.True(flow.From(map.Index(5, 1), West) && flow.To(map.Index(7, 1), East));
        Assert.Equal((3, 0), (flow.Distance(map.Index(3, 0)), flow.Distance(map.Index(4, 1))));
    }

    [Fact]
    public void Old_rivers_from_coast_to_coast_rise_in_the_middle()
    {
        var map = Map("~gggg~", "~wwww~", "~gggg~");
        var flow = RiverFlow.For(map);
        Assert.True(flow.To(map.Index(1, 1), West) && flow.To(map.Index(4, 1), East));
    }

    /// <summary>The wheel of a water mill turns with the river on all four sides.</summary>
    [Theory]
    [InlineData(0, 2, 1, false)]
    [InlineData(2, 2, 2, true)]
    public void A_mill_knows_on_which_side_the_water_comes(int rotation, int x, int y, bool left)
    {
        var flow = RiverFlow.For(Map("ggggggg~", "glggggg~", "glwwwww~", "ggggggg~"));
        Assert.Equal(left, flow.RunsLeft(new TilePos(x, y), 2, 2, rotation));
        // The same river turned by a quarter runs south, mirrored it runs north.
        flow = RiverFlow.For(Map("ggggg", "gllgg", "ggwgg", "ggwgg", "ggwgg", "~~~~~"));
        Assert.Equal(!left, flow.RunsLeft(rotation == 0 ? new TilePos(1, 2) : new TilePos(2, 2), 2, 2, rotation == 0 ? 3 : 1));
    }

    [Fact]
    public void Stones_lie_in_the_straight_river_on_the_side_the_byte_names()
    {
        var map = TestUtil.Content.GetTileMap("archipelago_01");
        var flow = RiverFlow.For(map);
        var stones = 0;
        for (var i = 0; i < map.TileCount; i++)
        {
            if (flow.StoneAt(i) is not var (x, z)) continue;
            stones++;
            var side = Enumerable.Range(0, 4).Single(s => flow.To(i, s));
            var (dx, dz) = RiverFlow.Sides[side];
            Assert.True(flow.From(i, RiverFlow.Opposite(side)));
            var (ox, oz) = (x - i % map.Width - 0.5f, z - i / map.Width - 0.5f);
            Assert.Equal(RiverFlow.StoneAlong - 0.5f, ox * dx + oz * dz, 3);
            Assert.InRange(Math.Abs(ox * dz - oz * dx), 0.03f, 0.17f);
        }
        Assert.InRange(stones, 3, 40);
    }
}
