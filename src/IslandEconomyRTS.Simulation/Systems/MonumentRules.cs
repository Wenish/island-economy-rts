using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-063 special buildings: the monument unlock (balance.monumentUnlock), the once-per-player limit
/// (<see cref="BuildingDefinition.MaxPerPlayer"/>) and the decaying tax tolerance granted by the palace and the
/// cathedral (<see cref="BuildingDefinition.TaxTolerance"/>).</summary>
public static class MonumentRules
{
    public static bool IsMonumentUnlocked(GameSimulation sim, int playerId) =>
        sim.State.Players.TryGetValue(playerId, out var p) && p.MonumentUnlocked;

    /// <summary>Buildings of the kind the player owns, unfinished ones included, ruins excluded.</summary>
    public static int CountForPlayer(GameSimulation sim, int playerId, string defId)
    {
        var n = 0;
        foreach (var b in sim.State.Buildings.Values)
            if (b.OwnerId == playerId && b.DefId == defId && !b.IsRuin) n++;
        return n;
    }

    /// <summary>DD-077: arches the player may still place (credits minus owned ones, unfinished included).</summary>
    public static int FreeTriumphCredits(GameSimulation sim, int playerId, BuildingDefinition def) =>
        sim.State.Players.TryGetValue(playerId, out var p)
            ? Math.Max(0, p.TriumphalArchCredits - CountForPlayer(sim, playerId, def.Id))
            : 0;

    /// <summary>Residents of balance.monumentUnlock's tier or higher living in completed residences whose happiness
    /// reaches its minimum.</summary>
    public static int HappyResidents(GameSimulation sim, int playerId)
    {
        var rule = sim.Content.Balance.MonumentUnlock;
        var tier = sim.Content.FindTier(rule.TierId);
        if (tier is null) return 0;
        var total = 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Residence is not { } r || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
            if (r.Happiness < rule.MinHappiness) continue;
            if (sim.Content.FindTier(r.TierId) is { } t && t.Order >= tier.Order) total += r.Residents;
        }
        return total;
    }

    /// <summary>Seconds the condition still has to hold (0 once unlocked).</summary>
    public static double SecondsUntilUnlock(GameSimulation sim, PlayerState player)
    {
        if (player.MonumentUnlocked) return 0;
        var needed = SimTime.SecondsToTicks(sim.Content.Balance.MonumentUnlock.Seconds);
        return Math.Max(0, needed - player.MonumentProgressTicks) / (double)SimConstants.TicksPerSecond;
    }

    /// <summary>Called by the population system once per interval (players in ascending id), after happiness was
    /// updated: the condition held over the interval adds it to the progress, a miss resets it.</summary>
    public static void UpdateMonumentProgress(GameSimulation sim, int intervalTicks)
    {
        var rule = sim.Content.Balance.MonumentUnlock;
        var needed = SimTime.SecondsToTicks(rule.Seconds);
        foreach (var p in sim.State.Players.Values)
        {
            if (p.MonumentUnlocked) continue;
            if (HappyResidents(sim, p.Id) < rule.MinResidents)
            {
                p.MonumentProgressTicks = 0;
                continue;
            }
            p.MonumentProgressTicks += intervalTicks;
            if (p.MonumentProgressTicks < needed) continue;
            p.MonumentUnlocked = true;
            p.MonumentProgressTicks = 0;
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.MonumentUnlocked, p.Id));
        }
    }

    public static void GrantTaxTolerance(GameSimulation sim, int playerId, TaxToleranceDefinition def)
    {
        if (!sim.State.Players.TryGetValue(playerId, out var p)) return;
        (p.TaxTolerances ??= []).Add(new TaxToleranceState
        {
            TierId = def.TierId,
            Happiness = def.Happiness,
            StartTick = sim.State.Tick,
            DurationTicks = Math.Max(1, SimTime.SecondsToTicks(def.DurationSeconds)),
        });
    }

    /// <summary>Current happiness points of tax penalty the player's grants cancel for the tier (sum of all grants,
    /// each decaying linearly to 0).</summary>
    public static double TaxToleranceBonus(GameSimulation sim, PlayerState player, string tierId)
    {
        if (player.TaxTolerances is not { Count: > 0 } grants) return 0;
        var now = sim.State.Tick;
        var bonus = 0.0;
        foreach (var g in grants)
        {
            if (g.TierId != tierId) continue;
            var left = g.StartTick + g.DurationTicks - now;
            if (left > 0) bonus += g.Happiness * Math.Min(1.0, left / (double)g.DurationTicks);
        }
        return bonus;
    }

    /// <summary>Seconds until the player's last grant has decayed (0 = none active).</summary>
    public static double TaxToleranceSecondsLeft(GameSimulation sim, PlayerState player)
    {
        if (player.TaxTolerances is not { Count: > 0 } grants) return 0;
        var end = grants.Max(g => g.StartTick + g.DurationTicks);
        return Math.Max(0, end - sim.State.Tick) / (double)SimConstants.TicksPerSecond;
    }

    /// <summary>Removes expired grants (the list goes back to null when empty).</summary>
    public static void PruneTaxTolerances(GameSimulation sim)
    {
        var now = sim.State.Tick;
        foreach (var p in sim.State.Players.Values)
        {
            if (p.TaxTolerances is not { } grants) continue;
            grants.RemoveAll(g => g.StartTick + g.DurationTicks <= now);
            if (grants.Count == 0) p.TaxTolerances = null;
        }
    }
}
