using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-167: the colours of a region follow from the place on the map and from nothing else.</summary>
public class RegionFieldTests
{
    private static IEnumerable<(float U, float V)> Places()
    {
        for (var v = -30; v <= 30; v++)
        for (var u = -30; u <= 30; u++) yield return (u / 25f, v / 25f);
    }

    [Fact]
    public void Middle_IsTheDefaultPalette()
    {
        Assert.Equal(0f, RegionField.Land(0f, 0f).Total);
        Assert.Equal(0f, RegionField.Land(0.05f, -0.05f).Total);
        Assert.Equal(0f, RegionField.Sea(0f, 0f).Total);
    }

    [Fact]
    public void Weights_NeverExceedOneTogether()
    {
        foreach (var (u, v) in Places())
            foreach (var w in new[] { RegionField.Land(u, v), RegionField.Sea(u, v) })
            {
                Assert.InRange(w.Total, 0f, 1.0001f);
                Assert.True(w.North >= 0f && w.East >= 0f && w.South >= 0f && w.West >= 0f);
                Assert.True(w.North == 0f || w.South == 0f);
                Assert.True(w.East == 0f || w.West == 0f);
            }
    }

    [Fact]
    public void Sides_AndDiagonals()
    {
        Assert.Equal(1f, RegionField.Land(0f, -1f).North, 3);
        Assert.Equal(1f, RegionField.Land(1f, 0f).East, 3);
        Assert.Equal(1f, RegionField.Land(0f, 1f).South, 3);
        Assert.Equal(1f, RegionField.Land(-1f, 0f).West, 3);
        var southEast = RegionField.Land(0.7f, 0.7f);
        Assert.Equal(0.5f, southEast.South, 3);
        Assert.Equal(southEast.South, southEast.East, 4);
    }

    /// <summary>No place where the change of the sea can be seen: nowhere steep, and the slope itself never jumps.</summary>
    [Fact]
    public void Sea_ChangesSlowlyAndWithoutABend()
    {
        const float step = 0.002f; // one tile on a map of 1000
        foreach (var (du, dv) in new[] { (1f, 0f), (0f, 1f), (0.7071f, 0.7071f), (0.7071f, -0.7071f), (0.9f, 0.436f) })
            foreach (var beside in new[] { 0f, 0.05f, 0.4f, -0.7f })
            {
                float[] At(float s) { var w = RegionField.Sea(s * du - beside * dv, s * dv + beside * du); return [w.North, w.East, w.South, w.West]; }
                for (var s = -1.5f; s < 1.5f; s += step)
                {
                    var (a, b, c) = (At(s), At(s + step), At(s + 2 * step));
                    for (var k = 0; k < 4; k++)
                    {
                        Assert.True(MathF.Abs(b[k] - a[k]) / step < 2.3f, $"steep at {s} along {du},{dv}");
                        Assert.True(MathF.Abs(c[k] - 2 * b[k] + a[k]) / step < 0.06f, $"bend at {s} along {du},{dv}");
                    }
                }
            }
    }

    private static readonly IReadOnlyDictionary<string, TerrainType> Legend = new Dictionary<string, TerrainType> { ["~"] = TerrainType.Ocean, ["g"] = TerrainType.Grass };

    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    public void Island_DoesNotDependOnTheSizeOfTheMap(int size)
    {
        // The same place in the far south east, as one tile in the middle of a tenth of the map.
        var tile = (int)(size * 0.85f) * size + (int)(size * 0.85f);
        var weights = RegionField.Island(size, size, [tile]);
        var exact = RegionField.Land(0.7f, 0.7f);
        Assert.Equal(exact.Total, weights.Total, 1);
        Assert.Equal(exact.South, weights.South, 1);
    }

    [Fact]
    public void Islands_AreTheSameInEveryClimate()
    {
        var maps = new[] { ClimateMode.NorthSouth, ClimateMode.Random, ClimateMode.Fair }.Select(climate =>
            TileMap.FromDefinition(ProceduralMaps.TryCreate(ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 2, 4242, Climate: climate)))!)).ToArray();
        var looks = maps.Select(map => Enumerable.Range(0, map.Islands.Count).Select(i => RegionField.Island(map.Width, map.Height, map.IslandTileIndices(i))).ToArray()).ToArray();
        Assert.True(maps[0].Islands.Zip(maps[1].Islands).Any(p => !p.First.Fertilities.SequenceEqual(p.Second.Fertilities)), "the climates have to differ for this test");
        Assert.Equal(looks[0], looks[1]);
        Assert.Equal(looks[0], looks[2]);
        Assert.Contains(looks[0], w => w.Total > 0.5f);
        Assert.Equal(RegionField.Rows(maps[0]).Rows, RegionField.Rows(maps[2]).Rows);
    }

    [Fact]
    public void Rows_GiveEveryIslandItsOwnNumberUpToTheCoast()
    {
        var map = TileMap.FromDefinition(ProceduralMaps.TryCreate(ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 2, 4242)))!);
        var (rows, width, _) = RegionField.Rows(map);
        Assert.DoesNotContain((byte)0, rows);
        for (var i = 0; i < map.TileCount; i++)
            if (map.GetIslandIndex(i) is >= 0 and var island)
                Assert.Equal(island + 1, rows[i / map.Width / RegionField.RowTiles * width + i % map.Width / RegionField.RowTiles]);
    }
}
