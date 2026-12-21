using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>Land unit test helpers on west_isle of archipelago_01 (open grass around <see cref="Sites.InlandGrass"/>).</summary>
internal static class Troops
{
    public const double WestX = 46.5;
    public const double EastX = 54.5;
    public const double RowY = 48.5;

    /// <summary>Player 1's settlement founded, dev mode on.</summary>
    public static GameSimulation NewSim(ulong seed = 42)
    {
        var sim = Sites.Founded(seed);
        sim.State.Match.DevMode = true;
        return sim;
    }

    public static List<UnitState> Spawn(GameSimulation sim, string defId, int count, double x, double y, int owner = 1)
    {
        var before = sim.State.Units.Keys.ToHashSet();
        Sea.Ok(sim, owner, new DevSpawnUnitsCommand(owner, defId, count, x, y));
        return sim.State.Units.Values.Where(u => !before.Contains(u.Id)).ToList();
    }

    public static List<int> Ids(IEnumerable<UnitState> units) => units.Select(u => u.Id).ToList();

    public static bool AllIdle(IEnumerable<UnitState> units) => units.All(u => u.Orders.Count == 0);

    public static void RunUntilIdle(GameSimulation sim, IReadOnlyCollection<UnitState> units, int maxTicks = 2000) =>
        Assert.True(Sea.RunUntil(sim, () => AllIdle(units), maxTicks),
            "units did not arrive: " + string.Join(", ", units.Where(u => u.Orders.Count > 0).Select(u => $"{u.Id}@{u.X:F2},{u.Y:F2}")));

    public static double MinPairDistance(IReadOnlyList<UnitState> units)
    {
        var min = double.MaxValue;
        for (var i = 0; i < units.Count; i++)
        for (var j = i + 1; j < units.Count; j++)
            min = Math.Min(min, UnitRules.Distance(units[i].X, units[i].Y, units[j].X, units[j].Y));
        return min;
    }

    public static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    public static string UnitsJson(GameSimulation sim) =>
        System.Text.Json.JsonSerializer.Serialize(sim.State.Units, SaveGameSerializer.JsonOptions);
}

/// <summary>DD-071/DD-074: unit movement, formation, separation, blocking, path budget and save continuation.</summary>
public class UnitMovementTests
{
    [Fact]
    public void SingleUnit_WalksStraightToTheTarget_AndFacesItsWay()
    {
        var sim = Troops.NewSim();
        var unit = Troops.Spawn(sim, "infantry", 1, Troops.WestX, Troops.RowY).Single();
        Assert.Equal((Troops.WestX, Troops.RowY), (unit.X, unit.Y));
        Sea.Ok(sim, 1, new MoveUnitsCommand([unit.Id], Troops.EastX, Troops.RowY + 3));
        Assert.Single(unit.Orders);
        sim.Tick();
        Assert.False(unit.PathRequested);
        Assert.Equal(2, unit.Waypoints.Count); // start + target: a straight diagonal without stairs

        var ticks = 0;
        while (unit.Orders.Count > 0 && ticks++ < 400) sim.Tick();
        Assert.Empty(unit.Orders);
        Assert.True(UnitRules.Distance(unit.X, unit.Y, Troops.EastX, Troops.RowY + 3) <= UnitRules.ArrivalRadius);
        var expected = Math.Atan2(3, 8) * 180 / Math.PI;
        Assert.InRange(unit.Rotation, expected - 1, expected + 1);
        // 8.5 tiles at 1.6 tiles/s ≈ 107 ticks plus turning.
        Assert.InRange(ticks, 100, 130);
    }

    [Fact]
    public void Group_ArrivesInBlockFormation_MeleeInFront_NoTwoOnTheSamePoint()
    {
        var sim = Troops.NewSim();
        var infantry = Troops.Spawn(sim, "infantry", 4, Troops.WestX, Troops.RowY - 2);
        var musketeers = Troops.Spawn(sim, "musketeer", 4, Troops.WestX, Troops.RowY + 2);
        var all = infantry.Concat(musketeers).ToList();
        Sea.Ok(sim, 1, new MoveUnitsCommand(Troops.Ids(all), Troops.EastX, Troops.RowY, DirX: 1, DirY: 0, Width: 4));
        Assert.All(all, u => Assert.Equal(sim.Content.GetUnit("musketeer").Speed, u.Orders[0].MaxSpeed)); // slowest
        Troops.RunUntilIdle(sim, all);

        Assert.True(Troops.MinPairDistance(all) >= 0.38, $"min distance {Troops.MinPairDistance(all):F3}");
        Assert.True(infantry.Min(u => u.X) > musketeers.Max(u => u.X), "melee units stand in front (east) of ranged units");
        Assert.InRange(all.Average(u => u.X), Troops.EastX - 0.3, Troops.EastX + 0.3);
        Assert.InRange(all.Average(u => u.Y), Troops.RowY - 0.3, Troops.RowY + 0.3);
        var nav = LandNavigation.For(sim);
        Assert.All(all, u => Assert.True(nav.IsPassable(u.Tile, 1)));
    }

