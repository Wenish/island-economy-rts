using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-074: free land navigation on the patched river map of <see cref="Rivers"/> (south river y=47,
/// x=38..58; west river x=47, y=31..46; player 1's Trading Post at (57,40)).</summary>
public class LandNavigationTests
{
    private static readonly TilePos Bridge = new(50, Rivers.SouthRow);

    private static void Ok(GameSimulation sim, IGameCommand cmd)
    {
        var r = sim.ExecuteNow(1, cmd);
        Assert.True(r.Success, $"{cmd.GetType().Name}: {r}");
    }

    /// <summary>Every point along the path (from the start) lies on a tile passable for the owner and avoids <paramref name="avoid"/>.</summary>
    private static void AssertWalkable(LandNavigation nav, double sx, double sy, List<(double X, double Y)> path, int owner,
        TilePos? avoid = null)
    {
        var (ax, ay) = (sx, sy);
        foreach (var (bx, by) in path)
        {
            var len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            var steps = Math.Max(1, (int)Math.Ceiling(len / 0.05));
            for (var s = 0; s <= steps; s++)
            {
                var t = (double)s / steps;
                var tile = LandNavigation.TileAt(ax + (bx - ax) * t, ay + (by - ay) * t);
                Assert.True(nav.IsPassable(tile, owner), $"path crosses blocked tile {tile}");
                Assert.NotEqual(avoid, tile);
            }
            (ax, ay) = (bx, by);
        }
    }

    private static double Length(double sx, double sy, List<(double X, double Y)> path)
    {
        var total = 0.0;
        foreach (var (x, y) in path)
        {
            total += Math.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy));
            (sx, sy) = (x, y);
        }
        return total;
    }

    [Fact]
    public void Terrain_rock_river_and_water_block_while_grass_and_bridges_are_passable()
    {
        var sim = Rivers.Founded();
        var nav = LandNavigation.For(sim);
        Assert.False(nav.IsPassable(Rivers.SpringRock, 1));
        Assert.False(nav.IsPassable(Sites.Rock, 1));
        Assert.False(nav.IsPassable(Bridge, 1));
        Assert.False(nav.IsPassable(new TilePos(Rivers.SouthToX + 2, Rivers.SouthRow), 1)); // shallow water
        Assert.True(nav.IsPassable(Sites.InlandGrass, 1));
        Assert.True(nav.IsPassable(Sites.ForestSite, 0));
        Assert.Equal(LandNavigation.ForestSpeedFactor, nav.StepCostFactor(Sites.ForestSite));
        Assert.Equal(1.0, nav.StepCostFactor(Sites.InlandGrass));

        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        nav = LandNavigation.For(sim);
        Assert.True(nav.IsPassable(Bridge, 1));
        Assert.Equal(1.0, nav.StepCostFactor(Bridge));
    }

    [Fact]
    public void River_without_bridge_is_detoured_and_a_bridge_gives_a_straight_crossing()
    {
        var sim = Rivers.Founded();
        var nav = LandNavigation.For(sim);
        const double sx = 50.5, sy = 45.5, tx = 50.5, ty = 49.5;
        var detour = nav.FindPath(sx, sy, tx, ty, 1, 0.3);
        if (detour is not null)
        {
            AssertWalkable(nav, sx, sy, detour, 1);
            Assert.True(Length(sx, sy, detour) > 6, "the river must be walked around");
        }

        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        var nav2 = LandNavigation.For(sim);
        var straight = nav2.FindPath(sx, sy, tx, ty, 1, 0.3);
        Assert.NotNull(straight);
        Assert.Equal([(tx, ty)], straight);
        Assert.Equal(nav2.IslandComponentOf(new TilePos(50, 45)), nav2.IslandComponentOf(new TilePos(50, 49)));
    }

    [Fact]
    public void Buildings_block_and_paths_go_around_them()
    {
        var sim = Rivers.Founded();
        var house = Eco.Force(sim, "pioneer_residence", Sites.Residence);
        var nav = LandNavigation.For(sim);
        Assert.False(nav.IsPassable(house.Origin, 1));
        Assert.False(nav.IsPassable(house.Origin, 0));
        Assert.False(nav.IsPassable(new TilePos(57, 41), 1)); // Trading Post

        var (sx, sy) = (house.Origin.X - 1.5, house.Origin.Y + 0.5);
        var (tx, ty) = (house.Origin.X + 3.5, house.Origin.Y + 0.5);
        var path = nav.FindPath(sx, sy, tx, ty, 1, 0.3);
        Assert.NotNull(path);
        Assert.True(path.Count >= 2, "the house is in the way");
        Assert.Equal((tx, ty), path[^1]);
        AssertWalkable(nav, sx, sy, path, 1);
    }

    [Fact]
    public void Open_ground_gives_one_straight_diagonal_segment_without_stairs()
    {
        var sim = Rivers.Founded();
        var nav = LandNavigation.For(sim);
        var origin = FindOpenRect(sim, nav, 8, 5);
        var (sx, sy) = (origin.X + 0.3, origin.Y + 0.4);
        var (tx, ty) = (origin.X + 7.7, origin.Y + 4.6);
        var path = nav.FindPath(sx, sy, tx, ty, 1, 0.3);
        Assert.Equal([(tx, ty)], path);
        Assert.True(nav.LineOfSight(sx, sy, tx, ty, 1, 0.3));
        Assert.Empty(nav.FindPath(tx, ty, tx, ty, 1, 0.3)!);
    }

    [Fact]
    public void Radius_wider_than_a_one_tile_gap_avoids_it()
    {
        var sim = Rivers.Founded();
        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        var nav = LandNavigation.For(sim);
        const double sx = 50.5, sy = 45.5, tx = 50.5, ty = 49.5;
        var thin = nav.FindPath(sx, sy, tx, ty, 1, 0.4);
        Assert.Equal([(tx, ty)], thin);

        var wide = nav.FindPath(sx, sy, tx, ty, 1, 0.6);
        if (wide is not null)
        {
            AssertWalkable(nav, sx, sy, wide, 1, avoid: Bridge);
            Assert.True(Length(sx, sy, wide) > 6);
        }
        Assert.False(nav.LineOfSight(sx, sy, tx, ty, 1, 0.6));
    }

    [Fact]
    public void Paths_are_deterministic_and_independent_of_the_cache()
    {
        var a = Rivers.Founded();
        var b = Rivers.Founded();
        Eco.Force(a, "pioneer_residence", Sites.Residence);
        Eco.Force(b, "pioneer_residence", Sites.Residence);
        var navA = LandNavigation.For(a);
        var navB = LandNavigation.For(b);
        const double sx = 50.5, sy = 45.5, tx = 52.2, ty = 36.7;
        var first = navA.FindPath(sx, sy, tx, ty, 1, 0.3);
        Assert.NotNull(first);
        AssertWalkable(navA, sx, sy, first, 1);
        var cached = navA.FindPath(sx, sy, tx, ty, 1, 0.3);
        var fresh = navB.FindPath(sx, sy, tx, ty, 1, 0.3);
        Assert.Equal(first, cached);
        Assert.Equal(first, fresh);
        if (first.Count > 1) Assert.True(navA.Stats.CacheHits >= 1);
    }

    [Fact]
    public void Unreachable_targets_return_null()
    {
        var sim = Rivers.Founded();
        var nav = LandNavigation.For(sim);
        // Open sea, far from any coast.
        Assert.Null(nav.FindPath(50.5, 45.5, 2.5, 2.5, 1, 0.3));
        // Another island: land never connects islands.
        var own = sim.Map.GetIslandIndex(new TilePos(50, 45));
        TilePos? other = null;
        for (var i = 0; i < sim.Map.TileCount && other is null; i++)
        {
            var p = sim.Map.PosOf(i);
            var island = sim.Map.GetIslandIndex(i);
            if (island >= 0 && island != own && nav.IsPassable(p, 1)) other = p;
        }
        Assert.NotNull(other);
        Assert.NotEqual(nav.IslandComponentOf(new TilePos(50, 45)), nav.IslandComponentOf(other.Value));
        Assert.Null(nav.FindPath(50.5, 45.5, other.Value.X + 0.5, other.Value.Y + 0.5, 1, 0.3));
    }

    [Fact]
    public void Blocked_target_snaps_to_the_nearest_passable_tile()
    {
        var sim = Rivers.Founded();
        var nav = LandNavigation.For(sim);
        var path = nav.FindPath(50.5, 45.5, Bridge.X + 0.5, Bridge.Y + 0.5, 1, 0.3);
        Assert.NotNull(path);
        var end = LandNavigation.TileAt(path[^1].X, path[^1].Y);
        Assert.True(nav.IsPassable(end, 1));
        Assert.Equal(1, Math.Max(Math.Abs(end.X - Bridge.X), Math.Abs(end.Y - Bridge.Y)));
        Assert.Equal(new TilePos(50, 46), nav.NearestPassable(50.5, 47.2, 3, 1));
    }

    [Fact]
    public void Gates_open_for_owner_only_and_neutral_queries_treat_them_as_closed()
    {
        var sim = Rivers.Founded();
        var nav = LandNavigation.For(sim);
        var tp = sim.State.Buildings[Sites.Settlement(sim).TradingPostBuildingId];
        Assert.True(nav.IsGateOpenFor(tp, 1));
        Assert.False(nav.IsGateOpenFor(tp, 0));
        Assert.False(nav.IsGateOpenFor(tp, 2));
        Assert.False(sim.Content.GetBuilding(tp.DefId).Gate);
    }

    [Fact]
    public void Updated_tiles_equal_a_full_rebuild_after_every_change()
    {
        var sim = Rivers.Founded();
        var nav = LandNavigation.For(sim);
        void Check(string step) => Assert.True(nav.MatchesFullRebuild(), step);
        Check("start");
        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        Check("bridge");
        var house = Eco.Force(sim, "pioneer_residence", Sites.Residence);
        Check("house");
        foreach (var id in new[] { "wall", "gate", "city_gate" })
        {
            var b = Eco.Force(sim, id, Sites.ForestSite);
            Check(id);
            Assert.False(nav.IsPassable(b.Origin, 0));
            FireRules.MakeRuin(sim, b);
            Check(id + " in ruins");
            Assert.True(nav.IsPassable(b.Origin, 0));
            b.IsRuin = false;
            sim.Grid.BuildingConditionChanged();
            Check(id + " rebuilt");
            Assert.False(nav.IsPassable(b.Origin, 0));
            sim.Grid.RemoveBuilding(b);
            Check(id + " removed");
        }
        sim.Grid.Plant(Sites.ForestSite, null, 1, 0);
        Check("tree");
        Assert.Equal(LandNavigation.ForestSpeedFactor, nav.StepCostFactor(Sites.ForestSite));
        sim.Grid.RemoveVegetation(sim.Map.Index(Sites.ForestSite));
        Check("felled");
        foreach (var kind in Enum.GetValues<RoadKind>())
        {
            sim.Grid.AddRoad(Sites.InlandGrass, 1, house.SettlementId, kind);
            Check($"{kind}");
        }
        sim.Grid.RemoveRoad(Sites.InlandGrass);
        Check("road removed");
        sim.Grid.RemoveRoad(Bridge);
        Check("bridge removed");
        sim.Grid.Rebuild();
        Check("grid rebuilt");
    }

    /// <summary>First (row-major) rectangle of the player's island where every tile is passable open ground (factor 1).</summary>
    private static TilePos FindOpenRect(GameSimulation sim, LandNavigation nav, int w, int h)
    {
        var island = sim.Map.GetIslandIndex(Sites.TradingPost);
        for (var y = 0; y < sim.Map.Height - h; y++)
        for (var x = 0; x < sim.Map.Width - w; x++)
        {
            var ok = true;
            for (var dy = 0; dy < h && ok; dy++)
            for (var dx = 0; dx < w && ok; dx++)
            {
                var p = new TilePos(x + dx, y + dy);
                ok = sim.Map.GetIslandIndex(p) == island && nav.IsPassable(p, 1) && nav.StepCostFactor(p) == 1.0;
            }
            if (ok) return new TilePos(x, y);
        }
        Assert.Fail("no open rectangle");
        return default;
    }
}
