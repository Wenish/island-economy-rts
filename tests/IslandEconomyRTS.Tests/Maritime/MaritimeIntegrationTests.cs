using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>Scope integration tests 5 (two islands + manual transport) and 6 (trade route over multiple cycles
/// incl. shortage and full storage).</summary>
public class MaritimeIntegrationTests
{
    [Fact]
    public void Integration5_TwoSettlements_ManualTransportBetweenIslands()
    {
        var sim = Sites.NewSim();
        var (a, b, ship) = Sea.TwoSettlements(sim);
        Assert.NotEqual(a.IslandId, b.IslandId);
        Assert.Equal("sugar_isle", b.IslandId);
        // Founding B used the carried goods; the rest went into B's inventory.
        Assert.Equal(14, b.GetAmount("wood"));
        Assert.Equal(2, b.GetAmount("tools"));
        Assert.Equal(0, MaritimeCargo(ship));

        var foodTotal = Sea.TotalGood(sim, "food");
        var foodA = a.GetAmount("food");
        Sea.Dock(sim, 1, ship, a.Id);
        Sea.Ok(sim, 1, new LoadCargoCommand(ship.Id, "food", 15));
        Assert.Equal(foodTotal, Sea.TotalGood(sim, "food"));
        Sea.Dock(sim, 1, ship, b.Id);
        // Can't unload at the wrong place: B's inventory only changes by unloading here.
        Sea.Ok(sim, 1, new UnloadCargoCommand(ship.Id, "food", 15));
        Assert.Equal(foodA - 15, a.GetAmount("food"));
        Assert.Equal(15, b.GetAmount("food"));
        Assert.Equal(foodTotal, Sea.TotalGood(sim, "food"));
        Assert.Equal(0, ship.CargoAmount("food"));
    }

    private static int MaritimeCargo(ShipState ship) => ship.Cargo.Sum(c => c.Amount);

    private static (GameSimulation Sim, SettlementState A, SettlementState B, ShipState Ship, TradeRouteState Route) RouteSetup(ulong seed = 42)
    {
        var sim = Sites.NewSim(seed);
        var (a, b, ship) = Sea.TwoSettlements(sim);
        Sites.SetTradingPostTier(sim, b, sim.Content.Balance.TradingPostTiers.Count); // capacity 100 like A
        a.Inventory["wood"] = 100;
        b.Inventory["wood"] = 30;
        Sea.Ok(sim, 1, new CreateTradeRouteCommand("Wood run", [
            new RouteStopSpec(RouteStopKind.Settlement, a.Id, [new CargoInstructionSpec("wood", CargoAction.Load, Amount: 40, MinSourceStock: 20)]),
            new RouteStopSpec(RouteStopKind.Settlement, b.Id, [new CargoInstructionSpec("wood", CargoAction.Unload, MaxDestinationStock: 90)]),
        ]));
        var route = sim.State.TradeRoutes.Values.Single();
        Sea.Ok(sim, 1, new AssignShipToRouteCommand(route.Id, ship.Id));
        return (sim, a, b, ship, route);
    }

    [Fact]
    public void Integration6_TradeRoute_MultipleCycles_ShortageAndFullStorage_NeverStalls()
    {
        var (sim, a, b, ship, route) = RouteSetup();
        var total = Sea.TotalGood(sim, "wood");
        var arrivals = 0;
        var sawMissing = false;
        var sawFull = false;
        for (var t = 0; t < 20 * 60 * 8; t++)
        {
            sim.Tick();
            foreach (var e in sim.DrainEvents())
            {
                if (e.Type == SimEventType.ShipArrived && e.EntityId == ship.Id) arrivals++;
                if (e.Type == SimEventType.RouteWarning && e.EntityId == route.Id)
                {
                    sawMissing |= e.Message == nameof(RouteWarning.MissingGoods);
                    sawFull |= e.Message == nameof(RouteWarning.DestinationFull);
                }
            }
            Assert.Equal(total, Sea.TotalGood(sim, "wood"));
            Assert.InRange(a.GetAmount("wood"), 20, 100); // min source stock respected
            Assert.InRange(b.GetAmount("wood"), 0, 90);   // max destination stock respected
        }

        // Cycle 1: A 100→60, B 30→70. Cycle 2: A 60→20, B 70→90 (20 stay on board: destination full).
        // Cycle 3+: A at its minimum (missing goods), B full — the ship keeps sailing anyway.
        Assert.Equal(20, a.GetAmount("wood"));
        Assert.Equal(90, b.GetAmount("wood"));
        Assert.Equal(20, ship.CargoAmount("wood"));
        Assert.True(sawMissing, "missing goods warning expected");
        Assert.True(sawFull, "destination full warning expected");
        Assert.True(arrivals >= 6, $"route stalled after {arrivals} arrivals");

        // The route recovers once goods are available again.
        b.Inventory["wood"] = 0;
        a.Inventory["wood"] = 80;
        total = Sea.TotalGood(sim, "wood");
        Assert.True(Sea.RunUntil(sim, () => b.GetAmount("wood") >= 60, 20 * 60 * 4));
        Assert.Equal(total, Sea.TotalGood(sim, "wood"));
    }

    [Fact]
    public void TradeRoute_SaveLoadMidRoute_ContinuesIdentically()
    {
        var (direct, _, _, _, _) = RouteSetup(9);
        var (other, _, _, _, _) = RouteSetup(9);
        direct.RunTicks(700);
        other.RunTicks(700);
        var bytes = SaveGameSerializer.SerializeState(other.State);
        var reloaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(bytes));
        direct.RunTicks(1500);
        reloaded.RunTicks(1500);
        Assert.Equal(
            Convert.ToBase64String(SaveGameSerializer.SerializeStateJson(direct.State)),
            Convert.ToBase64String(SaveGameSerializer.SerializeStateJson(reloaded.State)));
    }

    [Fact]
    public void MaritimeCommands_RoundTripThroughSerializer()
    {
        IGameCommand[] cmds =
        [
            new MoveShipCommand([1, 2], 10.5, 20.5, 0, true),
            new QueueShipCommand([3], 1, 2, 7),
            new StopShipCommand([4]),
            new LoadCargoCommand(1, "wood", 5),
            new UnloadCargoCommand(1, "wood", 5),
            new BuyGoodsCommand(1, "tools", 3),
            new SellGoodsCommand(1, "wood", 3),
            new BuildShipCommand(5, "small_trading_ship"),
            new CancelShipBuildCommand(5, 9),
            new CreateTradeRouteCommand("r", [new RouteStopSpec(RouteStopKind.Settlement, 3, [new CargoInstructionSpec("wood", CargoAction.Load, 10, 5, 0)])]),
            new UpdateTradeRouteCommand(1, null, []),
            new DeleteTradeRouteCommand(1),
            new AssignShipToRouteCommand(1, 2, 1),
            new UnassignShipFromRouteCommand(2),
            new PauseTradeRouteCommand(1),
            new ResumeTradeRouteCommand(1),
        ];
        foreach (var c in cmds)
        {
            var json = CommandSerializer.Serialize(c);
            var back = CommandSerializer.Deserialize(json);
            Assert.Equal(c.GetType(), back.GetType());
            Assert.Equal(json, CommandSerializer.Serialize(back));
        }
    }
}
