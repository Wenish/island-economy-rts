using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-155: warships chase on their own, stances and attack move of ships. All on the open water along the
/// northern map edge (row <see cref="Row"/>).</summary>
public sealed class ShipPursuitTests
{
    private const double Row = 5.5;

    private static GameSimulation NewSim(bool war = true)
    {
        var sim = GameSimulation.CreateNew(ContentLoader.LoadEmbedded(), new MatchConfig
        {
            MapId = "archipelago_01",
            Seed = 42,
            DisastersEnabled = false,
            Slots =
            [
                new PlayerSlotConfig { SlotIndex = 0, Kind = SlotKind.Human, Name = "P1", Team = 1 },
                new PlayerSlotConfig { SlotIndex = 1, Kind = SlotKind.Human, Name = "P2", Team = 2 },
            ],
        });
        foreach (var id in sim.State.Ships.Keys.ToList()) sim.State.Ships.Remove(id);
        var nav = WaterNavigation.For(sim);
        for (var x = 3; x < 60; x++) Assert.True(nav.IsNavigable(new TilePos(x, (int)Row)), $"no open water at {x}");
        if (war) Sea.Ok(sim, 1, new DeclareWarCommand(2));
        return sim;
    }

    private static ShipState Ship(GameSimulation sim, int owner, double x, string defId = "small_warship", int? cannons = null)
    {
        var def = sim.Content.GetShip(defId);
        var ship = GameSimulation.CreateShip(sim.State, def, owner, x, Row, 0);
        ship.MountedCannons = cannons ?? def.MaxCannons;
        return ship;
    }

    /// <summary>An unarmed merchant that stays where it is.</summary>
    private static ShipState Prey(GameSimulation sim, double x) => Ship(sim, 2, x, "small_trading_ship", 0);

    private static bool Alive(GameSimulation sim, ShipState ship) => sim.State.Ships.ContainsKey(ship.Id);

    private static void Run(GameSimulation sim, double seconds)
    {
        for (var i = SimTime.SecondsToTicks(seconds); i > 0; i--) sim.Tick();
    }

    private static ShipOrderKind? Lead(ShipState ship) => ship.Orders.Count > 0 ? ship.Orders[0].Kind : null;

    [Fact]
    public void Idle_warship_sinks_what_it_sees_takes_the_next_and_returns_to_its_post()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        var first = Prey(sim, 21.5);
        var second = Prey(sim, 25.5);

