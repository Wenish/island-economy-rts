using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-071/DD-076: land combat, counters, towers and ships against units, orders and diplomacy.</summary>
public class LandCombatTests
{
    private static readonly TilePos TowerOrigin = new(50, 48);

    /// <summary>Player 1 founded, dev mode, at war with player 2 (AI paused).</summary>
    private static GameSimulation AtWar(ulong seed = 42)
    {
        var sim = Troops.NewSim(seed);
        Assert.True(sim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        return sim;
    }

    private static bool Alive(GameSimulation sim, UnitState u) => sim.State.Units.ContainsKey(u.Id);

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    /// <summary>A completed watchtower owned by <paramref name="owner"/> (forced into player 1's settlement).</summary>
    private static BuildingState Tower(GameSimulation sim, int owner, bool firing)
    {
        var b = Eco.Force(sim, "watchtower", TowerOrigin);
        b.OwnerId = owner;
        b.Enabled = firing;
        return b;
    }

    [Fact]
    public void Content_DefinesCombatTuning()
    {
        var mil = TestUtil.Content.Military;
        Assert.Equal((8.0, 0.5), (mil.IdleChaseDistance, mil.ShipVsUnitMultiplier));
        Assert.Equal(25, LandCombatRules.Damage(14, 1.75));
        Assert.Equal(12, LandCombatRules.Damage(30, 0.4));
    }

    [Fact]
    public void Cavalry_BeatsCannoneers()
    {
        var sim = AtWar();
        var cav = Troops.Spawn(sim, "cavalry", 1, Troops.WestX, Troops.RowY).Single();
        var gun = Troops.Spawn(sim, "cannoneer", 1, Troops.WestX + 4, Troops.RowY, owner: 2).Single();
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, gun) || !Alive(sim, cav), Ticks(30)));
        Assert.False(Alive(sim, gun));
        Assert.True(Alive(sim, cav));
        Assert.True(cav.Health >= 90 - 2 * 12, $"cavalry health {cav.Health}");
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitKilled && e.EntityId == gun.Id && e.Value == cav.Id && e.PlayerId == 2);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitAttacked && e.EntityId == cav.Id && e.Value == gun.Id && e.Message == "24");
    }

    [Fact]
    public void Musketeers_BeatCavalry()
    {
        var sim = AtWar();
        var musketeers = Troops.Spawn(sim, "musketeer", 3, Troops.WestX, Troops.RowY);
        var cavalry = Troops.Spawn(sim, "cavalry", 2, Troops.WestX + 6, Troops.RowY, owner: 2);
        Assert.True(Sea.RunUntil(sim, () => cavalry.All(c => !Alive(sim, c)) || musketeers.All(m => !Alive(sim, m)), Ticks(60)));
        Assert.All(cavalry, c => Assert.False(Alive(sim, c)));
        Assert.Contains(musketeers, m => Alive(sim, m));
    }

    [Fact]
    public void Cannoneers_DestroyATowerFasterThanInfantry()
    {
        int TicksToDestroy(string unitDef)
        {
            var sim = AtWar();
            var tower = Tower(sim, 2, firing: false);
            var unit = Troops.Spawn(sim, unitDef, 1, Troops.WestX, Troops.RowY).Single();
            Sea.Ok(sim, 1, new AttackBuildingUnitsCommand([unit.Id], tower.Id));
            var ticks = 0;
            while (!tower.IsRuin && ticks++ < Ticks(120)) sim.Tick();
            Assert.True(tower.IsRuin, $"{unitDef} did not destroy the tower");
            Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingDestroyed && e.EntityId == tower.Id && e.Value == unit.Id);
            Assert.Equal(0, unit.AttackTargetBuildingId);
            return ticks;
        }
        var cannoneer = TicksToDestroy("cannoneer");
        var infantry = TicksToDestroy("infantry");
        Assert.True(cannoneer * 3 < infantry, $"cannoneer {cannoneer} ticks, infantry {infantry} ticks");
    }

    [Fact]
    public void Watchtower_KillsHostileUnits()
    {
        var sim = AtWar();
        var tower = Tower(sim, 1, firing: true);
        var enemy = Troops.Spawn(sim, "infantry", 1, 51.5, 54.5, owner: 2).Single();
        Sea.Ok(sim, 2, new HoldUnitsCommand([enemy.Id]));
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, enemy), Ticks(30)));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitKilled && e.EntityId == enemy.Id && e.Value == tower.Id);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitAttacked && e.EntityId == tower.Id && e.Message == "16");
    }

    [Fact]
    public void Watchtower_PrefersTheUnitThatAttackedItsOwner()
    {
        var sim = AtWar();
        var tower = Tower(sim, 1, firing: true);
        var near = Troops.Spawn(sim, "infantry", 1, 51.5, 52.5, owner: 2).Single();
        var attacker = Troops.Spawn(sim, "infantry", 1, 51.5, 56.5, owner: 2).Single();
        Sea.Ok(sim, 2, new HoldUnitsCommand([near.Id, attacker.Id]));
        attacker.LastHitOwnerId = 1;
        attacker.LastHitTick = 1;
        sim.Tick();
        Assert.Equal(100, near.Health);
        Assert.Equal(100 - 16, attacker.Health);
    }

    [Fact]
    public void Warship_HitsAUnitOnTheBeach_AtHalfDamage()
    {
        var sim = AtWar();
        var nav = LandNavigation.For(sim);
        // A passable land tile with navigable water two tiles east of it.
        TilePos? beach = null;
        for (var y = 44; y <= 56 && beach is null; y++)
        for (var x = 54; x <= 62 && beach is null; x++)
        {
            var land = new TilePos(x, y);
            var water = new TilePos(x + 2, y);
            if (nav.IsPassable(land, 2) && sim.Map.InBounds(water) && TerrainInfo.IsWater(sim.Map.GetTerrain(water))
                && TerrainInfo.IsWater(sim.Map.GetTerrain(new TilePos(x + 3, y))))
                beach = land;
        }
        Assert.NotNull(beach);
        var b = beach!.Value;
        var enemy = Troops.Spawn(sim, "infantry", 1, b.X + 0.5, b.Y + 0.5, owner: 2).Single();
        Sea.Ok(sim, 2, new HoldUnitsCommand([enemy.Id]));
        var warship = GameSimulation.CreateShip(sim.State, sim.Content.GetShip("small_warship"), 1, b.X + 3.0, b.Y + 0.5, 0);
        warship.MountedCannons = 8; // 8 × 4 = 32 per broadside, 16 against units
        sim.Tick();
        Assert.Equal(100 - 16, enemy.Health);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.UnitAttacked && e.EntityId == warship.Id && e.Value == enemy.Id);
    }

    [Fact]
    public void AttackMove_FightsOnTheWay_ThenWalksOn()
    {
        var sim = AtWar();
        var squad = Troops.Spawn(sim, "infantry", 3, Troops.WestX, Troops.RowY);
        var enemy = Troops.Spawn(sim, "infantry", 1, Troops.WestX + 4, Troops.RowY, owner: 2).Single();
        Sea.Ok(sim, 2, new HoldUnitsCommand([enemy.Id]));
        Sea.Ok(sim, 1, new AttackMoveUnitsCommand(Troops.Ids(squad), Troops.EastX + 2, Troops.RowY));
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, enemy), Ticks(30)));
        Troops.RunUntilIdle(sim, squad.Where(u => Alive(sim, u)).ToList(), Ticks(30));
        Assert.All(squad, u => Assert.True(u.X > Troops.EastX - 1, $"unit {u.Id} stopped at {u.X:F2}"));
    }

    [Fact]
    public void Move_IgnoresEnemiesOnTheWay()
    {
        var sim = AtWar();
        var unit = Troops.Spawn(sim, "musketeer", 1, Troops.WestX, Troops.RowY).Single();
        var enemy = Troops.Spawn(sim, "infantry", 1, Troops.WestX + 4, Troops.RowY + 2.5, owner: 2).Single();
        Sea.Ok(sim, 2, new HoldUnitsCommand([enemy.Id]));
        Sea.Ok(sim, 1, new MoveUnitsCommand([unit.Id], Troops.EastX, Troops.RowY));
        for (var i = 0; i < Ticks(2); i++) sim.Tick();
        Assert.Equal(100, enemy.Health);
        Assert.Equal(0, unit.AttackTargetUnitId);
    }

    [Fact]
    public void Hold_StaysInPlace_AndOnlyFightsInRange()
    {
        var sim = AtWar();
        var holder = Troops.Spawn(sim, "infantry", 1, Troops.WestX, Troops.RowY).Single();
        var enemy = Troops.Spawn(sim, "infantry", 1, Troops.WestX + 4, Troops.RowY, owner: 2).Single();
        Sea.Ok(sim, 1, new HoldUnitsCommand([holder.Id]));
        Sea.Ok(sim, 2, new HoldUnitsCommand([enemy.Id]));
        var (x, y) = (holder.X, holder.Y);
        for (var i = 0; i < Ticks(3); i++) sim.Tick();
        Assert.Equal((x, y), (holder.X, holder.Y));
        Assert.Equal(100, enemy.Health);

        // Without hold the idle unit goes for the enemy in sight.
        Sea.Ok(sim, 1, new StopUnitsCommand([holder.Id]));
        Assert.True(Sea.RunUntil(sim, () => enemy.Health < 100, Ticks(6)));
        Assert.True(holder.X > x + 1);
    }

    [Fact]
    public void IdleUnit_ChasesAtMostTheLeashDistance_ThenReturns()
    {
        var sim = AtWar();
        var guard = Troops.Spawn(sim, "infantry", 1, Troops.WestX, Troops.RowY).Single();
        var (x, y) = (guard.X, guard.Y);
        var runner = Troops.Spawn(sim, "cavalry", 1, Troops.WestX + 3, Troops.RowY, owner: 2).Single();
        sim.Tick();
        // The cavalry flees south; the guard follows up to 8 tiles and then walks back.
        Sea.Ok(sim, 2, new MoveUnitsCommand([runner.Id], Troops.WestX + 3, Troops.RowY + 12));
        var maxAway = 0.0;
        for (var i = 0; i < Ticks(25); i++)
        {
            sim.Tick();
            maxAway = Math.Max(maxAway, UnitRules.Distance(guard.X, guard.Y, x, y));
        }
        Assert.True(maxAway is > 1 and < 9.5, $"max distance {maxAway:F2}");
        Assert.True(UnitRules.Distance(guard.X, guard.Y, x, y) < 1.0, $"guard at {guard.X:F2},{guard.Y:F2}");
    }

    [Fact]
    public void Peace_NoCombat()
    {
        var sim = Troops.NewSim();
        var mine = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        var theirs = Troops.Spawn(sim, "infantry", 2, Troops.WestX + 1.5, Troops.RowY, owner: 2);
        var tower = Tower(sim, 1, firing: true);
        for (var i = 0; i < Ticks(5); i++) sim.Tick();
        Assert.All(mine.Concat(theirs), u => Assert.Equal(100, u.Health));
        Assert.DoesNotContain(sim.PendingEvents, e => e.Type == SimEventType.UnitAttacked);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new AttackUnitCommand(Troops.Ids(mine), theirs[0].Id)).Reason);
        _ = tower;
    }

    [Fact]
    public void AttackUnit_ChasesBeyondSight_AndKills()
    {
        var sim = AtWar();
        var squad = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        var enemy = Troops.Spawn(sim, "musketeer", 1, Troops.EastX + 4, Troops.RowY, owner: 2).Single();
        Sea.Ok(sim, 2, new HoldUnitsCommand([enemy.Id]));
        Sea.Ok(sim, 1, new AttackUnitCommand(Troops.Ids(squad), enemy.Id));
        Assert.All(squad, u => Assert.Equal(enemy.Id, u.AttackTargetUnitId));
        Assert.True(Sea.RunUntil(sim, () => !Alive(sim, enemy), Ticks(40)));
        Assert.All(squad, u => Assert.Equal(0, u.AttackTargetUnitId));
    }

    [Fact]
    public void AttackCommands_RejectInvalidTargets()
    {
        var sim = AtWar();
        var mine = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        var theirs = Troops.Spawn(sim, "infantry", 1, Troops.EastX, Troops.RowY, owner: 2).Single();
        var kontor = sim.State.Buildings.Values.First(b => b.DefId == "trading_post");
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new AttackUnitCommand(Troops.Ids(mine), mine[1].Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new AttackUnitCommand(Troops.Ids(mine), 999_999)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.Validate(2, new AttackUnitCommand(Troops.Ids(mine), theirs.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new AttackBuildingUnitsCommand(Troops.Ids(mine), kontor.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.Validate(1, new AttackBuildingUnitsCommand(Troops.Ids(mine), 999_999)).Reason);
        var ownTower = Tower(sim, 1, firing: false);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new AttackBuildingUnitsCommand(Troops.Ids(mine), ownTower.Id)).Reason);
        Assert.True(sim.Validate(1, new AttackUnitCommand(Troops.Ids(mine), theirs.Id)).Success);
    }

    // ---- DD-077: attacking ships from the shore ----

    /// <summary>Easternmost passable land tile per row of the troops' island with open water 2 and 3 tiles east.</summary>
    private static List<TilePos> EastBeaches(GameSimulation sim)
    {
        var nav = LandNavigation.For(sim);
        var home = LandNavigation.TileAt(Troops.EastX, Troops.RowY);
        var island = sim.Map.GetIslandIndex(home);
        var component = nav.IslandComponentOf(home);
        bool Water(int x, int y) => sim.Map.InBounds(new TilePos(x, y)) && TerrainInfo.IsWater(sim.Map.GetTerrain(new TilePos(x, y)));
        var beaches = new List<TilePos>();
        for (var y = 30; y <= 70; y++)
        for (var x = 80; x >= 40; x--)
        {
            var land = new TilePos(x, y);
            if (!sim.Map.InBounds(land) || sim.Map.GetIslandIndex(land) != island || nav.IslandComponentOf(land) != component) continue;
            if (!nav.IsPassable(land, 1) || !Water(x + 2, y) || !Water(x + 3, y)) continue;
            beaches.Add(land);
            break;
        }
        return beaches;
    }

    private static TilePos BeachNearRow(List<TilePos> beaches) => beaches.OrderBy(b => Math.Abs(b.Y + 0.5 - Troops.RowY)).ThenBy(b => b.Y).First();

    /// <summary>An unarmed large warship of <paramref name="owner"/> just off the beach.</summary>
    private static ShipState ShipOff(GameSimulation sim, TilePos beach, int owner = 2)
    {
        var ship = GameSimulation.CreateShip(sim.State, sim.Content.GetShip("large_warship"), owner, beach.X + 3.0, beach.Y + 0.5, 0);
        ship.MountedCannons = 0;
        return ship;
    }

    private static double ShipReach(GameSimulation sim, UnitState u, ShipState s) =>
        LandCombatRules.ReachDistance(sim.Content.GetUnit(u.DefId), u.X, u.Y, s);

    [Fact]
    public void AttackShip_MusketeerWalksToTheShore_AndDamagesAHostileShip()
    {
        var sim = AtWar();
        var beach = BeachNearRow(EastBeaches(sim));
        var ship = ShipOff(sim, beach);
        var musketeer = Troops.Spawn(sim, "musketeer", 1, beach.X - 5.5, beach.Y + 0.5).Single();
        var infantry = Troops.Spawn(sim, "infantry", 1, beach.X - 5.5, beach.Y + 2.5).Single();
        Assert.True(ShipReach(sim, musketeer, ship) > 4.0);
        Sea.Ok(sim, 1, new AttackShipUnitsCommand([musketeer.Id, infantry.Id], ship.Id));
        Assert.Equal(ship.Id, musketeer.AttackTargetShipId);
        Assert.Equal(UnitOrderKind.Chase, musketeer.Orders.Single().Kind);
        Assert.Equal(0, infantry.AttackTargetShipId);
        Assert.Equal(UnitOrderKind.Move, infantry.Orders.Single().Kind);

        var max = ship.Health;
        Assert.True(Sea.RunUntil(sim, () => ship.Health < max, Ticks(20)), $"musketeer at {musketeer.X:F2},{musketeer.Y:F2}");
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.ShipAttacked && e.EntityId == musketeer.Id && e.Value == ship.Id);
        Assert.True(ShipReach(sim, musketeer, ship) <= 4.0);
        Assert.Equal(max, ship.Health + LandCombatRules.Damage(14, sim.Content.GetUnit("musketeer").VsShip));
        Troops.RunUntilIdle(sim, [infantry], Ticks(20));
        Assert.True(UnitRules.Distance(infantry.X, infantry.Y, ship.X, ship.Y) < 5.0, $"infantry at {infantry.X:F2},{infantry.Y:F2}");
    }

    [Fact]
    public void AttackShip_RejectsInvalidOrders()
    {
        var sim = AtWar();
        var beach = BeachNearRow(EastBeaches(sim));
        var hostile = ShipOff(sim, beach);
        var own = ShipOff(sim, beach, owner: 1);
        var infantry = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        var musketeer = Troops.Spawn(sim, "musketeer", 1, Troops.WestX, Troops.RowY + 3).Single();
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new AttackShipUnitsCommand(Troops.Ids(infantry), hostile.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.Validate(1, new AttackShipUnitsCommand([musketeer.Id], own.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.Validate(1, new AttackShipUnitsCommand([musketeer.Id], 999_999)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.Validate(2, new AttackShipUnitsCommand([musketeer.Id], own.Id)).Reason);
        Assert.True(sim.Validate(1, new AttackShipUnitsCommand([musketeer.Id, infantry[0].Id], hostile.Id)).Success);

        var peace = Troops.NewSim();
        var peaceShip = ShipOff(peace, BeachNearRow(EastBeaches(peace)));
        var peaceUnit = Troops.Spawn(peace, "musketeer", 1, Troops.WestX, Troops.RowY).Single();
        Assert.Equal(CommandRejectReason.InvalidTarget, peace.Validate(1, new AttackShipUnitsCommand([peaceUnit.Id], peaceShip.Id)).Reason);
    }

    [Fact]
    public void AttackShip_FollowsTheShipAlongTheCoast()
    {
        var sim = AtWar();
        var beaches = EastBeaches(sim);
        var first = BeachNearRow(beaches);
        var second = beaches.Where(b => Math.Abs(b.Y - first.Y) is >= 6 and <= 10).OrderBy(b => Math.Abs(b.Y - first.Y)).ThenBy(b => b.Y).First();
        var ship = ShipOff(sim, first);
        var musketeer = Troops.Spawn(sim, "musketeer", 1, first.X - 4.5, first.Y + 0.5).Single();
        Sea.Ok(sim, 1, new AttackShipUnitsCommand([musketeer.Id], ship.Id));
        var max = ship.Health;
        Assert.True(Sea.RunUntil(sim, () => ship.Health < max, Ticks(20)));

        (ship.X, ship.Y) = (second.X + 3.0, second.Y + 0.5);
        Assert.True(ShipReach(sim, musketeer, ship) > 4.0);
        var health = ship.Health;
        Assert.True(Sea.RunUntil(sim, () => ship.Health < health, Ticks(30)), $"musketeer at {musketeer.X:F2},{musketeer.Y:F2}");
        Assert.True(ShipReach(sim, musketeer, ship) <= 4.0);
        Assert.Equal(ship.Id, musketeer.AttackTargetShipId);
    }

    [Fact]
    public void AttackShip_KeepsTheTargetOutOfRange_AndDropsItWhenSunk()
    {
        var sim = AtWar();
        var beach = BeachNearRow(EastBeaches(sim));
        var ship = ShipOff(sim, beach);
        var max = ship.Health;
        var musketeer = Troops.Spawn(sim, "musketeer", 1, beach.X - 4.5, beach.Y + 0.5).Single();
        Sea.Ok(sim, 1, new AttackShipUnitsCommand([musketeer.Id], ship.Id));
        (ship.X, ship.Y) = (beach.X + 12.0, beach.Y + 0.5);
        for (var i = 0; i < Ticks(10); i++) sim.Tick();
        Assert.Equal(ship.Id, musketeer.AttackTargetShipId);
        Assert.Equal(max, ship.Health);
        Assert.True(ShipReach(sim, musketeer, ship) > 4.0);

        (ship.X, ship.Y) = (beach.X + 3.0, beach.Y + 0.5);
        ship.Health = 1;
        Assert.True(Sea.RunUntil(sim, () => !sim.State.Ships.ContainsKey(ship.Id), Ticks(20)));
        sim.Tick();
        Assert.Equal(0, musketeer.AttackTargetShipId);
        Assert.Empty(musketeer.Orders);
    }

    [Fact]
    public void AttackShip_SaveLoad_ContinuesIdentically()
    {
        var sim = AtWar();
        var beach = BeachNearRow(EastBeaches(sim));
        var ship = ShipOff(sim, beach);
        var squad = Troops.Spawn(sim, "musketeer", 2, beach.X - 6.5, beach.Y + 0.5);
        Sea.Ok(sim, 1, new AttackShipUnitsCommand(Troops.Ids(squad), ship.Id));
        for (var i = 0; i < Ticks(2); i++) sim.Tick();
        Assert.All(squad, u => Assert.Equal(UnitOrderKind.Chase, u.Orders[0].Kind));
        var loaded = Troops.Reload(sim);
        for (var i = 0; i < Ticks(15); i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.True(ship.Health < sim.Content.GetShip("large_warship").MaxHealth);
        Assert.Equal(ship.Health, loaded.State.Ships[ship.Id].Health);
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));
    }

    [Fact]
    public void SaveLoad_MidFight_ContinuesIdentically()
    {
        var sim = AtWar();
        var squad = Troops.Spawn(sim, "infantry", 3, Troops.WestX, Troops.RowY);
        Troops.Spawn(sim, "musketeer", 2, Troops.WestX + 7, Troops.RowY, owner: 2);
        Sea.Ok(sim, 1, new AttackMoveUnitsCommand(Troops.Ids(squad), Troops.EastX + 2, Troops.RowY));
        for (var i = 0; i < Ticks(3); i++) sim.Tick();
        Assert.Contains(sim.State.Units.Values, u => u.Health < sim.Content.GetUnit(u.DefId).MaxHealth);
        var loaded = Troops.Reload(sim);
        for (var i = 0; i < Ticks(10); i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));
    }
}
