using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Pipeline step 12: victory. Reads state only (population code is untouched) and refreshes
/// <see cref="VictoryState.Progress"/> every <see cref="IntervalTicks"/> for all modes.
/// <list type="bullet">
/// <item>Continuous Game (<see cref="VictoryType.None"/>): never ends.</item>
/// <item>Economic Skirmish (<see cref="VictoryType.SettlerResidents"/>): progress = residents of the condition's
/// tier or higher over all the player's settlements. The first player with progress ≥ target wins (several in the
/// same check: highest progress, then lowest player id). All other players are defeated. The match result
/// (winner, end tick, duration, reason) stays in <see cref="VictoryState"/>; the simulation stops advancing.</item>
/// </list>
/// DD-073: every check first defeats players without settlement, ship and land unit (all modes,
/// <see cref="Land.DefeatRules"/>); in modes with a winner the last undefeated player wins.
/// Teams are not used for victory in 0.0.1 (one winner). After Keep playing (<see cref="VictoryState.Continued"/>)
/// the match behaves like a Continuous Game.</summary>
public sealed class VictorySystem : ISimulationSystem
{
    public const int IntervalTicks = SimConstants.TicksPerSecond;

    public string Name => "Victory";

    public void Update(GameSimulation sim)
    {
        if (!SimTime.IsDue(sim.State.Tick, IntervalTicks)) return;
        Evaluate(sim);
    }

    /// <summary>Refreshes progress and ends the match if a target is reached. Safe to call any time.</summary>
    public static void Evaluate(GameSimulation sim)
    {
        var victory = sim.State.Victory;
        if (victory.IsEnded) return;
        var def = sim.Content.FindVictoryCondition(victory.ConditionId);
        var tier = def?.TierId is null ? sim.Content.Tiers.FirstOrDefault(t => t.Id == "settlers") : sim.Content.FindTier(def.TierId);
        foreach (var player in sim.State.Players.Values)
            victory.Progress[player.Id] = tier is null ? 0 : ResidentsAtOrAbove(sim, player.Id, tier);
        victory.ProgressTick = sim.State.Tick;

        Land.DefeatRules.Check(sim);
        if (victory.Continued || def is null || def.Type == VictoryType.None) return;
        if (LastStanding(sim) is { } survivor)
        {
            End(sim, survivor, 0, $"{sim.State.Players[survivor].Name} defeated all opponents");
            return;
        }
        if (victory.Target <= 0) return;
        var winner = 0;
        var best = -1;
        foreach (var (playerId, progress) in victory.Progress)
        {
            if (!sim.State.Players.TryGetValue(playerId, out var p) || p.IsDefeated) continue;
            if (progress < victory.Target || progress <= best) continue;
            best = progress;
            winner = playerId;
        }
        if (winner == 0) return;

        var name = sim.State.Players[winner].Name;
        End(sim, winner, best, $"{name} reached {best} {tier?.Name ?? "Settler"} residents (target {victory.Target})");
    }

    /// <summary>DD-073: the only undefeated player once at least two players took part and all others are defeated.</summary>
    private static int? LastStanding(GameSimulation sim)
    {
        if (sim.State.Players.Count < 2) return null;
        int? survivor = null;
        foreach (var p in sim.State.Players.Values)
        {
            if (p.IsDefeated) continue;
            if (survivor is not null) return null;
            survivor = p.Id;
        }
        return survivor;
    }

    private static void End(GameSimulation sim, int winner, int value, string reason)
    {
        var victory = sim.State.Victory;
        victory.IsEnded = true;
        victory.WinnerPlayerId = winner;
        victory.EndedTick = sim.State.Tick;
        victory.EndReason = reason;
        foreach (var p in sim.State.Players.Values)
            if (p.Id != winner) p.IsDefeated = true;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.MatchEnded, SimConstants.NoPlayer) { EntityId = winner, Value = value, Message = reason });
    }

    /// <summary>Residents in the player's residences whose tier order ≥ <paramref name="tier"/>'s order.</summary>
    public static int ResidentsAtOrAbove(GameSimulation sim, int playerId, PopulationTierDefinition tier)
    {
        var total = 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Residence is null) continue;
            var t = sim.Content.FindTier(b.Residence.TierId);
            if (t is not null && t.Order >= tier.Order) total += b.Residence.Residents;
        }
        return total;
    }
}