        Run(sim, 0.5);
        Assert.Equal(ShipOrderKind.Pursue, Lead(ship));
        Assert.Equal(first.Id, ship.Orders[0].TargetId);
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, first), 2000));
        // The next target is taken in the tick the first one sinks.
        Assert.Equal((ShipOrderKind.Pursue, second.Id), (ship.Orders[0].Kind, ship.Orders[0].TargetId));
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, second), 2000));
        Assert.Equal(ShipOrderKind.ReturnToPost, Lead(ship));
        Assert.True(Sea.RunUntil(sim, () => ship.Orders.Count == 0, 2000));
        Assert.InRange(ship.X, 9.5, 11.5);
        Assert.False(ship.HasPost);
    }

    [Fact]
    public void Defensive_warship_gives_up_a_chase_beyond_its_limit()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 5.5);
        var prey = Prey(sim, 15.5);
        prey.Health = 1_000_000;
        Sea.Ok(sim, 2, new MoveShipCommand([prey.Id], 58.5, Row));
        var farthest = 0.0;
        for (var i = 0; i < 1200; i++)
        {
            sim.Tick();
            farthest = Math.Max(farthest, ship.X);
        }
        var limit = sim.Content.GetShip(ship.DefId).IdleChaseDistance;
        Assert.InRange(farthest, 5.5 + limit / 2, 5.5 + limit + 1);
        Assert.InRange(ship.X, 4.5, 6.5);
        Assert.Empty(ship.Orders);
    }

    [Fact]
    public void Returning_warship_fights_an_enemy_that_turns_up()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        var prey = Prey(sim, 21.5);
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, prey), 2000));
        Assert.Equal(ShipOrderKind.ReturnToPost, Lead(ship));
        var next = Prey(sim, ship.X + 11);
        Run(sim, 0.5);
        Assert.Equal((ShipOrderKind.Pursue, next.Id), (ship.Orders[0].Kind, ship.Orders[0].TargetId));
        Assert.Single(ship.Orders);
        Assert.Equal(10.5, ship.PostX); // still the first post
    }

    [Fact]
    public void Aggressive_warship_stays_where_the_fight_ends()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        Sea.Ok(sim, 1, new SetShipStanceCommand([ship.Id], UnitStance.Normal));
        var prey = Prey(sim, 21.5);
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, prey), 2000));
        Run(sim, 10);
        Assert.Empty(ship.Orders);
        Assert.True(ship.X > 13, $"at {ship.X:F1}");
    }

    [Fact]
    public void Stand_ground_fires_in_range_only_and_no_attack_only_on_order()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        var near = Prey(sim, 16.5);
        var far = Prey(sim, 21.5);
        Sea.Ok(sim, 1, new SetShipStanceCommand([ship.Id], UnitStance.Passive));
        Run(sim, 10);
        Assert.Equal((100, 100), (near.Health, far.Health));

        Sea.Ok(sim, 1, new SetShipStanceCommand([ship.Id], UnitStance.Hold));
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, near), 1000));
        Run(sim, 10);
        Assert.Equal((10.5, 100), (ship.X, far.Health));

        // An explicit attack chases in every stance, and the ship fires at nothing else.
        Sea.Ok(sim, 1, new SetShipStanceCommand([ship.Id], UnitStance.Passive));
        var bystander = Prey(sim, 12.5);
        Sea.Ok(sim, 1, new AttackShipCommand([ship.Id], far.Id));
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, far), 2000));
        Run(sim, 5);
        Assert.Equal(100, bystander.Health);
        Assert.Equal(UnitStance.Passive, ship.Stance);
    }

    [Theory]
    [InlineData("merchant")]
    [InlineData("route")]
    [InlineData("docked")]
    [InlineData("troops")]
    [InlineData("unarmed")]
    public void Ships_with_other_duties_never_chase(string duty)
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5, duty == "merchant" ? "small_trading_ship" : "small_warship", duty == "unarmed" ? 0 : null);
        if (duty == "route") ship.TradeRouteId = 77;
        if (duty == "docked") ship.DockedAtId = 77;
        if (duty == "troops") ship.EmbarkedUnitIds = [77];
        Prey(sim, 21.5);
        for (var i = 0; i < 100; i++)
        {
            ShipPursuitRules.Update(sim); // only this rule: the made-up ids mean nothing to the other systems
            sim.State.Tick++;
        }
        Assert.Empty(ship.Orders);
        Assert.False(ship.HasPost);
    }

    [Fact]
    public void Patrol_and_attack_move_fight_on_the_way_and_keep_their_orders()
    {
        var sim = NewSim();
        var patrol = Ship(sim, 1, 10.5);
        var first = Prey(sim, 25.5);
        Sea.Ok(sim, 1, new PatrolShipCommand([patrol.Id], 40.5, Row));
        Assert.True(Sea.RunUntil(sim, () => Lead(patrol) == ShipOrderKind.Pursue, 1000));
        Assert.Equal(3, patrol.Orders.Count);
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, first), 1000));
        Assert.Equal([ShipOrderKind.Patrol, ShipOrderKind.Patrol], patrol.Orders.Select(o => o.Kind));
        Assert.Equal(40.5, patrol.Orders[0].TargetX);
        Assert.True(Sea.RunUntil(sim, () => patrol.X > 39, 2000));

        sim.State.Ships.Remove(patrol.Id);
        var attacker = Ship(sim, 1, 10.5);
        var second = Prey(sim, 25.5);
        Sea.Ok(sim, 1, new AttackMoveShipsCommand([attacker.Id], 35.5, Row));
        Sea.Ok(sim, 1, new QueueShipCommand([attacker.Id], 45.5, Row));
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, second), 2000));
        Assert.Equal([ShipOrderKind.AttackMove, ShipOrderKind.Move], attacker.Orders.Select(o => o.Kind));
        Assert.True(Sea.RunUntil(sim, () => attacker.Orders.Count == 0, 2000));
        Assert.InRange(attacker.X, 44.5, 46.5);
    }

    [Fact]
    public void Move_sails_on_past_an_enemy_and_fires_in_passing()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        var prey = Prey(sim, 25.5);
        prey.Health = 10_000;
        Sea.Ok(sim, 1, new MoveShipCommand([ship.Id], 45.5, Row));
        while (ship.Orders.Count > 0)
        {
            Assert.Equal(ShipOrderKind.Move, Lead(ship));
            sim.Tick();
        }
        Assert.True(prey.Health < 10_000);
    }

    [Fact]
    public void Queued_order_ends_an_idle_chase_at_once()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        Prey(sim, 21.5);
        Run(sim, 0.5);
        Assert.Equal(ShipOrderKind.Pursue, Lead(ship));
        Sea.Ok(sim, 1, new QueueShipCommand([ship.Id], 5.5, Row));
        Assert.Equal([ShipOrderKind.Move], ship.Orders.Select(o => o.Kind));
        Assert.False(ship.HasPost);
    }

    [Fact]
    public void Peace_white_flag_and_tribute_prevent_and_end_a_chase()
    {
        var sim = NewSim(war: false);
        var ship = Ship(sim, 1, 10.5);
        var prey = Prey(sim, 21.5);
        Run(sim, 2);
        Assert.Empty(ship.Orders);

        Sea.Ok(sim, 1, new DeclareWarCommand(2));
        Run(sim, 0.5);
        Assert.Equal(ShipOrderKind.Pursue, Lead(ship));
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.Peace, 1);
        sim.Tick();
        Assert.NotEqual(ShipOrderKind.Pursue, Lead(ship));
        sim.State.Ships.Remove(prey.Id);

        // A ship under a white flag leaves pirates alone.
        var flagged = Ship(sim, 1, 30.5);
        flagged.SurrenderedUntilTick = sim.State.Tick + 10_000;
        var pirate = Ship(sim, -1, 41.5, "small_trading_ship", 0);
        for (var i = 0; i < 20; i++)
        {
            ShipPursuitRules.Update(sim);
            sim.State.Tick++;
        }
        Assert.Empty(flagged.Orders);
        flagged.SurrenderedUntilTick = 0;
        for (var i = 0; i < 20; i++)
        {
            ShipPursuitRules.Update(sim);
            sim.State.Tick++;
        }
        Assert.Equal(DiplomacyRules.CanAttackShip(sim, 1, pirate), Lead(flagged) == ShipOrderKind.Pursue);
    }

    [Fact]
    public void Warship_helps_an_own_ship_nearby_that_is_under_fire()
    {
        var sim = NewSim();
        var helper = Ship(sim, 1, 10.5);
        var victim = Prey(sim, 17.5);
        victim.OwnerId = 1;
        var attacker = Ship(sim, 2, 24.5);
        Sea.Ok(sim, 2, new SetShipStanceCommand([attacker.Id], UnitStance.Hold));
        Run(sim, 1);
        Assert.Equal(attacker.Id, victim.LastAttackedByShipId);
        Assert.Equal((ShipOrderKind.Pursue, attacker.Id), (helper.Orders[0].Kind, helper.Orders[0].TargetId)); // 14 tiles, sight is 12
    }

    [Fact]
    public void Chasing_warship_turns_to_a_clearly_nearer_enemy()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        var far = Prey(sim, 22.0);
        Run(sim, 0.5);
        Assert.Equal(far.Id, ship.Orders[0].TargetId);
        var slightlyNearer = Prey(sim, 21.5);
        Run(sim, 0.5);
        Assert.Equal(far.Id, ship.Orders[0].TargetId);
        sim.State.Ships.Remove(slightlyNearer.Id);
        var near = Prey(sim, 19.8);
        Run(sim, 0.25);
        Assert.Equal(near.Id, ship.Orders[0].TargetId);
        Assert.Single(ship.Orders);
    }

    [Fact]
    public void Attack_move_and_stance_commands_reject_bad_input()
    {
        var sim = NewSim();
        var own = Ship(sim, 1, 10.5);
        var merchant = Ship(sim, 1, 5.5, "small_trading_ship");
        var foreign = Prey(sim, 55.5);

        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(1, new AttackMoveShipsCommand([foreign.Id], 20, Row)).Reason);
        Assert.Equal(CommandRejectReason.OutOfRange, sim.ExecuteNow(1, new AttackMoveShipsCommand([own.Id], -5, Row)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new AttackMoveShipsCommand([], 20, Row)).Reason);
        for (var i = 0; i < MaritimeRules.MaxOrdersPerShip; i++) Sea.Ok(sim, 1, new AttackMoveShipsCommand([own.Id], 20 + i, Row, Queue: true));
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new AttackMoveShipsCommand([own.Id], 20, Row, Queue: true)).Reason);

        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(1, new SetShipStanceCommand([foreign.Id], UnitStance.Hold)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new SetShipStanceCommand([own.Id], (UnitStance)99)).Reason);
        foreach (var stance in new[] { UnitStance.Normal, UnitStance.Defensive })
            Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new SetShipStanceCommand([own.Id, merchant.Id], stance)).Reason);
        Assert.Null(own.Stance);
        Sea.Ok(sim, 1, new SetShipStanceCommand([own.Id, merchant.Id], UnitStance.Passive));
        Assert.Equal((UnitStance.Passive, UnitStance.Passive), (own.Stance, merchant.Stance));

        // Defaults per type; the stance outlives the next order.
        Assert.Equal(UnitStance.Hold, ShipPursuitRules.StanceOf(foreign, sim.Content.GetShip(foreign.DefId)));
        Assert.Equal(UnitStance.Defensive, ShipPursuitRules.StanceOf(Ship(sim, 1, 50.5), sim.Content.GetShip("small_warship")));
        Sea.Ok(sim, 1, new MoveShipCommand([own.Id], 20, Row));
        Assert.Equal(UnitStance.Passive, own.Stance);
    }

    [Fact]
    public void Save_and_load_in_a_chase_and_on_the_way_back_continues_identically()
    {
        var sim = NewSim();
        var ship = Ship(sim, 1, 10.5);
        Prey(sim, 21.5);
        foreach (var kind in new[] { ShipOrderKind.Pursue, ShipOrderKind.ReturnToPost })
        {
            Assert.True(Sea.RunUntil(sim, () => Lead(ship) == kind && ship.X > 11.5, 2000), kind.ToString());
            var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
            Run(sim, 15);
            Run(loaded, 15);
            Assert.Equal(SaveGameSerializer.SerializeState(sim.State), SaveGameSerializer.SerializeState(loaded.State));
            if (kind == ShipOrderKind.Pursue) Prey(sim, 21.5); // the fight above is over: a fresh target for the way back
        }
        Assert.InRange(ship.X, 9, 12);
    }
}
