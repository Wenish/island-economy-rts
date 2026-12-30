using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>Pipeline step 11: AI players. Each AI decides every difficulty.decisionIntervalSeconds (game time, so
/// game speed scales it like every other system) in ascending player id order. Decisions only issue normal
/// commands through <see cref="GameSimulation.ExecuteNow"/> (same validation path as human commands, executed
/// immediately so nothing is pending between ticks and saves stay exact). Not-implemented difficulties run the
/// Medium AI with the Medium parameters.</summary>
public sealed class AiSystem : ISimulationSystem
{
    public string Name => "AI";

    public void Update(GameSimulation sim)
    {
        MediumAi.RecordPirateEvents(sim);
        foreach (var ai in sim.State.AiStates.Values)
        {
            if (!sim.State.Players.TryGetValue(ai.PlayerId, out var player) || player.IsDefeated || !player.IsAi) continue;
            if (ai.Paused || sim.State.Tick < ai.NextDecisionTick) continue;
            // The chosen level comes first, so saves from before DD-133 pick up the difficulty they asked for.
            var difficulty = MatchFactory.EffectiveAiDifficulty(sim.Content,
                string.IsNullOrEmpty(ai.DifficultyId) ? ai.EffectiveDifficultyId : ai.DifficultyId);
            if (ai.EffectiveDifficultyId != difficulty.Id) ai.EffectiveDifficultyId = difficulty.Id;
            ai.NextDecisionTick = sim.State.Tick + Math.Max(1, SimTime.SecondsToTicks(difficulty.DecisionIntervalSeconds));
            new MediumAi(sim, ai, difficulty).Decide();
        }
    }
}
