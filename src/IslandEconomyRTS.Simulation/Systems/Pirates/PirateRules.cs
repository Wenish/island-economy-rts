using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069: pirate faction setup and shared queries (docs/design/PirateSystem.md, "Mehrere Piratencrews",
/// "Fraktion"). Crews are not players; their owner ids are -1 .. -4.</summary>
public static class PirateRules
{
    /// <summary>Crews for a map whose longer side is <paramref name="mapSide"/> tiles: by pirates.json crewCounts,
    /// plus plagueExtraCrews in Plague mode, at most the number of crew definitions; 0 when pirates are off.</summary>
    public static int CrewCount(PirateDefinition pirates, int mapSide, MatchConfig config)
    {
        if (!config.PiratesEnabled) return 0;
        var count = 0;
        foreach (var c in pirates.CrewCounts)
            if (mapSide >= c.MinMapSide) count = c.Crews;
        if (config.PirateMode == PirateMode.Plague) count += pirates.PlagueExtraCrews;
        return Math.Clamp(count, 0, Math.Min(pirates.Crews.Count, SimConstants.MaxPirateCrews));
    }

    /// <summary>Creates the waiting crews of a new match (or of a save without crews) in definition order.</summary>
    public static void EnsureCrews(GameState state, ContentDatabase content, int mapSide)
    {
        if (state.PirateCrews.Count > 0) return;
        var count = CrewCount(content.Pirates, mapSide, state.Match);
        for (var i = 0; i < count; i++)
        {
            state.PirateCrews.Add(new PirateCrewState
            {
                Id = -(i + 1),
                DefId = content.Pirates.Crews[i].Id,
                Status = PirateCrewStatus.Waiting,
            });
        }
    }

    public static PirateCrewDefinition? CrewDefinition(GameSimulation sim, int ownerId) =>
        sim.State.FindPirateCrew(ownerId) is { } crew ? sim.Content.Pirates.FindCrew(crew.DefId) : null;

    /// <summary>The crew the debug spawn would send next: the first waiting or returning crew (list order) whose
    /// arrival is not requested yet.</summary>
    public static PirateCrewState? NextSpawnableCrew(GameState state)
    {
        foreach (var crew in state.PirateCrews)
            if (crew.Status is PirateCrewStatus.Waiting or PirateCrewStatus.Returning && !crew.ArrivalRequested) return crew;
        return null;
    }

    /// <summary>DD-070 debug spawn beyond the map's crew count: the next unused crew definition (null when all
    /// definitions, at most <see cref="SimConstants.MaxPirateCrews"/>, take part already).</summary>
    public static PirateCrewDefinition? NextUnusedCrewDefinition(GameState state, ContentDatabase content)
    {
        var count = state.PirateCrews.Count;
        return count < Math.Min(content.Pirates.Crews.Count, SimConstants.MaxPirateCrews) ? content.Pirates.Crews[count] : null;
    }

    /// <summary>Adds the waiting crew of <see cref="NextUnusedCrewDefinition"/> (debug spawn only).</summary>
    public static PirateCrewState AddCrew(GameState state, ContentDatabase content)
    {
        var def = NextUnusedCrewDefinition(state, content) ?? throw new InvalidOperationException("No unused pirate crew definition.");
        var crew = new PirateCrewState { Id = -(state.PirateCrews.Count + 1), DefId = def.Id, Status = PirateCrewStatus.Waiting };
        state.PirateCrews.Add(crew);
        return crew;
    }

    /// <summary>Pirate-vs-player hostility: always, unless the player pays tribute to this crew.</summary>
    public static bool IsHostileToPlayer(GameSimulation sim, int crewId, int playerId)
    {
        var crew = sim.State.FindPirateCrew(crewId);
        if (crew is null || !sim.State.Players.ContainsKey(playerId)) return false;
        return !crew.HasTributeFrom(playerId, sim.State.Tick);
    }
}
