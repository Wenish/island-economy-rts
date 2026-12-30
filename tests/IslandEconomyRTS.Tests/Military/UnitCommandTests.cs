using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-071: unit content, unit commands (validation, ownership, limits), dev spawn and snapshots.</summary>
public class UnitCommandTests
{
    [Fact]
    public void Content_HasTheFourUnitTypesWithTheirCounters()
    {
        var db = TestUtil.Content;
        Assert.Equal(["infantry", "cavalry", "musketeer", "cannoneer"], db.Units.Select(u => u.Id));
        Assert.Equal(99, db.Military.MaxUnitsPerPlayer);
        Assert.Equal(0.6, db.Military.FormationSpacing);
        var cav = db.GetUnit("cavalry");
        Assert.Equal((90, 12, 2.6, 0.28, 2), (cav.MaxHealth, cav.Damage, cav.Speed, cav.Radius, cav.TransportSlots));
        Assert.Equal(2.0, cav.MultiplierAgainstUnit("cannoneer"));
        Assert.Equal(1.0, cav.MultiplierAgainstUnit("infantry"));
        Assert.Equal(1.75, db.GetUnit("musketeer").MultiplierAgainstUnit("cavalry"));
        var gun = db.GetUnit("cannoneer");
        Assert.Equal((0.4, 3.0, 8.0, UnitRole.Ranged), (gun.MultiplierAgainstUnit("infantry"), gun.VsBuilding, gun.Sight, gun.Role));
        Assert.True(gun.CanAttackShips);
        Assert.False(db.GetUnit("infantry").CanAttackShips);
        Assert.Equal(new UnlockRequirement { TierId = "merchants", MinResidents = 400 }, db.GetUnit("musketeer").Unlock);
        Assert.Equal("swords", db.GetUnit("infantry").Cost.Goods.Single().Resource);
    }

