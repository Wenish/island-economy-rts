using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Natives;

/// <summary>DD-083 barter (WP-5): delivery for credit, pickup from credit and real stock, friendship rate, range for
/// ships and market carts, per-tribe war, discovery, save continuation.</summary>
public class NativeTradeTests
{
    private const string MidMap = "proc_isles_g5_rand_ns_2_5_a_tl";
    private const string BigMap = "proc_isles_g5_rand_ns_10_1_80_lh";
    private const int Player = 1;

    private static GameSimulation NewSim(string mapId = MidMap)
    {
        var config = MatchConfigs.QuickPlay("Tester", 42).Calm();
        config.NativeMode = NativeMode.Normal;
        config.MapId = mapId;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static GameSimulation Copy(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static NativeTribeState CoastalTribe(GameSimulation sim) => sim.State.NativeTribes.First(t => t.Coastal);

    private static SettlementState Village(GameSimulation sim, NativeTribeState tribe) => NativeVillageRules.Village(sim.State, tribe)!;

    private static BuildingState ChiefHut(GameSimulation sim, NativeTribeState tribe) => sim.State.Buildings[tribe.ChiefHutBuildingId];

    /// <summary>A small trading ship of player 1 on the navigable tile nearest to the chief hut.</summary>
    private static ShipState ShipAtVillage(GameSimulation sim, NativeTribeState tribe)
    {
        var hut = ChiefHut(sim, tribe);
        var nav = WaterNavigation.For(sim);
        TilePos? best = null;
        var bestDist = double.MaxValue;
        for (var dy = -8; dy <= 10; dy++)
        for (var dx = -8; dx <= 10; dx++)
        {
            var t = hut.Origin.Offset(dx, dy);
            if (!sim.Map.InBounds(t) || !nav.IsNavigable(t)) continue;
            var d = NativeTradeRules.DistanceToFootprint(sim, t.X + 0.5, t.Y + 0.5, hut);
            if (d < bestDist) { bestDist = d; best = t; }
        }
        Assert.NotNull(best);
        return Sea.Spawn(sim, Player, best!.Value.X + 0.5, best.Value.Y + 0.5);
    }

    /// <summary>A market cart of player 1 right next to the chief hut (state set up directly; tests do not tick it).</summary>
    private static MarketCartState CartAtVillage(GameSimulation sim, NativeTribeState tribe)
    {
        var hut = ChiefHut(sim, tribe);
        var cart = new MarketCartState
        {
            Id = sim.State.AllocateEntityId(), OwnerId = Player, IslandId = tribe.IslandId,
            X = hut.Origin.X - 0.5, Y = hut.Origin.Y + 0.5,
        };
        for (var i = 0; i < MarketCartRules.Def(sim).CargoSlots; i++) cart.Cargo.Add(new CargoSlot());
        sim.State.MarketCarts[cart.Id] = cart;
        return cart;
    }

    private static void Load(GameSimulation sim, ShipState ship, string resource, int amount) =>
        MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), resource, amount);

    private static CommandResult Run(GameSimulation sim, IGameCommand cmd, int player = Player) => sim.ExecuteNow(player, cmd);

    [Fact]
    public void Ship_DeliversForCredit_AndPicksUpFromCreditAndStock()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var village = Village(sim, tribe);
        var ship = ShipAtVillage(sim, tribe);
        Load(sim, ship, "cloth", 10);
        var demand = NativeVillageRules.Demand(sim, tribe, "cloth");
        Assert.True(demand >= 3, $"cloth demand {demand}");
        var clothBefore = village.GetAmount("cloth");

