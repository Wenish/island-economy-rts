using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Natives;

/// <summary>DD-083 automatic routes (WP-6): market cart routes between an own Kontor and a native village, village stops
/// on ship routes, validation, warnings, manual suspension and save continuation.</summary>
public class NativeRouteTests
{
    private const string MidMap = "proc_isles_g6_rand_ns_2_5_a_tl";
    private const int Player = 1;

    private sealed record Setup(GameSimulation Sim, NativeTribeState Tribe, SettlementState Kontor, MarketCartState Cart);

    private static GameSimulation NewSim()
    {
        var config = MatchConfigs.QuickPlay("Tester", 42).Calm();
        config.NativeMode = NativeMode.Normal;
        config.MapId = MidMap;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static GameSimulation Copy(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    /// <summary>Player 1 founds a Kontor on the island of the (coastal) tribe as close to the chief hut as allowed,
    /// raises it to the top tier and requests its market cart.</summary>
    private static Setup KontorOnVillageIsland()
    {
        var skip = new HashSet<TilePos>();
        for (var attempt = 0; attempt < 10; attempt++)
            if (TryKontorOnVillageIsland(skip) is { } setup) return setup;
        throw new InvalidOperationException("no founding site with room for a market cart on the village island");
    }

    /// <summary>One founding attempt; a site without room for the cart is added to <paramref name="skip"/> (null).</summary>
    private static Setup? TryKontorOnVillageIsland(HashSet<TilePos> skip)
    {
        var sim = NewSim();
        var tribe = sim.State.NativeTribes.First(t => t.Coastal);
        var hut = sim.State.Buildings[tribe.ChiefHutBuildingId];
        var island = sim.Map.GetIslandIndex(tribe.IslandId);
        var ship = Sites.Ship(sim, Player);
        var nav = WaterNavigation.For(sim);
        var water = new List<(double Dist, TilePos Tile)>();
        for (var dy = -40; dy <= 40; dy++)
        for (var dx = -40; dx <= 40; dx++)
        {
            var t = hut.Origin.Offset(dx, dy);
            if (!sim.Map.InBounds(t) || !nav.IsNavigable(t)) continue;
            var nearIsland = false;
            foreach (var d in TilePos.AllNeighbours)
            {
                var n = t.Offset(d.X, d.Y);
                if (sim.Map.InBounds(n) && sim.Map.GetIslandIndex(n) == island) nearIsland = true;
            }
            if (nearIsland) water.Add((dx * dx + dy * dy, t));
        }
        water.Sort((a, b) => a.Dist != b.Dist ? a.Dist.CompareTo(b.Dist) : (a.Tile.Y, a.Tile.X).CompareTo((b.Tile.Y, b.Tile.X)));
        var preview = new PlacementPreview();
        foreach (var (_, w) in water)
        {
            ship.X = w.X + 0.5;
            ship.Y = w.Y + 0.5;
            for (var oy = -3; oy <= 3; oy++)
            for (var ox = -3; ox <= 3; ox++)
            {
                var origin = w.Offset(ox, oy);
                if (skip.Contains(origin) || PlacementCheck.FoundingRotation(sim, Player, ship.Id, origin, preview) is not (var rotation and >= 0)) continue;
                Sea.Ok(sim, Player, new FoundSettlementCommand(ship.Id, origin, rotation));
                var kontor = sim.State.Settlements.Values.Single(s => s.OwnerId == Player && s.IslandId == tribe.IslandId);
                Sites.SetTradingPostTier(sim, kontor, sim.Content.Balance.TradingPostTiers.Count);
                Sites.CompleteAll(sim);
                if (!sim.Validate(Player, new RequestMarketCartCommand(kontor.TradingPostBuildingId)).Success)
                {
                    skip.Add(origin);
                    return null;
                }
                Sea.Ok(sim, Player, new RequestMarketCartCommand(kontor.TradingPostBuildingId));
                var cart = sim.State.MarketCarts.Values.Single(c => c.HomeBuildingId == kontor.TradingPostBuildingId);
                return new Setup(sim, tribe, kontor, cart);
            }
        }
        throw new InvalidOperationException("no founding site on the village island");
    }

    private static SettlementState Village(GameSimulation sim, NativeTribeState tribe) => NativeVillageRules.Village(sim.State, tribe)!;

    /// <summary>Kontor: unload the tribe's good, load cloth and alcohol. Village: deliver both, pick up the tribe's good.</summary>
    private static RouteStopSpec[] BarterStops(Setup s, int amount = 5) =>
    [
        new(RouteStopKind.Settlement, s.Kontor.Id,
        [
            new CargoInstructionSpec(s.Tribe.OfferResource, CargoAction.Unload),
            new CargoInstructionSpec("cloth", CargoAction.Load, amount),
            new CargoInstructionSpec("alcohol", CargoAction.Load, amount),
        ]),
        new(RouteStopKind.NativeVillage, s.Tribe.Id,
        [
            new CargoInstructionSpec("cloth", CargoAction.Unload),
            new CargoInstructionSpec("alcohol", CargoAction.Unload),
            new CargoInstructionSpec(s.Tribe.OfferResource, CargoAction.Load),
        ]),
    ];

    private static TradeRouteState CreateCartRoute(Setup s, RouteStopSpec[] stops)
    {
        Sea.Ok(s.Sim, Player, new CreateTradeRouteCommand("Barter", stops, TradeVehicle.MarketCart));
        var route = s.Sim.State.TradeRoutes.Values.Last();
        Assert.Equal(TradeVehicle.MarketCart, route.Vehicle);
        return route;
    }

    private static void Stock(Setup s, int goods = 60, int offer = 40)
    {
        ConstructionRules.AddToInventory(s.Kontor, "cloth", goods);
        ConstructionRules.AddToInventory(s.Kontor, "alcohol", goods);
        ConstructionRules.AddToInventory(Village(s.Sim, s.Tribe), s.Tribe.OfferResource, offer);
    }

    /// <summary>Runs until the cart completed <paramref name="rounds"/> visits of the village stop (index 1 → 0).</summary>
    private static int RunRounds(GameSimulation sim, MarketCartState cart, int rounds, int maxTicks)
    {
        var done = 0;
        var last = cart.RouteStopIndex;
        for (var i = 0; i < maxTicks && done < rounds; i++)
        {
            sim.Tick();
            if (last == 1 && cart.RouteStopIndex == 0) done++;
            last = cart.RouteStopIndex;
        }
        return done;
    }

    [Fact]
    public void CartRoute_KontorToVillage_RunsSeveralRoundsWithoutIntervention()
    {
        var s = KontorOnVillageIsland();
        Stock(s);
        var route = CreateCartRoute(s, BarterStops(s));
        Sea.Ok(s.Sim, Player, new AssignMarketCartToRouteCommand(route.Id, s.Cart.Id));
        var offerBefore = s.Kontor.GetAmount(s.Tribe.OfferResource);

        Assert.Equal(3, RunRounds(s.Sim, s.Cart, 3, 40_000));
        var relation = s.Tribe.FindRelation(Player)!;
        Assert.True(relation.DeliveredTons >= 10, $"delivered {relation.DeliveredTons}");
        Assert.True(relation.PickedUpTons >= 10, $"picked up {relation.PickedUpTons}");
        Assert.True(s.Kontor.GetAmount(s.Tribe.OfferResource) >= offerBefore + 10, "the tribe's good arrives at the Kontor");
        Assert.True(relation.Discovered);
        Assert.DoesNotContain(RouteWarning.Unreachable, route.Warnings);
        Assert.DoesNotContain(RouteWarning.StopDemolished, route.Warnings);
        Assert.DoesNotContain(RouteWarning.NoShips, route.Warnings);
    }

    [Fact]
    public void CartRoute_IsRejected_ForStopsOnOtherIslands_AndWrongStopsOrGoods()
    {
        var s = KontorOnVillageIsland();
        var sim = s.Sim;
        var stops = BarterStops(s);

        var trader = Sea.TraderId(sim);
        RouteStopSpec[] traderStops = [stops[0], new(RouteStopKind.Trader, trader, [])];
        Assert.Equal(CommandRejectReason.InvalidTarget,
            sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, traderStops, TradeVehicle.MarketCart)).Reason);
        // A village on another island than the Kontor (the tribe's island id is changed for the check only).
        var villageIsland = s.Tribe.IslandId;
        var otherIsland = sim.Map.Islands.First(i => i.Id != villageIsland).Id;
        s.Tribe.IslandId = otherIsland;
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, stops, TradeVehicle.MarketCart)).Reason);
        Assert.True(sim.Validate(Player, new CreateTradeRouteCommand(null, stops)).Success, "ship routes may span islands");
        s.Tribe.IslandId = villageIsland;
        RouteStopSpec[] wrongLoad = [stops[0], new(RouteStopKind.NativeVillage, s.Tribe.Id, [new CargoInstructionSpec("wood", CargoAction.Load)])];
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, wrongLoad, TradeVehicle.MarketCart)).Reason);
        RouteStopSpec[] wrongUnload = [stops[0], new(RouteStopKind.NativeVillage, s.Tribe.Id, [new CargoInstructionSpec("wood", CargoAction.Unload)])];
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, wrongUnload, TradeVehicle.MarketCart)).Reason);
        RouteStopSpec[] unknownTribe = [stops[0], new(RouteStopKind.NativeVillage, -41, [])];
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, unknownTribe, TradeVehicle.MarketCart)).Reason);
        // The village is no Settlement/ForeignSettlement stop.
        RouteStopSpec[] asSettlement = [stops[0], new(RouteStopKind.ForeignSettlement, s.Tribe.SettlementId, [])];
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, asSettlement, TradeVehicle.MarketCart)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, asSettlement)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(2, new CreateTradeRouteCommand(null, stops, TradeVehicle.MarketCart)).Reason);

        var cartRoute = CreateCartRoute(s, stops);
        Sea.Ok(sim, Player, new CreateTradeRouteCommand("Ships", stops));
        var shipRoute = sim.State.TradeRoutes.Values.Last();
        Assert.Equal(TradeVehicle.Ship, shipRoute.Vehicle);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new AssignMarketCartToRouteCommand(shipRoute.Id, s.Cart.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new AssignShipToRouteCommand(cartRoute.Id, Sites.Ship(sim, Player).Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new AssignMarketCartToRouteCommand(cartRoute.Id, s.Cart.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(Player, new AssignMarketCartToRouteCommand(cartRoute.Id, s.Cart.Id, 5)).Reason);

        var island = s.Cart.IslandId;
        s.Cart.IslandId = "elsewhere";
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new AssignMarketCartToRouteCommand(cartRoute.Id, s.Cart.Id)).Reason);
        s.Cart.IslandId = island;
        Sea.Ok(sim, Player, new AssignMarketCartToRouteCommand(cartRoute.Id, s.Cart.Id));
        Assert.Equal(cartRoute.Id, s.Cart.TradeRouteId);
        Assert.Equal([s.Cart.Id], cartRoute.CartIds);
        // Updating the stops onto another island than the assigned cart is rejected.
        s.Tribe.IslandId = otherIsland;
        RouteStopSpec[] villageOnly = [stops[1], stops[1]];
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new UpdateTradeRouteCommand(cartRoute.Id, null, villageOnly)).Reason);
        s.Tribe.IslandId = villageIsland;
        Sea.Ok(sim, Player, new UpdateTradeRouteCommand(cartRoute.Id, null, villageOnly));
        Sea.Ok(sim, Player, new UnassignMarketCartFromRouteCommand(s.Cart.Id));
        Assert.Equal(0, s.Cart.TradeRouteId);
        Assert.Empty(cartRoute.CartIds);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(Player, new UnassignMarketCartFromRouteCommand(s.Cart.Id)).Reason);
    }

    [Fact]
    public void CartRoute_WarnsNoBarter_WhenAtWar_OrWithoutDemand()
    {
        var s = KontorOnVillageIsland();
        var sim = s.Sim;
        Stock(s);
        var route = CreateCartRoute(s, BarterStops(s));
        Sea.Ok(sim, Player, new AssignMarketCartToRouteCommand(route.Id, s.Cart.Id));
        s.Tribe.Relation(Player).AtWar = true;
        sim.DrainEvents();
        Assert.Equal(1, RunRounds(sim, s.Cart, 1, 20_000));
        Assert.Contains(RouteWarning.NoBarter, route.Stops[1].Warnings);
        Assert.Contains(RouteWarning.NoBarter, route.Warnings);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.RouteWarning && e.Value == (int)RouteWarning.NoBarter);
        Assert.Equal(0, s.Tribe.FindRelation(Player)!.DeliveredTons);
        Assert.True(s.Cart.CargoAmount("cloth") > 0, "nothing was delivered");

        // Peace, but the village needs nothing and offers nothing: still NoBarter, nothing moves.
        s.Tribe.Relation(Player).AtWar = false;
        var village = Village(sim, s.Tribe);
        ConstructionRules.AddToInventory(village, "cloth", 200);
        ConstructionRules.AddToInventory(village, "alcohol", 200);
        Assert.Equal(0, NativeVillageRules.Demand(sim, s.Tribe, "cloth"));
        Assert.Equal(1, RunRounds(sim, s.Cart, 1, 20_000));
        Assert.Contains(RouteWarning.NoBarter, route.Stops[1].Warnings);
        Assert.Equal(0, s.Tribe.FindRelation(Player)!.DeliveredTons);
    }

    [Fact]
    public void ManualMove_SuspendsTheCartRoute_UntilResumed()
    {
        var s = KontorOnVillageIsland();
        var sim = s.Sim;
        Stock(s);
        var route = CreateCartRoute(s, BarterStops(s));
        Sea.Ok(sim, Player, new AssignMarketCartToRouteCommand(route.Id, s.Cart.Id));
        Assert.True(Sea.RunUntil(sim, () => s.Cart.RouteStopIndex == 1 && s.Cart.Activity == MarketCartActivity.Moving, 2000));
        Sea.Ok(sim, Player, new StopMarketCartCommand(s.Cart.Id));
        Assert.True(s.Cart.RouteSuspendedByManualOrder);
        sim.RunTicks(400);
        Assert.Equal(MarketCartActivity.Idle, s.Cart.Activity);
        Assert.Equal(1, s.Cart.RouteStopIndex);

        Sea.Ok(sim, Player, new ResumeTradeRouteCommand(route.Id));
        Assert.False(s.Cart.RouteSuspendedByManualOrder);
        Assert.Equal(1, RunRounds(sim, s.Cart, 1, 20_000));
        Assert.True(s.Tribe.FindRelation(Player)!.DeliveredTons > 0);
    }

    [Fact]
    public void ShipRoute_BartersAtACoastalVillageStop()
    {
        var s = KontorOnVillageIsland();
        var sim = s.Sim;
        Stock(s);
        Sea.Ok(sim, Player, new CreateTradeRouteCommand("Barter ships", BarterStops(s, 10)));
        var route = sim.State.TradeRoutes.Values.Last();
        var ship = Sites.Ship(sim, Player);
        foreach (var slot in ship.Cargo) { slot.Resource = null; slot.Amount = 0; }
        Sea.Ok(sim, Player, new AssignShipToRouteCommand(route.Id, ship.Id));
        var relation = () => s.Tribe.FindRelation(Player);
        Assert.True(Sea.RunUntil(sim, () => (relation()?.PickedUpTons ?? 0) > 0 && ship.RouteStopIndex == 0 && ship.CargoAmount(s.Tribe.OfferResource) == 0,
            30_000), $"ship at {ship.X:F1},{ship.Y:F1} stop {ship.RouteStopIndex} {ship.Activity} docked {ship.DockedAtId} orders {ship.Orders.Count}, "
            + $"warnings {string.Join(",", route.Warnings)}, delivered {relation()?.DeliveredTons}, picked {relation()?.PickedUpTons}, "
            + $"credit {relation()?.Credit}, offer {NativeTradeRules.Offer(sim, s.Tribe)}, cargo {string.Join(",", ship.Cargo.Select(c => $"{c.Resource}:{c.Amount}"))}");
        Assert.True(relation()!.DeliveredTons > 0);

        s.Tribe.Coastal = false;
        sim.Tick();
        Assert.Contains(RouteWarning.StopDemolished, route.Stops[1].Warnings);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(Player, new CreateTradeRouteCommand(null, BarterStops(s))).Reason);
        Sea.Ok(sim, Player, new CreateTradeRouteCommand(null, BarterStops(s), TradeVehicle.MarketCart));
    }

    [Fact]
    public void CartRoute_SurvivesSave_AndContinuesIdentically()
    {
        var s = KontorOnVillageIsland();
        Stock(s);
        var route = CreateCartRoute(s, BarterStops(s));
        Sea.Ok(s.Sim, Player, new AssignMarketCartToRouteCommand(route.Id, s.Cart.Id));
        Assert.True(Sea.RunUntil(s.Sim, () => s.Cart.RouteStopIndex == 1 && s.Cart.Activity == MarketCartActivity.Moving, 2000));
        s.Sim.RunTicks(30);
        var loaded = Copy(s.Sim);
        var loadedRoute = loaded.State.TradeRoutes[route.Id];
        Assert.Equal(TradeVehicle.MarketCart, loadedRoute.Vehicle);
        Assert.Equal(route.CartIds, loadedRoute.CartIds);
        Assert.Equal(route.Id, loaded.State.MarketCarts[s.Cart.Id].TradeRouteId);
        Assert.Equal(1, loaded.State.MarketCarts[s.Cart.Id].RouteStopIndex);

        s.Sim.RunTicks(3000);
        loaded.RunTicks(3000);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(s.Sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void RouteCommands_RoundTripAsJson()
    {
        IGameCommand[] cmds =
        [
            new AssignMarketCartToRouteCommand(3, 4, 1),
            new UnassignMarketCartFromRouteCommand(4),
        ];
        foreach (var cmd in cmds) Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
        var create = new CreateTradeRouteCommand("R", [new RouteStopSpec(RouteStopKind.NativeVillage, -10, [])], TradeVehicle.MarketCart);
        var back = Assert.IsType<CreateTradeRouteCommand>(CommandSerializer.Deserialize(CommandSerializer.Serialize(create)));
        Assert.Equal(TradeVehicle.MarketCart, back.Vehicle);
        Assert.Equal(RouteStopKind.NativeVillage, back.Stops[0].Kind);
        Assert.Equal(-10, back.Stops[0].TargetId);
    }
}
