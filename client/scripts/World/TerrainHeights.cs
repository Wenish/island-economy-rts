using Godot;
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
        TerrainType.ShallowWater => -0.32f,
        _ => -0.95f,
    };

    private float ComputeCorner(int cx, int cy)
    {
        float landSum = 0, waterSum = 0;
        var land = 0;
        for (var dy = -1; dy <= 0; dy++)
        for (var dx = -1; dx <= 0; dx++)
        {
            var x = cx + dx;
            var y = cy + dy;
            var t = Map.InBounds(x, y) ? Map.GetTerrain(x, y) : TerrainType.Ocean;
            var h = TileBaseHeight(t);
            if (TerrainInfo.IsLand(t)) { land++; landSum += h; }
            else waterSum += h;
        }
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

    /// <summary>Average height of a rectangle of tiles (building base).</summary>
    public float FootprintBase(int x0, int y0, int w, int h)
    {
        var max = float.MinValue;
        for (var y = y0; y < y0 + h; y++)
        for (var x = x0; x < x0 + w; x++)
            max = Mathf.Max(max, TileTop(x, y));
        return max == float.MinValue ? LandLevel : Mathf.Max(max, 0.05f);
    }

    /// <summary>Colour of a tile (deterministic small variation so the grid stays readable).</summary>
    public Color TileColor(int x, int y)
    {
        var t = Map.GetTerrain(x, y);
        var n = Hash01(x, y);
        var c = t switch
        {
            TerrainType.Grass => Palette.Grass.Lerp(Palette.GrassDark, n * 0.6f),
            TerrainType.Forest => Palette.ForestFloor.Lerp(Palette.GrassDark, n * 0.4f),
            TerrainType.Beach => Palette.Beach.Darkened(n * 0.06f),
            TerrainType.Rock => Palette.Rock.Darkened(n * 0.1f),
            TerrainType.ShallowWater => Palette.SeabedShallow.Darkened(0.1f + n * 0.05f),
            _ => Palette.SeabedDeep,
        };
        // Grass next to beach blends slightly towards sand.
        if (t == TerrainType.Grass && (IsBeach(x + 1, y) || IsBeach(x - 1, y) || IsBeach(x, y + 1) || IsBeach(x, y - 1)))
            c = c.Lerp(Palette.Beach, 0.18f);
        return c;
    }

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
