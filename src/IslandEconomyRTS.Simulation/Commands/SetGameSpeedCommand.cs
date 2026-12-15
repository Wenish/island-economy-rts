namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Sets the game speed (0 = pause, or 1/2/4 per balance.gameSpeeds). In multiplayer only the
/// host may change speed; AI players never do.</summary>
[GameCommand("setGameSpeed")]
public sealed record SetGameSpeedCommand(int Speed) : IMetaCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.Content.Balance.GameSpeeds.Contains(Speed))
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"speed {Speed} not allowed");
        var player = sim.State.Players[playerId];
        if (player.IsAi) return CommandResult.Fail(CommandRejectReason.NotAuthorized, "AI cannot change speed");
        if (sim.State.Match.IsMultiplayer && playerId != sim.State.Match.HostPlayerId)
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, "only the host controls speed");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        if (sim.State.Speed == Speed) return;
        sim.State.Speed = Speed;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.GameSpeedChanged, playerId) { Value = Speed });
    }
}
