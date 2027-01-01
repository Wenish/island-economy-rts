using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>River scene of the art lab (DD-166), <c>--art-lab=rivers</c>: one island with every kind of water. In the west a lake at the
/// foot of a mountain, in the middle a stream from a mountain that feeds a lake with two outflows, one of them with bends, mills and bridges, the other
/// forks. In the north a river straight from its mountain, in the south-west a small lake with a winding river. Mouths on all four sides.</summary>
public static partial class ArtLab
{
    private const int RiversSize = 56;

    private static string[] RiversMap()
    {
        static bool Land(int x, int y)
        {
            var (dx, dy) = (Math.Abs(x - 27), Math.Abs(y - 27));
            return dx <= 20 && dy <= 20 && dx + dy <= 33;
        }
        static bool Near(int x, int y, int reach, bool land)
        {
            for (var dy = -reach; dy <= reach; dy++)
            for (var dx = -reach; dx <= reach; dx++)
                if (Land(x + dx, y + dy) == land) return true;
            return false;
        }
        var grid = new char[RiversSize][];
        for (var y = 0; y < RiversSize; y++)
        {
            grid[y] = new char[RiversSize];
            for (var x = 0; x < RiversSize; x++)
                grid[y][x] = !Land(x, y) ? Near(x, y, 2, true) ? ':' : '~' : Near(x, y, 1, false) ? '.' : 'g';
        }
        // West: lake along the foot of a mountain, one outflow.
        Fill('r', (12, 15, 17), (13, 15, 18), (14, 14, 17), (15, 14, 16));
        Fill('l', (14, 18, 19), (15, 17, 20), (16, 14, 20), (17, 14, 19), (18, 15, 17));
        River((13, 17), (11, 17), (11, 20), (6, 20));
        // Middle: mountain, stream, lake with a bay, two outflows.
        Fill('r', (13, 25, 28), (14, 24, 29), (15, 24, 29), (16, 25, 28));
        River((26, 17), (26, 20));
        Fill('l', (21, 24, 28), (22, 23, 30), (23, 23, 31), (24, 23, 25), (24, 28, 31), (25, 29, 30));
        River((32, 23), (36, 23), (36, 26), (40, 26), (40, 24), (48, 24));
        River((24, 25), (24, 34), (26, 34), (26, 48));
        River((23, 30), (18, 30), (18, 33), (6, 33));
        // North: a spring that runs straight to the sea.
        Fill('r', (13, 36, 40), (14, 35, 40), (15, 36, 39));
        River((38, 12), (38, 6));
        // South: a small lake with a winding river.
        Fill('l', (34, 36, 38), (35, 35, 39), (36, 35, 37), (37, 36, 37));
        River((40, 35), (43, 35), (43, 37), (41, 37), (41, 40), (37, 40), (37, 43), (36, 43), (36, 48));
        // Woods.
        Fill('f', (18, 30, 34), (19, 31, 34), (20, 32, 34), (28, 12, 15), (29, 12, 15), (38, 30, 33), (39, 29, 33), (40, 29, 32));
        return grid.Select(r => new string(r)).ToArray();

        void Fill(char c, params (int Y, int X0, int X1)[] rows)
        {
            foreach (var (y, x0, x1) in rows)
                for (var x = x0; x <= x1; x++) grid[y][x] = c;
        }

        void River(params (int X, int Y)[] corners)
        {
            for (var k = 1; k < corners.Length; k++)
            {
                var ((x, y), (tx, ty)) = (corners[k - 1], corners[k]);
                while (true)
                {
                    if (Land(x, y)) grid[y][x] = 'w';
                    if ((x, y) == (tx, ty)) break;
                    (x, y) = (x + Math.Sign(tx - x), y + Math.Sign(ty - y));
                }
            }
        }
    }

    private static void FillRivers(GameSimulation sim, int player)
    {
        foreach (var (id, x, y, r) in new[]
        {
            ("water_mill", 33, 22, 0), ("water_mill", 42, 24, 2), ("water_mill", 25, 38, 3), ("settler_residence", 29, 29, 0), ("settler_residence", 32, 29, 0),
            ("citizen_residence", 29, 33, 0), ("grain_farm", 31, 33, 0), ("pioneer_residence", 20, 35, 0), ("pioneer_residence", 21, 25, 0), ("windmill", 19, 25, 0),
        }) Put(sim, player, id, x, y, r);
        // One of the mills has no grain: its wheel stands still and dry (DD-175).
        sim.State.Buildings.Values.Last(b => b.DefId == "water_mill").Status = ProductionStatus.MissingInput;
        foreach (var (x0, y0, x1, y1, kind) in new[]
        {
            (22, 28, 34, 28, RoadKind.Road), (28, 29, 28, 44, RoadKind.Road), (20, 37, 30, 37, RoadKind.Paved), (38, 21, 38, 29, RoadKind.Paved), (21, 31, 21, 28, RoadKind.Road),
            (18, 32, 20, 32, RoadKind.Road),
        })
            for (var y = Math.Min(y0, y1); y <= Math.Max(y0, y1); y++)
            for (var x = x0; x <= x1; x++)
            {
                if (sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y))) continue;
                var tile = new TilePos(x, y);
                sim.State.Roads[sim.Map.Index(tile)] = new RoadState { Tile = tile, OwnerId = player, Kind = RoadTypes.KindOn(sim.Map.GetTerrain(tile), kind) };
            }
        for (var y = 41; y <= 43; y++)
        for (var x = 30; x <= 33; x++)
            sim.State.Vegetation[sim.Map.Index(x, y)] = new VegetationState { Tile = new TilePos(x, y), Kind = VegetationKind.Field, Crop = "grain", ReadyTick = 0 };
        var ship = sim.State.Ships.Values.First();
        (ship.X, ship.Y, ship.Rotation) = (51.5, 30.5, 2.2);
    }
}
