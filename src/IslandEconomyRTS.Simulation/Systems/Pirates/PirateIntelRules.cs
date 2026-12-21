using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069: what players know about each crew (docs/design/PirateSystem.md, "Sichtbarkeit für Spieler"), stored
/// per player and crew in <see cref="PlayerState.PirateIntel"/>.
/// <list type="bullet">
/// <item>Rumor (<see cref="NoteSighting"/>): a ship of the crew came within behaviour.sightRadius of an own ship, tower
/// or Kontor (<see cref="PirateIntelSystem"/>), the crew raided an own Kontor, took an own ship's surrender, or the
/// player saw a crew clash. The rumor circle has intel.rumorRadiusFactor × the radius of the circle around the revier's
/// bounding box (<see cref="RevierCircle"/>) and contains it;
/// its offset comes from a hash of match seed, player, crew and wave tick, so it uses no RNG stream.</item>
/// <item>Known (<see cref="MarkKnown"/>): an own ship came within intel.surveyRadius of the nest island.</item>
/// <item>Reset (<see cref="ResetCrew"/>): a destroyed crew (returning or finally defeated) is forgotten by everyone.</item>
/// </list></summary>
public static class PirateIntelRules
{
    public static PirateIntelState? Get(PlayerState player, int crewId) =>
        player.PirateIntel is { } map && map.TryGetValue(crewId, out var intel) ? intel : null;

    public static PirateIntelLevel Level(GameSimulation sim, int playerId, int crewId) =>
        sim.State.Players.TryGetValue(playerId, out var p) ? Get(p, crewId)?.Level ?? PirateIntelLevel.None : PirateIntelLevel.None;

    /// <summary>All players forget the crew's revier and nest (a returning crew picks a new site; a finally defeated
    /// crew disappears from the map).</summary>
    public static void ResetCrew(GameSimulation sim, PirateCrewState crew)
    {
        foreach (var player in sim.State.Players.Values)
        {
            if (player.PirateIntel is not { } map || !map.Remove(crew.Id)) continue;
            if (map.Count == 0) player.PirateIntel = null;
        }
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateIntelUpdated, 0) { Value = crew.Id, Message = "reset" });
    }

    /// <summary>The player saw the crew (see the class summary): None becomes Rumor.</summary>
    public static void NoteSighting(GameSimulation sim, int playerId, int crewId)
    {
        if (!TryIntel(sim, playerId, crewId, out var player, out var crew)) return;
        if (Get(player, crewId) is not null) return;
        Create(sim, player, crew, PirateIntelLevel.Rumor);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateIntelUpdated, playerId) { Value = crewId, Message = "rumor" });
    }

    /// <summary>The player surveyed the nest island: the exact revier and nest become known.</summary>
    public static void MarkKnown(GameSimulation sim, int playerId, int crewId)
    {
        if (!TryIntel(sim, playerId, crewId, out var player, out var crew)) return;
        var intel = Get(player, crewId) ?? Create(sim, player, crew, PirateIntelLevel.Known);
        if (intel.KnownTick != 0) return;
        intel.Level = PirateIntelLevel.Known;
        intel.KnownTick = Math.Max(1, sim.State.Tick);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateIntelUpdated, playerId) { Value = crewId, Message = "known" });
    }

    /// <summary>Centre and radius of the player's rumor circle of the crew (contains the revier's enclosing circle,
    /// see <see cref="RevierCircle"/>; the stored offset is clamped to the current revier size).</summary>
    public static (double X, double Y, double Radius) RumorCircle(GameSimulation sim, PirateCrewState crew, PirateIntelState intel)
    {
        var (x, y, r) = RevierCircle(sim, crew);
        var factor = sim.Content.Pirates.Intel.RumorRadiusFactor;
        var (ox, oy) = (intel.RumorOffsetX, intel.RumorOffsetY);
        var max = (factor - 1) * r;
        var len = Math.Sqrt(ox * ox + oy * oy);
        if (len > max && len > 0) (ox, oy) = (ox * max / len, oy * max / len);
        return (x + ox, y + oy, r * factor);
    }

    /// <summary>DD-070: circle around the revier's bounding box (<see cref="PirateRevier.Bounds"/>), the base of the
    /// deliberately vague rumor; the old revier circle without an island list.</summary>
    public static (double X, double Y, double Radius) RevierCircle(GameSimulation sim, PirateCrewState crew)
    {
        if (crew.RevierIslands is null || PirateRevier.Bounds(sim, crew) is not { } b)
            return (crew.RevierX, crew.RevierY, sim.Content.Pirates.RevierRadius);
        var w = b.MaxX + 1 - b.MinX;
        var h = b.MaxY + 1 - b.MinY;
        return (b.MinX + w / 2.0, b.MinY + h / 2.0, Math.Sqrt(w * w + h * h) / 2);
    }

    private static bool TryIntel(GameSimulation sim, int playerId, int crewId, out PlayerState player, out PirateCrewState crew)
    {
        crew = null!;
        if (!sim.State.Players.TryGetValue(playerId, out player!)) return false;
        if (sim.State.FindPirateCrew(crewId) is not { Status: PirateCrewStatus.Active, HasRevier: true } c) return false;
        crew = c;
        return true;
    }

    private static PirateIntelState Create(GameSimulation sim, PlayerState player, PirateCrewState crew, PirateIntelLevel level)
    {
        var p = sim.Content.Pirates;
        var maxOffset = (p.Intel.RumorRadiusFactor - 1) * RevierCircle(sim, crew).Radius;
        var h = Hash(sim.State.Match.Seed, player.Id, crew.Id, crew.LastWaveTick);
        var angle = Unit(h) * 2 * Math.PI;
        var dist = Math.Sqrt(Unit(Mix(h))) * maxOffset;
        var intel = new PirateIntelState
        {
            Level = level,
            RumorOffsetX = Math.Cos(angle) * dist,
            RumorOffsetY = Math.Sin(angle) * dist,
            DiscoveredTick = sim.State.Tick,
        };
        (player.PirateIntel ??= new())[crew.Id] = intel;
        return intel;
    }

    private static ulong Hash(ulong seed, int playerId, int crewId, long waveTick) =>
        Mix(Mix(Mix(seed ^ 0x5049524154455321UL) ^ (uint)playerId) ^ ((ulong)(uint)crewId << 32) ^ (ulong)waveTick);

    /// <summary>SplitMix64 finaliser.</summary>
    private static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static double Unit(ulong h) => (h >> 11) * (1.0 / (1UL << 53));
}
