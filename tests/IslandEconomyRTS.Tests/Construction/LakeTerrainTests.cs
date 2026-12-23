using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.World;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>DD-017: a lake is land for the island flood fill, but not water, not navigable, not buildable, not
/// walkable and never bridged. Uses the carved lake of archipelago_01's west_isle.</summary>
public class LakeTerrainTests
{
    [Fact]
    public void Lake_terrain_is_land_but_not_water_buildable_walkable_or_coastal()
    {
        Assert.Equal(7, (int)TerrainType.Lake);
        Assert.True(TerrainInfo.IsLand(TerrainType.Lake));
        Assert.True(TerrainInfo.IsLake(TerrainType.Lake));
        Assert.False(TerrainInfo.IsRiver(TerrainType.Lake));
        Assert.False(TerrainInfo.IsWater(TerrainType.Lake));
        Assert.False(TerrainInfo.IsNavigable(TerrainType.Lake));
        Assert.False(TerrainInfo.IsBuildable(TerrainType.Lake));

        var sim = Rivers.Founded();
        var map = sim.Map;
        var west = map.GetIslandIndex("west_isle");
        var lake = map.GetIslandTiles(west).Where(t => map.GetTerrain(t) == TerrainType.Lake).ToList();
        Assert.InRange(lake.Count, 18, 30); // DD-018 round lake on a Large start island
        foreach (var t in lake)
        {
            Assert.Equal(west, map.GetIslandIndex(t));
            Assert.False(map.IsCoastal(t));
            Assert.False(sim.Grid.IsWalkableGround(t));
            foreach (var d in TilePos.Orthogonal)
                if (map.GetTerrain(t.Offset(d.X, d.Y)) is TerrainType.Grass or TerrainType.Forest)
                    Assert.False(map.IsCoastal(t.Offset(d.X, d.Y)), $"bank of the lake at {t} counts as coast");
        }
    }

    [Fact]
    public void Roads_and_bridges_on_a_lake_are_rejected()
    {
        var sim = Rivers.Founded();
        var map = sim.Map;
        var lake = map.GetIslandTiles(map.GetIslandIndex("west_isle")).First(t => map.GetTerrain(t) == TerrainType.Lake);
        foreach (var kind in new[] { RoadKind.Road, RoadKind.Bridge, RoadKind.Quay, RoadKind.Paved })
        {
            var preview = new PlacementPreview();
            Assert.False(PlacementCheck.CheckRoads(sim, 1, [lake], preview, kind));
            Assert.Equal(PlacementTileStatus.UnbuildableTerrain, preview.Tiles[0].Status);
            Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceRoadCommand([lake], kind)).Reason);
        }
        Assert.Empty(sim.State.Roads);
    }
}
