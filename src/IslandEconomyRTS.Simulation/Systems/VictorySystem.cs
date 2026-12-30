using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Pipeline step 12: victory. Refreshes <see cref="VictoryState.Progress"/> every <see cref="IntervalTicks"/>
/// for all modes.
/// <list type="bullet">
/// <item>Continuous Game (<see cref="VictoryType.None"/>): never ends; progress = Settler residents or higher.</item>
/// <item><see cref="VictoryType.SettlerResidents"/>: residents of the condition's tier or higher.</item>
/// <item>DD-134 <see cref="VictoryType.Population"/>: all residents. <see cref="VictoryType.Wealth"/>: treasury.
/// <see cref="VictoryType.Score"/>: <see cref="ScoreRules"/> total.</item>
/// <item>DD-134 <see cref="VictoryType.Military"/>: progress = conquered settlements. Losing the last settlement
/// defeats a player; the last side standing wins.</item>
/// </list>
/// The first player with progress ≥ target wins (several in the same check: highest progress, then lowest player id).
/// DD-134: the winner's lobby team wins too; all other players are defeated. The match result (winner, end tick,
/// duration, reason) stays in <see cref="VictoryState"/>; the simulation stops advancing.
/// DD-073: every check first defeats players without settlement, ship and land unit (all modes,
/// <see cref="Land.DefeatRules"/>); in modes with a winner the last undefeated side wins. After Keep playing
/// (<see cref="VictoryState.Continued"/>) the match behaves like a Continuous Game.</summary>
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
        var type = def?.Type ?? VictoryType.None;
        var tier = def?.TierId is null ? sim.Content.Tiers.FirstOrDefault(t => t.Id == "settlers") : sim.Content.FindTier(def.TierId);
        RefreshProgress(sim, type, tier);
        victory.ProgressTick = sim.State.Tick;

        Land.DefeatRules.Check(sim, military: type == VictoryType.Military && !victory.Continued);
        if (victory.Continued || def is null || type == VictoryType.None) return;
        if (LastStanding(sim) is { } survivor)
        {
            var player = sim.State.Players[survivor];
            var who = HasTeammates(sim, player) ? $"Team {player.Team}" : player.Name;
            End(sim, survivor, type == VictoryType.Military ? victory.Progress.GetValueOrDefault(survivor) : 0, $"{who} defeated all opponents");
            return;
        }
        if (!def.HasTarget || victory.Target <= 0) return;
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

        var what = type switch
        {
            VictoryType.Population => "residents",
            VictoryType.Wealth => "coins",
            VictoryType.Score => "points",
            _ => $"{tier?.Name ?? "Settler"} residents",
        };
        End(sim, winner, best, $"{sim.State.Players[winner].Name} reached {best} {what} (target {victory.Target})");
    }

    private static void RefreshProgress(GameSimulation sim, VictoryType type, PopulationTierDefinition? tier)
    {
        var progress = sim.State.Victory.Progress;
        var players = sim.State.Players.Values;
        switch (type)
        {
            case VictoryType.Population:
                CountResidents(sim, null);
                break;
            case VictoryType.Wealth:
                foreach (var p in players) progress[p.Id] = p.Treasury;
                break;
            case VictoryType.Score:
                foreach (var (id, score) in ScoreRules.ComputeAll(sim)) progress[id] = Clamp(score.Total);
                break;
            case VictoryType.Military:
                foreach (var p in players) progress[p.Id] = p.ConqueredSettlements;
                break;
            default:
                if (tier is not null) CountResidents(sim, tier);
                else foreach (var p in players) progress[p.Id] = 0;
                break;
        }
    }

    /// <summary>Residents of every player in one pass over the buildings; <paramref name="tier"/> null counts all.</summary>
    private static void CountResidents(GameSimulation sim, PopulationTierDefinition? tier)
    {
        var totals = new Dictionary<int, long>();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Residence is null || !sim.State.Players.ContainsKey(b.OwnerId)) continue;
            if (tier is not null)
            {
                var t = sim.Content.FindTier(b.Residence.TierId);
                if (t is null || t.Order < tier.Order) continue;
            }
            totals[b.OwnerId] = totals.GetValueOrDefault(b.OwnerId) + b.Residence.Residents;
        }
        var progress = sim.State.Victory.Progress;
        foreach (var p in sim.State.Players.Values) progress[p.Id] = Clamp(totals.GetValueOrDefault(p.Id));
    }

    private static int Clamp(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    private static bool SameSide(PlayerState a, PlayerState b) => a.Id == b.Id || (a.Team != 0 && a.Team == b.Team);

    private static bool HasTeammates(GameSimulation sim, PlayerState player)
    {
        if (player.Team == 0) return false;
        foreach (var p in sim.State.Players.Values)
            if (p.Id != player.Id && p.Team == player.Team) return true;
        return false;
    }

    /// <summary>DD-073, DD-134: the best survivor of the only undefeated side once at least two sides took part and all
    /// others are defeated.</summary>
    private static int? LastStanding(GameSimulation sim)
    {
        var progress = sim.State.Victory.Progress;
        PlayerState? survivor = null;
        foreach (var p in sim.State.Players.Values)
        {
            if (p.IsDefeated) continue;
            if (survivor is null) survivor = p;
            else if (!SameSide(survivor, p)) return null;
            else if (progress.GetValueOrDefault(p.Id) > progress.GetValueOrDefault(survivor.Id)) survivor = p;
        }
        if (survivor is null) return null;
        foreach (var p in sim.State.Players.Values)
            if (!SameSide(survivor, p)) return survivor.Id;
        return null;
    }

    private static void End(GameSimulation sim, int winner, int value, string reason)
    {
        var victory = sim.State.Victory;
        victory.IsEnded = true;
        victory.WinnerPlayerId = winner;
        victory.WinnerTeam = sim.State.Players[winner].Team;
        victory.EndedTick = sim.State.Tick;
        victory.EndReason = reason;
        foreach (var p in sim.State.Players.Values)
            if (!victory.IsWinner(p)) p.IsDefeated = true;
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
