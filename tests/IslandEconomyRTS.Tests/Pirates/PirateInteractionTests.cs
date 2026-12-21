using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-8): white flag, nest visits (tribute, contract, fence goods), parley and player intel.</summary>
public class PirateInteractionTests
{
    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    // ---------------------------------------------------------------- open sea (no nest)

    private sealed record SeaFixture(GameSimulation Sim, PirateCrewState Crew);

    /// <summary>Quick Play with pirates on; crew -1 active without revier (PirateShipSystem leaves its ships alone);
    /// all player ships removed.</summary>
    private static SeaFixture OpenSea(bool revier = false, bool settlements = false)
    {
        var sim = TestUtil.NewQuickPlay();
        if (settlements) Sea.TwoSettlements(sim);
        sim.State.Match.PirateMode = PirateMode.Normal;
        PirateRules.EnsureCrews(sim.State, sim.Content, Math.Max(sim.Map.Width, sim.Map.Height));
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId > 0).Select(s => s.Id).ToList()) sim.State.Ships.Remove(id);
        var crew = sim.State.PirateCrews[0];
        crew.Status = PirateCrewStatus.Active;
        crew.HasRevier = revier;
        (crew.RevierX, crew.RevierY) = (Sea.SugarApproachX, Sea.SugarApproachY);
        return new SeaFixture(sim, crew);
    }

    private static ShipState Pirate(GameSimulation sim, int crewId, double x, double y, int cannons = 3)
    {
        var ship = GameSimulation.CreateShip(sim.State, sim.Content.GetShip(sim.Content.Pirates.Wave.PirateShipId), crewId, x, y, 0);
        ship.MountedCannons = cannons;
        return ship;
    }

    private static ShipState PlayerShip(GameSimulation sim, double x, double y, int owner = 1, string defId = "small_trading_ship") =>
        GameSimulation.CreateShip(sim.State, sim.Content.GetShip(defId), owner, x, y, 0);

    private static void Load(GameSimulation sim, ShipState ship, string res, int amount) =>
        MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), res, amount);

    [Fact]
    public void Surrender_needs_a_hostile_pirate_in_range_and_hands_the_cargo_to_it()
    {
        var f = OpenSea();
        var ship = PlayerShip(f.Sim, Sea.SugarApproachX, Sea.SugarApproachY);
        Load(f.Sim, ship, "tools", 20);
        Assert.Equal(CommandRejectReason.OutOfRange, f.Sim.ExecuteNow(1, new SurrenderShipCommand(ship.Id)).Reason);

        var range = f.Sim.Content.GetShip("pirate_ship").AttackRange + f.Sim.Content.Pirates.Behaviour.SurrenderRangeMargin;
        var far = Pirate(f.Sim, f.Crew.Id, ship.X, ship.Y - range - 1.5);
        Assert.Equal(CommandRejectReason.OutOfRange, f.Sim.ExecuteNow(1, new SurrenderShipCommand(ship.Id)).Reason);
        far.PirateTask = PirateShipTask.FenceTrip; // peaceful ships take no surrender
        var near = Pirate(f.Sim, f.Crew.Id, ship.X, ship.Y - 3);
        near.PirateTask = PirateShipTask.FenceTrip;
        Assert.Equal(CommandRejectReason.OutOfRange, f.Sim.ExecuteNow(1, new SurrenderShipCommand(ship.Id)).Reason);
        near.PirateTask = PirateShipTask.Patrol;
        Assert.Equal(CommandRejectReason.NotOwner, f.Sim.ExecuteNow(2, new SurrenderShipCommand(ship.Id)).Reason);

        Sea.Ok(f.Sim, 1, new MoveShipCommand([ship.Id], ship.X - 5, ship.Y));
        f.Sim.DrainEvents();
        Sea.Ok(f.Sim, 1, new SurrenderShipCommand(ship.Id));
        var events = f.Sim.DrainEvents();
        Assert.True(ship.IsSurrendered(f.Sim.State.Tick));
        Assert.Equal(f.Sim.State.Tick + Ticks(f.Sim.Content.Pirates.Behaviour.SurrenderImmunitySeconds), ship.SurrenderedUntilTick);
        Assert.Empty(ship.Orders);
        Assert.Equal((0, 20), (ship.CargoAmount("tools"), near.CargoAmount("tools")));
        Assert.Contains(events, e => e.Type == SimEventType.PirateShipSurrendered && e.PlayerId == 1 && e.EntityId == ship.Id && e.Message == "manual");
        Assert.Contains(events, e => e.Type == SimEventType.PirateShipPlundered && e.EntityId == ship.Id);
        Assert.False(DiplomacyRules.CanAttackShip(f.Sim, f.Crew.Id, ship));
        Assert.Equal(CommandRejectReason.InvalidState, f.Sim.ExecuteNow(1, new SurrenderShipCommand(ship.Id)).Reason);
    }

    [Fact]
    public void Unarmed_ships_surrender_automatically_and_keep_their_orders()
    {
        var f = OpenSea();
        var ship = PlayerShip(f.Sim, Sea.SugarApproachX, Sea.SugarApproachY);
        Load(f.Sim, ship, "wood", 30);
        var health = ship.Health;
        Assert.True(ship.AutoSurrenders);
        Assert.Null(ship.AutoSurrender);
        var pirate = Pirate(f.Sim, f.Crew.Id, ship.X, ship.Y - 3);
        Sea.Ok(f.Sim, 1, new MoveShipCommand([ship.Id], ship.X - 5, ship.Y));
        f.Sim.DrainEvents();
        Assert.True(Sea.RunUntil(f.Sim, () => ship.IsSurrendered(f.Sim.State.Tick), Ticks(2)));

        Assert.Equal(health, ship.Health);
        Assert.Equal((0, 30), (ship.CargoAmount("wood"), pirate.CargoAmount("wood")));
        Assert.NotEmpty(ship.Orders); // a route ship would continue its route
        Assert.Contains(f.Sim.DrainEvents(), e => e.Type == SimEventType.PirateShipSurrendered && e.EntityId == ship.Id && e.Message == "auto");
        f.Sim.RunTicks(Ticks(10));
        Assert.Equal(health, ship.Health);
    }

    [Fact]
    public void Armed_ships_and_opted_out_ships_fight_instead_of_surrendering()
    {
        var f = OpenSea();
        var armed = PlayerShip(f.Sim, Sea.SugarApproachX, Sea.SugarApproachY, defId: "small_warship");
        armed.MountedCannons = 2;
        Assert.False(armed.AutoSurrenders);
        var optedOut = PlayerShip(f.Sim, Sea.SugarApproachX, Sea.SugarApproachY + 1);
        Assert.Equal(CommandRejectReason.NotOwner, f.Sim.ExecuteNow(2, new SetShipAutoSurrenderCommand([optedOut.Id], false)).Reason);
        Sea.Ok(f.Sim, 1, new SetShipAutoSurrenderCommand([optedOut.Id], false));
        Assert.False(optedOut.AutoSurrenders);
        armed.Health = optedOut.Health = 10_000;
        Pirate(f.Sim, f.Crew.Id, armed.X, armed.Y - 2);
        Pirate(f.Sim, f.Crew.Id, optedOut.X, optedOut.Y + 2);
        f.Sim.RunTicks(Ticks(4));
        Assert.False(armed.IsSurrendered(f.Sim.State.Tick));
        Assert.False(optedOut.IsSurrendered(f.Sim.State.Tick));
        Assert.True(armed.Health < 10_000);
        Assert.True(optedOut.Health < 10_000);

        // The setting survives a save.
        var copy = Reload(f.Sim);
        Assert.False(copy.State.Ships[optedOut.Id].AutoSurrender);
        Assert.Null(copy.State.Ships[armed.Id].AutoSurrender);
    }

    // ---------------------------------------------------------------- at the nest

    private const int MaxFoundingTicks = 30_000;

    private static readonly Lazy<byte[]> FoundedSave = new(() =>
    {
        var config = MatchConfigs.QuickPlay("Tester", 42);
        config.DisastersEnabled = false;
        config.PirateMode = PirateMode.Normal;
        config.DevMode = true;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Sea.Ok(sim, 1, new DevSpawnPirateCrewCommand());
        var crew = sim.State.PirateCrews[0];
        Assert.True(Sea.RunUntil(sim, () => crew.NestBuildingId != 0, MaxFoundingTicks), "nest was not founded");
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId > 0).Select(s => s.Id).ToList()) sim.State.Ships.Remove(id);
        foreach (var p in sim.State.Players.Values) p.PirateIntel = null;
        return SaveGameSerializer.SerializeState(sim.State);
    });

    private sealed record NestFixture(GameSimulation Sim, PirateCrewState Crew, SettlementState Nest, BuildingState Kontor, ShipState Visitor);

    /// <summary>Founded nest of crew -1 and an unarmed ship of player 1 at the nest's dock tile.</summary>
    private static NestFixture AtNest()
    {
        var sim = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(FoundedSave.Value));
        var crew = sim.State.PirateCrews[0];
        var kontor = sim.State.Buildings[crew.NestBuildingId];
        var nest = sim.State.Settlements[kontor.SettlementId];
        Assert.True(MaritimeRules.TryGetHarbour(sim, nest.Id, out var harbour));
        var visitor = PlayerShip(sim, harbour.DockX, harbour.DockY);
        sim.State.Players[1].Treasury = 10_000;
        return new NestFixture(sim, crew, nest, kontor, visitor);
    }

    [Fact]
    public void Tribute_moves_coins_to_the_crew_and_stops_hostility_until_it_expires()
    {
        var f = AtNest();
        var player = f.Sim.State.Players[1];
        var price = f.Sim.Content.Pirates.Tribute.BaseCoins + PopulationRules.PlayerResidents(f.Sim, 1) * f.Sim.Content.Pirates.Tribute.CoinsPerResident;
        Assert.Equal(price, PirateVisitRules.TributePrice(f.Sim, 1));
        var (coins, treasury) = (player.Treasury, f.Crew.Treasury);
        f.Sim.DrainEvents();
        Sea.Ok(f.Sim, 1, new PayPirateTributeCommand(f.Visitor.Id, f.Crew.Id));
        Assert.Equal((coins - price, treasury + price), (player.Treasury, f.Crew.Treasury));
        Assert.False(DiplomacyRules.AreHostile(f.Sim, f.Crew.Id, 1));
        Assert.Contains(f.Sim.DrainEvents(), e => e.Type == SimEventType.PirateTributePaid && e.PlayerId == 1 && e.Value == f.Crew.Id);
        var duration = Ticks(f.Sim.Content.Pirates.Tribute.DurationSeconds);
        Assert.Equal(f.Sim.State.Tick + duration, f.Crew.Tributes.Single().ExpiresTick);

        Sea.Ok(f.Sim, 1, new PayPirateTributeCommand(f.Visitor.Id, f.Crew.Id)); // extends from the current expiry
        Assert.Equal(f.Sim.State.Tick + 2 * duration, f.Crew.Tributes.Single().ExpiresTick);

        var copy = Reload(f.Sim);
        Assert.Equal(f.Crew.Tributes.Single().ExpiresTick, copy.State.PirateCrews[0].Tributes.Single().ExpiresTick);

        f.Crew.Tributes.Single().ExpiresTick = f.Sim.State.Tick + 5;
        f.Sim.RunTicks(SimConstants.TicksPerSecond + 5);
        Assert.Empty(f.Crew.Tributes);
        Assert.True(DiplomacyRules.AreHostile(f.Sim, f.Crew.Id, 1));
    }

    [Fact]
    public void Nest_visits_need_an_unarmed_own_ship_in_range_and_enough_coins()
    {
        var f = AtNest();
        var player = f.Sim.State.Players[1];
        var coins = player.Treasury;
        Assert.Equal(CommandRejectReason.NotOwner, f.Sim.ExecuteNow(2, new PayPirateTributeCommand(f.Visitor.Id, f.Crew.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, f.Sim.ExecuteNow(1, new PayPirateTributeCommand(f.Visitor.Id, -2)).Reason);
        f.Visitor.MountedCannons = 1;
        Assert.Equal(CommandRejectReason.InvalidState, f.Sim.ExecuteNow(1, new PayPirateTributeCommand(f.Visitor.Id, f.Crew.Id)).Reason);
        f.Visitor.MountedCannons = 0;
        var far = PlayerShip(f.Sim, Sea.SugarApproachX, Sea.SugarApproachY);
        Assert.Equal(CommandRejectReason.OutOfRange, f.Sim.ExecuteNow(1, new PayPirateTributeCommand(far.Id, f.Crew.Id)).Reason);
        player.Treasury = PirateVisitRules.TributePrice(f.Sim, 1) - 1;
        Assert.Equal(CommandRejectReason.InsufficientFunds, f.Sim.ExecuteNow(1, new PayPirateTributeCommand(f.Visitor.Id, f.Crew.Id)).Reason);
        Assert.Equal(CommandRejectReason.InsufficientFunds, f.Sim.ExecuteNow(1, new HirePiratesCommand(f.Visitor.Id, f.Crew.Id, 2)).Reason);
        Assert.Empty(f.Crew.Tributes);
        Assert.Empty(f.Crew.Contracts);
        player.Treasury = coins;

        // Players never dock at a nest (no unloading, no trade routes there).
        Assert.Equal(CommandRejectReason.InvalidTarget, f.Sim.ExecuteNow(1, new MoveShipCommand([f.Visitor.Id], 0, 0, f.Nest.Id)).Reason);
        var home = f.Sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == 1);
        if (home is not null)
        {
            var stops = new List<RouteStopSpec> { new(RouteStopKind.Settlement, home.Id, []), new(RouteStopKind.ForeignSettlement, f.Nest.Id, []) };
            Assert.Equal(CommandRejectReason.InvalidTarget, f.Sim.ExecuteNow(1, new CreateTradeRouteCommand("x", stops)).Reason);
        }
    }

    [Fact]
    public void Attacking_the_crew_voids_the_tribute()
    {
        var f = AtNest();
        Sea.Ok(f.Sim, 1, new PayPirateTributeCommand(f.Visitor.Id, f.Crew.Id));
        var warship = PlayerShip(f.Sim, f.Visitor.X, f.Visitor.Y, defId: "small_warship");
        warship.MountedCannons = 2;
        var crewShip = f.Sim.State.Ships.Values.First(s => s.OwnerId == f.Crew.Id);
        f.Sim.DrainEvents();
        Sea.Ok(f.Sim, 1, new AttackShipCommand([warship.Id], crewShip.Id));
        Assert.Empty(f.Crew.Tributes);
        Assert.True(DiplomacyRules.AreHostile(f.Sim, f.Crew.Id, 1));
        Assert.Contains(f.Sim.DrainEvents(), e => e.Type == SimEventType.PirateTributeVoided && e.PlayerId == 1 && e.Value == f.Crew.Id);
        Assert.Equal(CommandRejectReason.NotOwner, f.Sim.ExecuteNow(1, new AttackShipCommand([warship.Id], f.Visitor.Id)).Reason);
    }

    [Fact]
    public void Contract_targets_another_player_anonymously()
    {
        var f = AtNest();
        var player = f.Sim.State.Players[1];
        Assert.Equal(CommandRejectReason.InvalidTarget, f.Sim.ExecuteNow(1, new HirePiratesCommand(f.Visitor.Id, f.Crew.Id, 1)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, f.Sim.ExecuteNow(1, new HirePiratesCommand(f.Visitor.Id, f.Crew.Id, 99)).Reason);
        player.Team = f.Sim.State.Players[2].Team = 1;
        Assert.Equal(CommandRejectReason.InvalidTarget, f.Sim.ExecuteNow(1, new HirePiratesCommand(f.Visitor.Id, f.Crew.Id, 2)).Reason);
        player.Team = f.Sim.State.Players[2].Team = 0;
        f.Sim.State.Match.PeacefulMode = true;
        Assert.False(f.Sim.ExecuteNow(1, new HirePiratesCommand(f.Visitor.Id, f.Crew.Id, 2)).Success);
        f.Sim.State.Match.PeacefulMode = false;
        Assert.Empty(f.Crew.Contracts);

        var (coins, treasury) = (player.Treasury, f.Crew.Treasury);
        var price = f.Sim.Content.Pirates.Contract.Coins;
        f.Sim.DrainEvents();
        Sea.Ok(f.Sim, 1, new HirePiratesCommand(f.Visitor.Id, f.Crew.Id, 2));
        Assert.Equal((coins - price, treasury + price), (player.Treasury, f.Crew.Treasury));
        var contract = f.Crew.Contracts.Single();
        Assert.Equal((1, 2, f.Sim.State.Tick + Ticks(f.Sim.Content.Pirates.Contract.DurationSeconds)), (contract.PlayerId, contract.TargetPlayerId, contract.ExpiresTick));
        Assert.True(PirateRaidRules.HasContractAgainst(f.Sim, f.Crew, 2));
        var events = f.Sim.DrainEvents();
        var notice = Assert.Single(events, e => e.Type == SimEventType.PiratesHiredAgainstYou);
        Assert.Equal((2, f.Crew.Id, 0, null), (notice.PlayerId, notice.Value, notice.EntityId, notice.Message));

        Sea.Ok(f.Sim, 1, new HirePiratesCommand(f.Visitor.Id, f.Crew.Id, 2)); // replaces the hirer's old contract
        Assert.Single(f.Crew.Contracts);
        var copy = Reload(f.Sim);
        Assert.Equal(2, copy.State.PirateCrews[0].Contracts.Single().TargetPlayerId);
    }

    [Fact]
    public void Fence_goods_sell_the_stock_above_the_reserve_at_seventy_percent()
    {
        var f = AtNest();
        var player = f.Sim.State.Players[1];
        var reserve = PirateFenceRules.Reserve(f.Sim, f.Crew, f.Nest, f.Kontor).GetValueOrDefault("spices");
        f.Nest.Inventory["spices"] = reserve + 20;
        var price = PirateVisitRules.FencePrice(f.Sim.Content, "spices");
        var traderPrice = TradeOfferRules.ReferenceGood(f.Sim.Content, "spices")!.BuyPrice;
        Assert.Equal((int)Math.Round(traderPrice * 0.7, MidpointRounding.AwayFromZero), price);
        Assert.Equal(20, PirateVisitRules.FenceSupply(f.Sim, f.Crew, f.Nest, f.Kontor, "spices"));

        Assert.Equal(CommandRejectReason.InsufficientResources, f.Sim.ExecuteNow(1, new BuyPirateGoodsCommand(f.Visitor.Id, f.Crew.Id, "spices", 21)).Reason);
        if (f.Sim.Content.Resources.FirstOrDefault(r => !r.IsCurrency && TradeOfferRules.ReferenceGood(f.Sim.Content, r.Id) is null) is { } untraded)
        {
            f.Nest.Inventory[untraded.Id] = 30;
            Assert.Equal(CommandRejectReason.NotAuthorized, f.Sim.ExecuteNow(1, new BuyPirateGoodsCommand(f.Visitor.Id, f.Crew.Id, untraded.Id, 1)).Reason);
        }
        Assert.Equal(CommandRejectReason.InvalidArgument, f.Sim.ExecuteNow(1, new BuyPirateGoodsCommand(f.Visitor.Id, f.Crew.Id, "spices", 0)).Reason);
        player.Treasury = price * 5 - 1;
        Assert.Equal(CommandRejectReason.InsufficientFunds, f.Sim.ExecuteNow(1, new BuyPirateGoodsCommand(f.Visitor.Id, f.Crew.Id, "spices", 5)).Reason);
        player.Treasury = 10_000;

        var (coins, treasury) = (player.Treasury, f.Crew.Treasury);
        Sea.Ok(f.Sim, 1, new BuyPirateGoodsCommand(f.Visitor.Id, f.Crew.Id, "spices", 15));
        Assert.Equal((15, reserve + 5), (f.Visitor.CargoAmount("spices"), f.Nest.GetAmount("spices")));
        Assert.Equal((coins - 15 * price, treasury + 15 * price), (player.Treasury, f.Crew.Treasury));
    }

    [Fact]
    public void Unarmed_visitors_parley_while_armed_ships_are_fired_upon()
    {
        var f = AtNest();
        Assert.True(PirateVisitRules.IsParleying(f.Sim, f.Crew.Id, f.Visitor));
        Assert.False(DiplomacyRules.CanAttackShip(f.Sim, f.Crew.Id, f.Visitor));
        f.Visitor.MountedCannons = 1;
        Assert.True(DiplomacyRules.CanAttackShip(f.Sim, f.Crew.Id, f.Visitor));
        f.Visitor.MountedCannons = 0;

        // Far away it is fair game, unless it is sailing to the nest.
        var far = PlayerShip(f.Sim, Sea.SugarApproachX, Sea.SugarApproachY);
        Assert.True(DiplomacyRules.CanAttackShip(f.Sim, f.Crew.Id, far));
        far.Orders.Add(new ShipOrder { Kind = ShipOrderKind.Move, TargetX = f.Visitor.X, TargetY = f.Visitor.Y });
        Assert.False(DiplomacyRules.CanAttackShip(f.Sim, f.Crew.Id, far));

        var health = f.Visitor.Health;
        f.Sim.RunTicks(Ticks(10));
        Assert.Equal(health, f.Visitor.Health);
        Assert.False(f.Visitor.IsSurrendered(f.Sim.State.Tick));
    }

    // ---------------------------------------------------------------- intel

    [Fact]
    public void Sighting_a_pirate_ship_starts_a_rumor_whose_circle_contains_the_revier()
    {
        var f = OpenSea(revier: true);
        var pirate = Pirate(f.Sim, f.Crew.Id, Sea.SugarApproachX, Sea.SugarApproachY, cannons: 0);
        var sight = f.Sim.Content.Pirates.Behaviour.SightRadius;
        var ship = PlayerShip(f.Sim, pirate.X - sight - 15, pirate.Y);
        ship.AutoSurrender = false;
        var rng = f.Sim.State.PirateRng.State;
        f.Sim.RunTicks(SimConstants.TicksPerSecond + 1);
        Assert.Equal(PirateIntelLevel.None, PirateIntelRules.Level(f.Sim, 1, f.Crew.Id));

        (ship.X, ship.Y) = (pirate.X - sight + 2, pirate.Y);
        MaritimeRules.StopShip(ship, manual: false);
        f.Sim.DrainEvents();
        f.Sim.RunTicks(SimConstants.TicksPerSecond + 1);
        var intel = PirateIntelRules.Get(f.Sim.State.Players[1], f.Crew.Id);
        Assert.NotNull(intel);
        Assert.Equal(PirateIntelLevel.Rumor, intel.Level);
        Assert.Contains(f.Sim.DrainEvents(), e => e.Type == SimEventType.PirateIntelUpdated && e.PlayerId == 1 && e.Value == f.Crew.Id && e.Message == "rumor");
        Assert.Equal(PirateIntelLevel.None, PirateIntelRules.Level(f.Sim, 2, f.Crew.Id));

        var (cx, cy, radius) = PirateIntelRules.RumorCircle(f.Sim, f.Crew, intel);
        Assert.Equal(f.Sim.Content.Pirates.RevierRadius * f.Sim.Content.Pirates.Intel.RumorRadiusFactor, radius);
        var offset = Math.Sqrt((cx - f.Crew.RevierX) * (cx - f.Crew.RevierX) + (cy - f.Crew.RevierY) * (cy - f.Crew.RevierY));
        Assert.True(offset + f.Sim.Content.Pirates.RevierRadius <= radius + 1e-9);
        Assert.True(offset > 0);

        // Deterministic and independent of the pirate RNG stream: a second sim gets the same circle.
        var g = OpenSea(revier: true);
        PirateIntelRules.NoteSighting(g.Sim, 1, g.Crew.Id);
        var other = PirateIntelRules.Get(g.Sim.State.Players[1], g.Crew.Id)!;
        Assert.Equal((intel.RumorOffsetX, intel.RumorOffsetY), (other.RumorOffsetX, other.RumorOffsetY));
        Assert.Equal(rng, g.Sim.State.PirateRng.State);
        PirateIntelRules.NoteSighting(g.Sim, 2, g.Crew.Id);
        var p2 = PirateIntelRules.Get(g.Sim.State.Players[2], g.Crew.Id)!;
        Assert.NotEqual((intel.RumorOffsetX, intel.RumorOffsetY), (p2.RumorOffsetX, p2.RumorOffsetY));
    }

    [Fact]
    public void Kontor_and_raid_sightings_count_and_inactive_crews_give_no_intel()
    {
        var f = OpenSea(revier: true, settlements: true);
        PirateIntelRules.NoteSighting(f.Sim, 1, -2); // crew -2 is not active
        Assert.Equal(PirateIntelLevel.None, PirateIntelRules.Level(f.Sim, 1, -2));
        Assert.Null(f.Sim.State.Players[1].PirateIntel);

        var colony = f.Sim.State.Settlements.Values.Where(s => s.OwnerId == 1).OrderBy(s => s.Id).Last();
        var kontor = f.Sim.State.Buildings[colony.TradingPostBuildingId];
        var def = f.Sim.Content.GetBuilding(kontor.DefId);
        var (kx, ky) = Footprint.Center(kontor.Origin, def.Footprint.Width, def.Footprint.Height, kontor.Rotation);
        var nav = WaterNavigation.For(f.Sim);
        var water = nav.NearestNavigable(WaterNavigation.TileAt(kx, ky), 6)!.Value;
        Pirate(f.Sim, f.Crew.Id, water.X + 0.5, water.Y + 0.5, cannons: 0);
        f.Sim.RunTicks(SimConstants.TicksPerSecond + 1);
        Assert.Equal(PirateIntelLevel.Rumor, PirateIntelRules.Level(f.Sim, 1, f.Crew.Id));
    }

    [Fact]
    public void Surveying_the_nest_island_reveals_the_revier_and_a_reset_forgets_it()
    {
        var f = AtNest();
        f.Sim.DrainEvents();
        f.Sim.RunTicks(SimConstants.TicksPerSecond + 1);
        var intel = PirateIntelRules.Get(f.Sim.State.Players[1], f.Crew.Id);
        Assert.NotNull(intel);
        Assert.Equal(PirateIntelLevel.Known, intel.Level);
        Assert.True(intel.KnownTick > 0);
        Assert.Contains(f.Sim.DrainEvents(), e => e.Type == SimEventType.PirateIntelUpdated && e.PlayerId == 1 && e.Message == "known");

        // A sighting never downgrades known intel; the intel survives a save.
        PirateIntelRules.NoteSighting(f.Sim, 1, f.Crew.Id);
        Assert.Equal(PirateIntelLevel.Known, intel.Level);
        var copy = Reload(f.Sim);
        var copied = PirateIntelRules.Get(copy.State.Players[1], f.Crew.Id)!;
        Assert.Equal((intel.Level, intel.RumorOffsetX, intel.RumorOffsetY, intel.DiscoveredTick, intel.KnownTick),
            (copied.Level, copied.RumorOffsetX, copied.RumorOffsetY, copied.DiscoveredTick, copied.KnownTick));
        f.Sim.RunTicks(Ticks(5));
        copy.RunTicks(Ticks(5));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(f.Sim.State), SaveGameSerializer.SerializeStateJson(copy.State));

        PirateIntelRules.ResetCrew(f.Sim, f.Crew);
        Assert.Equal(PirateIntelLevel.None, PirateIntelRules.Level(f.Sim, 1, f.Crew.Id));
        Assert.Null(f.Sim.State.Players[1].PirateIntel);
    }

    // ---------------------------------------------------------------- protocol

    [Fact]
    public void Pirate_commands_round_trip_through_the_command_serializer()
    {
        IGameCommand[] commands =
        [
            new SurrenderShipCommand(7),
            new PayPirateTributeCommand(7, -1),
            new HirePiratesCommand(7, -2, 3),
            new BuyPirateGoodsCommand(7, -1, "spices", 5),
        ];
        foreach (var cmd in commands) Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
        var auto = new SetShipAutoSurrenderCommand([4, 9], false);
        var json = CommandSerializer.Serialize(auto);
        Assert.Contains("\"$type\":\"setShipAutoSurrender\"", json);
        var back = Assert.IsType<SetShipAutoSurrenderCommand>(CommandSerializer.Deserialize(json));
        Assert.Equal([4, 9], back.ShipIds);
        Assert.False(back.Enabled);
    }
}
