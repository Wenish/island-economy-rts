using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>DD-015 in multiplayer: Kai (quay) commands cross the wire with their kind and replay identically.</summary>
public class QuayReplayTests
{
    [Fact]
    public void Quay_command_round_trips_through_codec()
    {
        var payload = CommandSerializer.SerializeToUtf8(new PlaceRoadCommand([new TilePos(58, 44)], RoadKind.Quay));
        var decoded = (CommandMessage)MessageCodec.TryDecode(MessageCodec.Encode(new CommandMessage(3, payload))).Message!;
        var cmd = Assert.IsType<PlaceRoadCommand>(CommandSerializer.Deserialize(decoded.CommandJson));
        Assert.Equal(RoadKind.Quay, cmd.Kind);
        Assert.Equal([new TilePos(58, 44)], cmd.Tiles);
        Assert.True(ProtocolConstants.ProtocolVersion >= 9);
    }

    [Fact]
    public void Guest_quay_command_replays_identically()
    {
        using var wire = new InProcessTransport();
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(true));
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        Sites.Settlement(sim, 1).Inventory["bricks"] = 10;
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        var guest = new ClientSession(InProcessTransport.ConnectClient(wire, 1002),
            new ClientSessionOptions { Content = TestUtil.Content, ContentHash = TestUtil.Content.ContentHash });
        using var _ = guest;
        guest.Poll();
        host.Poll();
        guest.Poll();
        Assert.NotNull(guest.Replica);

        // Guest (player 2) has no territory there: rejected by the host. Host's own Kai is accepted.
        guest.SubmitCommand(new PlaceRoadCommand([new TilePos(58, 44)], RoadKind.Quay));
        host.Poll();
        host.SubmitLocal(new PlaceRoadCommand([new TilePos(58, 43), new TilePos(58, 44)], RoadKind.Quay));
        host.TickOnce();
        guest.Poll();
        Assert.Equal(new[] { false }, guest.DrainCommandAcks().Select(a => a.Success));
        Assert.Equal(RoadKind.Quay, guest.Replica!.State.Roads[sim.Map.Index(new TilePos(58, 44))].Kind);
        Assert.Equal(2, guest.Replica.State.Roads.Count);
        host.TickOnce();
        guest.Poll();
        Assert.Equal(0, guest.ResyncRequests);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(host.Simulation.State), SaveGameSerializer.SerializeStateJson(guest.Replica.State));
    }
}
