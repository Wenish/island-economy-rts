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
    /// <summary>255 = plateau (all land except beach), levelled ground of harbour buildings, quays and mills, and that of
    /// mills alone (<see cref="SetDocks"/>); per tile.</summary>
    private readonly byte[] _high, _pad, _mill;
    /// <summary>Land mask on the tiles of a reef: a shoal that stays under water. The rocks stand on it, and the swell runs out on it in rings.</summary>
    private const byte Shoal = 102;
    private readonly HashSet<int> _reefs = new();

    /// <summary>Rock tile of a small group with nothing but sea around it: no ground above the water, only rocks that stand in it.</summary>
    public bool IsReef(int tile) => _reefs.Contains(tile);

    public TerrainField(TileMap map)
    {
        Map = map;
        (_w, _h) = (map.Width, map.Height);
        Land = new byte[map.TileCount];
        Wet = new byte[map.TileCount];
        _high = new byte[map.TileCount];
        _pad = new byte[map.TileCount];
        _mill = new byte[map.TileCount];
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
        CollectReefs();
        foreach (var i in _reefs) (Land[i], _high[i]) = (Shoal, 0);

        void Mouth(int x, int y)
        {
            if (map.InBounds(x, y) && TerrainInfo.IsWater(map.GetTerrain(x, y))) Wet[map.Index(x, y)] = 255;
        }
    }

    private void CollectReefs()
    {
        var seen = new HashSet<int>();
        for (var start = 0; start < Map.TileCount; start++)
        {
            if (Map.GetTerrain(start) != TerrainType.Rock || !seen.Add(start)) continue;
            var (group, alone) = (new List<int> { start }, true);
            for (var k = 0; k < group.Count; k++)
            {
                var (x, y) = (group[k] % _w, group[k] / _w);
                for (var d = 0; d < 9; d++)
                {
                    var (nx, ny) = (x + d % 3 - 1, y + d / 3 - 1);
                    if (!Map.InBounds(nx, ny)) continue;
                    var t = Map.GetTerrain(nx, ny);
                    if (t == TerrainType.Rock && d % 2 == 1) { if (seen.Add(ny * _w + nx)) group.Add(ny * _w + nx); }
                    else if (t != TerrainType.Rock && !TerrainInfo.IsWater(t)) alone = false;
                }
            }
            if (alone && group.Count <= MountainField.ReefTiles) _reefs.UnionWith(group);
        }
    }

    private readonly Dictionary<int, byte> _docks = new();
    private readonly HashSet<int> _pads = new(), _mills = new(), _dockCorners = new(), _padCorners = new();

    /// <summary>Lowers the land under waterfront buildings (<see cref="ShoreDocks"/>) and restores tiles that are no longer
    /// docks. <paramref name="pads"/> are the tiles of all buildings and quays on levelled ground, <paramref name="mills"/> those of
    /// them that belong to water mills. Returns the changed tiles.</summary>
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
        foreach (var i in _mills)
            if (!mills.Contains(i)) { _mill[i] = 0; changed.Add(i); }
        foreach (var i in mills)
            if (_mill[i] == 0) { _mill[i] = 255; changed.Add(i); }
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

    private readonly HashSet<int> _bridges = new(), _abutments = new();

    /// <summary>DD-096: bridges lie at island level. The plateau tiles at their ends (abutments) keep the land up to the edge
    /// towards the bridge, the river does not cut into them. Returns the changed tiles.</summary>
    public List<int> SetBridges(HashSet<int> bridges)
    {
        var changed = new List<int>();
        if (bridges.SetEquals(_bridges)) return changed;
        foreach (var i in _bridges) if (!bridges.Contains(i)) changed.Add(i);
        foreach (var i in bridges) if (!_bridges.Contains(i)) changed.Add(i);
        var abutments = new HashSet<int>();
        foreach (var i in bridges)
        {
            var (x, y) = (i % _w, i / _w);
            foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
            {
                if (!Map.InBounds(nx, ny)) continue;
                var n = ny * _w + nx;
                if (_high[n] != 0 && Wet[n] == 0) abutments.Add(n);
            }
        }
        foreach (var i in _abutments) if (!abutments.Contains(i)) changed.Add(i);
        foreach (var i in abutments) if (!_abutments.Contains(i)) changed.Add(i);
        _bridges.Clear();
        _bridges.UnionWith(bridges);
        _abutments.Clear();
        _abutments.UnionWith(abutments);
        return changed;
    }

    /// <summary>True on a bridge tile (DD-096): its deck lies at island level.</summary>
    public bool IsBridge(int x, int y) => _bridges.Count > 0 && _bridges.Contains(y * _w + x);

    /// <summary>True if a position lies on an abutment tile, its edges and corners included.</summary>
    private bool OnAbutment(float x, float z)
    {
        var (x0, x1, z0, z1) = Touched(x, z);
        for (var j = z0; j <= z1; j++)
        for (var i = x0; i <= x1; i++)
            if (_abutments.Contains(j * _w + i)) return true;
        return false;
    }

    /// <summary>True on levelled ground of a harbour building, quay or water mill.</summary>
    public bool IsPad(int x, int y) => _pad[y * _w + x] != 0;

    /// <summary>True on the ground of a harbour building or quay: level with the island (DD-095).</summary>
    public bool IsHarbour(int x, int y) => Harbour(y * _w + x);

    private bool Harbour(int i) => _pad[i] != 0 && _mill[i] == 0;

    /// <summary>Height at which the model of a building on levelled ground stands.</summary>
    public float PadBase(int x, int y) => _mill[y * _w + x] != 0 ? ArtStyle.MillBase : ArtStyle.HarbourBase;

    /// <summary>A point lies on a tile border if it is this close to it, and then belongs to the tiles on both sides.</summary>
    private const float Touch = 1e-3f;

    /// <summary>Tiles a position lies on: one, or two or four on a border.</summary>
    private (int X0, int X1, int Z0, int Z1) Touched(float x, float z) =>
        (Math.Clamp(Mathf.FloorToInt(x - Touch), 0, _w - 1), Math.Clamp(Mathf.FloorToInt(x + Touch), 0, _w - 1),
         Math.Clamp(Mathf.FloorToInt(z - Touch), 0, _h - 1), Math.Clamp(Mathf.FloorToInt(z + Touch), 0, _h - 1));

    /// <summary>Harbour ground is flat at land level up to its edge, except on borders to open bank or water: there the edge
    /// drops, under the quay wall or the model.</summary>
    private bool OnHarbour(float x, float z)
    {
        var (x0, x1, z0, z1) = Touched(x, z);
        var any = false;
        for (var j = z0; j <= z1; j++)
        for (var i = x0; i <= x1; i++)
        {
            var k = j * _w + i;
            if (Harbour(k)) any = true;
            else if (_high[k] == 0) return false;
        }
        return any;
    }

    /// <summary>Plateau and harbour ground that keeps its land: a dock lowered beside it does not cut into it. On the border to
    /// the dock the edge stays up, the dock drops below its deck or model.</summary>
    private bool Dry(float x, float z)
    {
        var (x0, x1, z0, z1) = Touched(x, z);
        for (var j = z0; j <= z1; j++)
        for (var i = x0; i <= x1; i++)
        {
            var k = j * _w + i;
            if (Land[k] == 255 && (_high[k] != 0 || Harbour(k))) return true;
        }
        return false;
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

    /// <summary>Surface of rivers and lakes for a land curve value: level inland, a steep drop over the edge of the island (<see cref="WaterfallMeshes"/>).</summary>
    private static float InlandSurface(float shore) => Mathf.Lerp(ArtStyle.SeaLevel - 0.03f, ArtStyle.InlandWaterLevel, Mathf.SmoothStep(0.62f, 0.84f, shore));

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
        {
            if (_mills.Count > 0) h = Mathf.Lerp(h, ArtStyle.MillGround, Tiles(_mill, x, z, out _));
            if (OnHarbour(x, z)) h = ArtStyle.HarbourGround;
        }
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
        if (s < 0.9999f && _docks.Count > 0 && _dockCorners.Contains(Mathf.RoundToInt(z) * (_w + 1) + Mathf.RoundToInt(x)) && Dry(x, z)) s = 1f;
        if (s <= 1e-4f) return SeaFloor(x, z);
        var wob = Wobble(x, z);
        var h = Level(x, z, shore);
        if (s < 0.9999f)
        {
            var t = s + wob * 0.06f * 4f * s * (1f - s);
            h = Mathf.Lerp(SeaFloor(x, z) * 0.5f + SeaFloorShallow * 0.5f, h, Mathf.SmoothStep(ShoreFrom, ShoreTo, t));
        }
        var w = Tiles(Wet, x, z, out _);
        if (w > 1e-3f && !(_abutments.Count > 0 && OnAbutment(x, z))) h = Mathf.Lerp(h, Mathf.Min(h, InlandSurface(shore) - InlandDepth), Mathf.SmoothStep(0.36f, 0.72f, w + wob * 0.05f));
        return h;
    }
}
