using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-156: cannonballs lead their target, do their damage where they land, can miss and have a small splash.</summary>
public class CannonballTests(ITestOutputHelper output)
{
    /// <summary>Open water of archipelago_01 from x = 3 to 60 (see ShipPursuitTests).</summary>
    private const double SeaRow = 5.5;
    private const double X = Troops.WestX + 4, Y = Troops.RowY;

    private static GameSimulation AtWar()
    {
        var sim = Troops.NewSim();
        Sea.Ok(sim, 1, new DeclareWarCommand(2));
        return sim;
    }

    private static CannonballRules.Shooter Gun(int owner, double x, double y, int id = 0) => new(owner, CannonSource.Unit, id, "cannoneer", x, y);

    /// <summary>A unit that does nothing on its own.</summary>
    private static UnitState Dummy(GameSimulation sim, double x, double y, int owner = 2, string unit = "infantry")
    {
        var u = Troops.Spawn(sim, unit, 1, x, y, owner).Single();
        u.Stance = UnitStance.Passive;
        return u;
    }

    private static ShipState Ship(GameSimulation sim, int owner, double x, double y, string defId = "large_trading_ship") =>
        GameSimulation.CreateShip(sim.State, sim.Content.GetShip(defId), owner, x, y, 0);

    private static void Land(GameSimulation sim) => Assert.True(Sea.RunUntil(sim, () => sim.State.Cannonballs.Count == 0, 60));

    private static void FireAt(GameSimulation sim, UnitState target, double x, double y) => CannonballRules.FireAtUnit(sim, Gun(1, x, y), target, 30);

    // ---- flight and leading ----

