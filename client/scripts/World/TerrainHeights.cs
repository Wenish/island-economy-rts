using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Presentation-only terrain height field: heights at tile corners (W+1)×(H+1), derived from the
/// tile terrain. Land is almost flat (readable grid); coasts slope into the water.</summary>
public sealed class TerrainHeights
{
    public const float LandLevel = 0.22f;
    public const float WaterLevel = 0f;
    /// <summary>DD-016: stream bed inside a river tile, below the water plane so the shared water surface shows.</summary>
    public const float RiverBed = -0.16f;

    private readonly float[] _corner;
    public TileMap Map { get; }
    public int Width => Map.Width;
    public int Height => Map.Height;

    public TerrainHeights(TileMap map)
    {
        Map = map;
        _corner = new float[(map.Width + 1) * (map.Height + 1)];
        for (var cy = 0; cy <= map.Height; cy++)
        for (var cx = 0; cx <= map.Width; cx++)
            _corner[cy * (map.Width + 1) + cx] = ComputeCorner(cx, cy);
    }

    public static float TileBaseHeight(TerrainType t) => t switch
    {
        TerrainType.Grass => LandLevel,
        TerrainType.Forest => LandLevel + 0.02f,
        TerrainType.Beach => 0.12f,
        TerrainType.Rock => 0.32f,
        // Corners touching a river sink a little, so the banks dip towards the stream.
        TerrainType.River => 0.12f,
        // DD-017 lakes use the same channel mesh as rivers (TerrainBuilder.RiverTile).
        TerrainType.Lake => 0.12f,
        TerrainType.ShallowWater => -0.32f,
        _ => -0.95f,
    };

    private float ComputeCorner(int cx, int cy)
    {
        float landSum = 0, waterSum = 0;
        var land = 0;
        var rock = 0;
        var wet = 0;
        for (var dy = -1; dy <= 0; dy++)
        for (var dx = -1; dx <= 0; dx++)
        {
            var x = cx + dx;
            var y = cy + dy;
            var t = Map.InBounds(x, y) ? Map.GetTerrain(x, y) : TerrainType.Ocean;
            if (t == TerrainType.Rock) rock++;
            if (t is TerrainType.River or TerrainType.Lake) wet++;
            var h = TileBaseHeight(t);
            if (TerrainInfo.IsLand(t)) { land++; landSum += h; }
            else waterSum += h;
        }
        // Raise only internal rock corners. Adjacent entrances and roads stay on level ground.
        if (rock == 4)
        {
            var depth = 1;
            for (; depth < 4; depth++)
            {
                if (!SolidRock(cx - depth - 1, cy - 1) || !SolidRock(cx + depth, cy) ||
                    !SolidRock(cx, cy - depth - 1) || !SolidRock(cx - 1, cy + depth)) break;
            }
            return .34f + depth * .72f + Hash01(cx, cy, 8) * .54f;
        }
        // Inside a lake (or where lake and river meet) the shared corner sinks to the bed so the pond is one
        // continuous water surface; three wet tiles round off inner bends and lake notches into a low bank.
        if (land == 4 && wet == 4) return RiverBed;
        if (land == 4 && wet == 3) return 0.04f;
        if (land == 4) return landSum / 4f;
        if (land == 0) return waterSum / 4f;
        var landAvg = landSum / land;
        var waterAvg = waterSum / (4 - land);
        // Coast: pull towards a gentle beach slope that meets the water line.
        var f = land / 4f;
        return Mathf.Lerp(Mathf.Min(waterAvg, -0.25f), landAvg, f * f * 0.9f + 0.1f);
    }

    public float Corner(int cx, int cy)
    {
        cx = Math.Clamp(cx, 0, Map.Width);
        cy = Math.Clamp(cy, 0, Map.Height);
        return _corner[cy * (Map.Width + 1) + cx];
    }

    /// <summary>Highest corner of a tile (buildings and overlays sit on top of it).</summary>
    public float TileTop(int x, int y) =>
        Mathf.Max(Mathf.Max(Corner(x, y), Corner(x + 1, y)), Mathf.Max(Corner(x, y + 1), Corner(x + 1, y + 1)));