        Sea.Ok(sim, Player, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "cloth", 3));
        var relation = tribe.FindRelation(Player)!;
        Assert.Equal(7, ship.CargoAmount("cloth"));
        Assert.Equal(clothBefore + 3, village.GetAmount("cloth"));
        Assert.Equal(4.5, relation.Credit, 9);
        Assert.Equal(3, relation.DeliveredTons);
        Assert.Equal(3, relation.Friendship, 9);

        ConstructionRules.AddToInventory(village, tribe.OfferResource, 10);
        var stock = village.GetAmount(tribe.OfferResource);
        // Only whole tons of credit: 4.5 → 4, the half ton stays.
        Assert.Equal(CommandRejectReason.InsufficientFunds, Run(sim, new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, 5)).Reason);
        Sea.Ok(sim, Player, new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, 4));
        Assert.Equal(4, ship.CargoAmount(tribe.OfferResource));
        Assert.Equal(stock - 4, village.GetAmount(tribe.OfferResource));
        Assert.Equal(0.5, relation.Credit, 9);
        Assert.Equal(4, relation.PickedUpTons);
        Assert.Equal(7, relation.Friendship, 9);
        Assert.Equal(CommandRejectReason.InsufficientFunds, Run(sim, new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, 1)).Reason);

        // The kept half ton counts: one more ton delivered gives 2.0 t of credit.
        Sea.Ok(sim, Player, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "cloth", 1));
        Sea.Ok(sim, Player, new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, 2));
        Assert.Equal(0, relation.Credit, 9);
    }

    [Fact]
    public void Pickup_IsLimitedByTheRealStock_AndCargoSpace()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var village = Village(sim, tribe);
        var ship = ShipAtVillage(sim, tribe);
        tribe.Relation(Player).Credit = 1000;
        ConstructionRules.RemoveFromInventory(village, tribe.OfferResource, village.GetAmount(tribe.OfferResource));
        ConstructionRules.AddToInventory(village, tribe.OfferResource, 2);
        Assert.Equal(CommandRejectReason.InsufficientResources, Run(sim, new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, 3)).Reason);
        Assert.Equal(2, NativeTradeRules.MaxPickup(sim, tribe, Player, 100));

        var def = sim.Content.GetShip(ship.DefId);
        foreach (var slot in ship.Cargo) { slot.Resource = "wood"; slot.Amount = def.SlotCapacity; }
        Assert.Equal(CommandRejectReason.CargoFull, Run(sim, new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, 1)).Reason);
    }

    [Fact]
    public void Delivery_IsRejected_ForOtherGoods_MissingCargo_AndAboveTheDemand()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var ship = ShipAtVillage(sim, tribe);
        Load(sim, ship, "wood", 5);
        Assert.Equal(CommandRejectReason.InvalidArgument, Run(sim, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "wood", 1)).Reason);
        Assert.Equal(CommandRejectReason.CargoEmpty, Run(sim, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "alcohol", 1)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, Run(sim, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "cloth", 0)).Reason);

        var demand = NativeVillageRules.Demand(sim, tribe, "alcohol");
        Load(sim, ship, "alcohol", demand + 5);
        Assert.Equal(CommandRejectReason.LimitReached, Run(sim, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "alcohol", demand + 1)).Reason);
        Sea.Ok(sim, Player, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "alcohol", demand));
        // Demand met: nothing more is taken.
        Assert.Equal(0, NativeVillageRules.Demand(sim, tribe, "alcohol"));
        Assert.Equal(CommandRejectReason.LimitReached, Run(sim, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "alcohol", 1)).Reason);
    }

    [Fact]
    public void Barter_IsRejected_OutOfRange_Inland_ForeignVehicle_AndUnknownTribe()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var ship = ShipAtVillage(sim, tribe);
        Load(sim, ship, "cloth", 2);
        var deliver = new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "cloth", 1);
        Assert.True(sim.Validate(Player, deliver).Success);

        Assert.Equal(CommandRejectReason.NotFound, Run(sim, deliver with { TribeId = -40 }).Reason);
        Assert.Equal(CommandRejectReason.NotFound, Run(sim, deliver with { Vehicle = TradeVehicle.MarketCart }).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, Run(sim, deliver with { Vehicle = (TradeVehicle)7 }).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, Run(sim, deliver, player: 2).Reason);

        tribe.Coastal = false;
        Assert.Equal(CommandRejectReason.NotCoastal, Run(sim, deliver).Reason);
        tribe.Coastal = true;

        var far = Sea.Spawn(sim, Player, ship.X, ship.Y);
        var hut = ChiefHut(sim, tribe);
        var reach = sim.Content.GetShip(far.DefId).DockingRange + sim.Content.Natives.Trade.ShipRangeMargin;
        far.X = hut.Origin.X - reach - 2;
        far.Y = hut.Origin.Y - reach - 2;
        Load(sim, far, "cloth", 2);
        Assert.Equal(CommandRejectReason.OutOfRange, Run(sim, deliver with { VehicleId = far.Id }).Reason);

        var cart = CartAtVillage(sim, tribe);
        cart.X += -MarketCartRules.Def(sim).TradeRange - 2;
        Assert.Equal(CommandRejectReason.OutOfRange, Run(sim, new PickUpFromNativesCommand(TradeVehicle.MarketCart, cart.Id, tribe.Id, 1)).Reason);
        cart.X = hut.Origin.X - 0.5;
        cart.IslandId = "elsewhere";
        Assert.Equal(CommandRejectReason.OutOfRange, Run(sim, new PickUpFromNativesCommand(TradeVehicle.MarketCart, cart.Id, tribe.Id, 1)).Reason);
    }

    [Fact]
    public void MarketCart_BartersAtTheChiefHut_EvenInland()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        tribe.Coastal = false;
        var village = Village(sim, tribe);
        var cart = CartAtVillage(sim, tribe);
        MarketCartRules.AddCargo(sim, cart, "alcohol", 2);
        Sea.Ok(sim, Player, new DeliverToNativesCommand(TradeVehicle.MarketCart, cart.Id, tribe.Id, "alcohol", 2));
        Assert.Equal(0, cart.CargoAmount("alcohol"));
        Assert.Equal(3.0, tribe.FindRelation(Player)!.Credit, 9);

        ConstructionRules.AddToInventory(village, tribe.OfferResource, 5);
        Sea.Ok(sim, Player, new PickUpFromNativesCommand(TradeVehicle.MarketCart, cart.Id, tribe.Id, 3));
        Assert.Equal(3, cart.CargoAmount(tribe.OfferResource));
        Assert.Equal(0, tribe.FindRelation(Player)!.Credit, 9);
    }

    [Fact]
    public void War_BlocksBarter_OnlyWithThatTribe()
    {
        var sim = NewSim(BigMap);
        Assert.True(sim.State.NativeTribes.Count >= 2);
        var enemy = sim.State.NativeTribes[0];
        var friend = sim.State.NativeTribes[1];
        enemy.Relation(Player).AtWar = true;
        var enemyCart = CartAtVillage(sim, enemy);
        var friendCart = CartAtVillage(sim, friend);
        MarketCartRules.AddCargo(sim, enemyCart, "cloth", 1);
        MarketCartRules.AddCargo(sim, friendCart, "cloth", 1);
        Assert.Equal(CommandRejectReason.NotAuthorized,
            Run(sim, new DeliverToNativesCommand(TradeVehicle.MarketCart, enemyCart.Id, enemy.Id, "cloth", 1)).Reason);
        Assert.Equal(CommandRejectReason.NotAuthorized,
            Run(sim, new PickUpFromNativesCommand(TradeVehicle.MarketCart, enemyCart.Id, enemy.Id, 1)).Reason);
        Sea.Ok(sim, Player, new DeliverToNativesCommand(TradeVehicle.MarketCart, friendCart.Id, friend.Id, "cloth", 1));
        // Another player's war is not ours.
        Assert.True(NativeTradeRules.CheckTribe(sim, 2, enemy.Id, out _, out _, out _).Success);
    }

    [Fact]
    public void FriendshipTiers_RaiseTheRate_UpTo2()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var tiers = sim.Content.Natives.Trade.FriendshipTiers;
        var relation = tribe.Relation(Player);
        Assert.Equal(1.5, NativeTradeRules.CreditPerTon(sim, relation));
        for (var i = 0; i < tiers.Count; i++)
        {
            relation.Friendship = tiers[i].MinTons * sim.Content.Natives.Trade.FriendshipPerTon;
            Assert.Equal(i, NativeTradeRules.FriendshipTier(sim, relation));
            Assert.Equal(tiers[i].CreditPerDeliveredTon, NativeTradeRules.CreditPerTon(sim, relation));
        }
        Assert.Equal("Vertraut", tiers[^1].Name);
        Assert.Equal(2.0, NativeTradeRules.CreditPerTon(sim, relation));

        var ship = ShipAtVillage(sim, tribe);
        Load(sim, ship, "cloth", 2);
        var before = relation.Credit;
        Sea.Ok(sim, Player, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "cloth", 2));
        Assert.Equal(before + 4.0, relation.Credit, 9);
    }

    [Fact]
    public void SplittingADelivery_GivesExactlyTheSameCredit_AcrossATierThreshold()
    {
        var bulk = NewSim();
        var tribe = CoastalTribe(bulk);
        var threshold = bulk.Content.Natives.Trade.FriendshipTiers[1].MinTons;
        tribe.Relation(Player).Friendship = threshold - 2;
        var single = Copy(bulk);
        var bulkShip = ShipAtVillage(bulk, tribe);
        Load(bulk, bulkShip, "cloth", 3);
        var singleTribe = single.State.NativeTribes.Single(t => t.Id == tribe.Id);
        var singleShip = ShipAtVillage(single, singleTribe);
        Load(single, singleShip, "cloth", 3);
        Assert.True(NativeVillageRules.Demand(bulk, tribe, "cloth") >= 3);

        Sea.Ok(bulk, Player, new DeliverToNativesCommand(TradeVehicle.Ship, bulkShip.Id, tribe.Id, "cloth", 3));
        for (var i = 0; i < 3; i++)
            Sea.Ok(single, Player, new DeliverToNativesCommand(TradeVehicle.Ship, singleShip.Id, singleTribe.Id, "cloth", 1));

        var rates = bulk.Content.Natives.Trade.FriendshipTiers;
        Assert.Equal(2 * rates[0].CreditPerDeliveredTon + rates[1].CreditPerDeliveredTon, tribe.FindRelation(Player)!.Credit, 9);
        Assert.Equal(tribe.FindRelation(Player)!.Credit, singleTribe.FindRelation(Player)!.Credit);
        Assert.Equal(tribe.FindRelation(Player)!.Friendship, singleTribe.FindRelation(Player)!.Friendship);
    }

    [Fact]
    public void PassingShip_DiscoversTheVillageOnce()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        Assert.False(tribe.FindRelation(Player)?.Discovered ?? false);
        sim.DrainEvents();
        ShipAtVillage(sim, tribe);
        sim.Tick();
        Assert.True(tribe.FindRelation(Player)!.Discovered);
        var events = sim.DrainEvents().Where(e => e.Type == SimEventType.NativeVillageDiscovered).ToList();
        var e = Assert.Single(events);
        Assert.Equal(Player, e.PlayerId);
        Assert.Equal(tribe.Id, e.Value);
        Assert.Equal(tribe.SettlementId, e.EntityId);

        ShipAtVillage(sim, tribe);
        sim.Tick();
        Assert.DoesNotContain(sim.DrainEvents(), x => x.Type == SimEventType.NativeVillageDiscovered);
    }

    [Fact]
    public void FarShip_DoesNotDiscoverTheVillage()
    {
        var sim = NewSim();
        foreach (var ship in sim.State.Ships.Values.Where(s => s.OwnerId == Player))
            foreach (var tribe in sim.State.NativeTribes)
                Assert.True(NativeTradeRules.DistanceToFootprint(sim, ship.X, ship.Y, ChiefHut(sim, tribe)) > sim.Content.Natives.Trade.DiscoveryRadius);
        sim.RunTicks(5);
        Assert.All(sim.State.NativeTribes, t => Assert.False(t.FindRelation(Player)?.Discovered ?? false));
    }

    [Fact]
    public void Barter_SurvivesSave_AndContinuesIdentically()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var ship = ShipAtVillage(sim, tribe);
        Load(sim, ship, "cloth", 3);
        Sea.Ok(sim, Player, new DeliverToNativesCommand(TradeVehicle.Ship, ship.Id, tribe.Id, "cloth", 3));
        sim.RunTicks(20);
        var loaded = Copy(sim);
        var relation = loaded.State.NativeTribes.Single(t => t.Id == tribe.Id).FindRelation(Player)!;
        Assert.Equal(tribe.FindRelation(Player)!.Credit, relation.Credit);
        Assert.Equal(tribe.FindRelation(Player)!.Friendship, relation.Friendship);
        Assert.True(relation.Discovered);

        foreach (var s in new[] { sim, loaded })
        {
            var t = s.State.NativeTribes.Single(x => x.Id == tribe.Id);
            ConstructionRules.AddToInventory(Village(s, t), t.OfferResource, 4);
            Sea.Ok(s, Player, new PickUpFromNativesCommand(TradeVehicle.Ship, ship.Id, t.Id, 4));
            s.RunTicks(200);
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Commands_RoundTripAsJson()
    {
        IGameCommand[] cmds =
        [
            new DeliverToNativesCommand(TradeVehicle.MarketCart, 4, -10, "cloth", 3),
            new PickUpFromNativesCommand(TradeVehicle.Ship, 5, -11, 2),
        ];
        foreach (var cmd in cmds) Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
    }
}
