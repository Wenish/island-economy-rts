using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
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
        Assert.True(Sea.RunUntil(sim, () => cart.Activity == MarketCartActivity.Idle, maxTicks), $"cart stuck at {cart.Tile}");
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
        Assert.Empty(cart.Waypoints);

        // Off the road onto open grass.
        Drive(sim, cart, Sites.InlandGrass);
        Assert.Equal(Sites.InlandGrass, cart.Tile);
    }

    /// <summary>Tiles under the remaining path, sampled every 0.2 tiles.</summary>
    private static List<TilePos> PathTiles(MarketCartState cart)
    {
        var tiles = new List<TilePos>();
        for (var i = Math.Max(1, cart.WaypointIndex); i < cart.Waypoints.Count; i++)
        {
            var (a, b) = (cart.Waypoints[i - 1], cart.Waypoints[i]);
            var steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) / 0.2));
            for (var s = 0; s <= steps; s++)
            {
                var t = LandNavigation.TileAt(a.X + (b.X - a.X) * s / steps, a.Y + (b.Y - a.Y) * s / steps);
                if (tiles.Count == 0 || tiles[^1] != t) tiles.Add(t);
            }
        }
        return tiles;
    }

    [Fact]
    public void Move_PrefersRoads_AndRoadsAreFaster()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Drive(sim, cart, new TilePos(55, 34));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 55, 54));
        Assert.All(PathTiles(cart), t => Assert.True(sim.Grid.HasRoad(t), $"{t} is no road"));
        var onRoad = 0;
        Assert.True(Sea.RunUntil(sim, () => { onRoad++; return cart.Activity == MarketCartActivity.Idle; }, 4000));
        // 20 road tiles at 2 tiles/s = 10 s, plus turning around and slowing down before the target.
        Assert.InRange(onRoad, 200, 235);

        // Off the road the same distance takes longer (offRoadSpeedFactor 0.6: about 17 s).
        Drive(sim, cart, Sites.InlandGrass);
        var from = cart.Tile;
        Assert.Equal(1.0 * MarketCartRules.Def(sim).OffRoadSpeedFactor, MarketCartRules.SpeedFactor(sim, cart.X, cart.Y), 6);
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, from.X, from.Y - 1));
        var oneTile = 0;
        Assert.True(Sea.RunUntil(sim, () => { oneTile++; return cart.Activity == MarketCartActivity.Idle; }, 400));
        Assert.True(oneTile * 20 > onRoad, $"one off-road tile {oneTile} ticks, 20 road tiles {onRoad}");
    }

    [Fact]
    public void Move_TurnsSmoothly_AndDrivesStraightLinesOverOpenLand()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Drive(sim, cart, Sites.InlandGrass);
        var maxTurn = MarketCartRules.TurnRateDegreesPerSecond * SimConstants.FixedDeltaSeconds + 1e-9;
        var target = Sites.InlandGrass.Offset(-3, -3);
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, target.X, target.Y));
        // Open grass: start and target only, a straight diagonal without stairs.
        Assert.Equal(2, cart.Waypoints.Count);
        var rotation = cart.Rotation;
        Assert.True(Sea.RunUntil(sim, () =>
        {
            Assert.True(Math.Abs(MarketCartRules.DeltaDegrees(rotation, cart.Rotation)) <= maxTurn, $"{rotation} -> {cart.Rotation}");
            rotation = cart.Rotation;
            return cart.Activity == MarketCartActivity.Idle;
        }, 1000));
        Assert.Equal((target.X + 0.5, target.Y + 0.5), (cart.X, cart.Y));
        Assert.Equal(225, cart.Rotation, 6);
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
    public void Stop_BrakesWithinAShortDistance()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 55, 54));
        sim.RunTicks(45);
        Assert.Equal(MarketCartActivity.Moving, cart.Activity);
        var (x, y) = (cart.X, cart.Y);
        Sea.Ok(sim, 1, new StopMarketCartCommand(cart.Id));
        Assert.True(Sea.RunUntil(sim, () => cart.Activity == MarketCartActivity.Idle, 40));
        Assert.NotEqual(new TilePos(55, 54), cart.Tile);
        Assert.Empty(cart.Waypoints);
        Assert.InRange(Math.Sqrt((cart.X - x) * (cart.X - x) + (cart.Y - y) * (cart.Y - y)), 0, MarketCartRules.StopDistance + 1e-9);
        var stopped = (cart.X, cart.Y);
        sim.RunTicks(10);
        Assert.Equal(stopped, (cart.X, cart.Y));
    }

    [Fact]
    public void Path_BlockedByANewBuilding_IsPlannedAgain()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Drive(sim, cart, new TilePos(50, 34));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 50, 50));
        var tiles = PathTiles(cart);
        var blocked = tiles[tiles.Count / 2];
        Eco.Force(sim, "pioneer_residence", blocked);
        Assert.Contains(PathTiles(cart), t => sim.Grid.BuildingAt(t) != 0);
        sim.Tick();
        Assert.DoesNotContain(PathTiles(cart), t => sim.Grid.BuildingAt(t) != 0);
        Assert.True(Sea.RunUntil(sim, () => cart.Activity == MarketCartActivity.Idle, 4000));
        Assert.Equal((50.5, 50.5), (cart.X, cart.Y));
    }

    [Fact]
    public void Target_WalledOffWhileDriving_StopsTheCart()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Drive(sim, cart, Sites.InlandGrass);
        var target = Sites.InlandGrass.Offset(0, -6);
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, target.X, target.Y));
        sim.Tick();
        Assert.Equal(MarketCartActivity.Moving, cart.Activity);
        var here = cart.Tile;
        // Enclose the cart: no way out any more.
        foreach (var d in TilePos.AllNeighbours)
            if (sim.Grid.BuildingAt(here.Offset(d.X, d.Y)) == 0) Eco.Force(sim, "ornamental_tree", here.Offset(d.X, d.Y));
        sim.Tick();
        Assert.Equal(MarketCartActivity.Idle, cart.Activity);
        Assert.Empty(cart.Waypoints);
        Assert.Equal(here, cart.Tile);
    }

    [Fact]
    public void OldSave_MovingCartWithTilePath_LoadsIdleAtItsPosition()
    {
        var sim = Eco.WithRoads();
        var cart = Request(sim, TradingPost(sim));
        Sea.Ok(sim, 1, new MoveMarketCartCommand(cart.Id, 50, 50));
        sim.RunTicks(20);
        var json = System.Text.Json.Nodes.JsonNode.Parse(SaveGameSerializer.SerializeStateJson(sim.State))!;
        var node = json["marketCarts"]![cart.Id.ToString()]!.AsObject();
        // Format 14 layout: tile path instead of waypoints and rotation.
        node.Remove("waypoints");
        node.Remove("waypointIndex");
        node.Remove("rotation");
        node["tile"] = new System.Text.Json.Nodes.JsonObject { ["x"] = 56, ["y"] = 41 };
        node["target"] = new System.Text.Json.Nodes.JsonObject { ["x"] = 50, ["y"] = 50 };
        node["path"] = System.Text.Json.Nodes.JsonNode.Parse("[{\"x\":56,\"y\":41},{\"x\":56,\"y\":42}]");
        node["pathIndex"] = 0;
        node["progress"] = 0.4;
        using var ms = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            gz.Write(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()));
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(ms.ToArray()));

        var lc = loaded.State.MarketCarts[cart.Id];
        Assert.Equal(MarketCartActivity.Idle, lc.Activity);
        Assert.Empty(lc.Waypoints);
        Assert.Equal((cart.X, cart.Y), (lc.X, lc.Y));
        loaded.RunTicks(20);
        Assert.Equal((cart.X, cart.Y), (lc.X, lc.Y));
        Sea.Ok(loaded, 1, new MoveMarketCartCommand(cart.Id, 50, 50));
        Assert.True(Sea.RunUntil(loaded, () => lc.Activity == MarketCartActivity.Idle, 4000));
        Assert.Equal((50.5, 50.5), (lc.X, lc.Y));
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
        Assert.Equal(cart.Waypoints, lc.Waypoints);
        Assert.Equal(cart.WaypointIndex, lc.WaypointIndex);
        Assert.Equal(cart.Rotation, lc.Rotation);

        sim.RunTicks(600);
        loaded.RunTicks(600);
        Assert.Equal((50.5, 50.5), (cart.X, cart.Y));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}