    /// <summary>DD-074: ground height at a continuous position (tile units): bilinear interpolation of the
    /// <see cref="TileTop"/> of the four tile centres around the point, so movers glide over slopes without steps.</summary>
    public float HeightAt(float x, float z)
    {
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

    private float ClampedTop(int x, int y) => TileTop(Math.Clamp(x, 0, Map.Width - 1), Math.Clamp(y, 0, Map.Height - 1));

    /// <summary>Rendered ground height at a continuous position: bilinear over the tile's corners (close to the terrain
    /// mesh triangles), never below the water plane. Used for mouse picking.</summary>
    public float SurfaceAt(float x, float z)
    {
        var x0 = Mathf.FloorToInt(x);
        var z0 = Mathf.FloorToInt(z);
        var tx = x - x0;
        var tz = z - z0;
        var top = Mathf.Lerp(Corner(x0, z0), Corner(x0 + 1, z0), tx);
        var bottom = Mathf.Lerp(Corner(x0, z0 + 1), Corner(x0 + 1, z0 + 1), tx);
        return Mathf.Max(Mathf.Lerp(top, bottom, tz), WaterLevel);
    }

    /// <summary>Height for markers and rings at a continuous position: <see cref="HeightAt"/> on land, the water plane
    /// over water.</summary>
    public float MarkerHeight(float x, float z) => Mathf.Max(HeightAt(x, z), WaterLevel);

    /// <summary>Highest terrain point of the map (upper bound for ray marching).</summary>
    public float MaxHeight => _maxHeight ??= _corner.Max();
    private float? _maxHeight;

    /// <summary>Average height of a rectangle of tiles (building base).</summary>
    public float FootprintBase(int x0, int y0, int w, int h)
    {
        if (w == 1 && h == 1 && SolidRock(x0, y0))
        {
            // Sit the portal on the slope at its actual centre, not on the highest corner.
            var even = ((x0 + y0) & 1) == 0;
            return (Corner(x0, even ? y0 : y0 + 1) + Corner(x0 + 1, even ? y0 + 1 : y0)) * .5f;
        }
        var max = float.MinValue;
        for (var y = y0; y < y0 + h; y++)
        for (var x = x0; x < x0 + w; x++)
            max = Mathf.Max(max, TileTop(x, y));
        return max == float.MinValue ? LandLevel : Mathf.Max(max, 0.05f);
    }

    /// <summary>Colour of a tile (deterministic small variation so the grid stays readable). A cleared forest
    /// tile (no tree, DD-014) is coloured as grass, including the beach blend.</summary>
    public Color TileColor(int x, int y, bool clearedForest = false)
    {
        var t = Map.GetTerrain(x, y);
        if (clearedForest && t == TerrainType.Forest) t = TerrainType.Grass;
        var n = Hash01(x, y);
        var c = t switch
        {
            TerrainType.Grass => Palette.Grass.Lerp(Palette.GrassDark, n * 0.6f),
            TerrainType.Forest => Palette.ForestFloor.Lerp(Palette.GrassDark, n * 0.4f),
            TerrainType.Beach => Palette.Beach.Darkened(n * 0.06f),
            TerrainType.Rock => Palette.Rock.Darkened(n * 0.1f),
            TerrainType.River => Palette.RiverBank.Darkened(n * 0.08f),
            TerrainType.Lake => Palette.RiverBank.Lerp(Palette.Beach, 0.3f).Darkened(n * 0.08f),
            TerrainType.ShallowWater => Palette.SeabedShallow.Darkened(0.1f + n * 0.05f),
            _ => Palette.SeabedDeep,
        };
        // DD-057: brown soil (fields grow slower) is clearly brown, under trees a little less.
        if (Soil.IsBrown(Map.Index(x, y)))
            c = c.Lerp(Palette.BrownSoil, t == TerrainType.Grass ? 0.6f : 0.4f);
        // Grass next to beach blends slightly towards sand.
        if (t == TerrainType.Grass && (IsBeach(x + 1, y) || IsBeach(x - 1, y) || IsBeach(x, y + 1) || IsBeach(x, y - 1)))
            c = c.Lerp(Palette.Beach, 0.18f);
        return c;
    }

    private SoilMap Soil => _soil ??= SoilMap.For(Map);
    private SoilMap? _soil;

    // A summit can project several tiles beyond the ground under the cursor. Intersect
    // the same alternating triangles as TerrainBuilder, taking the frontmost rock face.
    public TilePos? PickMountain(Vector3 top, Vector3 bottom, GameSimulation? sim = null)
    {
        TilePos? nearest = null;
        var height = float.NegativeInfinity;
        for (var y = Mathf.FloorToInt(Math.Min(top.Z, bottom.Z)); y <= Math.Max(top.Z, bottom.Z); y++)
        for (var x = Mathf.FloorToInt(Math.Min(top.X, bottom.X)); x <= Math.Max(top.X, bottom.X); x++)
        {
            if (!SolidRock(x, y)) continue;
            Vector3 a = new(x, Corner(x, y), y), b = new(x + 1, Corner(x + 1, y), y);
            Vector3 c = new(x + 1, Corner(x + 1, y + 1), y + 1), d = new(x, Corner(x, y + 1), y + 1);
            if (((x + y) & 1) == 0) { Test(a, b, c); Test(a, c, d); }
            else { Test(a, b, d); Test(b, c, d); }

            // A portal can project above the terrain triangle into the next screen tile.
            var origin = new TilePos(x, y);
            if (sim != null && sim.State.Buildings.TryGetValue(sim.Grid.BuildingAt(origin), out var mine))
            {
                var tr = BuildingRenderer.FootprintTransform(this, origin, 1, 1, mine.Rotation);
                var left = tr * new Vector3(.08f, 0, -.48f);
                var right = tr * new Vector3(.08f, 0, .48f);
                Test(left, right, left + Vector3.Up);
                Test(right, right + Vector3.Up, left + Vector3.Up);
            }

            void Test(Vector3 p, Vector3 q, Vector3 r)
            {
                var hit = Geometry3D.SegmentIntersectsTriangle(top, bottom, p, q, r);
                if (hit.VariantType != Variant.Type.Vector3 || hit.AsVector3().Y <= height) return;
                height = hit.AsVector3().Y;
                nearest = new TilePos(x, y);
            }
        }
        return nearest;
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

    private bool SolidRock(int x, int y) => Map.InBounds(x, y) && Map.GetTerrain(x, y) == TerrainType.Rock;

    private bool IsBeach(int x, int y) => Map.InBounds(x, y) && Map.GetTerrain(x, y) == TerrainType.Beach;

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
