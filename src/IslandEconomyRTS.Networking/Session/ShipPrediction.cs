using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Networking;

/// <summary>Guest-only visual prediction. Ordered transports deliver an ack before its authoritative
/// snapshot. Ignore older frames while the order is in flight, then rebase on each new host path.</summary>
public sealed class ShipPrediction(int playerId)
{
    // One immutable map per session. Do not retain a navigation grid for every past snapshot.
    private WaterNavigation? _navigation;
    private readonly Dictionary<int, Track> _tracks = [];
    private readonly List<int> _expired = [];

    public void Submit(GameSimulation sim, uint sequence, IGameCommand command)
    {
        if (sequence == 0 || sim.IsPaused || command is not (MoveShipCommand or QueueShipCommand or AttackMoveShipsCommand or StopShipCommand)) return;
        foreach (var motion in ShipMotionPreview.Create(sim, playerId, command))
        {
            _tracks.TryGetValue(motion.Id, out var prior);
            if (command is QueueShipCommand or AttackMoveShipsCommand { Queue: true } && prior is { Pending: true }) continue;
            _navigation ??= WaterNavigation.For(sim);
            if (prior != null) motion.ContinueFrom(prior.Motion, prior.Display);
            _tracks[motion.Id] = new Track(motion, sequence);
        }
    }

    public void Acknowledge(uint sequence, bool success, uint lastSnapshotSequence)
    {
        foreach (var (id, track) in _tracks)
        {
            if (track.Sequence != sequence) continue;
            if (!success) _tracks.Remove(id);
            else track.After = lastSnapshotSequence;
        }
    }

    public void Update(GameSimulation sim, uint snapshotSequence, double deltaSeconds)
    {
        if (sim.IsPaused || sim.State.Victory.IsEnded)
        {
            _tracks.Clear();
            return;
        }
        _expired.Clear();
        foreach (var (id, track) in _tracks)
        {
            if (!sim.State.Ships.TryGetValue(id, out var ship) || ship.OwnerId != playerId)
            {
                _expired.Add(id);
                continue;
            }
            if (track.After is { } after && snapshotSequence > after)
            {
                track.After = snapshotSequence;
                if (track.Settled && ship.Speed == 0 && ship.Orders.Count == 0)
                {
                    _expired.Add(id);
                    continue;
                }
                track.Reset(ship);
            }
            if (!track.Advance(sim, _navigation!, deltaSeconds)) _expired.Add(id);
        }
        foreach (var id in _expired) _tracks.Remove(id);
    }

    public bool TryGetPose(int shipId, out ShipPose pose)
    {
        if (_tracks.TryGetValue(shipId, out var track))
        {
            pose = track.Display;
            return true;
        }
        pose = default;
        return false;
    }

    private sealed class Track(ShipMotionPreview motion, uint sequence)
    {
        public ShipMotionPreview Motion => motion;
        public uint Sequence => sequence;
        public uint? After;
        public bool Pending => After == null;
        public ShipPose Display { get; private set; } = motion.Pose;
        private ShipPose _previous = motion.Pose;
        private ShipPose _offset;
        private double _age, _ticks;
        public bool Settled { get; private set; }

        public void Reset(ShipState ship)
        {
            motion.Reset(ship);
            _previous = motion.Pose;
            _offset = Difference(Display, _previous);
            _ticks = _age = 0;
            Settled = ship.Speed == 0 && ship.Orders.Count == 0;
        }

        public bool Advance(GameSimulation sim, WaterNavigation navigation, double delta)
        {
            _age += delta;
            // Bound extrapolation during stalls, including at 4x. Give up if the host stays silent.
            if (_age > 1) return false;
            if (_age > 0.4) return true;
            _ticks += delta * sim.TicksPerRealSecond;
            while (_ticks > 0)
            {
                _previous = motion.Pose;
                motion.Step(sim, navigation);
                _ticks--;
            }
            var step = Difference(motion.Pose, _previous);
            double t = _ticks + 1;
            double correction = Math.Max(0, 1 - _age / 0.12);
            Display = new ShipPose(
                _previous.X + step.X * t + _offset.X * correction,
                _previous.Y + step.Y * t + _offset.Y * correction,
                _previous.Rotation + step.Rotation * t + _offset.Rotation * correction);
            return true;
        }

        private static ShipPose Difference(ShipPose a, ShipPose b) =>
            new(a.X - b.X, a.Y - b.Y, Math.IEEERemainder(a.Rotation - b.Rotation, Math.Tau));
    }
}
