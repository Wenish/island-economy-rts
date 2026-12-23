using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Continuous ground shape behind the tile map: land, steep coast, sea shelf, rivers and lakes as smooth masks, so
/// coasts and banks run organically although the gameplay tiles stay square. The land and wet masks are also uploaded
/// for the shaders (<see cref="TerrainMaps"/>), which evaluate the same spline and the same wobble, so foam and wet stones
/// follow the mesh exactly.</summary>
public sealed class TerrainField
{
    public const float SeaFloorDeep = ArtStyle.SeaLevel - 0.95f;
    public const float SeaFloorShallow = ArtStyle.SeaLevel - 0.45f;
    /// <summary>Depth of rivers and lakes below their surface.</summary>
    private const float InlandDepth = 0.20f;
    /// <summary>Plateau mask from the foot to the top of the coast bank. It ends well before 0.5, the edge of the meadow tile:
    /// every tile of building land is flat up to its edge, the whole bank lies on the coast tile.</summary>
    private const float BankFrom = 0.02f, BankTo = 0.36f;
    /// <summary>Land mask from the sea floor to the foot of the bank. The water line lies at about 0.61, a little inside the
    /// last land tile, so quays and piers reach the sea. The foam thresholds in water.gdshader belong to these values.</summary>
    private const float ShoreFrom = 0.19f, ShoreTo = 0.85f;

    private readonly int _w, _h;
    public TileMap Map { get; }
    /// <summary>255 = land (rivers and lakes included), 0 = sea; per tile. Docks lie between (<see cref="SetDocks"/>).</summary>
    public byte[] Land { get; }
    /// <summary>255 = river or lake, also the sea tiles right at a mouth; per tile.</summary>
    public byte[] Wet { get; }
    /// <summary>255 = plateau (all land except beach), and levelled ground of harbour buildings and mills (<see cref="SetDocks"/>); per tile.</summary>
    private readonly byte[] _high, _pad;

    public TerrainField(TileMap map)
    {
        Map = map;
        (_w, _h) = (map.Width, map.Height);
        Land = new byte[map.TileCount];
        Wet = new byte[map.TileCount];
        _high = new byte[map.TileCount];
        _pad = new byte[map.TileCount];
        for (var i = 0; i < Land.Length; i++)
        {
            var t = map.GetTerrain(i);
            if (TerrainInfo.IsLand(t)) Land[i] = 255;
            if (TerrainInfo.IsLand(t) && t != TerrainType.Beach) _high[i] = 255;
            if (t is not (TerrainType.River or TerrainType.Lake)) continue;
            Wet[i] = 255;
            var (x, y) = (i % _w, i / _w);
            Mouth(x + 1, y); Mouth(x - 1, y); Mouth(x, y + 1); Mouth(x, y - 1);
        }

        void Mouth(int x, int y)
        {
            if (map.InBounds(x, y) && TerrainInfo.IsWater(map.GetTerrain(x, y))) Wet[map.Index(x, y)] = 255;
        }
    }

    private readonly Dictionary<int, byte> _docks = new();
    private readonly HashSet<int> _pads = new(), _mills = new(), _dockCorners = new(), _padCorners = new();

    /// <summary>Lowers the land under waterfront buildings (<see cref="ShoreDocks"/>) and restores tiles that are no longer
    /// docks. <paramref name="pads"/> are the tiles of all buildings on levelled ground, <paramref name="mills"/> those of them that
    /// belong to water mills. Returns the changed tiles.</summary>
    public List<int> SetDocks(Dictionary<int, byte> docks, HashSet<int> pads, HashSet<int> mills)
    {
        var changed = new List<int>();
        foreach (var i in _docks.Keys)
            if (!docks.ContainsKey(i)) { Land[i] = 255; changed.Add(i); }
        foreach (var (i, land) in docks)
            if (Land[i] != land) { Land[i] = land; changed.Add(i); }
        foreach (var i in _pads)
            if (!pads.Contains(i)) { _pad[i] = 0; changed.Add(i); }
        foreach (var i in pads)
            if (_pad[i] == 0) { _pad[i] = 255; changed.Add(i); }
        if (changed.Count == 0) return changed;
        _mills.Clear();
        _mills.UnionWith(mills);
        _docks.Clear();
        _dockCorners.Clear();
        _pads.Clear();
        _padCorners.Clear();
        foreach (var i in pads)
        {
            _pads.Add(i);
            for (var cy = i / _w - 1; cy <= i / _w + 2; cy++)
            for (var cx = i % _w - 1; cx <= i % _w + 2; cx++) { _dockCorners.Add(cy * (_w + 1) + cx); _padCorners.Add(cy * (_w + 1) + cx); }
        }
        foreach (var (i, land) in docks)
        {
            _docks[i] = land;
            for (var cy = i / _w - 1; cy <= i / _w + 2; cy++)
            for (var cx = i % _w - 1; cx <= i % _w + 2; cx++) _dockCorners.Add(cy * (_w + 1) + cx);
        }
        return changed;
    }

