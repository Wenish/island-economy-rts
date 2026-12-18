using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-022: Trading Post quay tiles standing on the sea (pier) block ships; the overlay is derived from the
/// buildings (never saved) and survives save/load.</summary>
public class PierNavigationTests
{
    private sealed record PierSite(TilePos Origin, int Rotation, List<TilePos> SeaTiles);

    /// <summary>First founding site on west_isle (row-major, rotations 0–3) whose quay row stands partly on the sea.</summary>
    private static PierSite FindPierSite(GameSimulation sim, ShipState ship)
    {
        var def = sim.Content.SettlementCoreBuilding;
        var preview = new PlacementPreview();
        for (var y = 25; y <= 65; y++)
        for (var x = 40; x <= 66; x++)
        for (var r = 0; r < 4; r++)
        {
            var origin = new TilePos(x, y);
            if (!PlacementCheck.CheckFoundSettlement(sim, 1, ship.Id, origin, r, preview)) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, r);
            var sea = new List<TilePos>();
            for (var dy = 0; dy < h; dy++)
            for (var dx = 0; dx < w; dx++)
                if (sim.Map.IsNavigable(x + dx, y + dy)) sea.Add(new TilePos(x + dx, y + dy));
            if (sea.Count > 0) return new PierSite(origin, r, sea);
        }
        throw new InvalidOperationException("no pier site found near the start ship");
    }

    private static (GameSimulation Sim, PierSite Site, BuildingState Post) FoundPier(Action<GameSimulation, PierSite>? beforeFounding = null)
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        var site = FindPierSite(sim, ship);
        beforeFounding?.Invoke(sim, site);
        Sea.Ok(sim, 1, new FoundSettlementCommand(ship.Id, site.Origin, site.Rotation));
        var post = sim.State.Buildings[Sites.Settlement(sim).TradingPostBuildingId];
        return (sim, site, post);
    }

    [Fact]
    public void FoundingPier_BlocksItsSeaTiles_ForAnExistingNavigationInstance()
    {
        var (sim, site, _) = FoundPier();
        var nav = WaterNavigation.For(sim); // created before founding by the placement check
        var mapOnly = new WaterNavigation(sim.Map);
        foreach (var t in site.SeaTiles)
        {
            Assert.True(mapOnly.IsNavigable(t));
            Assert.False(nav.IsNavigable(t), $"pier tile {t} still navigable");
            Assert.Equal(0, nav.ComponentOf(t));
        }
        Assert.NotNull(MaritimeRules.SettlementDockTile(sim, Sites.Settlement(sim)));
    }

    [Fact]
    public void PathAlongTheCoast_NeverEntersThePier()
    {
        var (sim, site, post) = FoundPier();
        var nav = WaterNavigation.For(sim);
        var dock = MaritimeRules.SettlementDockTile(sim, Sites.Settlement(sim))!.Value;
        // Lateral axis of the quay: rotations 0/2 face ±Y, so the quay runs along X (and vice versa).
        var lateral = site.Rotation % 2 == 0 ? new TilePos(1, 0) : new TilePos(0, 1);
        var pier = site.SeaTiles[0];
        var a = nav.NearestNavigable(new TilePos(pier.X - 4 * lateral.X, pier.Y - 4 * lateral.Y), 4, nav.ComponentOf(dock));
        var b = nav.NearestNavigable(new TilePos(pier.X + 4 * lateral.X, pier.Y + 4 * lateral.Y), 4, nav.ComponentOf(dock));
        Assert.NotNull(a);
        Assert.NotNull(b);
        foreach (var (from, to) in new[] { (a!.Value, b!.Value), (new TilePos(64, 42), dock), (b!.Value, dock) })
        {
            var path = nav.FindPath(from, to);
            Assert.NotEmpty(path);
            foreach (var p in path) Assert.NotEqual(post.Id, sim.Grid.BuildingAt(p));
            for (var i = 0; i + 1 < path.Count; i++)
                Assert.True(nav.LineOfSight(path[i], path[i + 1], out _), $"segment {path[i]}->{path[i + 1]} crosses the pier");
        }
    }

    [Fact]
    public void Navigation_AfterSaveLoad_EqualsNavigationBefore()
    {
        var (sim, site, _) = FoundPier();
        var before = WaterNavigation.For(sim);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        var after = WaterNavigation.For(loaded);
        for (var y = 0; y < sim.Map.Height; y++)
        for (var x = 0; x < sim.Map.Width; x++)
        {
            var t = new TilePos(x, y);
            Assert.Equal(before.IsNavigable(t), after.IsNavigable(t));
            Assert.Equal(before.IsNearLand(t), after.IsNearLand(t));
            Assert.Equal(before.ComponentOf(t), after.ComponentOf(t));
        }
        foreach (var t in site.SeaTiles) Assert.False(after.IsNavigable(t));
        var dock = MaritimeRules.SettlementDockTile(loaded, Sites.Settlement(loaded))!.Value;
        Assert.Equal(before.FindPath(new TilePos(64, 42), dock), after.FindPath(new TilePos(64, 42), dock));

        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(
            Convert.ToBase64String(SaveGameSerializer.SerializeStateJson(sim.State)),
            Convert.ToBase64String(SaveGameSerializer.SerializeStateJson(loaded.State)));
    }

    [Fact]
    public void ShipOnAPierTile_IsMovedToOpenWater()
    {
        ShipState? other = null;
        var (sim, site, post) = FoundPier((s, pier) =>
        {
            var t = pier.SeaTiles[0];
            other = Sea.Spawn(s, 2, t.X + 0.5, t.Y + 0.5);
        });
        var nav = WaterNavigation.For(sim);
        var tile = WaterNavigation.TileAt(other!.X, other.Y);
        Assert.True(nav.IsNavigable(tile), $"ship left on {tile}");
        Assert.NotEqual(post.Id, sim.Grid.BuildingAt(tile));
        Assert.Equal(other.X, Math.Floor(other.X) + 0.5);
        var dock = MaritimeRules.SettlementDockTile(sim, Sites.Settlement(sim))!.Value;
        Assert.Equal(nav.ComponentOf(dock), nav.ComponentOf(tile));
        Assert.True(Math.Max(Math.Abs(tile.X - site.SeaTiles[0].X), Math.Abs(tile.Y - site.SeaTiles[0].Y)) <= FoundSettlementCommand.PierEvictRadius);
    }

    [Fact]
    public void RemovingThePier_ReopensTheWater()
    {
        var (sim, site, post) = FoundPier();
        var nav = WaterNavigation.For(sim);
        sim.Grid.RemoveBuilding(post);
        foreach (var t in site.SeaTiles) Assert.True(nav.IsNavigable(t));
    }
}
