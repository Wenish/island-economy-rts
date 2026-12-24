using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Where the shore gives way to buildings that belong into the water. Shipyards, harbour offices and huts may only
/// stand on land (placement rules), so their piers would end in the coast bank. The front tiles that touch the
/// sea are therefore lowered in the land mask (<see cref="TerrainField.SetDocks"/>): the sea reaches under pier and
/// slipway. Presentation only, the tile map stays as it is.</summary>
public static class ShoreDocks
{
    /// <summary>Remaining land (0 = open water, 255 = coast) of the front tiles per building. A hut is one tile, so only
    /// its front half gets wet.</summary>
    private static readonly Dictionary<string, byte> Front = new()
    {
        ["trading_post"] = 0,
        ["small_shipyard"] = 0,
        ["large_shipyard"] = 0,
        ["harbour_office"] = 0,
        ["pirate_trading_post"] = 0,
        ["pirate_hideout"] = 0,
        ["pirate_fortress"] = 0,
        ["fishermans_hut"] = 155,
        ["pirate_fisher"] = 155,
        ["native_fisher"] = 155,
    };
    /// <summary>Land left under a quay (road kind) on the last coast tile before the sea: none, the sea reaches the foot of its
    /// wall (DD-095). Its paving stays at island level.</summary>
    private const byte QuayLand = 0;

    public static bool IsWaterfront(string defId) => Front.ContainsKey(defId);

    /// <summary>Number of front tiles with the sea right before them.</summary>
    public static int SeaFront(TileMap map, BuildingDefinition def, TilePos origin, int rotation) =>
        Footprint.FrontTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation).Count(p => Sea(map, p.X, p.Y));

    /// <summary>Rotation in which a building is shown. A pier that looks inland (AI players, older saves, hasty clicks)
    /// makes no sense, so waterfront buildings turn to the side with the most sea. Their footprints are square and the
    /// rules ignore their rotation, so nothing else changes.</summary>
    public static int Facing(TileMap map, BuildingDefinition def, TilePos origin, int rotation)
    {
        if (!IsWaterfront(def.Id) || def.Footprint.Width != def.Footprint.Height) return rotation;
        var best = SeaFront(map, def, origin, rotation);
        if (best > 0) return rotation;
        foreach (var candidate in (ReadOnlySpan<int>)[0, 3, 1, 2]) // sides that face the camera first
        {
            var sea = SeaFront(map, def, origin, candidate);
            if (sea > best) (best, rotation) = (sea, candidate);
        }
        return rotation;
    }

    /// <summary>Height of buildings that stand on levelled ground nearer to the water: harbour buildings and water mills. Null
    /// for all others, they stand on the plateau.</summary>
    public static float? Base(BuildingDefinition def) => def.RequiresCoast ? ArtStyle.HarbourBase : def.RequiresRiver ? ArtStyle.MillBase : null;

    /// <summary>Lowered tiles of the current layout: tile index → remaining land, all tiles on levelled ground (harbour
    /// buildings, quays and water mills), and those of them that belong to water mills.</summary>
    public static void Collect(SimDriver driver, TileMap map, Dictionary<int, byte> docks, HashSet<int> pads, HashSet<int> mills)
    {
        docks.Clear();
        pads.Clear();
        mills.Clear();
        var state = driver.Sim.State;
        foreach (var b in state.Buildings.Values)
        {
            if (driver.Sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            if (Base(def) is not null)
                foreach (var t in Footprint.Tiles(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation))
                {
                    if (!map.InBounds(t)) continue;
                    pads.Add(map.Index(t));
                    if (!def.RequiresCoast) mills.Add(map.Index(t));
                }
            if (!Front.TryGetValue(b.DefId, out var land)) continue;
            var rotation = Facing(map, def, b.Origin, b.Rotation);
            var (dx, dy) = Footprint.NormalizeRotation(rotation) switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
            var fronts = Footprint.FrontTiles(b.Origin, def.Footprint.Width, def.Footprint.Height, rotation);
            if (!fronts.Any(f => Sea(map, f.X, f.Y))) continue;
            foreach (var front in fronts)
            {
                // On a slanting coast some front tiles have one more coast tile before them: clear it if nothing uses it.
                var ahead = Sea(map, front.X, front.Y);
                if (!ahead && !(Sea(map, front.X + dx, front.Y + dy) && Unused(front))) continue;
                Lower(front.X - dx, front.Y - dy, land);
                if (!ahead) Lower(front.X, front.Y, land);
            }
        }
        foreach (var r in state.Roads.Values)
        {
            var (x, y) = (r.Tile.X, r.Tile.Y);
            if (r.Kind != RoadKind.Quay || !map.InBounds(x, y)) continue;
            pads.Add(map.Index(x, y));
            if (Sea(map, x + 1, y) || Sea(map, x - 1, y) || Sea(map, x, y + 1) || Sea(map, x, y - 1)) Lower(x, y, QuayLand);
        }

        bool Unused(TilePos p) => driver.Sim.Grid.BuildingAt(p) == 0 && !driver.Sim.Grid.HasRoad(p);
        void Lower(int x, int y, byte land)
        {
            if (map.InBounds(x, y) && TerrainInfo.IsLand(map.GetTerrain(x, y))) docks[map.Index(x, y)] = land;
        }
    }

    private static bool Sea(TileMap map, int x, int y) => !map.InBounds(x, y) || TerrainInfo.IsWater(map.GetTerrain(x, y));
}