    [Fact]
    public void LineFormation_StandsInOneRowAcrossTheFacing()
    {
        var sim = Troops.NewSim();
        var units = Troops.Spawn(sim, "infantry", 5, Troops.WestX, Troops.RowY);
        Sea.Ok(sim, 1, new SetFormationCommand(Troops.Ids(units), UnitFormation.Line));
        Assert.All(units, u => Assert.Equal(UnitFormation.Line, u.Formation));
        Sea.Ok(sim, 1, new MoveUnitsCommand(Troops.Ids(units), Troops.EastX, Troops.RowY, DirX: 1, DirY: 0));
        Troops.RunUntilIdle(sim, units);
        Assert.True(units.Max(u => u.X) - units.Min(u => u.X) < 0.3, "one row");
        Assert.InRange(units.Max(u => u.Y) - units.Min(u => u.Y), 2.2, 2.6); // 4 gaps of 0.6
    }

    [Fact]
    public void Group_WalksAtTheSpeedOfItsSlowestUnit_UnlessFormationIsOff()
    {
        var sim = Troops.NewSim();
        var cav = Troops.Spawn(sim, "cavalry", 1, Troops.WestX, Troops.RowY).Single();
        var gun = Troops.Spawn(sim, "cannoneer", 1, Troops.WestX, Troops.RowY + 1).Single();
        Sea.Ok(sim, 1, new MoveUnitsCommand([cav.Id, gun.Id], Troops.EastX, Troops.RowY));
        for (var i = 0; i < 60; i++) sim.Tick();
        Assert.InRange(cav.X - gun.X, -0.3, 0.3);

        Sea.Ok(sim, 1, new MoveUnitsCommand([cav.Id, gun.Id], Troops.WestX, Troops.RowY, Formation: false));
        Assert.All(new[] { cav, gun }, u => Assert.Equal(0, u.Orders[0].MaxSpeed));
        var (cx, gx) = (cav.X, gun.X);
        for (var i = 0; i < 20; i++) sim.Tick();
        Assert.True(cx - cav.X > (gx - gun.X) * 1.8, "cavalry runs at its own speed without formation");
    }

    [Fact]
    public void Separation_PushesStackedUnitsApart_OntoPassableGround()
    {
        var sim = Troops.NewSim();
        var def = sim.Content.GetUnit("infantry");
        var a = GameSimulation.CreateUnit(sim.State, def, 1, Troops.WestX, Troops.RowY, 0);
        var b = GameSimulation.CreateUnit(sim.State, def, 1, Troops.WestX, Troops.RowY, 0);
        var cavDef = sim.Content.GetUnit("cavalry");
        var c = GameSimulation.CreateUnit(sim.State, cavDef, 2, Troops.WestX + 0.1, Troops.RowY, 0);
        for (var i = 0; i < 40; i++) sim.Tick();
        var units = new List<UnitState> { a, b, c };
        Assert.True(UnitRules.Distance(a.X, a.Y, b.X, b.Y) >= 2 * def.Radius - 1e-6);
        Assert.True(UnitRules.Distance(a.X, a.Y, c.X, c.Y) >= def.Radius + cavDef.Radius - 1e-6);
        Assert.True(UnitRules.Distance(b.X, b.Y, c.X, c.Y) >= def.Radius + cavDef.Radius - 1e-6);
        var nav = LandNavigation.For(sim);
        Assert.All(units, u => Assert.True(nav.IsPassable(u.Tile, u.OwnerId)));
    }

    [Fact]
    public void Units_NeverEnterBuildings_AndReplanWhenABuildingAppearsOnTheirWay()
    {
        var sim = Troops.NewSim();
        var unit = Troops.Spawn(sim, "infantry", 1, Troops.WestX, Troops.RowY).Single();
        Sea.Ok(sim, 1, new MoveUnitsCommand([unit.Id], Troops.EastX, Troops.RowY));
        for (var i = 0; i < 10; i++) sim.Tick();
        var house = Eco.Force(sim, "pioneer_residence", new TilePos(50, 47));
        var def = sim.Content.GetBuilding(house.DefId);
        var nav = LandNavigation.For(sim);
        var visited = new HashSet<TilePos>();
        Assert.True(Sea.RunUntil(sim, () =>
        {
            visited.Add(unit.Tile);
            return unit.Orders.Count == 0;
        }, 600));
        Assert.True(UnitRules.Distance(unit.X, unit.Y, Troops.EastX, Troops.RowY) <= UnitRules.ArrivalRadius);
        Assert.All(visited, t => Assert.True(nav.IsPassable(t, 1), $"walked over blocked tile {t}"));
        foreach (var t in Footprint.Tiles(house.Origin, def.Footprint.Width, def.Footprint.Height, house.Rotation))
            Assert.DoesNotContain(t, visited);
    }

