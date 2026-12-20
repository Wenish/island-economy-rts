using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

public class ShipyardDemolishTests
{
    [Fact]
    public void Demolishing_a_shipyard_refunds_its_queued_ship_orders()
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        var def = sim.Content.GetBuilding("small_shipyard");
        var yard = ConstructionRules.CreateBuilding(sim, def, 1, s.Id, new TilePos(56, 45), 0);
        Sea.Ok(sim, 1, new PlaceRoadCommand([new TilePos(57, 43), new TilePos(57, 44)]));
        Sites.CompleteAll(sim);
        s.Inventory["wood"] = 60;
        s.Inventory["tools"] = 40;
        s.Inventory["cloth"] = 20;
        var player = sim.State.Players[1];
        var shipDef = sim.Content.GetShip("small_trading_ship");
        var shipConstructionBefore = player.Finance.Lifetime.ShipConstruction;
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, shipDef.Id));
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, shipDef.Id));
        sim.RunTicks(100); // head order in progress
        Assert.Equal(2, yard.Shipyard!.Queue.Count);
        var treasury = player.Treasury;

        Sea.Ok(sim, 1, new DemolishBuildingCommand(yard.Id));

        var fraction = sim.Content.Balance.ShipBuildCancelRefundFraction;
        var yardRefund = (int)Math.Floor(def.BuildCost.Coins * sim.Content.Balance.DemolishRefundFraction);
        Assert.Equal(treasury + yardRefund + 2 * (int)Math.Floor(shipDef.BuildCost.Coins * fraction), player.Treasury);
        Assert.Equal(shipConstructionBefore, player.Finance.Lifetime.ShipConstruction);
        int YardGood(string r) => (int)Math.Floor(def.BuildCost.Goods.Where(g => g.Resource == r).Sum(g => g.Amount) * sim.Content.Balance.DemolishRefundFraction);
        Assert.Equal(60 - 50 + YardGood("wood") + 50, s.GetAmount("wood"));
        Assert.Equal(40 - 20 + YardGood("tools") + 20, s.GetAmount("tools"));
        Assert.Equal(20, s.GetAmount("cloth"));
        Assert.Empty(yard.Shipyard.Queue);
        Assert.False(sim.State.Buildings.ContainsKey(yard.Id));
        sim.RunTicks(SimTime.SecondsToTicks(shipDef.BuildTimeSeconds) * 2);
        Assert.Equal(2, sim.State.Ships.Values.Count(sh => sh.OwnerId != 0)); // no player ship appears later
    }
}
