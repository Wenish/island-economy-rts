using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Networking;

public class ShipPredictionTests
{
    private const double Frame = 1.0 / 60;
    private static MoveShipCommand Move(int id) => new([id], 80.5, 88.5);

    [Fact]
    public void FirstFrameMovesOnlyOwnedShipAndLeavesSnapshotUntouched()
    {
        var sim = Sites.NewSim();
        var own = Sites.Ship(sim, 1);
        var foreign = Sites.Ship(sim, 2);
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        var prediction = new ShipPrediction(1);
        prediction.Submit(sim, 1, Move(own.Id));
        prediction.Submit(sim, 2, Move(foreign.Id));
        prediction.Update(sim, 1, Frame);

        Assert.True(prediction.TryGetPose(own.Id, out var pose));
        Assert.True(pose.X != own.X || pose.Y != own.Y || pose.Rotation != own.Rotation);
        Assert.False(prediction.TryGetPose(foreign.Id, out _));
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
    }

    [Fact]
    public void RejectionCancelsOnlyTheMatchingOrder()
    {
        var sim = Sites.NewSim();
        var id = Sites.Ship(sim, 1).Id;
        var prediction = new ShipPrediction(1);
        prediction.Submit(sim, 7, Move(id));
        prediction.Submit(sim, 8, new MoveShipCommand([id], 8.5, 42.5));
        prediction.Acknowledge(7, false, 1);
        prediction.Update(sim, 1, Frame);
        Assert.True(prediction.TryGetPose(id, out _));
        prediction.Acknowledge(8, false, 1);
        Assert.False(prediction.TryGetPose(id, out _));
    }

    [Fact]
    public void StopWhileInFlightBrakesAndReturnsControlToStationarySnapshots()
    {
        var sim = Sites.NewSim();
        var id = Sites.Ship(sim, 1).Id;
        var prediction = new ShipPrediction(1);
        prediction.Submit(sim, 1, Move(id));
        prediction.Update(sim, 1, 0.2);
        Assert.True(prediction.TryGetPose(id, out var moving));
        prediction.Submit(sim, 2, new StopShipCommand([id]));
        prediction.Acknowledge(1, true, 1);
        prediction.Update(sim, 2, Frame);
        Assert.True(prediction.TryGetPose(id, out var braking));
        Assert.True(Math.Abs(moving.X - braking.X) + Math.Abs(moving.Y - braking.Y) < 0.1);
        prediction.Acknowledge(2, true, 2);
        prediction.Update(sim, 2, Frame); // Ack received before its snapshot.
        prediction.Update(sim, 3, 0.15);
        Assert.True(prediction.TryGetPose(id, out var stopped));
        Assert.Equal(sim.State.Ships[id].X, stopped.X, 6);
        Assert.Equal(sim.State.Ships[id].Y, stopped.Y, 6);
        prediction.Update(sim, 4, Frame);
        Assert.False(prediction.TryGetPose(id, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PauseOrMissingSnapshotsEndPrediction(bool pause)
    {
        var sim = Sites.NewSim();
        var id = Sites.Ship(sim, 1).Id;
        var prediction = new ShipPrediction(1);
        prediction.Submit(sim, 1, Move(id));
        prediction.Update(sim, 1, Frame);
        Assert.True(prediction.TryGetPose(id, out _));
        if (pause) Sea.Ok(sim, 1, new SetGameSpeedCommand(0));
        for (var i = 0; i < (pause ? 1 : 70); i++)
            prediction.Update(sim, pause ? 2u : 1u, Frame);
        Assert.False(prediction.TryGetPose(id, out _));
    }

    [Fact]
    public void ConfirmedMoveKeepsAdvancingBetweenSnapshotsAndQueuedWaypointDoesNotRedirect()
    {
        var host = Sites.NewSim();
        var id = Sites.Ship(host, 1).Id;
        GameSimulation Snapshot() => GameSimulation.FromState(host.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(host.State)));
        var guest = Snapshot();
        var prediction = new ShipPrediction(1);
        var control = new ShipPrediction(1);
        foreach (var p in new[] { prediction, control })
        {
            p.Submit(guest, 1, Move(id));
            p.Update(guest, 1, Frame);
            p.Acknowledge(1, true, 1);
        }
        Sea.Ok(host, 1, Move(id));
        for (uint sequence = 2; sequence <= 7; sequence++)
        {
            for (var tick = 0; tick < (sequence == 2 ? 1 : 5); tick++) host.Tick();
            guest = Snapshot();
            if (sequence == 4) prediction.Submit(guest, 2, new QueueShipCommand([id], 8.5, 42.5));
            (double X, double Y) start = default;
            for (var frame = 0; frame < 15; frame++)
            {
                prediction.Update(guest, sequence, Frame);
                control.Update(guest, sequence, Frame);
                Assert.True(prediction.TryGetPose(id, out var pose));
                Assert.True(control.TryGetPose(id, out var expected));
                Assert.Equal(expected, pose);
                if (frame == 0) start = (pose.X, pose.Y);
                if (frame == 14) Assert.NotEqual(start, (pose.X, pose.Y));
            }
        }
    }
}