    [Fact]
    public void BlockedTarget_SnapsToPassableGround_AndBuildingOnAUnitPushesItOut()
    {
        var sim = Troops.NewSim();
        var unit = Troops.Spawn(sim, "infantry", 1, Sites.Rock.X - 3.5, Sites.Rock.Y + 0.5).Single();
        Sea.Ok(sim, 1, new MoveUnitsCommand([unit.Id], Sites.Rock.X + 0.5, Sites.Rock.Y + 0.5));
        Troops.RunUntilIdle(sim, [unit], 600);
        var nav = LandNavigation.For(sim);
        Assert.True(nav.IsPassable(unit.Tile, 1));
        Assert.True(UnitRules.Distance(unit.X, unit.Y, Sites.Rock.X + 0.5, Sites.Rock.Y + 0.5) <= LandNavigation.TargetSnapRadius + 1);

        var idle = Troops.Spawn(sim, "infantry", 1, Troops.EastX, Troops.RowY).Single();
        Eco.Force(sim, "pioneer_residence", idle.Tile);
        sim.Tick();
        Assert.True(LandNavigation.For(sim).IsPassable(idle.Tile, 1));
    }

    [Fact]
    public void PathRequests_AreServedWithinTheBudgetPerTick()
    {
        var sim = Troops.NewSim();
        var units = Troops.Spawn(sim, "infantry", 40, 50.5, 50.5);
        Sea.Ok(sim, 1, new MoveUnitsCommand(Troops.Ids(units), 50.5, 44.5));
        Assert.All(units, u => Assert.True(u.PathRequested));
        sim.Tick();
        Assert.Equal(40 - UnitRules.PathRequestsPerTick, units.Count(u => u.PathRequested));
        sim.Tick();
        sim.Tick();
        Assert.Equal(0, units.Count(u => u.PathRequested));
        Troops.RunUntilIdle(sim, units, 3000);
        Assert.True(Troops.MinPairDistance(units) >= 0.55, $"min distance {Troops.MinPairDistance(units):F3}");
    }

    [Fact]
    public void Patrol_WalksBackAndForth_AndQueueAppendsOrders()
    {
        var sim = Troops.NewSim();
        var unit = Troops.Spawn(sim, "cavalry", 1, Troops.WestX, Troops.RowY).Single();
        Sea.Ok(sim, 1, new PatrolUnitsCommand([unit.Id], Troops.EastX, Troops.RowY));
        Assert.Equal(2, unit.Orders.Count);
        Assert.True(Sea.RunUntil(sim, () => unit.X > Troops.EastX - 0.2, 400));
        Assert.True(Sea.RunUntil(sim, () => unit.X < Troops.WestX + 0.2, 400));
        Assert.True(Sea.RunUntil(sim, () => unit.X > Troops.EastX - 0.2, 400));
        Assert.Equal(2, unit.Orders.Count);
        Assert.All(unit.Orders, o => Assert.Equal(UnitOrderKind.Patrol, o.Kind));

        Sea.Ok(sim, 1, new MoveUnitsCommand([unit.Id], 50.5, Troops.RowY));
        Sea.Ok(sim, 1, new QueueUnitsCommand([unit.Id], 50.5, Troops.RowY + 3));
        Assert.Equal(2, unit.Orders.Count);
        Troops.RunUntilIdle(sim, [unit], 600);
        Assert.True(UnitRules.Distance(unit.X, unit.Y, 50.5, Troops.RowY + 3) <= UnitRules.ArrivalRadius);
    }

    [Fact]
    public void SaveAndLoad_MidMove_ContinuesIdentically()
    {
        var sim = Troops.NewSim();
        var units = Troops.Spawn(sim, "infantry", 6, Troops.WestX, Troops.RowY);
        units.AddRange(Troops.Spawn(sim, "cannoneer", 3, Troops.WestX, Troops.RowY + 3));
        Sea.Ok(sim, 1, new AttackMoveUnitsCommand(Troops.Ids(units), Troops.EastX, Troops.RowY + 1));
        Sea.Ok(sim, 1, new QueueUnitsCommand(Troops.Ids(units), 50.5, 44.5));
        for (var i = 0; i < 45; i++) sim.Tick();
        Assert.Contains(units, u => u.Waypoints.Count > 0);

        var loaded = Troops.Reload(sim);
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));
        for (var i = 0; i < 300; i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));
        Assert.True(Troops.AllIdle(sim.State.Units.Values));
    }

    [Fact]
    public void SameCommands_GiveTheSameUnitState()
    {
        string Run()
        {
            var sim = Troops.NewSim();
            var units = Troops.Spawn(sim, "infantry", 12, Troops.WestX, Troops.RowY);
            Sea.Ok(sim, 1, new MoveUnitsCommand(Troops.Ids(units), Troops.EastX, Troops.RowY + 2));
            for (var i = 0; i < 200; i++) sim.Tick();
            return Troops.UnitsJson(sim);
        }

        Assert.Equal(Run(), Run());
    }
}
