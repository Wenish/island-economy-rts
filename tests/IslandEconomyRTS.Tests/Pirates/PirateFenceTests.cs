using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-7): fence trips to the Free Trader and fights between crews.</summary>
public class PirateFenceTests
{
    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    // ---------------------------------------------------------------- fence trips (founded nest)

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
        return SaveGameSerializer.SerializeState(sim.State);
    });

    private sealed record NestFixture(GameSimulation Sim, PirateCrewState Crew, SettlementState Nest, BuildingState Kontor, TraderState Trader);

    private static NestFixture Founded()
    {
        var sim = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(FoundedSave.Value));
        var crew = sim.State.PirateCrews[0];
        var kontor = sim.State.Buildings[crew.NestBuildingId];
        return new NestFixture(sim, crew, sim.State.Settlements[kontor.SettlementId], kontor, sim.State.Traders.Values.First());
    }

    private static ShipState CrewShip(NestFixture f) =>
        f.Sim.State.Ships.Values.First(s => s.OwnerId == f.Crew.Id && s.DefId == f.Sim.Content.Pirates.Wave.PirateShipId);

    private static void EmptyCargo(ShipState ship)
    {
        foreach (var slot in ship.Cargo) { slot.Resource = null; slot.Amount = 0; }
    }

    private static Dictionary<string, long> GoodsTotals(NestFixture f, ShipState ship)
    {
        var totals = new Dictionary<string, long>();
        foreach (var r in f.Sim.Content.Resources.Where(r => !r.IsCurrency))
            totals[r.Id] = f.Nest.GetAmount(r.Id) + ship.CargoAmount(r.Id) + f.Trader.Stock.GetOrDefault(r.Id);
        return totals;
    }

    [Fact]
    public void Trade_conserves_goods_and_coins_and_respects_trader_stock_limits()
    {
        var f = Founded();
        var ship = CrewShip(f);
        var def = f.Sim.Content.GetShip(ship.DefId);
        EmptyCargo(ship);
        f.Trader.Stock["jewelry"] = f.Sim.Content.FindTrader(f.Trader.DefId)!.Goods.Single(g => g.Resource == "jewelry").MaxStock - 5; // room for 5
        MaritimeRules.AddCargo(ship, def, "jewelry", 20);
        f.Nest.Inventory.Remove("jewelry");
        f.Nest.Inventory.Remove("cloth");
        f.Trader.Stock["cloth"] = 2; // the reserve wants cloth (ship repairs), the trader has only 2
        ship.Health = def.MaxHealth - 10; // repair goods are only bought while a crew ship is damaged
        foreach (var (res, amount) in PirateFenceRules.Reserve(f.Sim, f.Crew, f.Nest, f.Kontor))
            if (res != "cloth") f.Nest.Inventory[res] = Math.Max(f.Nest.GetAmount(res), amount); // nothing else is missing
        f.Crew.Treasury = 10_000;
        var before = GoodsTotals(f, ship);
        var treasury = f.Crew.Treasury;
        var traderDef = f.Sim.Content.FindTrader(f.Trader.DefId)!;

        var (income, cost) = PirateFenceRules.Trade(f.Sim, f.Crew, ship, f.Trader, f.Nest, f.Kontor);

        var jewelry = traderDef.Goods.Single(g => g.Resource == "jewelry");
        Assert.Equal(15, ship.CargoAmount("jewelry"));
        Assert.Equal(jewelry.MaxStock, f.Trader.Stock.GetOrDefault("jewelry"));
        Assert.Equal(5 * jewelry.SellPrice, income);
        Assert.Equal(2, ship.CargoAmount("cloth"));
        Assert.Equal(0, f.Trader.Stock.GetOrDefault("cloth"));
        Assert.Equal(treasury + income - cost, f.Crew.Treasury);
        Assert.Equal(2 * traderDef.Goods.Single(g => g.Resource == "cloth").BuyPrice, cost);
        Assert.Equal(before, GoodsTotals(f, ship));
        foreach (var g in traderDef.Goods)
            Assert.InRange(f.Trader.Stock.GetOrDefault(g.Resource), 0, Math.Max(g.MaxStock, g.InitialStock));
    }

    [Fact]
    public void Purchases_are_limited_by_the_treasury_and_reserve_goods_are_not_sold()
    {
        var f = Founded();
        var ship = CrewShip(f);
        var def = f.Sim.Content.GetShip(ship.DefId);
        EmptyCargo(ship);
        f.Nest.Inventory.Remove("cloth");
        f.Nest.Inventory.Remove("food");
        MaritimeRules.AddCargo(ship, def, "food", 5); // below the safety stock: kept
        f.Crew.Treasury = 0;
        var trader = f.Trader.Stock.GetOrDefault("food");

        var (income, cost) = PirateFenceRules.Trade(f.Sim, f.Crew, ship, f.Trader, f.Nest, f.Kontor);

        Assert.Equal((0, 0), (income, cost));
        Assert.Equal(5, ship.CargoAmount("food"));
        Assert.Equal(0, ship.CargoAmount("cloth"));
        Assert.Equal(trader, f.Trader.Stock.GetOrDefault("food"));
        Assert.Equal(0, f.Crew.Treasury);
    }

    [Fact]
    public void Planned_cost_sums_open_entries_up_to_the_first_unaffordable_one()
    {
        var f = Founded();
        var hut = f.Sim.Content.GetBuilding(f.Sim.Content.Pirates.Nest.HutBuildingId).BuildCost;
        f.Crew.Treasury = 0;
        var poor = PirateNestSystem.NextPlannedCost(f.Sim, f.Crew, f.Nest, f.Kontor)!;
        Assert.Equal(hut.Coins, poor.Coins);

        // Affordable entries (even ones without a site) don't hide the next real need behind them.
        f.Crew.Treasury = hut.Coins * 2 + 1;
        var two = PirateNestSystem.NextPlannedCost(f.Sim, f.Crew, f.Nest, f.Kontor)!;
        Assert.True(two.Coins > hut.Coins * 2, $"planned {two.Coins}");
        f.Crew.Treasury = 100_000;
        foreach (var res in new[] { "wood", "tools", "cannons", "cloth" }) f.Nest.Inventory[res] = 30;
        Assert.True(PirateNestSystem.NextPlannedCost(f.Sim, f.Crew, f.Nest, f.Kontor)!.Coins > two.Coins);
    }

    [Fact]
    public void Shopping_trip_buys_only_what_completes_the_plan()
    {
        var f = Founded();
        var ship = CrewShip(f);
        EmptyCargo(ship);
        f.Nest.Inventory.Remove("wood");
        f.Nest.Inventory.Remove("food");
        f.Nest.Inventory.Remove("cannons");
        f.Trader.Stock["wood"] = 50;
        f.Crew.Treasury = 5_000;
        Assert.True(PirateFenceRules.ShoppingNeed(f.Sim, f.Crew, f.Nest, f.Kontor, ship, f.Trader));
        f.Trader.Stock["wood"] = 0;
        Assert.False(PirateFenceRules.ShoppingNeed(f.Sim, f.Crew, f.Nest, f.Kontor, ship, f.Trader));
        f.Trader.Stock["wood"] = 50;
        f.Crew.Treasury = 10;
        Assert.False(PirateFenceRules.ShoppingNeed(f.Sim, f.Crew, f.Nest, f.Kontor, ship, f.Trader));

        f.Crew.Treasury = 5_000;
        var planned = PirateFenceRules.PlannedCost(f.Sim, f.Crew, f.Nest, f.Kontor)!;
        var food = f.Trader.Stock.GetOrDefault("food");
        PirateFenceRules.Trade(f.Sim, f.Crew, ship, f.Trader, f.Nest, f.Kontor);
        Assert.Equal(planned.Goods.Single(g => g.Resource == "wood").Amount, ship.CargoAmount("wood"));
        // Safety stock (food, cannons) and repair goods of undamaged ships are never bought.
        Assert.Equal((0, 0, 0), (ship.CargoAmount("food"), ship.CargoAmount("cannons"), ship.CargoAmount("cloth")));
        Assert.Equal(food, f.Trader.Stock.GetOrDefault("food"));
    }

    [Fact]
    public void Surplus_triggers_a_fence_trip_that_sells_at_the_trader_and_returns_home()
    {
        var f = Founded();
        foreach (var s in f.Sim.State.Ships.Values.Where(s => s.OwnerId == f.Crew.Id)) { EmptyCargo(s); s.PirateTask = PirateShipTask.Patrol; }
        f.Nest.Inventory["jewelry"] = 10; // 10 × 110 ≥ 400
        f.Trader.Stock["jewelry"] = 0;

        Assert.True(Sea.RunUntil(f.Sim, () => f.Sim.State.Ships.Values.Any(s => s.PirateTask == PirateShipTask.FenceTrip), Ticks(5)), "no fence trip");
        var ship = f.Sim.State.Ships.Values.Single(s => s.PirateTask == PirateShipTask.FenceTrip);
        Assert.Equal(f.Crew.Id, ship.OwnerId);
        Assert.Equal(f.Trader.Id, ship.PirateTargetId);

        Assert.True(Sea.RunUntil(f.Sim, () => ship.PirateFenceLeg == PirateFenceLeg.Sell, Ticks(300)), $"not loaded ({ship.PirateTask})");
        Assert.Equal(10, ship.CargoAmount("jewelry"));
        Assert.Equal(0, f.Nest.GetAmount("jewelry"));

        // Save continuation while under way.
        var copy = GameSimulation.FromState(f.Sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(f.Sim.State)));
        var copyShip = copy.State.Ships[ship.Id];
        Assert.Equal((ship.PirateTask, ship.PirateFenceLeg, ship.PirateTargetId), (copyShip.PirateTask, copyShip.PirateFenceLeg, copyShip.PirateTargetId));
        f.Sim.RunTicks(Ticks(20));
        copy.RunTicks(Ticks(20));
        Assert.Equal((ship.X, ship.Y, ship.PirateFenceLeg), (copyShip.X, copyShip.Y, copyShip.PirateFenceLeg));

        Assert.True(Sea.RunUntil(f.Sim, () => ship.PirateFenceLeg == PirateFenceLeg.Home || ship.PirateTask != PirateShipTask.FenceTrip, Ticks(1200)),
            $"did not reach the trader (at {ship.X:F1},{ship.Y:F1})");
        Assert.Equal(PirateShipTask.FenceTrip, ship.PirateTask);
        Assert.Equal(0, ship.CargoAmount("jewelry"));
        Assert.True(f.Trader.Stock.GetOrDefault("jewelry") >= 10);
        Assert.True(Sea.RunUntil(f.Sim, () => ship.PirateTask != PirateShipTask.FenceTrip, Ticks(1200)), "did not come home");
        Assert.Equal(PirateShipTask.Patrol, ship.PirateTask);
    }

    [Fact]
    public void Fence_ship_does_not_open_fire_but_returns_fire()
    {
        var f = Founded();
        f.Crew.HasRevier = false; // PirateShipSystem leaves the ship where it is
        var ship = CrewShip(f);
        ship.MountedCannons = 3;
        ship.Health = 10_000;
        ship.PirateTask = PirateShipTask.FenceTrip;
        ship.PirateFenceLeg = PirateFenceLeg.Sell;
        ship.PirateTargetId = f.Trader.Id;
        MaritimeRules.StopShip(ship, manual: false);
        (ship.X, ship.Y) = (Sea.SugarApproachX, Sea.SugarApproachY);
        var prey = Sea.Spawn(f.Sim, 1, ship.X - 3, ship.Y);
        prey.Health = 10_000;
        prey.AutoSurrender = false;
        f.Sim.DrainEvents();
        f.Sim.RunTicks(Ticks(6));
        Assert.DoesNotContain(f.Sim.DrainEvents(), e => e.Type == SimEventType.ShipAttacked && e.EntityId == ship.Id);

        // Hit by player 1: the fence ship fires back at player 1's ships.
        ship.LastAttackedByOwnerId = 1;
        ship.LastAttackedTick = f.Sim.State.Tick;
        f.Sim.RunTicks(Ticks(4));
        Assert.Contains(f.Sim.DrainEvents(), e => e.Type == SimEventType.ShipAttacked && e.EntityId == ship.Id && e.Value == prey.Id);
    }

    // ---------------------------------------------------------------- crew vs crew

    private sealed record ClashFixture(GameSimulation Sim, PirateCrewState A, PirateCrewState B, SettlementState Colony);

    /// <summary>Two active crews without revier (their ships only fight, PirateShipSystem leaves them alone) next to
    /// player 1's colony on sugar_isle; no player ships.</summary>
    private static ClashFixture ClashSetup()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.State.Match.PirateMode = PirateMode.Normal;
        PirateRules.EnsureCrews(sim.State, sim.Content, Math.Max(sim.Map.Width, sim.Map.Height));
        var (_, colony, _) = Sea.TwoSettlements(sim);
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId > 0).Select(s => s.Id).ToList()) sim.State.Ships.Remove(id);
        if (sim.State.PirateCrews.Count < 2)
            sim.State.PirateCrews.Add(new PirateCrewState { Id = -2, DefId = sim.Content.Pirates.Crews[1].Id });
        foreach (var c in sim.State.PirateCrews) c.Status = PirateCrewStatus.Active;
        return new ClashFixture(sim, sim.State.PirateCrews[0], sim.State.PirateCrews[1], colony);
    }

    private static ShipState Pirate(GameSimulation sim, PirateCrewState crew, double x, double y, int cannons)
    {
        var ship = GameSimulation.CreateShip(sim.State, sim.Content.GetShip(sim.Content.Pirates.Wave.PirateShipId), crew.Id, x, y, 0);
        ship.MountedCannons = cannons;
        return ship;
    }

    [Fact]
    public void Crews_fight_down_to_the_floor_then_the_loser_surrenders_and_loses_its_cargo()
    {
        var f = ClashSetup();
        var sim = f.Sim;
        var winner = Pirate(sim, f.A, Sea.SugarApproachX, Sea.SugarApproachY, cannons: 10);
        var loser = Pirate(sim, f.B, Sea.SugarApproachX - 3, Sea.SugarApproachY, cannons: 1);
        var def = sim.Content.GetShip(loser.DefId);
        MaritimeRules.AddCargo(loser, def, "tools", 30);
        MaritimeRules.AddCargo(loser, def, "wood", 20);
        var floor = PirateClashRules.HealthFloor(sim, loser);
        Assert.Equal((int)Math.Ceiling(def.MaxHealth * sim.Content.Pirates.Clash.HealthFloorFraction), floor);

        var events = new List<SimEvent>();
        sim.DrainEvents();
        for (var i = 0; i < Ticks(90) && !loser.IsSurrendered(sim.State.Tick); i++)
        {
            sim.Tick();
            events.AddRange(sim.DrainEvents());
        }
        Assert.True(loser.IsSurrendered(sim.State.Tick), $"no surrender (health {loser.Health})");
        Assert.Equal(floor, loser.Health);
        Assert.True(sim.State.Ships.ContainsKey(loser.Id));
        Assert.Equal((30, 20), (winner.CargoAmount("tools"), winner.CargoAmount("wood")));
        Assert.Equal(0, MaritimeRules.CargoTotal(loser));
        Assert.Equal(sim.State.Tick + Ticks(sim.Content.Pirates.Clash.ImmunitySeconds), loser.SurrenderedUntilTick);
        Assert.Contains(events, e => e.Type == SimEventType.PirateCrewClash && e.PlayerId == 1 && e.EntityId == loser.Id
            && e.Value == f.B.Id && e.Message == f.A.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.DoesNotContain(events, e => e.Type == SimEventType.PirateShipPlundered);

        // Nobody fires on afterwards: the loser is untouchable for pirates and does not shoot at them.
        var winnerHealth = winner.Health;
        sim.RunTicks(Ticks(15));
        Assert.Equal(floor, loser.Health);
        Assert.Equal(winnerHealth, winner.Health);
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.ShipDestroyed);
    }

    [Fact]
    public void Players_are_not_bound_by_the_floor_and_can_sink_a_surrendered_loser()
    {
        var f = ClashSetup();
        var sim = f.Sim;
        var loser = Pirate(sim, f.B, Sea.SugarApproachX, Sea.SugarApproachY, cannons: 0);
        loser.Health = PirateClashRules.HealthFloor(sim, loser);
        loser.SurrenderedUntilTick = sim.State.Tick + Ticks(180);
        var hunter = GameSimulation.CreateShip(sim.State, sim.Content.GetShip("small_warship"), 1, Sea.SugarApproachX - 3, Sea.SugarApproachY, 0);
        hunter.MountedCannons = 4;
        Assert.True(Sea.RunUntil(sim, () => !sim.State.Ships.ContainsKey(loser.Id), Ticks(60)), "player could not sink the loser");
    }

    [Fact]
    public void Clash_floor_never_heals_a_ship_already_below_it()
    {
        var f = ClashSetup();
        var sim = f.Sim;
        var attacker = Pirate(sim, f.A, Sea.SugarApproachX, Sea.SugarApproachY, cannons: 3);
        var target = Pirate(sim, f.B, Sea.SugarApproachX - 3, Sea.SugarApproachY, cannons: 0);
        target.Health = 5; // damaged by a player before
        Assert.True(Sea.RunUntil(sim, () => target.IsSurrendered(sim.State.Tick), Ticks(10)));
        Assert.Equal(5, target.Health);
        Assert.True(sim.State.Ships.ContainsKey(target.Id));
        Assert.True(attacker.Health > 0);
    }
}
