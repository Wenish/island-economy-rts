using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.World;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>DD-016 in multiplayer: bridge commands cross the wire with their kind and replay identically.</summary>
public class BridgeReplayTests
{
    private static readonly TilePos Bridge = new(50, Rivers.SouthRow);

    [Fact]
    public void Bridge_command_round_trips_through_codec()
    {
        var payload = CommandSerializer.SerializeToUtf8(new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        var decoded = (CommandMessage)MessageCodec.TryDecode(MessageCodec.Encode(new CommandMessage(3, payload))).Message!;
        var cmd = Assert.IsType<PlaceRoadCommand>(CommandSerializer.Deserialize(decoded.CommandJson));
        Assert.Equal(RoadKind.Bridge, cmd.Kind);
        Assert.Equal([Bridge], cmd.Tiles);
        Assert.True(ProtocolConstants.ProtocolVersion >= 10);
    }

    [Fact]
    public void Guest_bridge_command_replays_identically()
    {
        using var wire = new InProcessTransport();
        var content = Rivers.Content;
        var sim = GameSimulation.CreateNew(content, TestUtil.TwoHumans(true));
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        var guest = new ClientSession(InProcessTransport.ConnectClient(wire, 1002),
            new ClientSessionOptions { Content = content, ContentHash = content.ContentHash });
        using var _ = guest;
        guest.Poll();
        host.Poll();
        guest.Poll();
        Assert.NotNull(guest.Replica);

        // Guest (player 2) has no territory there: rejected by the host. Host's own bridge is accepted.
        guest.SubmitCommand(new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        host.Poll();
        host.SubmitLocal(new PlaceRoadCommand([Bridge, Bridge.Offset(1, 0)], RoadKind.Bridge));
        host.TickOnce();
        guest.Poll();
        Assert.Equal(new[] { false }, guest.DrainCommandAcks().Select(a => a.Success));
        Assert.Equal(RoadKind.Bridge, guest.Replica!.State.Roads[sim.Map.Index(Bridge)].Kind);
        Assert.Equal(2, guest.Replica.State.Roads.Count);

        // DD-093: a plain road drawn over the river becomes road, bridge, road on both sides.
        TilePos north = new(52, Rivers.SouthRow - 1), over = new(52, Rivers.SouthRow), south = new(52, Rivers.SouthRow + 1);
        host.SubmitLocal(new PlaceRoadCommand([north, over, south]));
        host.TickOnce();
        guest.Poll();
        Assert.Equal(new[] { RoadKind.Road, RoadKind.Bridge, RoadKind.Road },
            new[] { north, over, south }.Select(t => guest.Replica!.State.Roads[sim.Map.Index(t)].Kind));
        host.TickOnce();
        guest.Poll();
        Assert.Equal(0, guest.ResyncRequests);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(host.Simulation.State), SaveGameSerializer.SerializeStateJson(guest.Replica.State));
    }
}
