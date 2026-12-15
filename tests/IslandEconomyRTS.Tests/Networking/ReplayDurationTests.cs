using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Networking;

public class ReplayDurationTests
{
    [Fact]
    public void FourTimesSpeedKeepsGuestInSyncDuringAiConstructionAndGuestCommands()
    {
        // Opt in to 13 real-time minutes at 4x, covering both game minute 12 and wall minute 12.
        int seconds = Environment.GetEnvironmentVariable("ISLAND_LONG_REPLAY") == "1" ? 13 * 60 : 15;
        var config = TestUtil.TwoHumans(multiplayer: true);
        config.InitialSpeed = 4;
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Ai });
        var sim = MatchFactory.Create(TestUtil.Content, config);
        double now = 0;
        using var wire = new InProcessTransport();
        using var host = new HostSession(sim, wire, new() { UseReplay = true, Clock = () => now });
        using var guest = new ClientSession(InProcessTransport.ConnectClient(wire, 1002), new()
        {
            Content = TestUtil.Content, ContentHash = TestUtil.Content.ContentHash, Clock = () => now,
        });
        guest.Poll();
        host.Poll();
        guest.Poll();
        Assert.NotNull(guest.Replica);

        for (int second = 0; second < seconds; second++)
        {
            guest.SubmitCommand(new SetTaxRateCommand("pioneers", second % 2 == 0 ? 110 : 90));
            for (int frame = 0; frame < SimConstants.TicksPerSecond; frame++)
            {
                now += SimConstants.FixedDeltaSeconds;
                Assert.Equal(4, host.Update(SimConstants.FixedDeltaSeconds));
                host.DrainLocalEvents();
                guest.Poll();
                guest.DrainEvents();
                Assert.True(guest.ResyncRequests == 0, $"Resync at host tick {sim.CurrentTick}, guest tick {guest.Replica.CurrentTick}");
            }
            Assert.True(Assert.Single(guest.DrainCommandAcks()).Success);
            Assert.Equal(sim.CurrentTick, guest.Replica.CurrentTick);
        }

        Assert.Contains(sim.State.Buildings.Values, building => building.OwnerId == 3);
        Assert.Equal(seconds * SimConstants.TicksPerSecond * 4, guest.ReplaySteps);
        Assert.Equal(1, host.Stats.SnapshotsSent);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(guest.Replica.State));
    }
}
