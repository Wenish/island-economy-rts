using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>"Keep playing" after the match ended (UI rebuild gap decision 1, frame O03). Only the host (the human
/// player in singleplayer) may continue. The result (winner, end tick, reason) stays in <see cref="VictoryState"/>,
/// <see cref="VictoryState.Continued"/> turns the match into a continuous game: ticks advance again, commands are
/// accepted and no further winner is declared. Players the victory marked defeated play on when they still own a
/// settlement, ship or land unit. Players that lost everything stay defeated.</summary>
[GameCommand("continueMatch")]
public sealed record ContinueMatchCommand : IMetaCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Victory.IsEnded) return CommandResult.Fail(CommandRejectReason.InvalidState, "match has not ended");
        var player = sim.State.Players[playerId];
        if (player.IsAi) return CommandResult.Fail(CommandRejectReason.NotAuthorized, "AI cannot continue the match");
        if (sim.State.Match.IsMultiplayer && playerId != sim.State.Match.HostPlayerId)
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, "only the host can continue the match");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var state = sim.State;
        state.Victory.IsEnded = false;
        state.Victory.Continued = true;
        var alive = new HashSet<int>();
        foreach (var s in state.Settlements.Values) alive.Add(s.OwnerId);
        foreach (var s in state.Ships.Values) alive.Add(s.OwnerId);
        foreach (var u in state.Units.Values) alive.Add(u.OwnerId);
        foreach (var p in state.Players.Values)
            if (p.IsDefeated && alive.Contains(p.Id)) p.IsDefeated = false;
        sim.Emit(new SimEvent(state.Tick, SimEventType.MatchContinued, playerId));
    }
}
