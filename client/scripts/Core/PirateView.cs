using System.Runtime.CompilerServices;
using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Core;

/// <summary>DD-069: what the local player sees of one crew (docs/design/PirateSystem.md, "Sichtbarkeit für Spieler").
/// Rumor: inexact circle (<see cref="Center"/>, <see cref="Radius"/>); Known: exact revier (<see cref="Mask"/>, DD-070)
/// and nest position.</summary>
public readonly record struct PirateZone(PirateCrewState Crew, string Name, Color Color, PirateIntelLevel Level,
    Vector2 Center, float Radius, Vector2? Nest, PirateRevierMask? Mask = null);

/// <summary>DD-070: tile mask of one crew's revier (revier water plus the revier islands' own tiles, see
/// <see cref="PirateRevier"/>), with its water tiles, merged border segments (tile-corner coordinates, pairs) and
/// row runs of revier water. Built by <see cref="PirateView.RevierMask"/> only when the revier changes.</summary>
public sealed class PirateRevierMask
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required ulong[] Bits { get; init; }
    /// <summary>Navigable water tile indices of the revier, row-major ascending.</summary>
    public required int[] Water { get; init; }
    /// <summary>Border line where the mask changes: segment endpoints in pairs (tile corners, x = column, y = row).</summary>
    public required Vector2[] Border { get; init; }
    /// <summary>Row runs of revier water: (row, first column, last column inclusive).</summary>
    public required (int Y, int X0, int X1)[] WaterRuns { get; init; }

    public bool Has(int index) => (Bits[index >> 6] & (1UL << (index & 63))) != 0;

    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && Has(y * Width + x);
}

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
            PirateRevierMask? mask = null;
            if (intel.Level == PirateIntelLevel.Known)
            {
                center = new Vector2((float)crew.RevierX, (float)crew.RevierY);
                radius = (float)sim.Content.Pirates.RevierRadius;
                nest = BuildingCenter(sim, crew.NestBuildingId);
                mask = RevierMask(sim, crew);
            }
            else
            {
                var (x, y, r) = PirateIntelRules.RumorCircle(sim, crew, intel);
                center = new Vector2((float)x, (float)y);
                radius = (float)r;
            }
            list.Add(new PirateZone(crew, CrewName(sim, crew.Id), CrewColor(sim, crew.Id), intel.Level, center, radius, nest, mask));
        }
        return list;
    }

    private sealed class MaskEntry
    {
        public bool Built;
        public int[]? Islands;
        public double X, Y;
        public PirateRevierMask? Mask;
    }

    private static readonly ConditionalWeakTable<GameSimulation, Dictionary<int, MaskEntry>> Masks = new();

    /// <summary>Number of revier masks built so far (diagnostics / tests: must not grow while reviers stay).</summary>
    public static int MaskBuilds { get; private set; }

    /// <summary>DD-070: the crew's revier mask; rebuilt only when its island list (or, for old saves without one, the
    /// circle centre) changes. Snapshot clients get new list instances each update, so lists compare by content.
    /// Null without a revier.</summary>
    public static PirateRevierMask? RevierMask(GameSimulation sim, PirateCrewState crew)
    {
        if (!crew.HasRevier) return null;
        var cache = Masks.GetOrCreateValue(sim);
        if (!cache.TryGetValue(crew.Id, out var entry)) cache[crew.Id] = entry = new MaskEntry();
        var islands = crew.RevierIslands;
        var same = islands is null
            ? entry.Islands is null && entry.X == crew.RevierX && entry.Y == crew.RevierY
            : entry.Islands is not null && islands.SequenceEqual(entry.Islands);
        if (same && entry.Built) return entry.Mask;
        entry.Built = true;
        entry.Islands = islands?.ToArray();
        entry.X = crew.RevierX;
        entry.Y = crew.RevierY;
        entry.Mask = BuildMask(sim, crew);
        MaskBuilds++;
        return entry.Mask;
    }

    private static PirateRevierMask? BuildMask(GameSimulation sim, PirateCrewState crew)
    {
        if (PirateRevier.Bounds(sim, crew) is not { } b) return null;
        var map = sim.Map;
        int w = map.Width, h = map.Height;
        int minX = Math.Max(0, b.MinX - 1), minY = Math.Max(0, b.MinY - 1);
        int maxX = Math.Min(w - 1, b.MaxX + 1), maxY = Math.Min(h - 1, b.MaxY + 1);
        var zones = PirateRevier.Zones(sim);
        bool[]? islandMask = null;
        if (crew.RevierIslands is { } list)
        {
            islandMask = new bool[zones.IslandCount];
            foreach (var i in list)
                if (i >= 0 && i < islandMask.Length) islandMask[i] = true;
        }
        var bits = new ulong[(map.TileCount + 63) >> 6];
        var isWater = new bool[(maxX - minX + 1) * (maxY - minY + 1)];
        var water = new List<int>();
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            var i = y * w + x;
            bool wet;
            if (islandMask is not null)
            {
                var z = zones.ZoneAt(i);
                if (z < 0 || z >= islandMask.Length || !islandMask[z]) continue;
                wet = zones.DistanceAt(i) > 0;
            }
            else
            {
                if (!PirateRevier.IsInRevier(sim, crew, new TilePos(x, y))) continue;
                wet = TerrainInfo.IsNavigable(map.GetTerrain(x, y));
            }
            bits[i >> 6] |= 1UL << (i & 63);
            if (!wet) continue;
            water.Add(i);
            isWater[(y - minY) * (maxX - minX + 1) + (x - minX)] = true;
        }
        var mask = new PirateRevierMask { Width = w, Height = h, Bits = bits, Water = water.ToArray(), Border = [], WaterRuns = [] };

        var border = new List<Vector2>();
        // Horizontal edges on the line between rows y-1 and y, merged into runs.
        for (var y = minY; y <= maxY + 1; y++)
        {
            var start = -1;
            for (var x = minX; x <= maxX + 1; x++)
            {
                var edge = x <= maxX && mask.Contains(x, y) != mask.Contains(x, y - 1);
                if (edge && start < 0) start = x;
                else if (!edge && start >= 0)
                {
                    border.Add(new Vector2(start, y));
                    border.Add(new Vector2(x, y));
                    start = -1;
                }
            }
        }
        for (var x = minX; x <= maxX + 1; x++)
        {
            var start = -1;
            for (var y = minY; y <= maxY + 1; y++)
            {
                var edge = y <= maxY && mask.Contains(x, y) != mask.Contains(x - 1, y);
                if (edge && start < 0) start = y;
                else if (!edge && start >= 0)
                {
                    border.Add(new Vector2(x, start));
                    border.Add(new Vector2(x, y));
                    start = -1;
                }
            }
        }
        var runs = new List<(int, int, int)>();
        var bw = maxX - minX + 1;
        for (var y = minY; y <= maxY; y++)
        {
            var start = -1;
            for (var x = minX; x <= maxX + 1; x++)
            {
                var wet = x <= maxX && isWater[(y - minY) * bw + (x - minX)];
                if (wet && start < 0) start = x;
                else if (!wet && start >= 0)
                {
                    runs.Add((y, start, x - 1));
                    start = -1;
                }
            }
        }
        return new PirateRevierMask
        {
            Width = w, Height = h, Bits = bits, Water = mask.Water, Border = border.ToArray(), WaterRuns = runs.ToArray(),
        };
    }

    /// <summary>Known zones whose revier contains the tile (DD-070: <see cref="PirateRevier.IsInRevier(GameSimulation, PirateCrewState, TilePos)"/>).</summary>
    public static IEnumerable<PirateZone> KnownZonesAt(GameSimulation sim, IReadOnlyList<PirateZone> zones, TilePos tile)
    {
        foreach (var z in zones)
            if (z.Level == PirateIntelLevel.Known && PirateRevier.IsInRevier(sim, z.Crew, tile)) yield return z;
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
                h.Add(crew.HasRevier);
                if (crew.RevierIslands is { } islands)
                    foreach (var i in islands) h.Add(i);
            }
        return h.ToHashCode();
    }

    /// <summary>Known reviere the straight segment a→b (tile coordinates) passes through, sampled every tile with
    /// <see cref="PirateRevier.IsInRevier(GameSimulation, PirateCrewState, double, double)"/>; empty if none.</summary>
    public static IEnumerable<PirateZone> KnownZonesOnSegment(GameSimulation sim, IReadOnlyList<PirateZone> zones, Vector2 a, Vector2 b)
    {
        var steps = Math.Max(1, (int)Mathf.Ceil(a.DistanceTo(b)));
        foreach (var z in zones)
        {
            if (z.Level != PirateIntelLevel.Known) continue;
            for (var i = 0; i <= steps; i++)
            {
                var p = a.Lerp(b, (float)i / steps);
                if (!PirateRevier.IsInRevier(sim, z.Crew, p.X, p.Y)) continue;
                yield return z;
                break;
            }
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
