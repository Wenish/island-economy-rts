using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>DD-026: the Trading Post can be demolished once no other building of its settlement exists.</summary>
public class TradingPostDemolishTests
{
    private static BuildingState TradingPost(GameSimulation sim) =>
        sim.State.Buildings[Sites.Settlement(sim).TradingPostBuildingId];

    [Fact]
    public void Demolish_TradingPostOnEmptyIsland_AbandonsSettlement()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var tp = TradingPost(sim);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(55, 42), new TilePos(54, 42)])).Success);
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Sites.InlandGrass], null)).Success);
        var treeIdx = sim.Map.Index(Sites.InlandGrass);
        Assert.True(sim.State.Vegetation.ContainsKey(treeIdx));
        sim.RunTicks(5);
        Assert.Contains(sim.State.Carts.Values, c => c.SettlementId == s.Id);
        var ship = Sites.Ship(sim, 1);
        ship.DockedAtId = s.Id;
        ship.Activity = ShipActivity.Docked;
        var treasury = sim.State.Players[1].Treasury;
        sim.DrainEvents();

        var r = sim.ExecuteNow(1, new DemolishBuildingCommand(tp.Id));

        Assert.True(r.Success, r.ToString());
        var refund = (int)Math.Floor(sim.Content.GetBuilding(tp.DefId).BuildCost.Coins * sim.Content.Balance.DemolishRefundFraction);
        Assert.Equal(treasury + refund, sim.State.Players[1].Treasury);
        Assert.False(sim.State.Settlements.ContainsKey(s.Id));
        Assert.False(sim.State.Buildings.ContainsKey(tp.Id));
        Assert.Empty(sim.State.Roads);
        Assert.False(sim.State.Vegetation.ContainsKey(treeIdx));
        Assert.DoesNotContain(sim.State.Carts.Values, c => c.SettlementId == s.Id);
        Assert.DoesNotContain(sim.State.TerritorySettlement, t => t == s.Id);
        Assert.Equal(0, sim.Grid.BuildingAt(Sites.TradingPost));
        Assert.Equal(0, ship.DockedAtId);
        Assert.Equal(ShipActivity.Idle, ship.Activity);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingDemolished && e.EntityId == tp.Id);

        sim.RunTicks(50); // systems cope with the missing settlement
        Assert.DoesNotContain(sim.State.Carts.Values, c => c.OwnerId == 1);

        // The island is free again: founding fails only on the (unloaded) ship cargo, not on "already settled".
        // The island inventory with the founding goods is lost.
        var again = sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation));
        Assert.Equal(CommandRejectReason.InsufficientResources, again.Reason);
    }

    [Fact]
    public void Demolish_TradingPostRejectedWhileOtherBuildingsExist()
    {
        var sim = Sites.Founded();
        var tp = TradingPost(sim);
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence)).Success);
        var house = Sites.LastBuilding(sim);

        // Under construction counts, too.
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new DemolishBuildingCommand(tp.Id)).Reason);
        Sites.CompleteAll(sim);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new DemolishBuildingCommand(tp.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new DemolishBuildingCommand(tp.Id)).Reason);
        Assert.True(sim.State.Buildings.ContainsKey(tp.Id));

        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(house.Id)).Success);
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(tp.Id)).Success);
    }

    [Fact]
    public void Demolish_TradingPostRouteStopReportsDemolished()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        var route = new TradeRouteState { Id = sim.State.AllocateEntityId(), OwnerId = 1, Name = "r" };
        route.Stops.Add(new TradeRouteStop { Kind = RouteStopKind.Settlement, TargetId = s.Id });
        route.Stops.Add(new TradeRouteStop { Kind = RouteStopKind.Settlement, TargetId = s.Id });
        route.ShipIds.Add(ship.Id);
        ship.TradeRouteId = route.Id;
        sim.State.TradeRoutes[route.Id] = route;

        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(TradingPost(sim).Id)).Success);
        sim.RunTicks(100);
        Assert.Contains(RouteWarning.StopDemolished, route.Stops[0].Warnings);
    }

    [Fact]
    public void SaveLoad_AfterTradingPostDemolition_ContinuesIdentically()
    {
        var sim = Sites.Founded(seed: 11);
        sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(55, 42), new TilePos(54, 42)]));
        sim.RunTicks(10);
        var bytesBefore = SaveGameSerializer.SerializeState(sim.State);
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(TradingPost(sim).Id)).Success);
        sim.RunTicks(20);

        // Continuation from a save taken after the demolition.
        var bytes = SaveGameSerializer.SerializeState(sim.State);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(bytes));
        sim.RunTicks(300);
        loaded.RunTicks(300);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));

        // A save taken before the demolition replays the same result.
        var replay = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(bytesBefore));
        Assert.True(replay.ExecuteNow(1, new DemolishBuildingCommand(TradingPost(replay).Id)).Success);
        replay.RunTicks(320);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(replay.State));
    }
}
