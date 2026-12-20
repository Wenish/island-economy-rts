using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-062: player-steered market carts.</summary>
public class MarketCartTests
{
    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static BuildingState TradingPost(GameSimulation sim, int player = 1) =>
        sim.State.Buildings[Sites.Settlement(sim, player).TradingPostBuildingId];

    private static MarketCartState Request(GameSimulation sim, BuildingState home)
    {
        Sea.Ok(sim, home.OwnerId, new RequestMarketCartCommand(home.Id));
        return sim.State.MarketCarts.Values.Single(c => c.HomeBuildingId == home.Id);
    }

    /// <summary>Drives the cart through the command and runs until it stands still.</summary>
    private static void Drive(GameSimulation sim, MarketCartState cart, TilePos target, int maxTicks = 4000)
    {
        Sea.Ok(sim, cart.OwnerId, new MoveMarketCartCommand(cart.Id, target.X, target.Y));
        Assert.True(Sea.RunUntil(sim, () => cart.Activity == MarketCartActivity.Idle, maxTicks), $"cart stuck at {cart.CurrentTile}");
    }

    /// <summary>West_isle with player 1's roads and player 2's settlement on the south coast.</summary>
    private static (GameSimulation Sim, SettlementState Foreign) WithForeignSettlement()
    {
        var sim = Eco.WithRoads();
        var ship2 = Sites.Ship(sim, 2);
        ship2.X = 45.5;
        ship2.Y = 66.5;
        Sea.Ok(sim, 2, new FoundSettlementCommand(ship2.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation));
        var p2 = Sites.Settlement(sim, 2);
        Sites.ToLargeStorage(sim, p2, ship2);
        return (sim, p2);
    }

