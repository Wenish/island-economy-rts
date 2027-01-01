using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Presentation-only terrain height field: heights at tile corners (W+1)×(H+1), sampled from
/// the smooth <see cref="TerrainField"/> plus the mountains. Land is flat (readable building ground); coasts drop
/// steeply into the sea far below (DD-089).</summary>
public sealed class TerrainHeights
{
    public const float LandLevel = ArtStyle.LandLevel;
    /// <summary>Surface of the sea. Rivers and lakes lie higher: <see cref="WaterAt"/>.</summary>
    public const float WaterLevel = ArtStyle.SeaLevel;

    private readonly float[] _corner;
    public TileMap Map { get; }
    /// <summary>Smooth coast, bank and shelf shape; the corners are samples of it.</summary>
    public TerrainField Field { get; }
    /// <summary>Shape of the mountains above the land.</summary>
    public MountainField Mountains { get; }
    public int Width => Map.Width;
    public int Height => Map.Height;

    public TerrainHeights(TileMap map)
    {
        Map = map;
        Field = new TerrainField(map);
        Mountains = new MountainField(map, Field.IsReef);
        for (var i = 0; i < map.TileCount; i++)
        {
            if (map.GetTerrain(i) != TerrainType.River || SpringSide(i % map.Width, i / map.Width) is not (>= 0 and var side)) continue;
            var (x, y) = (i % map.Width, i / map.Width);
            Mountains.Models[Mountains.ModelAt(map.Index(x + Sides[side].Dx, y + Sides[side].Dy))].AddSpring(x, y, side);
        }
        _corner = new float[(map.Width + 1) * (map.Height + 1)];
        Parallel.For(0, map.Height + 1, cy =>
        {
            for (var cx = 0; cx <= map.Width; cx++) _corner[cy * (map.Width + 1) + cx] = ComputeCorner(cx, cy);
        });
    }

    private float ComputeCorner(int cx, int cy) => InsideRock(cx, cy) ? LandLevel + Mountains.Rise(cx, cy) : Field.Height(cx, cy);

    /// <summary>All four tiles around the corner are rock. Other corners stay on level ground, so entrances and roads beside
    /// a mountain do too.</summary>
    private bool InsideRock(int cx, int cy) => SolidRock(cx - 1, cy - 1) && SolidRock(cx, cy - 1) && SolidRock(cx - 1, cy) && SolidRock(cx, cy)
        && !IsReef(cx, cy);

    private bool IsReef(int x, int y) => Map.InBounds(x, y) && Field.IsReef(Map.Index(x, y));

    /// <summary>Ground on a rock tile, below the mountain (<see cref="MountainField.Foot"/>).</summary>
    public float RockHeight(int x, int y, float fx, float fz)
    {
        float Ground(int cx, int cy) => InsideRock(cx, cy) ? LandLevel : Corner(cx, cy);
        return Mathf.Lerp(Mathf.Lerp(Ground(x, y), Ground(x + 1, y), fx), Mathf.Lerp(Ground(x, y + 1), Ground(x + 1, y + 1), fx), fz)
            + Mountains.Foot(x + fx, y + fz);
    }

    /// <summary>Highest thing drawn on a rock tile: the foot of the mountain or a peak.</summary>
    private float RockTop(int x, int y, float fx, float fz) =>
        Mathf.Max(RockHeight(x, y, fx, fz), LandLevel + Mountains.Rise(x + fx, y + fz));

    /// <summary>Opens and closes the rock for mines and quarries (<see cref="MountainField.SetSites"/>). Returns the changed tiles.</summary>
    public List<int> SetMountainSites(Dictionary<int, MountainField.Site> sites)
    {
        var changed = Mountains.SetSites(sites);
        foreach (var i in changed)
            for (var k = 0; k < 4; k++)
            {
                var (cx, cy) = (i % Map.Width + (k & 1), i / Map.Width + (k >> 1));
                _corner[cy * (Map.Width + 1) + cx] = ComputeCorner(cx, cy);
            }
        return changed;
    }

    /// <summary>DD-096: bridges lie at island level, the land at their ends keeps its height up to the bridge. Recomputes the
    /// corners around the changed tiles and returns them.</summary>
    public List<int> SetBridges(HashSet<int> bridges)
    {
        var changed = Field.SetBridges(bridges);
        foreach (var i in changed)
            for (var k = 0; k < 4; k++)
            {
                var (cx, cy) = (i % Map.Width + (k & 1), i / Map.Width + (k >> 1));
                _corner[cy * (Map.Width + 1) + cx] = ComputeCorner(cx, cy);
            }
        return changed;
    }

