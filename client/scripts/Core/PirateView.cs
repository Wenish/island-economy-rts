using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Core;

/// <summary>DD-069: what the local player sees of one crew (docs/design/PirateSystem.md, "Sichtbarkeit für Spieler").
/// Rumor: inexact circle; Known: exact revier and nest position.</summary>
public readonly record struct PirateZone(PirateCrewState Crew, string Name, Color Color, PirateIntelLevel Level,
    Vector2 Center, float Radius, Vector2? Nest);

/// <summary>DD-069 presentation helpers for pirate crews: names, colours, ship status and the local player's intel.
/// Read-only over the sim state.</summary>
public static class PirateView
{
    public static string CrewName(GameSimulation sim, int crewId) => PirateRules.CrewDefinition(sim, crewId)?.Name ?? "Pirates";

    public static Color CrewColor(GameSimulation sim, int crewId) =>
        Palette.FromHex(PirateRules.CrewDefinition(sim, crewId)?.Color ?? "#202020");

    public static string CrewColorHex(GameSimulation sim, int crewId) => PirateRules.CrewDefinition(sim, crewId)?.Color ?? "#202020";

    /// <summary>Name of the crew's current nest stage (Pirate Camp / Hideout / Fortress).</summary>
    public static string StageName(GameSimulation sim, PirateCrewState crew)
    {
        if (crew.NestBuildingId != 0 && sim.State.Buildings.TryGetValue(crew.NestBuildingId, out var kontor)
            && sim.Content.FindBuilding(kontor.DefId) is { } def)
            return def.Name;
        var stages = sim.Content.Pirates.NestStages;
        return stages.Count == 0 ? "Nest" : stages[Math.Clamp(crew.NestStage, 0, stages.Count - 1)].Name;
    }

    /// <summary>Player-facing status of a pirate crew ship.</summary>
    public static string ShipStatus(GameSimulation sim, ShipState ship)
    {
        if (ship.IsSurrendered(sim.State.Tick)) return "Surrendered";
        if (sim.State.FindPirateCrew(ship.OwnerId) is { } crew && crew.FounderShipId == ship.Id && crew.NestBuildingId == 0)
            return "Sailing to found a nest";
        return ship.PirateTask switch
        {
            PirateShipTask.Patrol => "Patrolling",
            PirateShipTask.Hunt => "Hunting",
            PirateShipTask.Raid => "Raiding",
            PirateShipTask.Return => "Retreating to the nest",
            PirateShipTask.FenceTrip => "On a fence trip",
            _ => ship.PirateTask.ToString(),
        };
    }

    public static Vector2? BuildingCenter(GameSimulation sim, int buildingId)
    {
        if (!sim.State.Buildings.TryGetValue(buildingId, out var b) || sim.Content.FindBuilding(b.DefId) is not { } def) return null;
        var (x, y) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector2((float)x, (float)y);
    }

    /// <summary>Zones of the crews the player has intel on (crew order).</summary>
    public static List<PirateZone> Zones(GameSimulation sim, int playerId)
    {
        var list = new List<PirateZone>();
        if (!sim.State.Players.TryGetValue(playerId, out var player) || player.PirateIntel is not { Count: > 0 } intelMap) return list;
        foreach (var crew in sim.State.PirateCrews)
        {
            if (crew.Status != PirateCrewStatus.Active || !crew.HasRevier || !intelMap.TryGetValue(crew.Id, out var intel)) continue;
            if (intel.Level == PirateIntelLevel.None) continue;
            Vector2 center;
            float radius;
            Vector2? nest = null;
            if (intel.Level == PirateIntelLevel.Known)
            {
                center = new Vector2((float)crew.RevierX, (float)crew.RevierY);
                radius = (float)sim.Content.Pirates.RevierRadius;
                nest = BuildingCenter(sim, crew.NestBuildingId);
            }
            else
            {
                var (x, y, r) = PirateIntelRules.RumorCircle(sim, crew, intel);
                center = new Vector2((float)x, (float)y);
                radius = (float)r;
            }
            list.Add(new PirateZone(crew, CrewName(sim, crew.Id), CrewColor(sim, crew.Id), intel.Level, center, radius, nest));
        }
        return list;
    }

    /// <summary>Changes whenever <see cref="Zones"/> would draw something different.</summary>
    public static int Signature(GameSimulation sim, int playerId)
    {
        var h = new HashCode();
        h.Add(AppSettings.ShowPirateZones);
        if (sim.State.Players.TryGetValue(playerId, out var player) && player.PirateIntel is { } map)
            foreach (var (crewId, intel) in map)
            {
                h.Add(crewId);
                h.Add(intel.Level);
                if (sim.State.FindPirateCrew(crewId) is not { } crew) continue;
                h.Add(crew.Status);
                h.Add(crew.RevierX);
                h.Add(crew.RevierY);
                h.Add(crew.NestBuildingId);
                h.Add(crew.NestStage);
            }
        return h.ToHashCode();
    }

    /// <summary>Known reviere the segment a→b passes through (tile coordinates); empty if none.</summary>
    public static IEnumerable<PirateZone> KnownZonesOnSegment(IReadOnlyList<PirateZone> zones, Vector2 a, Vector2 b)
    {
        foreach (var z in zones)
        {
            if (z.Level != PirateIntelLevel.Known) continue;
            if (DistanceToSegment(z.Center, a, b) <= z.Radius) yield return z;
        }
    }

    public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var len = ab.LengthSquared();
        var t = len < 1e-6f ? 0f : Mathf.Clamp((p - a).Dot(ab) / len, 0f, 1f);
        return p.DistanceTo(a + ab * t);
    }
}
