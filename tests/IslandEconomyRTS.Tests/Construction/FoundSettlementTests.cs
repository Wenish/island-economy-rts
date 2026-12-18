using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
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
        Assert.Equal(100, s.Capacity);
        var tp = sim.State.Buildings[s.TradingPostBuildingId];
        Assert.Equal("trading_post", tp.DefId);
        Assert.Equal(IslandEconomyRTS.Simulation.State.ConstructionState.Completed, tp.Construction);
        // Cost: 100 coins (treasury), 6 wood + 3 tools (ship cargo); rest of cargo moved in.
        Assert.Equal(treasury - 100, sim.State.Players[1].Treasury);
        Assert.Equal(74, s.GetAmount("wood"));
        Assert.Equal(27, s.GetAmount("tools"));
        Assert.Equal(20, s.GetAmount("food"));
        Assert.All(ship.Cargo, c => { Assert.Null(c.Resource); Assert.Equal(0, c.Amount); });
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
        Assert.Equal(100, s.GetAmount("wood"));
        Assert.Equal(44, ship.CargoAmount("wood")); // 150 - 6 cost - 100 stored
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
        Assert.Equal(CommandRejectReason.NotCoastal, r.Reason);
    }

    [Theory]
    [InlineData(57, 41, 1)] // same tiles as the valid site, quay towards the island
    [InlineData(56, 41, 0)] // the pre-DD-021 test site: touches the coast but faces south onto land
    public void Found_RejectsQuayNotFacingWater(int x, int y, int rotation)
    {
        var sim = Sites.NewSim();
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, new TilePos(x, y), rotation));
        Assert.Equal(CommandRejectReason.NotCoastal, r.Reason);
        Assert.Equal("quay must face the water", r.Detail);
        Assert.Empty(sim.State.Settlements);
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
        Assert.Equal(Sites.TradingPost.X + 2, dock.X); // front column east of the 2×3 footprint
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
        // Any coastal 3×3 site on the trader islet.
        var site = map.GetIslandTiles(trader).First(t =>
            Footprint.Tiles(t, 3, 2, 0).All(f => map.IsBuildable(f) && map.GetIslandIndex(f) == trader) &&
            Footprint.Tiles(t, 3, 2, 0).Any(map.IsCoastal));
        var ship = Sites.Ship(sim, 1);
        ship.X = site.X + 1.5; ship.Y = site.Y + 1.5;
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, site)).Reason);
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
        Assert.Equal(p2.Id, sim.Grid.TerritoryAt(new TilePos(45, 55))); // only in P2's radius

        // P1 cannot build in P2 territory.
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(45, 55), 0, preview));
        Assert.Equal(CommandRejectReason.NotInTerritory, preview.PrimaryReason);
        Assert.All(preview.Tiles, t => Assert.Equal(PlacementTileStatus.ForeignTerritory, t.Status));
    }
}