    /// <summary>True on levelled ground of a harbour building or water mill.</summary>
    public bool IsPad(int x, int y) => _pad[y * _w + x] != 0;

    /// <summary>Height at which the model of a building on levelled ground stands.</summary>
    public float PadBase(int x, int y) => _mills.Contains(y * _w + x) ? ArtStyle.MillBase : ArtStyle.HarbourBase;

    /// <summary>Levelled height around a position: that of the mill if its ground is within reach, else harbour level.</summary>
    private float PadGround(float x, float z)
    {
        if (_mills.Count == 0) return ArtStyle.HarbourGround;
        var (tx, tz) = (Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        for (var j = Math.Max(tz - 1, 0); j <= Math.Min(tz + 1, _h - 1); j++)
        for (var i = Math.Max(tx - 1, 0); i <= Math.Min(tx + 1, _w - 1); i++)
            if (_mills.Contains(j * _w + i)) return ArtStyle.MillGround;
        return ArtStyle.HarbourGround;
    }

    /// <summary>True if the ground here is drawn in steps: plateau edge, or levelled ground nearby.</summary>
    public bool Stepped(int x, int y)
    {
        var high = _high[y * _w + x];
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
        {
            var i = Math.Clamp(y + dy, 0, _h - 1) * _w + Math.Clamp(x + dx, 0, _w - 1);
            if (_high[i] != high || _pad[i] != 0) return true;
        }
        return false;
    }

    /// <summary>True if a dock changes the height of this tile corner.</summary>
    public bool AtDock(int cx, int cy) => _dockCorners.Count > 0 && _dockCorners.Contains(cy * (_w + 1) + cx);

    /// <summary>Edge offset of coasts and banks in [-1, 1]. Must equal <c>wobble()</c> in painterly.gdshaderinc.</summary>
    public static float Wobble(float x, float z) =>
        0.5f * Mathf.Sin(x * 1.13f + 1.7f * Mathf.Sin(z * 0.71f)) + 0.5f * Mathf.Sin(z * 1.37f + 1.3f * Mathf.Sin(x * 0.83f) + 2f);

    private static void Weights(float f, Span<float> w)
    {
        var g = 1f - f;
        w[0] = g * g * g / 6f;
        w[1] = (4f - 6f * f * f + 3f * f * f * f) / 6f;
        w[3] = f * f * f / 6f;
        w[2] = 1f - w[0] - w[1] - w[3];
    }

    /// <summary>How much shapes follow the tiles (0 = flowing curves, 1 = tiles with slightly rounded corners), and how
    /// sharp a tile edge is. Must equal TILE_SHAPE and TILE_EDGE in painterly.gdshaderinc.</summary>
    private const float TileShape = 0.70f, TileEdge = 2f;

    /// <summary>Per-tile mask with straight edges and soft corners, 0..1, and the plain curve below it. Must equal <c>texture_tiles()</c>.</summary>
    public float Tiles(byte[] mask, float x, float z, out float curve, float edge = TileEdge)
    {
        var px = x - 0.5f;
        var pz = z - 0.5f;
        var ix = Mathf.FloorToInt(px);
        var iz = Mathf.FloorToInt(pz);
        var fx = Mathf.Clamp((px - ix - 0.5f) * edge + 0.5f, 0f, 1f);
        var fz = Mathf.Clamp((pz - iz - 0.5f) * edge + 0.5f, 0f, 1f);
        var (x0, x1) = (Math.Clamp(ix, 0, _w - 1), Math.Clamp(ix + 1, 0, _w - 1));
        var (z0, z1) = (Math.Clamp(iz, 0, _h - 1) * _w, Math.Clamp(iz + 1, 0, _h - 1) * _w);
        var square = Mathf.Lerp(Mathf.Lerp(mask[z0 + x0], mask[z0 + x1], fx), Mathf.Lerp(mask[z1 + x0], mask[z1 + x1], fx), fz) / 255f;
        curve = Cubic(mask, x, z);
        return Mathf.Lerp(curve, square, TileShape);
    }

    /// <summary>Cubic B-spline of a per-tile mask at a position in tiles. Must equal <c>texture_cubic()</c>.</summary>
    public float Cubic(byte[] mask, float x, float z)
    {
        var px = x - 0.5f;
        var pz = z - 0.5f;
        var ix = Mathf.FloorToInt(px);
        var iz = Mathf.FloorToInt(pz);
        Span<float> wx = stackalloc float[4];
        Span<float> wz = stackalloc float[4];
        Weights(px - ix, wx);
        Weights(pz - iz, wz);
        var sum = 0f;
        for (var j = 0; j < 4; j++)
        {
            var row = Math.Clamp(iz - 1 + j, 0, _h - 1) * _w;
            var line = 0f;
            for (var i = 0; i < 4; i++) line += wx[i] * mask[row + Math.Clamp(ix - 1 + i, 0, _w - 1)];
            sum += wz[j] * line;
        }
        return sum / 255f;
    }

    /// <summary>Surface of rivers and lakes for a land curve value: level inland, rapids over the last tile before the sea.</summary>
    private static float InlandSurface(float shore) => Mathf.Lerp(ArtStyle.SeaLevel - 0.03f, ArtStyle.InlandWaterLevel, Mathf.SmoothStep(0.62f, 0.97f, shore));

    /// <summary>Surface of rivers and lakes at a position in tiles (only meaningful on and beside them).</summary>
    public float InlandSurface(float x, float z) => InlandSurface(Cubic(Land, x, z));

    /// <summary>Ground level without water: stony foot, steep bank with buttresses and gullies, plateau, levelled harbour ground.</summary>
    private float Level(float x, float z, float shore)
    {
        var high = Tiles(_high, x, z, out _, 1f);
        var h = ArtStyle.LandLevel;
        if (high < 0.5f)
        {
            h = ArtStyle.SeaLevel + Mathf.Lerp(ArtStyle.ShoreLow, ArtStyle.ShoreTop, Mathf.SmoothStep(0.50f, 1f, shore));
            // Rubble at the foot.
            h += (ScatterRenderer.Patch(x, z, 0.30f, 58) - 0.5f) * 0.20f * Mathf.SmoothStep(0.55f, 0.75f, shore);
            if (high > 0f) high += (ScatterRenderer.Patch(x, z, 0.42f, 57) - 0.55f) * 0.26f * Mathf.SmoothStep(0f, 0.12f, high) * Mathf.SmoothStep(0.46f, 0.24f, high);
            h = Mathf.Lerp(h, ArtStyle.LandLevel, Mathf.SmoothStep(BankFrom, BankTo, high));
        }
        if (_pads.Count > 0 && _padCorners.Contains(Mathf.RoundToInt(z) * (_w + 1) + Mathf.RoundToInt(x)))
            h = Mathf.Lerp(h, PadGround(x, z), Tiles(_pad, x, z, out _));
        return h;
    }

    private float SeaFloor(float x, float z)
    {
        var tx = Math.Clamp(Mathf.FloorToInt(x), 0, _w - 1);
        var tz = Math.Clamp(Mathf.FloorToInt(z), 0, _h - 1);
        var shallow = 0;
        for (var dz = -1; dz <= 1; dz++)
        for (var dx = -1; dx <= 1; dx++)
        {
            var (nx, nz) = (tx + dx, tz + dz);
            if (Map.InBounds(nx, nz) && Map.GetTerrain(nx, nz) != TerrainType.Ocean) shallow++;
        }
        return Mathf.Lerp(SeaFloorDeep, SeaFloorShallow, shallow / 9f);
    }

    /// <summary>Ground height without mountains at a position in tiles.</summary>
    public float Height(float x, float z)
    {
        var s = Tiles(Land, x, z, out var shore);
        if (s <= 1e-4f) return SeaFloor(x, z);
        var wob = Wobble(x, z);
        var h = Level(x, z, shore);
        if (s < 0.9999f)
        {
            var t = s + wob * 0.06f * 4f * s * (1f - s);
            h = Mathf.Lerp(SeaFloor(x, z) * 0.5f + SeaFloorShallow * 0.5f, h, Mathf.SmoothStep(ShoreFrom, ShoreTo, t));
        }
        var w = Tiles(Wet, x, z, out _);
        if (w > 1e-3f) h = Mathf.Lerp(h, Mathf.Min(h, InlandSurface(shore) - InlandDepth), Mathf.SmoothStep(0.36f, 0.72f, w + wob * 0.05f));
        return h;
    }

    /// <summary>Mountain shape: irregular blocks about as large as a hut, each with a flat, slightly tilted top at
    /// the height of its centre, so slopes turn into ledges and cliffs. Blends into the plain slope at the foot.</summary>
    public static float RockBlocks(float x, float z, float slope, Func<float, float, float> surface)
    {
        var amount = Mathf.Clamp((slope - 0.40f) / 0.6f, 0f, 1f);
        if (amount <= 0) return slope;
        const float cell = 0.95f;
        var (gx, gz) = (Mathf.FloorToInt(x / cell), Mathf.FloorToInt(z / cell));
        var best = float.MaxValue;
        var (bx, bz, bi, bj) = (0f, 0f, 0, 0);
        for (var j = gz - 1; j <= gz + 1; j++)
        for (var i = gx - 1; i <= gx + 1; i++)
        {
            var px = (i + 0.15f + 0.7f * TerrainHeights.Hash01(i, j, 71)) * cell;
            var pz = (j + 0.15f + 0.7f * TerrainHeights.Hash01(i, j, 72)) * cell;
            var d = (px - x) * (px - x) + (pz - z) * (pz - z);
            if (d >= best) continue;
            best = d;
            (bx, bz, bi, bj) = (px, pz, i, j);
        }
        var tilt = (x - bx) * (TerrainHeights.Hash01(bi, bj, 73) - 0.5f) + (z - bz) * (TerrainHeights.Hash01(bi, bj, 74) - 0.5f);
        var top = surface(bx, bz) + (TerrainHeights.Hash01(bi, bj, 75) - 0.40f) * 0.55f + tilt * 0.5f;
        return Mathf.Lerp(slope, top, amount * 0.86f);
    }
}
