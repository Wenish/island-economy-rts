using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Construction;

public class FoundSettlementTests
{
    [Fact]
    public void Found_CreatesSettlementTradingPostTerritoryAndMovesCargo()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        var treasury = sim.State.Players[1].Treasury;

        var r = sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation));
        Assert.True(r.Success, r.ToString());

        var s = Sites.Settlement(sim);
        Assert.Equal("west_isle", s.IslandId);
        Assert.Equal(30, s.Capacity); // DD-034: Trading Post I
        Assert.Equal(1, s.TradingPostTier);
        var tp = sim.State.Buildings[s.TradingPostBuildingId];
        Assert.Equal("trading_post", tp.DefId);
        Assert.Equal(IslandEconomyRTS.Simulation.State.ConstructionState.Completed, tp.Construction);
        // Cost: 100 coins (treasury), 6 wood + 3 tools (ship cargo); rest of cargo moved in up to capacity 30,
        // the excess wood stays on the ship (nothing lost).
        Assert.Equal(treasury - 100, sim.State.Players[1].Treasury);
        Assert.Equal(30, s.GetAmount("wood"));
        Assert.Equal(27, s.GetAmount("tools"));
        Assert.Equal(20, s.GetAmount("food"));
        Assert.Equal(80 - 6 - 30, ship.CargoAmount("wood"));
        Assert.Equal(0, ship.CargoAmount("tools"));
        Assert.Equal(0, ship.CargoAmount("food"));
        // Footprint occupied, territory claimed around it but clipped to the island.
        Assert.Equal(tp.Id, sim.Grid.BuildingAt(new TilePos(57, 42)));
        Assert.Equal(s.Id, sim.Grid.TerritoryAt(new TilePos(50, 42)));
        Assert.Equal(0, sim.Grid.TerritoryAt(new TilePos(60, 42))); // water
        Assert.Equal(0, sim.Grid.TerritoryAt(new TilePos(30, 42))); // beyond radius 14
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.SettlementFounded && e.EntityId == s.Id);
    }

    [Fact]
    public void Found_OverflowRemainsInCargo()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        ship.Cargo[1].Amount = 50;
        ship.Cargo[3].Resource = "wood";
        ship.Cargo[3].Amount = 50; // 150 wood
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        var s = Sites.Settlement(sim);
        Assert.Equal(30, s.GetAmount("wood"));
        Assert.Equal(114, ship.CargoAmount("wood")); // 150 - 6 cost - 30 stored (Trading Post I)
    }

    [Fact]
    public void Found_RejectsShipTooFar()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        ship.X = 75.5;
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation));
        Assert.Equal(CommandRejectReason.OutOfRange, r.Reason);
        Assert.Empty(sim.State.Settlements);
    }

    [Fact]
    public void Found_RejectsNonCoastalSite()
    {
        var sim = Sites.NewSim();
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, new TilePos(54, 41)));
        // DD-037: inland the pier row stands on grass, which is rejected before the coast check.
        Assert.Equal(CommandRejectReason.InvalidPlacement, r.Reason);
        Assert.Equal("pier must be on beach or sea", r.Detail);
    }

    [Fact]
    public void Found_RejectsQuayNotFacingWater()
    {
        // South coast: pier on the beach row y63 (x43..45), but the tile in front of x45 is beach, not sea.
        var sim = Sites.NewSim();
        Assert.Equal(TerrainType.Beach, sim.Map.GetTerrain(new TilePos(45, 64)));
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, new TilePos(43, 61), 0));
        Assert.Equal(CommandRejectReason.NotCoastal, r.Reason);
        Assert.Equal("quay must face the water", r.Detail);
        Assert.Empty(sim.State.Settlements);
    }

    /// <summary>A valid founding site near player 1's ship whose quay row stands partly over the sea (DD-022).</summary>
    private static (TilePos Origin, int Rotation, TilePos SeaQuay) PierSite(GameSimulation sim)
    {
        var ship = Sites.Ship(sim, 1);
        var core = sim.Content.SettlementCoreBuilding.Footprint;
        var preview = new PlacementPreview();
        for (var y = (int)ship.Y - 10; y <= (int)ship.Y + 10; y++)
        for (var x = (int)ship.X - 10; x <= (int)ship.X + 10; x++)
        for (var r = 0; r < 4; r++)
        {
            var o = new TilePos(x, y);
            var sea = Footprint.Tiles(o, core.Width, core.Height, r).Where(t => sim.Map.IsWater(t)).ToList();
            if (sea.Count == 0 || !PlacementCheck.CheckFoundSettlement(sim, 1, ship.Id, o, r, preview)) continue;
            return (o, r, sea[0]);
        }
        throw new InvalidOperationException("no pier site near the ship");
    }

    [Fact]
    public void Found_QuayRowMayStandOverTheSea()
    {
        var sim = Sites.NewSim();
        var (origin, rotation, seaQuay) = PierSite(sim);
        var core = sim.Content.SettlementCoreBuilding.Footprint;
        Assert.True(Footprint.IsFrontRow(origin, core.Width, core.Height, rotation, seaQuay));
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, origin, rotation));
        Assert.True(r.Success, r.ToString());
        var s = Sites.Settlement(sim);
        Assert.Equal("west_isle", s.IslandId);
        Assert.Equal(s.TradingPostBuildingId, sim.Grid.BuildingAt(sim.Map.Index(seaQuay)));
        // Carts rest on the land side, never on the pier.
        sim.Tick();
        Assert.All(sim.State.Carts.Values, c => Assert.True(sim.Map.IsLand(c.HomeTile)));
    }

    [Fact]
    public void Found_PierOriginOverTheSea_StillClaimsTheIsland()
    {
        var sim = Sites.NewSim();
        // Quay west or north (rotation 1/2): the footprint origin is the pier tile. Test setup moves the ship there.
        var ship = Sites.Ship(sim, 1);
        var preview = new PlacementPreview();
        var island = sim.Map.GetIslandIndex("west_isle");
        var (origin, rotation) = sim.Map.GetIslandTiles(island).SelectMany(t => new[] { (t.Offset(-1, 0), 1), (t.Offset(0, -1), 2) })
            .First(c =>
            {
                if (!sim.Map.IsWater(c.Item1)) return false;
                ship.X = c.Item1.X + 0.5;
                ship.Y = c.Item1.Y + 0.5;
                return PlacementCheck.CheckFoundSettlement(sim, 1, ship.Id, c.Item1, c.Item2, preview);
            });
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, origin, rotation)).Success);
        var s = Sites.Settlement(sim);
        Assert.Equal("west_isle", s.IslandId);
        Assert.True(sim.State.TerritorySettlement.Count(t => t == s.Id) > 200, "territory claimed from a pier origin");
    }

    [Fact]
    public void Found_RejectsBackRowOverTheSea()
    {
        var sim = Sites.NewSim();
        var (origin, rotation, seaQuay) = PierSite(sim);
        // Same tiles, quay turned to the land: the sea tiles now lie in the back row.
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckFoundSettlement(sim, 1, Sites.Ship(sim, 1).Id, origin, rotation + 2, preview));
        Assert.Contains(preview.Tiles, t => t.Pos == seaQuay && t.Status == PlacementTileStatus.Water);
    }

    [Fact]
    public void Found_PierOnTheBeach_BuildingOnLand()
    {
        // DD-037: 3×3 with front east (x56..58); building on grass x56..57, pier on the beach column x58, sea at x59.
        var sim = Sites.NewSim();
        var origin = new TilePos(56, 40);
        Assert.Equal(TerrainType.Beach, sim.Map.GetTerrain(new TilePos(58, 41)));
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, origin, 3));
        Assert.True(r.Success, r.ToString());
        var s = Sites.Settlement(sim);
        Assert.Equal(9, Footprint.Tiles(origin, 3, 3, 3).Count(t => sim.Grid.BuildingAt(sim.Map.Index(t)) == s.TradingPostBuildingId));

        // Save continuation: the 3×3 post survives a save round trip and the game keeps running.
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(s.TradingPostBuildingId, loaded.Grid.BuildingAt(loaded.Map.Index(new TilePos(58, 42))));
        loaded.Tick();
    }

    [Fact]
    public void Found_RejectsPierOnGrass()
    {
        // Shifted one tile inland: the pier column x57 is grass, not beach.
        var sim = Sites.NewSim();
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckFoundSettlement(sim, 1, Sites.Ship(sim, 1).Id, new TilePos(55, 40), 3, preview));
        Assert.Equal("pier must be on beach or sea", preview.Detail);
        Assert.Contains(preview.Tiles, t => t.Pos == new TilePos(57, 41) && t.Status == PlacementTileStatus.QuayNeedsBeach);
        Assert.Contains(preview.Tiles, t => t.Pos == new TilePos(56, 41) && t.Status == PlacementTileStatus.Valid);
    }

    [Fact]
    public void FoundingRotation_TurnsTheQuayToTheWater()
    {
        var sim = Sites.NewSim();
        Assert.Equal(Sites.TradingPostRotation, PlacementCheck.FoundingRotation(sim, 1, Sites.Ship(sim, 1).Id, Sites.TradingPost, new PlacementPreview()));
        Assert.Equal(-1, PlacementCheck.FoundingRotation(sim, 1, Sites.Ship(sim, 1).Id, Sites.Residence, new PlacementPreview()));
    }

    [Fact]
    public void Ships_dock_in_front_of_the_quay()
    {
        var sim = Sites.Founded();
        var dock = MaritimeRules.SettlementDockTile(sim, Sites.Settlement(sim))!.Value;
        Assert.Equal(Sites.TradingPost.X + 3, dock.X); // front column east of the 3×3 footprint
        Assert.InRange(dock.Y, Sites.TradingPost.Y, Sites.TradingPost.Y + 2);
    }

    [Fact]
    public void Found_RejectsWaterTiles()
    {
        var sim = Sites.NewSim();
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckFoundSettlement(sim, 1, Sites.Ship(sim, 1).Id, new TilePos(57, 41), 0, preview));
        Assert.Equal(CommandRejectReason.InvalidPlacement, preview.PrimaryReason);
        Assert.Contains(preview.Tiles, t => t.Status == PlacementTileStatus.Water);
        Assert.Contains(preview.Tiles, t => t.Status == PlacementTileStatus.Valid);
    }

    [Fact]
    public void Found_RejectsOtherPlayersShipAndMissingCargo()
    {
        var sim = Sites.NewSim();
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation)).Reason);
        var ship = Sites.Ship(sim, 1);
        foreach (var c in ship.Cargo) { c.Resource = null; c.Amount = 0; }
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation)).Reason);
        sim.State.Players[1].Treasury = 99;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation)).Reason);
    }

    [Fact]
    public void Found_SecondSettlementOnSameIslandRejected()
    {
        var sim = Sites.Founded();
        var ship = Sites.Ship(sim, 1);
        ship.X = 45.5; ship.Y = 66.5;
        ship.Cargo[0].Resource = "wood"; ship.Cargo[0].Amount = 20;
        ship.Cargo[1].Resource = "tools"; ship.Cargo[1].Amount = 5;
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation));
        Assert.Equal(CommandRejectReason.LimitReached, r.Reason);
    }

    [Fact]
    public void Found_UnsettleableIslandRejected()
    {
        var sim = Sites.NewSim();
        var map = sim.Map;
        var trader = map.GetIslandIndex("trader_islet");
        // Any trader islet site whose tiles all pass (building on land, pier on beach or sea).
        var ship = Sites.Ship(sim, 1);
        var preview = new PlacementPreview();
        var (site, rotation) = map.GetIslandTiles(trader).SelectMany(t => Enumerable.Range(0, 4).Select(r => (t, r))).First(c =>
        {
            PlacementCheck.CheckFoundSettlement(sim, 1, ship.Id, c.t, c.r, preview);
            return preview.Tiles.Count == 9 && preview.Tiles.All(p => p.Status == PlacementTileStatus.Valid);
        });
        ship.X = site.X + 1.5; ship.Y = site.Y + 1.5;
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, site, rotation)).Reason);
    }

    [Fact]
    public void SecondPlayer_SameIsland_ContestedTilesKeepFirstOwner()
    {
        var sim = Sites.Founded();
        var p1 = Sites.Settlement(sim, 1);
        var ship2 = Sites.Ship(sim, 2);
        ship2.X = 45.5; ship2.Y = 66.5;

        // P2 cannot found on P1's territory.
        var blocked = sim.ExecuteNow(2, new FoundSettlementCommand(ship2.Id, new TilePos(54, 50)));
        Assert.Equal(CommandRejectReason.NotInTerritory, blocked.Reason);

        var r = sim.ExecuteNow(2, new FoundSettlementCommand(ship2.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation));
        Assert.True(r.Success, r.ToString());
        var p2 = Sites.Settlement(sim, 2);
        Assert.Equal(p1.Id, sim.Grid.TerritoryAt(new TilePos(50, 52))); // in both radii → first owner
        Assert.Equal(p2.Id, sim.Grid.TerritoryAt(new TilePos(45, 59))); // only in P2's range (DD-035 radii)

        // P1 cannot build in P2 territory.
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(45, 59), 0, preview));
        Assert.Equal(CommandRejectReason.NotInTerritory, preview.PrimaryReason);
        Assert.All(preview.Tiles, t => Assert.Equal(PlacementTileStatus.ForeignTerritory, t.Status));
    }
}