    [Theory]
    [InlineData("\"radius\": 0.2,", "\"radius\": 0.7,", "radius")]
    [InlineData("\"vsUnitType\": { \"cannoneer\": 2.0 }", "\"vsUnitType\": { \"dragoon\": 2.0 }", "dragoon")]
    [InlineData("\"tierId\": \"settlers\"", "\"tierId\": \"knights\"", "knights")]
    [InlineData("\"formationSpacing\": 0.6", "\"formationSpacing\": 0.4", "formationSpacing")]
    public void Validation_RejectsInvalidUnits(string from, string to, string error)
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        var units = files["Content/Data/units.json"];
        Assert.Contains(from, units);
        files["Content/Data/units.json"] = units.Replace(from, to);
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains(error));
    }

    [Fact]
    public void DevSpawn_CreatesIdleUnitsOnPassableGround_AndIsBounded()
    {
        var sim = Troops.NewSim();
        var units = Troops.Spawn(sim, "musketeer", 9, Troops.WestX, Troops.RowY, owner: 2);
        Assert.Equal(9, units.Count);
        var nav = LandNavigation.For(sim);
        Assert.All(units, u =>
        {
            Assert.Equal(2, u.OwnerId);
            Assert.Equal(70, u.Health);
            Assert.Empty(u.Orders);
            Assert.True(nav.IsPassable(u.Tile, 2));
        });
        Assert.True(Troops.MinPairDistance(units) >= 0.55);

        Assert.Equal(CommandRejectReason.UnknownPlayer, sim.ExecuteNow(1, new DevSpawnUnitsCommand(77, "infantry", 1, Troops.WestX, Troops.RowY)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "dragoon", 1, Troops.WestX, Troops.RowY)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "infantry", 0, Troops.WestX, Troops.RowY)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "infantry", 65, Troops.WestX, Troops.RowY)).Reason);
        Assert.Equal(CommandRejectReason.OutOfRange, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "infantry", 1, -5, Troops.RowY)).Reason);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "infantry", 1, 5.5, 5.5)).Reason);
        Troops.Spawn(sim, "infantry", 60, 50.5, 50.5);
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "infantry", 40, Troops.WestX, Troops.RowY)).Reason);

        sim.State.Match.DevMode = false;
        var count = sim.State.Units.Count;
        Assert.Equal(CommandRejectReason.DevOnly, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "infantry", 1, Troops.WestX, Troops.RowY)).Reason);
        Assert.Equal(count, sim.State.Units.Count);
    }

    [Fact]
    public void UnitCommands_RejectInvalidInput_WithoutChanges()
    {
        var sim = Troops.NewSim();
        var own = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        var foreign = Troops.Spawn(sim, "infantry", 1, Troops.EastX, Troops.RowY, owner: 2).Single();
        var ids = Troops.Ids(own);
        var before = Troops.UnitsJson(sim);

        CommandRejectReason Reject(IGameCommand cmd) => sim.ExecuteNow(1, cmd).Reason;
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(new MoveUnitsCommand([], Troops.EastX, Troops.RowY)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(new MoveUnitsCommand([ids[0], ids[0]], Troops.EastX, Troops.RowY)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(new MoveUnitsCommand(Enumerable.Range(1, 65).ToList(), Troops.EastX, Troops.RowY)));
        Assert.Equal(CommandRejectReason.NotFound, Reject(new MoveUnitsCommand([999999], Troops.EastX, Troops.RowY)));
        Assert.Equal(CommandRejectReason.NotOwner, Reject(new MoveUnitsCommand([ids[0], foreign.Id], Troops.EastX, Troops.RowY)));
        Assert.Equal(CommandRejectReason.NotOwner, Reject(new StopUnitsCommand([foreign.Id])));
        Assert.Equal(CommandRejectReason.NotOwner, Reject(new HoldUnitsCommand([foreign.Id])));
        Assert.Equal(CommandRejectReason.NotOwner, Reject(new SetFormationCommand([foreign.Id], UnitFormation.Line)));
        Assert.Equal(CommandRejectReason.NotOwner, Reject(new PatrolUnitsCommand([foreign.Id], Troops.WestX, Troops.RowY)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(new MoveUnitsCommand(ids, double.NaN, Troops.RowY)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(new MoveUnitsCommand(ids, Troops.EastX, Troops.RowY, Width: -1)));
        Assert.Equal(CommandRejectReason.OutOfRange, Reject(new MoveUnitsCommand(ids, -3, Troops.RowY)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(new SetFormationCommand(ids, (UnitFormation)9)));
        // Another island (sugar_isle) and open sea are not reachable over land.
        Assert.Equal(CommandRejectReason.Unreachable, Reject(new MoveUnitsCommand(ids, 106.5, 38.5)));
        Assert.Equal(CommandRejectReason.Unreachable, Reject(new AttackMoveUnitsCommand(ids, Sea.SugarApproachX, Sea.SugarApproachY)));

        own[0].EmbarkedShipId = 12345;
        Assert.Equal(CommandRejectReason.InvalidState, Reject(new MoveUnitsCommand(ids, Troops.EastX, Troops.RowY)));
        own[0].EmbarkedShipId = 0;
        Assert.Equal(before, Troops.UnitsJson(sim));

        for (var i = 0; i < UnitRules.MaxOrdersPerUnit; i++)
            Sea.Ok(sim, 1, new QueueUnitsCommand(ids, Troops.EastX - i % 2 * 4, Troops.RowY));
        Assert.All(own, u => Assert.Equal(UnitRules.MaxOrdersPerUnit, u.Orders.Count));
        Assert.Equal(CommandRejectReason.LimitReached, Reject(new QueueUnitsCommand(ids, Troops.EastX, Troops.RowY)));
        Assert.Equal(CommandRejectReason.LimitReached, Reject(new AttackMoveUnitsCommand(ids, Troops.EastX, Troops.RowY, Queue: true)));
    }

    [Fact]
    public void AttackMove_Stop_Hold_SetTheOrderFlagsAndStance()
    {
        var sim = Troops.NewSim();
        var units = Troops.Spawn(sim, "infantry", 3, Troops.WestX, Troops.RowY);
        var ids = Troops.Ids(units);

        Sea.Ok(sim, 1, new AttackMoveUnitsCommand(ids, Troops.EastX, Troops.RowY));
        Assert.All(units, u => Assert.Equal(UnitOrderKind.AttackMove, u.Orders.Single().Kind));
        Sea.Ok(sim, 1, new AttackMoveUnitsCommand(ids, Troops.WestX, Troops.RowY, Queue: true));
        Assert.All(units, u => Assert.Equal(2, u.Orders.Count));
        for (var i = 0; i < 20; i++) sim.Tick();

        units[0].AttackTargetUnitId = 4242;
        Sea.Ok(sim, 1, new HoldUnitsCommand(ids));
        Assert.All(units, u =>
        {
            Assert.Equal(UnitStance.Hold, u.Stance);
            Assert.Empty(u.Orders);
            Assert.Empty(u.Waypoints);
            Assert.Equal(0, u.AttackTargetUnitId);
        });
        var positions = units.Select(u => (u.X, u.Y)).ToList();
        for (var i = 0; i < 20; i++) sim.Tick();
        Assert.Equal(positions, units.Select(u => (u.X, u.Y)).ToList());

        Sea.Ok(sim, 1, new MoveUnitsCommand(ids, Troops.EastX, Troops.RowY));
        Assert.All(units, u => Assert.Equal(UnitStance.Hold, u.Stance)); // DD-154: orders keep the stance
        for (var i = 0; i < 10; i++) sim.Tick();
        Sea.Ok(sim, 1, new StopUnitsCommand(ids));
        Assert.All(units, u => Assert.Empty(u.Orders));
        positions = units.Select(u => (u.X, u.Y)).ToList();
        sim.Tick();
        Assert.Equal(positions, units.Select(u => (u.X, u.Y)).ToList());
    }

    [Fact]
    public void SingleUnitOrder_NotifiesWhenTheWayIsLost()
    {
        var sim = Troops.NewSim();
        var unit = Troops.Spawn(sim, "infantry", 1, Troops.WestX, Troops.RowY).Single();
        Sea.Ok(sim, 1, new MoveUnitsCommand([unit.Id], Troops.EastX, Troops.RowY));
        Assert.True(unit.Orders[0].NotifyUnreachable);
        unit.Orders[0].TargetX = 106.5; // now on sugar_isle: no land path
        unit.Orders[0].TargetY = 38.5;
        sim.DrainEvents();
        sim.Tick();
        Assert.Empty(unit.Orders);
        Assert.Contains(sim.DrainEvents(), e => e.Type == IslandEconomyRTS.Simulation.SimEventType.Notification && e.EntityId == unit.Id
            && e.Reason == CommandRejectReason.Unreachable);
    }

    [Fact]
    public void Commands_RoundTripThroughTheSerializer_AndUnitsSurviveSnapshots()
    {
        IGameCommand[] commands =
        [
            new MoveUnitsCommand([1, 2], 3.5, 4.5, false, 1, 0, 3),
            new AttackMoveUnitsCommand([5], 1, 2, true),
            new SetFormationCommand([7], UnitFormation.Line),
            new DevSpawnUnitsCommand(2, "cavalry", 4, 10, 11),
        ];
        foreach (var cmd in commands)
        {
            var back = CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd));
            Assert.Equal(CommandSerializer.Serialize(cmd), CommandSerializer.Serialize(back));
        }

        var sim = Troops.NewSim();
        var units = Troops.Spawn(sim, "cannoneer", 2, Troops.WestX, Troops.RowY);
        units[0].Health = 33;
        units[1].Stance = UnitStance.Hold;
        units[1].LastAttackedByOwnerId = 2;
        units[1].LastAttackedTick = 77;
        var state = SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State));
        Assert.Equal(33, state.Units[units[0].Id].Health);
        Assert.Equal(UnitStance.Hold, state.Units[units[1].Id].Stance);
        Assert.Equal((2, 77L), (state.Units[units[1].Id].LastAttackedByOwnerId, state.Units[units[1].Id].LastAttackedTick));
        Assert.Equal(Troops.UnitsJson(sim), System.Text.Json.JsonSerializer.Serialize(state.Units, SaveGameSerializer.JsonOptions));
    }
}
