namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Queues commands with the issuing player id taken from the session (never from the payload)
/// and executes them in submission order at the start of a tick.</summary>
public sealed class CommandProcessor
{
    private readonly GameSimulation _sim;
    private readonly Queue<PendingCommand> _queue = new();
    private long _nextSequence = 1;

    public CommandProcessor(GameSimulation sim)
    {
        _sim = sim;
    }

    public int PendingCount => _queue.Count;

    /// <summary>Queues <paramref name="command"/> for the next tick. Returns its sequence number, which
    /// appears in the rejection event if it fails.</summary>
    public long Enqueue(int sessionPlayerId, IGameCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var seq = _nextSequence++;
        _queue.Enqueue(new PendingCommand(seq, sessionPlayerId, command));
        return seq;
    }

    /// <summary>Common checks plus the command's own validation. Never mutates state.</summary>
    public CommandResult Validate(int playerId, IGameCommand command)
    {
        if (command is null) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "null command");
        if (!_sim.State.Players.TryGetValue(playerId, out var player))
            return CommandResult.Fail(CommandRejectReason.UnknownPlayer, $"player {playerId}");
        if (player.IsDefeated && command is not IMetaCommand) return CommandResult.Fail(CommandRejectReason.PlayerDefeated);
        if (_sim.State.Victory.IsEnded && command is not IMetaCommand)
            return CommandResult.Fail(CommandRejectReason.MatchEnded);
        if (command is IDevCommand && !_sim.State.Match.DevMode)
            return CommandResult.Fail(CommandRejectReason.DevOnly, "development mode is off");
        return command.Validate(_sim, playerId);
    }

    /// <summary>Validates and, if valid, executes immediately.</summary>
    public CommandResult Execute(int playerId, IGameCommand command, long sequence = 0)
    {
        var result = Validate(playerId, command);
        if (result.Success)
        {
            command.Execute(_sim, playerId);
        }
        else
        {
            _sim.Emit(new SimEvent(_sim.State.Tick, SimEventType.CommandRejected, playerId)
            {
                Reason = result.Reason,
                Message = result.Detail,
                CommandType = command?.GetType().Name,
                CommandSequence = sequence,
            });
        }
        return result;
    }

    internal void ProcessQueued(Action<int, IGameCommand>? accepted)
    {
        while (_queue.Count > 0)
        {
            var pending = _queue.Dequeue();
            if (Execute(pending.PlayerId, pending.Command, pending.Sequence).Success)
                accepted?.Invoke(pending.PlayerId, pending.Command);
        }
    }

    private readonly record struct PendingCommand(long Sequence, int PlayerId, IGameCommand Command);
}
