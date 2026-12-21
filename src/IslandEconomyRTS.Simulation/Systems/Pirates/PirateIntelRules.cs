using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069: what players know about each crew (docs/design/PirateSystem.md, "Sichtbarkeit für Spieler").
/// Intel levels per player and crew arrive with WP-8; the wave system already calls the reset.</summary>
public static class PirateIntelRules
{
    /// <summary>All players forget the crew's revier and nest (a returning crew picks a new site; a finally defeated
    /// crew disappears from the map).</summary>
    public static void ResetCrew(GameSimulation sim, PirateCrewState crew)
    {
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateIntelUpdated, 0) { Value = crew.Id, Message = "reset" });
    }

    /// <summary>The player saw a ship of the crew at (<paramref name="x"/>, <paramref name="y"/>) (clash, later also
    /// sightings and raids). WP-8 turns this into a rumor; until then it records nothing.</summary>
    public static void NoteSighting(GameSimulation sim, int playerId, int crewId, double x, double y)
    {
    }
}
