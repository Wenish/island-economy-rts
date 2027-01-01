using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Regional colours (DD-167), <c>--art-lab=regions</c>: the same island nine times, in the middle, on the four sides and in the four corners of the
/// map, each with meadow, poor soil, woods, mountain, lake, river, fields and some houses. What differs between them is the region and nothing else.</summary>
public static partial class ArtLab
{
    private const int RegionsSize = 120;
    private const int RegionsStep = 40;

    /// <summary>Middle of the nine islands, row by row.</summary>
    private static readonly (int X, int Y)[] RegionIslands =
        [.. Enumerable.Range(0, 9).Select(k => (RegionsStep / 2 + k % 3 * RegionsStep, RegionsStep / 2 + k / 3 * RegionsStep))];

    private static string[] RegionsMap()
    {
        static bool Land(int x, int y)
        {
            var (dx, dy) = ((x % RegionsStep) - RegionsStep / 2, (y % RegionsStep) - RegionsStep / 2);
            var turn = Math.Atan2(dy, dx);
            return Math.Sqrt(dx * dx + dy * dy) < 13.2 + 1.3 * Math.Sin(3 * turn + 0.6) + 0.8 * Math.Sin(5 * turn);
        }
        static bool Near(int x, int y, int reach, bool land)
        {
            for (var dy = -reach; dy <= reach; dy++)
            for (var dx = -reach; dx <= reach; dx++)
                if (Land(x + dx, y + dy) == land) return true;
            return false;
        }
        static char Inland(int dx, int dy) => (dx, dy) switch
        {
            ( >= -7 and <= -2, >= -8 and <= -4) => 'r',
            ( >= 2 and <= 5, >= -6 and <= -4) => 'l',
            (3, < -6) => 'w',
            ( >= -9 and <= -5, >= 2 and <= 7) => 'f',
            ( >= 7 and <= 9, >= 0 and <= 4) => 'f',
            _ => 'g',
        };
        var rows = new string[RegionsSize];
        for (var y = 0; y < RegionsSize; y++)
            rows[y] = new string([.. Enumerable.Range(0, RegionsSize).Select(x =>
            {
                if (x < 1 || y < 1 || !Land(x, y)) return Near(x, y, 2, true) ? ':' : '~';
                var tile = Inland(x % RegionsStep - RegionsStep / 2, y % RegionsStep - RegionsStep / 2);
                return tile != 'w' && Near(x, y, 1, false) ? '.' : tile;
            })]);
        return rows;
    }

    private static string RegionsJson(string[] rows)
    {
        var islands = RegionIslands.Select((at, k) => $$"""{ "id": "lab{{k}}", "name": "Lab {{k}}", "anchor": { "x": {{at.X}}, "y": {{at.Y}} }, "role": "{{(k == 4 ? "start" : "neutral")}}", "settleable": true, "fertilities": ["grain"], "ironDeposits": [], "resources": [] }""");
        return $$"""
            {
              "id": "art_lab", "name": "Art Lab", "width": {{RegionsSize}}, "height": {{RegionsSize}},
              "legend": { "~": "ocean", ":": "shallowWater", ".": "beach", "g": "grass", "f": "forest", "r": "rock", "w": "river", "l": "lake" },
              "islands": [ {{string.Join(",", islands)}} ],
              "startPositions": [ { "index": 0, "homeIslandId": "lab4", "shipSpawn": { "x": 40, "y": 40 }, "shipRotationDegrees": 0 } ],
              "traders": [],
              "rows": [{{string.Join(",", rows.Select(r => $"\"{r}\""))}}]
            }
            """;
    }

    private static void FillRegions(GameSimulation sim, int player)
    {
        foreach (var (cx, cy) in RegionIslands)
        {
            foreach (var (id, x, y, r) in new[]
            {
                ("settler_residence", -2, 1, 0), ("pioneer_residence", 1, 1, 0), ("citizen_residence", -2, 5, 0), ("windmill", 2, 5, 0), ("pioneer_residence", -2, 8, 0),
            }) Put(sim, player, id, cx + x, cy + y, r);
            for (var x = -4; x <= 6; x++) Road(cx + x, cy + 4, RoadKind.Road);
            for (var x = -2; x <= 2; x++) Road(cx + x, cy, RoadKind.Paved);
            for (var y = -2; y <= 0; y++)
            for (var x = 4; x <= 6; x++)
            {
                var tile = new TilePos(cx + x, cy + y);
                sim.State.Vegetation[sim.Map.Index(tile)] = new VegetationState { Tile = tile, Kind = VegetationKind.Field, Crop = "grain", ReadyTick = y == 0 ? 1400 : 0 };
            }
        }
        var ship = sim.State.Ships.Values.First();
        (ship.X, ship.Y, ship.Rotation) = (40.5, 60.5, 0.8);

        void Road(int x, int y, RoadKind kind)
        {
            if (sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y))) return;
            sim.State.Roads[sim.Map.Index(x, y)] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = kind };
        }
    }
}