    public float Corner(int cx, int cy)
    {
        cx = Math.Clamp(cx, 0, Map.Width);
        cy = Math.Clamp(cy, 0, Map.Height);
        return _corner[cy * (Map.Width + 1) + cx];
    }

    /// <summary>Highest corner of a tile (buildings and overlays sit on top of it); the deck on a bridge (DD-096).</summary>
    public float TileTop(int x, int y) => Field.IsBridge(x, y) ? LandLevel :
        Mathf.Max(Mathf.Max(Corner(x, y), Corner(x + 1, y)), Mathf.Max(Corner(x, y + 1), Corner(x + 1, y + 1)));

    /// <summary>DD-074: ground height at a continuous position (tile units): bilinear interpolation of the
    /// <see cref="TileTop"/> of the four tile centres around the point, so movers glide over slopes without steps. A mountain
    /// beside the point does not count: nobody walks up there, and trees at its foot would float.</summary>
    public float HeightAt(float x, float z)
    {
        if (SolidRock(Mathf.FloorToInt(x), Mathf.FloorToInt(z))) return SurfaceAt(x, z);
        var fx = x - 0.5f;
        var fz = z - 0.5f;
        var x0 = Mathf.FloorToInt(fx);
        var z0 = Mathf.FloorToInt(fz);
        var tx = fx - x0;
        var tz = fz - z0;
        var top = Mathf.Lerp(ClampedTop(x0, z0), ClampedTop(x0 + 1, z0), tx);
        var bottom = Mathf.Lerp(ClampedTop(x0, z0 + 1), ClampedTop(x0 + 1, z0 + 1), tx);
        return Mathf.Lerp(top, bottom, tz);
    }

    private float ClampedTop(int x, int y)
    {
        (x, y) = (Math.Clamp(x, 0, Map.Width - 1), Math.Clamp(y, 0, Map.Height - 1));
        if (SolidRock(x, y)) return IsReef(x, y) ? WaterLevel : LandLevel;
        // Quays and harbour ground lie level with the island (DD-095).
        if (Field.IsHarbour(x, y)) return ArtStyle.HarbourBase;
        // The coast drops: its highest corner would let people float.
        return Map.GetTerrain(x, y) == TerrainType.Beach ? Mathf.Max(Field.Height(x + 0.5f, y + 0.5f), WaterLevel + 0.03f) : TileTop(x, y);
    }

    /// <summary>Water surface above or below a position: river or lake on their tiles, otherwise the sea.</summary>
    public float WaterAt(float x, float z) => WaterAt(Mathf.FloorToInt(x), Mathf.FloorToInt(z), x, z);

    private float WaterAt(int tx, int tz, float x, float z)
    {
        return Map.InBounds(tx, tz) && Map.GetTerrain(tx, tz) is TerrainType.River or TerrainType.Lake ? Field.InlandSurface(x, z) : WaterLevel;
    }

    /// <summary>Tile corner on the ground or on the water surface, whichever is higher (lines and tints).</summary>
    public float CornerTop(int cx, int cy)
    {
        var top = Mathf.Max(Corner(cx, cy), WaterLevel);
        for (var i = 0; i < 4; i++) top = Mathf.Max(top, WaterAt(cx - (i & 1), cy - (i >> 1), cx, cy));
        return top;
    }

    /// <summary>Rendered ground height at a continuous position: the mountain on rock, elsewhere bilinear over the tile's corners
    /// (close to the terrain mesh triangles) and never below the water surface. Used for mouse picking.</summary>
    public float SurfaceAt(float x, float z)
    {
        var x0 = Mathf.FloorToInt(x);
        var z0 = Mathf.FloorToInt(z);
        var tx = x - x0;
        var tz = z - z0;
        if (SolidRock(x0, z0)) return IsReef(x0, z0) ? Mathf.Max(RockTop(x0, z0, tx, tz), WaterLevel) : RockTop(x0, z0, tx, tz);
        if (Map.InBounds(x0, z0) && Field.IsBridge(x0, z0)) return LandLevel;
        var top = Mathf.Lerp(Corner(x0, z0), Corner(x0 + 1, z0), tx);
        var bottom = Mathf.Lerp(Corner(x0, z0 + 1), Corner(x0 + 1, z0 + 1), tx);
        return Mathf.Max(Mathf.Lerp(top, bottom, tz), WaterAt(x, z));
    }

    /// <summary>Height for markers and rings at a continuous position: <see cref="HeightAt"/> on land, the water surface
    /// over water.</summary>
    public float MarkerHeight(float x, float z) => Mathf.Max(HeightAt(x, z), WaterAt(x, z));

