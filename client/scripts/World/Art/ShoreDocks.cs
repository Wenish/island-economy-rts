using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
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
    /// <summary>Buildings whose front tiles become open water. A hut is one tile, so its model brings the ground it stands on.</summary>
    private static readonly HashSet<string> Front =
    [
        "trading_post", "small_shipyard", "large_shipyard", "harbour_office", "fishermans_hut",
        "pirate_trading_post", "pirate_hideout", "pirate_fortress", "pirate_fisher", "native_fisher",
    ];
    /// <summary>Waterfront buildings that end in a stone quay with a coping on both sides.</summary>
    private static readonly HashSet<string> StoneFront = ["trading_post", "small_shipyard", "large_shipyard", "harbour_office"];
    /// <summary>Land left on a lowered tile (0 = open water, 255 = coast): none, also under a quay (road kind) on the last coast tile
    /// before the sea. The sea reaches the foot of the wall (DD-095), any rest would be a slope that covers landings and steps.</summary>
    private const byte OpenWater = 0;

    public static bool IsWaterfront(string defId) => Front.Contains(defId);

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
    public static float? Base(BuildingDefinition def) => def.RequiresCoast || def.BeachAllowed ? ArtStyle.HarbourBase : def.RequiresRiver ? ArtStyle.MillBase : null;

    /// <summary>Sides of a tile in the order of a foundation's bits: +Z, +X, -Z, -X. A quarter turn about Y leads from one to the next.</summary>
    public static readonly (int Dx, int Dy)[] Sides = [(0, 1), (1, 0), (0, -1), (-1, 0)];

    /// <summary>DD-158: walls, gates and towers bring no waterfront of their own. At the edge of the island they stand on the same
    /// masonry as a quay, down to the sea floor.</summary>
    public static bool HasFoundation(BuildingDefinition def) => def.BeachAllowed || (def.RequiresCoast && !IsWaterfront(def.Id));

    /// <summary>DD-159: palisades and wooden gates stand on timber piles, everything else on masonry.</summary>
    public static bool OnTimber(BuildingDefinition def) => def.BeachAllowed && !def.BuildCost.Goods.Any(g => g.Resource == "bricks");

    /// <summary>The ground of this tile has to be levelled for a wall or tower: the coast bank, or land with the sea right beside it.</summary>
    private static bool AtShore(TileMap map, TilePos p) => map.GetTerrain(p.X, p.Y) == TerrainType.Beach || Sides.Any(s => Sea(map, p.X + s.Dx, p.Y + s.Dy));

    /// <summary>Tiles of a wall, gate or tower that stand on masonry, each with the sides that show it (bits as in <see cref="Sides"/>).
    /// Empty away from shores and banks. <paramref name="planned"/> are tiles of pieces that are placed together with this one.</summary>
    public static void Foundation(GameSimulation sim, BuildingDefinition def, TilePos origin, int rotation, List<(TilePos Tile, int Open)> result, HashSet<int>? planned = null)
    {
        result.Clear();
        if (!HasFoundation(def)) return;
        var needed = false;
        var tiles = Footprint.Tiles(origin, def.Footprint.Width, def.Footprint.Height, rotation);
        foreach (var p in tiles)
        {
            if (!sim.Map.InBounds(p) || !TerrainInfo.IsLand(sim.Map.GetTerrain(p.X, p.Y))) continue;
            // DD-161: below a gate on a quay road the quay itself is the foundation.
            if (sim.State.Roads.TryGetValue(sim.Map.Index(p), out var road) && road.Kind == RoadKind.Quay) continue;
            var shore = AtShore(sim.Map, p);
            var open = 0;
            for (var s = 0; s < Sides.Length; s++)
            {
                var n = new TilePos(p.X + Sides[s].Dx, p.Y + Sides[s].Dy);
                if (tiles.Contains(n) || planned?.Contains(sim.Map.Index(n)) == true) continue;
                // The plateau is level up to its edge, so only the bank tile itself needs masonry towards other bank tiles.
                // DD-159: piers and quays of waterfront buildings stand a little inside their footprint, only our own wall closes that gap.
                if ((OpenSide(sim, n.X, n.Y) || HasWaterfront(sim, n)) && (shore || sim.Map.GetTerrain(n.X, n.Y) != TerrainType.Beach)) open |= 1 << s;
            }
            needed |= shore || open != 0;
            result.Add((p, open));
        }
        if (!needed) result.Clear();
    }

    private static bool HasWaterfront(GameSimulation sim, TilePos p) =>
        sim.Map.InBounds(p) && sim.State.Buildings.TryGetValue(sim.Grid.BuildingAt(p), out var b) && IsWaterfront(b.DefId);

    /// <summary>How far a model may reach at the front (local +Z). DD-160: the quay wall of a harbour building stands in one line with
    /// quay roads, whose face and coping lie just before the tile edge, over the sea. Every other model stays inside its footprint.</summary>
    public static float FrontLimit(BuildingDefinition def) =>
        def.Footprint.Height / 2f + (StoneFront.Contains(def.Id) ? RoadMeshes.WallFace - 0.5f + RoadMeshes.CopingLip + RoadMeshes.Apart : 0f);

    /// <summary>What a quay road shows on one side.</summary>
    public enum QuayEdge { Joined, Wall, Side }

    /// <summary>DD-160: edge of a quay road towards this tile. Waterfront buildings stand a little inside their footprint and huts have open
    /// water in front, so the quay closes its side there too: with a coping towards huts and camps, without one where the
    /// building brings its own.</summary>
    public static QuayEdge EdgeTowards(GameSimulation sim, TilePos p)
    {
        if (OpenSide(sim, p.X, p.Y)) return QuayEdge.Wall;
        if (!sim.Map.InBounds(p) || !sim.State.Buildings.TryGetValue(sim.Grid.BuildingAt(p), out var b) || !IsWaterfront(b.DefId)) return QuayEdge.Joined;
        return StoneFront.Contains(b.DefId) ? QuayEdge.Side : QuayEdge.Wall;
    }

    /// <summary>A quay or foundation shows its wall towards this tile: open bank, water, a river or the map border. Other quays, the
    /// plateau, harbour buildings, walls and towers lie at the same level and close the side.</summary>
    public static bool OpenSide(GameSimulation sim, int x, int y)
    {
        var map = sim.Map;
        if (!map.InBounds(x, y)) return true;
        var n = new TilePos(x, y);
        if (sim.Grid.HasRoad(n)) return false;
        if (sim.State.Buildings.TryGetValue(sim.Grid.BuildingAt(n), out var b) && sim.Content.FindBuilding(b.DefId) is { } def && (def.RequiresCoast || def.BeachAllowed)) return false;
        var t = map.GetTerrain(x, y);
        return !TerrainInfo.IsLand(t) || t is TerrainType.Beach or TerrainType.River or TerrainType.Lake;
    }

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
            if (HasFoundation(def))
            {
                foreach (var t in Footprint.Tiles(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation))
                    if (map.InBounds(t) && AtShore(map, t)) Level(t.X, t.Y);
            }
            else if (Base(def) is not null)
                foreach (var t in Footprint.Tiles(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation))
                {
                    if (!map.InBounds(t)) continue;
                    pads.Add(map.Index(t));
                    if (!def.RequiresCoast) mills.Add(map.Index(t));
                }
            if (!IsWaterfront(b.DefId)) continue;
            var rotation = Facing(map, def, b.Origin, b.Rotation);
            var (dx, dy) = Footprint.NormalizeRotation(rotation) switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
            var fronts = Footprint.FrontTiles(b.Origin, def.Footprint.Width, def.Footprint.Height, rotation);
            if (!fronts.Any(f => Sea(map, f.X, f.Y))) continue;
            foreach (var front in fronts)
            {
                // On a slanting coast some front tiles have one more coast tile before them: clear it if nothing uses it.
                var ahead = Sea(map, front.X, front.Y);
                if (!ahead && !(Sea(map, front.X + dx, front.Y + dy) && Unused(front))) continue;
                Lower(front.X - dx, front.Y - dy);
                if (!ahead) Lower(front.X, front.Y);
            }
        }
        foreach (var r in state.Roads.Values)
        {
            var (x, y) = (r.Tile.X, r.Tile.Y);
            if (r.Kind != RoadKind.Quay || !map.InBounds(x, y)) continue;
            Level(x, y);
        }

        bool Unused(TilePos p) => driver.Sim.Grid.BuildingAt(p) == 0 && !driver.Sim.Grid.HasRoad(p);
        // Level ground on masonry: the sea reaches the foot of the wall.
        void Level(int x, int y)
        {
            pads.Add(map.Index(x, y));
            if (Sea(map, x + 1, y) || Sea(map, x - 1, y) || Sea(map, x, y + 1) || Sea(map, x, y - 1)) Lower(x, y);
        }
        void Lower(int x, int y)
        {
            if (map.InBounds(x, y) && TerrainInfo.IsLand(map.GetTerrain(x, y))) docks[map.Index(x, y)] = OpenWater;
        }
    }

    private static bool Sea(TileMap map, int x, int y) => !map.InBounds(x, y) || TerrainInfo.IsWater(map.GetTerrain(x, y));
}
