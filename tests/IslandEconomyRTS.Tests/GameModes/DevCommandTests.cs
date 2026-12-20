using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.GameModes;

public class DevCommandTests
{
    private static GameSimulation Founded(bool devMode)
    {
        var sim = Sites.Founded();
        sim.State.Match.DevMode = devMode;
        return sim;
    }

    [Fact]
    public void Dev_commands_are_rejected_outside_dev_mode_without_changes()
    {
        var sim = Founded(devMode: false);
        var s = Sites.Settlement(sim);
        var treasury = sim.State.Players[1].Treasury;
        var wood = s.GetAmount("wood");
        var ships = sim.State.Ships.Count;
        Assert.Equal(CommandRejectReason.DevOnly, sim.ExecuteNow(1, new DevAddCoinsCommand(1000)).Reason);
        Assert.Equal(CommandRejectReason.DevOnly, sim.ExecuteNow(1, new DevAddGoodsCommand(s.Id, "wood", 10)).Reason);
        Assert.Equal(CommandRejectReason.DevOnly, sim.ExecuteNow(1, new DevSpawnShipCommand("small_trading_ship", 64.5, 42.5)).Reason);
        Assert.Equal(CommandRejectReason.DevOnly, sim.ExecuteNow(1, new DevSetAiPausedCommand(2, true)).Reason);
        Assert.Equal(treasury, sim.State.Players[1].Treasury);
        Assert.Equal(wood, s.GetAmount("wood"));
        Assert.Equal(ships, sim.State.Ships.Count);
    }

    [Fact]
    public void Dev_commands_work_in_dev_mode()
    {
        var sim = Founded(devMode: true);
        var s = Sites.Settlement(sim);
        var treasury = sim.State.Players[1].Treasury;
        Assert.True(sim.ExecuteNow(1, new DevAddCoinsCommand(1000)).Success);
        Assert.Equal(treasury + 1000, sim.State.Players[1].Treasury);

        Assert.True(sim.ExecuteNow(1, new DevAddGoodsCommand(s.Id, "cloth", 500)).Success);
        Assert.Equal(s.Capacity, s.GetAmount("cloth")); // capped by capacity

        var ship = Sites.Ship(sim, 1);
        Assert.True(sim.ExecuteNow(1, new DevAddGoodsCommand(ship.Id, "alcohol", 30)).Success);
        Assert.Equal(30, ship.CargoAmount("alcohol"));

        var ships = sim.State.Ships.Count;
        Assert.True(sim.ExecuteNow(1, new DevSpawnShipCommand("small_trading_ship", 64.5, 42.5)).Success);
        Assert.Equal(ships + 1, sim.State.Ships.Count);
        var spawned = sim.State.Ships.Values.Last();
        Assert.Equal(1, spawned.OwnerId);
        Assert.True(WaterNavigation.For(sim).IsNavigable(WaterNavigation.TileAt(spawned.X, spawned.Y)));

        Assert.True(sim.ExecuteNow(1, new DevSetAiPausedCommand(2, false)).Success);
        Assert.False(sim.State.AiStates[2].Paused);
    }

    [Fact]
    public void Dev_commands_validate_targets_and_amounts()
    {
        var sim = Founded(devMode: true);
        var s = Sites.Settlement(sim);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new DevAddGoodsCommand(s.Id, "wood", 5)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevAddGoodsCommand(s.Id, "coins", 5)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevAddGoodsCommand(s.Id, "wood", -5)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new DevAddGoodsCommand(99999, "wood", 5)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevAddCoinsCommand(0)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevSpawnShipCommand("galleon", 64.5, 42.5)).Reason);
        Assert.Equal(CommandRejectReason.OutOfRange, sim.ExecuteNow(1, new DevSpawnShipCommand("small_trading_ship", -50, 42.5)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new DevSetAiPausedCommand(1, true)).Reason);
    }

    [Fact]
    public void Every_dev_command_is_marked_and_refused_for_remote_clients()
    {
        var devTypes = CommandSerializer.CommandTypes.Where(c => c.TypeId.StartsWith("dev.", StringComparison.Ordinal)).ToList();
        Assert.Equal(5, devTypes.Count);
        Assert.All(devTypes, t => Assert.True(typeof(IDevCommand).IsAssignableFrom(t.Type), t.TypeId));
        Assert.All(CommandSerializer.CommandTypes.Where(c => typeof(IDevCommand).IsAssignableFrom(c.Type)), c => Assert.StartsWith("dev.", c.TypeId));
        Assert.True(RemoteCommandPolicy.IsDevCommand(new DevAddGoodsCommand(1, "wood", 1)));
        Assert.True(RemoteCommandPolicy.IsDevCommand(new DevSpawnShipCommand("small_trading_ship", 1, 1)));
        Assert.False(RemoteCommandPolicy.IsDevCommand(new PlaceRoadCommand([])));

        IGameCommand cmd = new DevAddGoodsCommand(7, "wood", 12);
        Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
    }
}