    /// <summary>Highest terrain point of the map (upper bound for ray marching).</summary>
    public float MaxHeight => _maxHeight ??= Mathf.Max(_corner.Max(), LandLevel + Mountains.Highest);
    private float? _maxHeight;

    /// <summary>Average height of a rectangle of tiles (building base).</summary>
    public float FootprintBase(int x0, int y0, int w, int h)
    {
        // Mines and quarries stand in a niche level with the road in front of them (DD-090), however high the rock is.
        if (SolidRock(x0, y0)) return LandLevel;
        if (Map.InBounds(x0, y0) && Field.IsPad(x0, y0)) return Field.PadBase(x0, y0);
        var max = float.MinValue;
        for (var y = y0; y < y0 + h; y++)
        for (var x = x0; x < x0 + w; x++)
            max = Mathf.Max(max, TileTop(x, y));
        return max == float.MinValue ? LandLevel : Mathf.Max(max, WaterLevel + 0.05f);
    }

    /// <summary>Mountain tile seen under the cursor: a summit covers ground several tiles behind it. Follows the ray from
    /// <paramref name="top"/> down to <paramref name="bottom"/> to the first surface. A portal counts as the tile it stands on. Null
    /// if the ray meets other ground first.</summary>
    public TilePos? PickMountain(Vector3 top, Vector3 bottom)
    {
        var steps = Math.Max(Mathf.CeilToInt(top.DistanceTo(bottom) / 0.08f), 1);
        for (var i = 0; i <= steps; i++)
        {
            var p = top.Lerp(bottom, i / (float)steps);
            var (x, z) = (Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z));
            if (SolidRock(x, z))
            {
                if (p.Y <= SurfaceAt(p.X, p.Z) || Mountains.InSite(p.X, p.Z, p.Y - LandLevel)) return new TilePos(x, z);
            }
            else if (p.Y <= LandLevel && p.Y <= SurfaceAt(p.X, p.Z)) return null;
        }
        return null;
    }

    /// <summary>A river tile edge is open (the channel continues through it) towards another river tile, water
    /// or the map border; towards other land it is closed by a bank.</summary>
    public bool RiverOpen(int x, int y) => !Map.InBounds(x, y) || Map.GetTerrain(x, y) is TerrainType.River or TerrainType.Lake || !TerrainInfo.IsLand(Map.GetTerrain(x, y));

    private static readonly (int Dx, int Dy)[] Sides = [(0, -1), (1, 0), (0, 1), (-1, 0)];

    /// <summary>DD-017 spring: side index (0 N, 1 E, 2 S, 3 W) of the rock a river head springs from, or -1. A head
    /// is a river tile with at most one open neighbour; the rock opposite that neighbour is preferred.</summary>
    public int SpringSide(int x, int y)
    {
        if (!Map.InBounds(x, y) || Map.GetTerrain(x, y) != TerrainType.River) return -1;
        var open = -1;
        for (var s = 0; s < 4; s++)
        {
            if (!RiverOpen(x + Sides[s].Dx, y + Sides[s].Dy)) continue;
            if (open >= 0) return -1;
            open = s;
        }
        if (open >= 0 && SolidRock(x + Sides[(open + 2) & 3].Dx, y + Sides[(open + 2) & 3].Dy)) return (open + 2) & 3;
        for (var s = 0; s < 4; s++)
            if (SolidRock(x + Sides[s].Dx, y + Sides[s].Dy)) return s;
        return -1;
    }

    /// <summary>True on the rock where a stream runs to its waterfall (<see cref="WaterfallMeshes"/>): nothing grows there.</summary>
    public bool InSpring(float x, float z)
    {
        var (tx, tz) = (Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        for (var s = 0; s < 4; s++)
        {
            var (dx, dz) = Sides[s];
            if (SpringSide(tx - dx, tz - dz) != s) continue;
            var (u, v) = (x - tx - 0.5f, z - tz - 0.5f);
            if (Mathf.Abs(dx == 0 ? u : v) < 0.42f && u * dx + v * dz < 0.35f) return true;
        }
        return false;
    }

    public bool SolidRock(int x, int y) => Map.InBounds(x, y) && Map.GetTerrain(x, y) == TerrainType.Rock;

    /// <summary>Deterministic hash in [0,1) for presentation jitter.</summary>
    public static float Hash01(int x, int y, int salt = 0)
    {
        unchecked
        {
            var h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(salt * 83492791);
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }

    /// <summary>World position of a tile centre on top of the terrain.</summary>
    public Vector3 TileCenter(int x, int y) => new(x + 0.5f, TileTop(x, y), y + 0.5f);
}