    [Fact]
    public void Request_CreatesOneCartNextToTheBuilding_ForItsCost()
    {
        var sim = Eco.WithRoads();
        var tp = TradingPost(sim);
        var treasury = sim.State.Players[1].Treasury;
        var cart = Request(sim, tp);

        Assert.Equal(treasury - sim.Content.Balance.MarketCart.Cost.Coins, sim.State.Players[1].Treasury);
        Assert.Equal(1, cart.OwnerId);
        Assert.Equal(tp.SettlementId, cart.SettlementId);
        Assert.Equal(Sites.Settlement(sim).IslandId, cart.IslandId);
        Assert.Equal(2, cart.Cargo.Count);
        Assert.Equal(new TilePos(56, 41), cart.Tile); // the road spur next to the Trading Post
        Assert.Equal((56.5, 41.5), (cart.X, cart.Y));
        Assert.Equal(MarketCartActivity.Idle, cart.Activity);

        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new RequestMarketCartCommand(tp.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new RequestMarketCartCommand(tp.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new RequestMarketCartCommand(999999)).Reason);

        var house = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new RequestMarketCartCommand(house.Id)).Reason);

        Sea.Ok(sim, 1, new PlaceBuildingCommand("marketplace", Eco.Marketplace));
        var market = Sites.LastBuilding(sim);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new RequestMarketCartCommand(market.Id)).Reason);
        Sites.CompleteAll(sim);
        sim.State.Players[1].Treasury = 10;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new RequestMarketCartCommand(market.Id)).Reason);
        sim.State.Players[1].Treasury = 1000;
        Assert.NotEqual(cart.Id, Request(sim, market).Id);
        Assert.Equal(2, sim.State.MarketCarts.Count);
    }

    [Fact]
    public void Move_ReachesTargetOnTheIsland_OverRoadsAndOpenLand()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Drive(sim, cart, new TilePos(55, 54));
        Assert.Equal(new TilePos(55, 54), cart.Tile);
        Assert.Equal((55.5, 54.5), (cart.X, cart.Y));
        Assert.Empty(cart.Path);

        // Off the road onto open grass.
        Drive(sim, cart, Sites.InlandGrass);
        Assert.Equal(Sites.InlandGrass, cart.Tile);
    }

    [Fact]
    public void Move_PrefersRoads_AndRoadsAreFaster()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Drive(sim, cart, new TilePos(55, 34));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 55, 54));
        Assert.All(cart.Path, t => Assert.True(sim.Grid.HasRoad(t), $"{t} is no road"));
        var onRoad = 0;
        Assert.True(Sea.RunUntil(sim, () => { onRoad++; return cart.Activity == MarketCartActivity.Idle; }, 4000));

        // The same distance next to the road (open land) takes longer.
        var sim2 = Eco.WithRoads();
        var cart2 = Request(sim2, TradingPost(sim2));
        var path = MarketCartRules.FindPath(sim2, new TilePos(54, 34), new TilePos(54, 54), MarketCartRules.IslandIndex(sim2, cart2));
        if (path is { Count: 21 } && path.All(t => !sim2.Grid.HasRoad(t)))
        {
            Drive(sim2, cart2, new TilePos(54, 34));
            Sea.Ok(sim2, 1, new MoveMarketCartCommand(cart2.Id, 54, 54));
            var offRoad = 0;
            Assert.True(Sea.RunUntil(sim2, () => { offRoad++; return cart2.Activity == MarketCartActivity.Idle; }, 4000));
            Assert.True(offRoad > onRoad, $"off road {offRoad} ticks, road {onRoad}");
        }
        // 20 road steps at 2 tiles/s = 10 s.
        Assert.InRange(onRoad, 195, 210);
    }

    [Fact]
    public void Move_RejectsWaterOtherIslandsAndForeignOwners()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        Assert.Equal(CommandRejectReason.InvalidTarget, Move(1, 64, 42));   // open sea (ship spawn)
        Assert.Equal(CommandRejectReason.InvalidTarget, Move(1, 110, 38));  // sugar_isle
        Assert.Equal(CommandRejectReason.InvalidTarget, Move(1, -1, 5));
        Assert.Equal(CommandRejectReason.NotOwner, Move(2, 55, 50));
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new StopMarketCartCommand(cart.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new DismissMarketCartCommand(cart.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new MarketCartLoadCommand(cart.Id, "wood", 1)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new MoveMarketCartCommand(999999, 55, 50)).Reason);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));

        CommandRejectReason Move(int player, int x, int y) => sim.ExecuteNow(player, new MoveMarketCartCommand(cart.Id, x, y)).Reason;
    }

    [Fact]
    public void Move_OntoABuilding_SnapsNextToIt()
    {
        var sim = Eco.WithRoads();
        var tp = TradingPost(sim);
        var cart = Request(sim, tp);
        Drive(sim, cart, new TilePos(55, 54));
        Drive(sim, cart, tp.Origin);
        Assert.False(sim.Grid.BuildingAt(cart.Tile) != 0);
        Assert.True(MarketCartRules.InRange(sim, cart, tp, sim.Content.GetBuilding(tp.DefId)));
    }

    [Fact]
    public void Stop_HaltsAfterTheCurrentStep()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 55, 54));
        sim.RunTicks(45);
        Assert.Equal(MarketCartActivity.Moving, cart.Activity);
        Sea.Ok(sim, 1, new StopMarketCartCommand(cart.Id));
        Assert.True(Sea.RunUntil(sim, () => cart.Activity == MarketCartActivity.Idle, 40));
        Assert.NotEqual(new TilePos(55, 54), cart.Tile);
        Assert.Equal((cart.Tile.X + 0.5, cart.Tile.Y + 0.5), (cart.X, cart.Y));
    }

    [Fact]
    public void Path_BlockedByANewBuilding_IsPlannedAgain()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Drive(sim, cart, new TilePos(50, 34));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 50, 50));
        var blocked = cart.Path[cart.Path.Count / 2];
        Eco.Force(sim, "pioneer_residence", blocked);
        Assert.True(Sea.RunUntil(sim, () => cart.Activity == MarketCartActivity.Idle, 4000));
        Assert.Equal(new TilePos(50, 50), cart.Tile);
    }

    [Fact]
    public void LoadAndUnload_AtOwnWarehouse_MoveGoods()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        var cart = Request(sim, TradingPost(sim));
        var wood = s.GetAmount("wood");
        Sea.Ok(sim, 1, new MarketCartLoadCommand(cart.Id, "wood", 10));
        Sea.Ok(sim, 1, new MarketCartLoadCommand(cart.Id, "tools", 4));
        Assert.Equal(wood - 10, s.GetAmount("wood"));
        Assert.Equal(10, cart.CargoAmount("wood"));
        Assert.Equal(CommandRejectReason.CargoFull, sim.ExecuteNow(1, new MarketCartLoadCommand(cart.Id, "food", 1)).Reason);
        Assert.Equal(CommandRejectReason.CargoFull, sim.ExecuteNow(1, new MarketCartLoadCommand(cart.Id, "tools", 7)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new MarketCartLoadCommand(cart.Id, "coins", 1)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new MarketCartLoadCommand(cart.Id, "tools", 0)).Reason);
        Assert.Equal(CommandRejectReason.CargoEmpty, sim.ExecuteNow(1, new MarketCartUnloadCommand(cart.Id, "wood", 11)).Reason);
        Assert.Equal(CommandRejectReason.NotDocked, sim.ExecuteNow(1, new MarketCartBuyCommand(cart.Id, "wood", 1)).Reason);

        Drive(sim, cart, new TilePos(55, 54));
        Assert.Equal(CommandRejectReason.NotDocked, sim.ExecuteNow(1, new MarketCartUnloadCommand(cart.Id, "wood", 1)).Reason);
        Assert.Equal(CommandRejectReason.OutOfRange, sim.ExecuteNow(1, new DismissMarketCartCommand(cart.Id)).Reason);

        Drive(sim, cart, new TilePos(56, 41));
        Sea.Ok(sim, 1, new MarketCartUnloadCommand(cart.Id, "wood", 6));
        Assert.Equal(wood - 4, s.GetAmount("wood"));
        Assert.Equal(4, cart.CargoAmount("wood"));
        s.ReservedIn["tools"] = s.Capacity - s.GetAmount("tools") - 1;
        Assert.Equal(CommandRejectReason.StorageFull, sim.ExecuteNow(1, new MarketCartUnloadCommand(cart.Id, "tools", 2)).Reason);
        s.ReservedIn.Remove("tools");

        // Dismissing next to home returns the cargo.
        var tools = s.GetAmount("tools");
        Sea.Ok(sim, 1, new DismissMarketCartCommand(cart.Id));
        Assert.Empty(sim.State.MarketCarts);
        Assert.Equal(wood, s.GetAmount("wood"));
        Assert.Equal(tools + 4, s.GetAmount("tools"));
    }

    [Fact]
    public void BuyAndSell_AtForeignSettlement_UseItsOffers()
    {
        var (sim, foreign) = WithForeignSettlement();
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.TradeAgreement, 1);
        var cart = Request(sim, TradingPost(sim));
        Sea.Ok(sim, 1, new MarketCartLoadCommand(cart.Id, "tools", 10));
        foreign.Inventory["wood"] = 50;
        foreign.Inventory["tools"] = 0;
        Sea.Ok(sim, 2, new SetTradeOfferCommand(foreign.Id, "wood", TradeOfferMode.Sell, 45, 9));
        // Below the Free Trader's purchase price (12), so only the cart serves this offer.
        Sea.Ok(sim, 2, new SetTradeOfferCommand(foreign.Id, "tools", TradeOfferMode.Buy, 8, 11));

        Drive(sim, cart, sim.State.Buildings[foreign.TradingPostBuildingId].Origin, 8000);
        Assert.Same(foreign, MarketCartRules.NearbySettlement(sim, cart, own: false));
        Assert.Equal(CommandRejectReason.NotDocked, sim.ExecuteNow(1, new MarketCartLoadCommand(cart.Id, "wood", 1)).Reason);

        var (p1, p2) = (sim.State.Players[1], sim.State.Players[2]);
        var (c1, c2) = (p1.Treasury, p2.Treasury);
        sim.DrainEvents();
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new MarketCartBuyCommand(cart.Id, "wood", 6)).Reason);
        Sea.Ok(sim, 1, new MarketCartBuyCommand(cart.Id, "wood", 5));
        Assert.Equal(5, cart.CargoAmount("wood"));
        Assert.Equal(45, foreign.GetAmount("wood"));
        Assert.Equal(c1 - 45, p1.Treasury);
        Assert.Equal(c2 + 45, p2.Treasury);

        Assert.Equal(CommandRejectReason.NotAuthorized, sim.ExecuteNow(1, new MarketCartSellCommand(cart.Id, "wood", 1)).Reason);
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new MarketCartSellCommand(cart.Id, "tools", 9)).Reason);
        Sea.Ok(sim, 1, new MarketCartSellCommand(cart.Id, "tools", 8));
        Assert.Equal(2, cart.CargoAmount("tools"));
        Assert.Equal(8, foreign.GetAmount("tools"));
        Assert.Equal(c1 - 45 + 88, p1.Treasury);
        Assert.Equal(c2 + 45 - 88, p2.Treasury);
        var events = sim.DrainEvents();
        Assert.Contains(events, e => e.Type == SimEventType.TradeExecuted && e.PlayerId == 1 && e.EntityId == cart.Id && e.Value == -5);
        Assert.Contains(events, e => e.Type == SimEventType.SettlementTradeExecuted && e.PlayerId == 2 && e.Value == -8);

        p1.Treasury = 5;
        foreign.Inventory["wood"] = 60;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new MarketCartBuyCommand(cart.Id, "wood", 1)).Reason);
    }

    [Fact]
    public void HomeDemolished_RemovesCartWithItsCargo()
    {
        var sim = Eco.WithRoads();
        var market = Eco.Force(sim, "marketplace", Eco.Marketplace);
        var cart = Request(sim, market);
        Sea.Ok(sim, 1, new MarketCartLoadCommand(cart.Id, "wood", 5));
        sim.DrainEvents();
        Sea.Ok(sim, 1, new DemolishBuildingCommand(market.Id));
        sim.Tick();
        Assert.Empty(sim.State.MarketCarts);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.MarketCartLost && e.EntityId == cart.Id && e.PlayerId == 1);
    }

    [Fact]
    public void Commands_RoundTripAsJson()
    {
        IGameCommand[] cmds =
        [
            new RequestMarketCartCommand(3), new MoveMarketCartCommand(4, 10, 11), new StopMarketCartCommand(4),
            new DismissMarketCartCommand(4), new MarketCartLoadCommand(4, "wood", 5), new MarketCartUnloadCommand(4, "wood", 5),
            new MarketCartBuyCommand(4, "tools", 2), new MarketCartSellCommand(4, "tools", 2),
        ];
        foreach (var cmd in cmds) Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
    }

    [Fact]
    public void MovingCart_SurvivesSave_AndContinuesIdentically()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Sea.Ok(sim, 1, new MarketCartLoadCommand(cart.Id, "wood", 7));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 50, 50));
        sim.RunTicks(37);
        var loaded = Reload(sim);
        var lc = loaded.State.MarketCarts[cart.Id];
        Assert.Equal(MarketCartActivity.Moving, lc.Activity);
        Assert.Equal(7, lc.CargoAmount("wood"));
        Assert.Equal(cart.Path, lc.Path);

        sim.RunTicks(600);
        loaded.RunTicks(600);
        Assert.Equal(new TilePos(50, 50), cart.Tile);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}