    [Fact]
    public void Cannoneer_DoesItsDamageWhenTheBallLands()
    {
        var sim = AtWar();
        var gun = Troops.Spawn(sim, "cannoneer", 1, X - 4, Y).Single();
        var enemy = Dummy(sim, X, Y);
        Assert.True(Sea.RunUntil(sim, () => sim.State.Cannonballs.Count > 0, 20));
        var ball = sim.State.Cannonballs.Values.Single();
        Assert.Equal((gun.Id, enemy.Id, 1, "cannoneer"), (ball.ShooterId, ball.TargetId, ball.OwnerId, ball.UnitDefId));
        Assert.InRange(ball.ImpactTick - ball.LaunchTick, 7, 9); // 4 tiles at 10 tiles/s
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.CannonFired && e.EntityId == gun.Id && e.Value == enemy.Id);
        while (sim.State.Tick < ball.ImpactTick - 1) sim.Tick();
        Assert.Equal(100, enemy.Health);
        Assert.DoesNotContain(sim.PendingEvents, e => e.Type == SimEventType.UnitAttacked);
        sim.Tick();
        Assert.Equal(100 - 12, enemy.Health);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitAttacked && e.EntityId == gun.Id && e.Value == enemy.Id && e.Message == "12");
        Assert.Equal(gun.Id, enemy.LastAttackedByUnitId);
    }

    [Theory]
    [InlineData("infantry")]
    [InlineData("cavalry")]
    public void WalkingUnit_IsLed_AndHitInFull(string unit)
    {
        var sim = AtWar();
        var enemy = Dummy(sim, Troops.WestX, Y, unit: unit);
        var health = enemy.Health;
        Sea.Ok(sim, 2, new MoveUnitsCommand([enemy.Id], Troops.EastX, Y));
        sim.RunTicks(15);
        Assert.Equal(sim.Content.GetUnit(unit).Speed, enemy.Speed, 6);
        FireAt(sim, enemy, X, Y + 5);
        var ball = sim.State.Cannonballs.Values.Single();
        Assert.True(ball.ToX > enemy.X + 0.5, "aimed at where the unit is, not where it will be");
        Land(sim);
        Assert.Equal(ball.ToX, enemy.X, 1);
        Assert.Equal(health - 12, enemy.Health);
    }

    [Fact]
    public void UnitThatTurnsAfterTheShot_GetsAway_OneThatStopsNearTheGunIsGrazed()
    {
        int Lost(double distance, Func<GameSimulation, UnitState, IGameCommand> reaction)
        {
            var sim = AtWar();
            var enemy = Dummy(sim, Troops.WestX, Y);
            Sea.Ok(sim, 2, new MoveUnitsCommand([enemy.Id], Troops.EastX, Y));
            sim.RunTicks(30);
            FireAt(sim, enemy, enemy.X, Y + distance);
            Sea.Ok(sim, 2, reaction(sim, enemy));
            Land(sim);
            return 100 - enemy.Health;
        }
        Assert.Equal(0, Lost(5, (_, u) => new MoveUnitsCommand([u.Id], u.X - 5, Y)));
        Assert.Equal(0, Lost(6, (_, u) => new StopUnitsCommand([u.Id])));
        Assert.InRange(Lost(2, (_, u) => new StopUnitsCommand([u.Id])), 1, 11);
    }

    [Fact]
    public void SailingShip_TakesTheWholeBroadside_UnlessItTurnsAway()
    {
        int Lost(bool turns)
        {
            var sim = AtWar();
            var ship = Ship(sim, 2, 10.5, SeaRow, "small_trading_ship");
            Sea.Ok(sim, 2, new MoveShipCommand([ship.Id], 58.5, SeaRow));
            sim.RunTicks(100);
            Assert.True(ship.Speed > 2.9);
            var gun = new CannonballRules.Shooter(1, CannonSource.Ship, 0, null, ship.X - 7, SeaRow);
            CannonballRules.FireAtShip(sim, gun, ship, 32, CannonballRules.BroadsideBalls(sim, 8));
            Assert.Equal(4, sim.State.Cannonballs.Count);
            if (turns) Sea.Ok(sim, 2, new MoveShipCommand([ship.Id], ship.X - 8, SeaRow));
            Land(sim);
            return 100 - ship.Health;
        }
        Assert.Equal(32, Lost(false));
        Assert.InRange(Lost(true), 0, 24);
    }

    // ---- splash ----

    [Fact]
    public void DamageShare_FallsFromTheMiddleToTheEdge()
    {
        var def = TestUtil.Content.Military.Cannonball;
        Assert.Equal(1, CannonballRules.DamageShare(def, -0.4));
        Assert.Equal(1, CannonballRules.DamageShare(def, def.FullDamageRadius));
        Assert.Equal(def.EdgeDamageFraction, CannonballRules.DamageShare(def, def.SplashRadius), 6);
        Assert.Equal(0, CannonballRules.DamageShare(def, def.SplashRadius + 0.01));
        var last = 1.0;
        for (var d = def.FullDamageRadius + 0.04; d <= def.SplashRadius; d += 0.04)
        {
            var share = CannonballRules.DamageShare(def, d);
            Assert.True(share < last);
            last = share;
        }
    }

    [Fact]
    public void Splash_HitsEnemiesAround_LessFurtherOut_NeverOwnOrNeutralUnits()
    {
        var sim = AtWar();
        var middle = Dummy(sim, X, Y);
        var near = Dummy(sim, X + 0.5, Y);
        var edge = Dummy(sim, X, Y + 0.65);
        var outside = Dummy(sim, X, Y - 1.2);
        var own = Dummy(sim, X - 0.5, Y, owner: 1);
        FireAt(sim, middle, X - 5, Y);
        Land(sim);
        Assert.Equal(88, middle.Health);
        Assert.InRange(near.Health, 89, 95);
        Assert.InRange(edge.Health, near.Health + 1, 99);
        Assert.Equal(100, outside.Health);
        Assert.Equal(100, own.Health);

        // Player 2 fires at the own unit among its comrades: only that one is hit.
        var before = middle.Health;
        CannonballRules.FireAtUnit(sim, Gun(2, X - 5, Y), own, 30);
        Land(sim);
        Assert.Equal((88, before), (own.Health, middle.Health));
    }

    [Fact]
    public void Broadside_SharesItsDamageAmongTheBalls()
    {
        var sim = AtWar();
        for (var cannons = 1; cannons <= 16; cannons++)
        {
            var ship = Ship(sim, 2, 20.5, SeaRow);
            var balls = CannonballRules.BroadsideBalls(sim, cannons);
            Assert.Equal(Math.Min(4, (cannons + 1) / 2), balls);
            CannonballRules.FireAtShip(sim, new(1, CannonSource.Ship, 0, null, 14.5, SeaRow), ship, cannons * 4, balls);
            Assert.Equal((balls, cannons * 4), (sim.State.Cannonballs.Count, sim.State.Cannonballs.Values.Sum(b => b.Damage)));
            Land(sim);
            Assert.Equal(160 - cannons * 4, ship.Health); // a ship lying still takes all of it
            sim.State.Ships.Remove(ship.Id);
        }
    }

    [Fact]
    public void Ship_IsHitAlongItsWholeHull()
    {
        var sim = AtWar();
        var ship = Ship(sim, 2, 20.5, SeaRow, "large_warship"); // 3.14 x 1.10, bow towards +X
        Assert.True(CannonballRules.DistanceToHull(sim, ship, 21.9, SeaRow) < 0);
        Assert.Equal(0.45, CannonballRules.DistanceToHull(sim, ship, 20.5, SeaRow + 1), 6);
        ship.Rotation = Math.PI / 2;
        Assert.True(CannonballRules.DistanceToHull(sim, ship, 21.9, SeaRow) > 0.5);
        Assert.True(CannonballRules.DistanceToHull(sim, ship, 20.5, SeaRow + 1.4) < 0);
    }

    [Fact]
    public void Building_TakesDirectHitsOnly_UnitsBesideItAreSplashed()
    {
        var sim = AtWar();
        var origin = new TilePos((int)X, (int)Y);
        var walls = new[] { origin, new TilePos(origin.X, origin.Y + 1), new TilePos(origin.X, origin.Y - 1) }.Select(o => Eco.Force(sim, "wall", o)).ToList();
        var guard = Dummy(sim, X - 0.75, Y, owner: 1);
        var def = sim.Content.GetBuilding("wall");
        CannonballRules.FireAtBuilding(sim, Gun(2, X - 5, Y), walls[0], def, 30);
        Land(sim);
        Assert.Equal([90, 0, 0], walls.Select(w => w.Damage));
        Assert.InRange(guard.Health, 89, 99);
        CannonballRules.FireAtBuilding(sim, new(2, CannonSource.Ship, 0, null, X - 5, Y), walls[0], def, 32, 4);
        Land(sim);
        Assert.Equal([90 + 32, 0, 0], walls.Select(w => w.Damage));
    }

    // ---- what counts on impact ----

    [Fact]
    public void Peace_StopsBallsInTheAir_ADeadShooterDoesNot()
    {
        var sim = AtWar();
        var enemy = Dummy(sim, X, Y);
        FireAt(sim, enemy, X - 5, Y);
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.Peace, 1);
        Land(sim);
        Assert.Equal(100, enemy.Health);

        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.War, 1);
        var gun = Troops.Spawn(sim, "cannoneer", 1, X - 5, Y).Single();
        CannonballRules.FireAtUnit(sim, Gun(1, gun.X, gun.Y, gun.Id), enemy, 30);
        LandCombatRules.KillUnit(sim, gun, 0);
        Land(sim);
        Assert.Equal(88, enemy.Health);
    }

    [Fact]
    public void WhiteFlag_StopsPirateBallsInTheAir()
    {
        var sim = AtWar();
        var crew = new PirateCrewState { Id = -1 };
        sim.State.PirateCrews.Add(crew);
        Assert.True(DiplomacyRules.AreHostile(sim, crew.Id, 1));
        var ship = Ship(sim, 1, 20.5, SeaRow);
        var pirate = new CannonballRules.Shooter(crew.Id, CannonSource.Ship, 0, null, 14.5, SeaRow);
        CannonballRules.FireAtShip(sim, pirate, ship, 40, 4);
        Land(sim);
        Assert.Equal(120, ship.Health);
        CannonballRules.FireAtShip(sim, pirate, ship, 40, 4);
        ship.SurrenderedUntilTick = sim.State.Tick + 1000;
        Land(sim);
        Assert.Equal(120, ship.Health);
    }

    [Fact]
    public void KillByABall_ShooterTakesTheNextTargetInTheSameTick()
    {
        var sim = AtWar();
        var gun = Troops.Spawn(sim, "cannoneer", 1, X - 4, Y).Single();
        var first = Dummy(sim, X, Y);
        var second = Dummy(sim, X, Y + 3);
        first.Health = 5;
        Assert.True(Sea.RunUntil(sim, () => !sim.State.Units.ContainsKey(first.Id), 100));
        Assert.Equal(second.Id, gun.AttackTargetUnitId);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitKilled && e.EntityId == first.Id && e.Value == gun.Id);
    }

    [Fact]
    public void SaveLoad_WithBallsInTheAir_ContinuesIdentically()
    {
        var sim = AtWar();
        var enemies = Troops.Spawn(sim, "infantry", 5, Troops.EastX, Y, owner: 2);
        Troops.Spawn(sim, "cannoneer", 3, Troops.WestX - 1, Y);
        Sea.Ok(sim, 2, new AttackMoveUnitsCommand(Troops.Ids(enemies), Troops.WestX, Y));
        Assert.True(Sea.RunUntil(sim, () => sim.State.Cannonballs.Count >= 2, 200));
        sim.RunTicks(3);
        Assert.NotEmpty(sim.State.Cannonballs);
        var loaded = Troops.Reload(sim);
        Assert.Equal(sim.State.Cannonballs.Count, loaded.State.Cannonballs.Count);
        for (var i = 0; i < 200; i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitAttacked);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    // ---- balance ----

    /// <summary>Health the enemies lost within 20 s to <paramref name="count"/> shooters, who stand right behind a line of own infantry
    /// that holds them up. Nobody dies, so the numbers compare the shooters alone.</summary>
    private static int DamageDealt(string shooter, int count, string enemy, int enemies, double spacing)
    {
        var sim = AtWar();
        var line = Troops.Spawn(sim, "infantry", 5, Troops.WestX + 1.5, Y);
        var guns = Troops.Spawn(sim, shooter, count, Troops.WestX, Y);
        var foes = new List<UnitState>();
        var side = (int)Math.Ceiling(Math.Sqrt(enemies));
        for (var i = 0; i < enemies; i++)
            foes.AddRange(Troops.Spawn(sim, enemy, 1, Troops.EastX + 1 + i / side * spacing, Y + (i % side - (side - 1) / 2.0) * spacing, owner: 2));
        for (var i = 0; i < line.Count; i++) (line[i].X, line[i].Y) = (Troops.WestX + 1.5, Y + (i - 2) * 0.6);
        for (var i = 0; i < count; i++) (guns[i].X, guns[i].Y) = (Troops.WestX, Y + (i - (count - 1) / 2.0) * 0.6);
        foreach (var u in sim.State.Units.Values) u.Health = 1_000_000;
        Sea.Ok(sim, 1, new HoldUnitsCommand(Troops.Ids(line.Concat(guns))));
        Sea.Ok(sim, 2, new AttackMoveUnitsCommand(Troops.Ids(foes), Troops.WestX, Y));
        var ids = guns.Select(g => g.Id).ToHashSet();
        var dealt = 0;
        for (var i = 0; i < SimTime.SecondsToTicks(20); i++)
        {
            sim.Tick();
            dealt += sim.DrainEvents().Where(e => e.Type == SimEventType.UnitAttacked && ids.Contains(e.EntityId)).Sum(e => int.Parse(e.Message!));
        }
        return dealt;
    }

    [Theory]
    [InlineData("infantry", 12, 0.6)]
    [InlineData("infantry", 6, 1.5)]
    [InlineData("cavalry", 9, 0.6)]
    public void Cannoneers_AreNotBetterAgainstUnitsThanMusketeersOfTheSameCost(string enemy, int enemies, double spacing)
    {
        // 3 cannoneers and 5 musketeers cost 300 coins each.
        var cannoneers = DamageDealt("cannoneer", 3, enemy, enemies, spacing);
        var musketeers = DamageDealt("musketeer", 5, enemy, enemies, spacing);
        output.WriteLine($"{enemies} {enemy} at {spacing}: cannoneers {cannoneers}, musketeers {musketeers}");
        Assert.InRange(cannoneers, 1, musketeers);
    }
}
