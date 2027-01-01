using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>All mountains of a map (DD-097): one <see cref="MountainModel"/> for each connected group of rock tiles, and the height above the
/// building land at any position. It is 0 on the outline, so roads and entrances beside a mountain stay level. Drawing, picking and everything that
/// stands on rock use the same triangles.</summary>
public sealed class MountainField
{
    /// <summary>Height of the largest massifs above the land, and of the smallest reefs in the sea.</summary>
    public const float MaxRise = 6.6f, ReefRise = 1.5f;
    /// <summary>Groups up to this size are reefs.</summary>
    public const int ReefTiles = 6;

    private readonly TileMap _map;
    private readonly int _w, _h;
    /// <summary>Massif number + 1 per tile, 0 off the rock.</summary>
    private readonly int[] _massif;
    /// <summary>Whole tiles to the nearest tile without rock (1 = edge tile): bounds the search for the exact distance.</summary>
    private readonly byte[] _depth;

    /// <summary>Art lab: chooses the member of the family by the first tile of a mountain.</summary>
    public static Func<Vector2I, MountainKind?>? LabKind { get; set; }
    public List<MountainModel> Models { get; } = new();

    /// <summary>Upper bound of <see cref="Rise"/> on this map.</summary>
    public float Highest { get; }

    /// <param name="reefs">Rock tiles in the open sea (<see cref="TerrainField.IsReef"/>).</param>
    public MountainField(TileMap map, Func<int, bool> reefs)
    {
        _map = map;
        (_w, _h) = (map.Width, map.Height);
        _massif = new int[map.TileCount];
        _depth = new byte[map.TileCount];
        var groups = new List<List<int>>();
        var stack = new Stack<int>();
        for (var start = 0; start < _massif.Length; start++)
        {
            if (map.GetTerrain(start) != TerrainType.Rock || _massif[start] != 0) continue;
            var tiles = new List<int>();
            groups.Add(tiles);
            _massif[start] = groups.Count;
            stack.Push(start);
            while (stack.TryPop(out var i))
            {
                tiles.Add(i);
                var (x, y) = (i % _w, i / _w);
                Visit(x + 1, y); Visit(x - 1, y); Visit(x, y + 1); Visit(x, y - 1);
            }
        }
        foreach (var tiles in groups)
        foreach (var i in tiles)
        {
            var depth = 1;
            while (depth < 12 && Ring(i % _w, i / _w, depth)) depth++;
            _depth[i] = (byte)depth;
        }
        // On all cores, the order stays.
        var models = new MountainModel[groups.Count];
        // Numbers of the reefs: the looks take turns, and every map begins with another one.
        var (reef, number) = (-1, new int[groups.Count]);
        for (var i = 0; i < number.Length; i++)
        {
            var first = groups[i][0];
            if (!reefs(first)) number[i] = -1;
            else number[i] = reef = reef < 0 ? (int)(TerrainHeights.Hash01(first % _w, first / _w, 229) * 1000f) : reef + 1;
        }
        Parallel.For(0, groups.Count, i => models[i] = Model(groups[i], number[i]));
        Models.AddRange(models);
        Highest = Models.Count == 0 ? 0f : Models.Max(m => m.Rise) + 0.5f;

        void Visit(int x, int y)
        {
            if (!Rock(x, y) || _massif[y * _w + x] != 0) return;
            _massif[y * _w + x] = groups.Count;
            stack.Push(y * _w + x);
        }

        // All tiles at this distance are rock.
        bool Ring(int x, int y, int r)
        {
            for (var k = -r; k <= r; k++)
                if (!Rock(x + k, y - r) || !Rock(x + k, y + r) || !Rock(x - r, y + k) || !Rock(x + r, y + k)) return false;
            return true;
        }
    }

    private bool Rock(int x, int y) => _map.InBounds(x, y) && _map.GetTerrain(x, y) == TerrainType.Rock;

    private MountainModel Model(List<int> tiles, int seaRocks)
    {
        tiles.Sort();
        var spots = new List<(float X, float Z, float Edge)>();
        foreach (var i in tiles)
        {
            var (x, y) = (i % _w, i / _w);
            foreach (var (px, pz) in (ReadOnlySpan<(float, float)>)[(x + 0.5f, y + 0.5f), (x + 0.98f, y + 0.98f)])
                if (Rock(Mathf.FloorToInt(px), Mathf.FloorToInt(pz))) spots.Add((px, pz, EdgeDistance(px, pz)));
        }
        var first = new Vector2I(tiles[0] % _w, tiles[0] / _w);
        // The wider the mountain, the higher.
        var rise = tiles.Count <= ReefTiles ? ReefRise : Mathf.Min(2.0f + 1.1f * spots.Max(s => s.Edge) + 0.018f * tiles.Count, MaxRise);
        return new MountainModel(tiles.ConvertAll(i => new Vector2I(i % _w, i / _w)), spots, tiles[0], rise, Rock, LabKind?.Invoke(first), seaRocks);
    }

    /// <summary>Ground under the mountain: grass that runs up a little to the rock, 0 on the outline.</summary>
    public float Foot(float x, float z)
    {
        var edge = EdgeDistance(x, z);
        if (edge <= 0f || Models[_massif[Mathf.FloorToInt(z) * _w + Mathf.FloorToInt(x)] - 1].Kind == MountainKind.Reef) return 0f;
        // The rock step covers it, only at its foot the grass runs up a little.
        var foot = 0.12f * Mathf.Min(edge / 0.5f, 1f);
        // Level floor in front of a mine or quarry, fading out at the borders of its tiles.
        if (_sites.Count == 0 || !_sites.TryGetValue(Mathf.FloorToInt(z) * _w + Mathf.FloorToInt(x), out var site)) return foot;
        var at = site.Local(x, z);
        var floor = Mathf.SmoothStep(0.99f, 0.84f, Mathf.Abs(at.X)) * Mathf.Clamp((at.Y + 0.46f) / 0.12f, 0f, 1f);
        return foot * (1f - floor);
    }

    /// <summary>Exact distance from a position on rock to the outline of its mountain, in tiles.</summary>
    private float EdgeDistance(float x, float z)
    {
        var (tx, tz) = (Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        if (!Rock(tx, tz)) return 0f;
        int reach = _depth[tz * _w + tx];
        var best = (reach + 1f) * (reach + 1f);
        for (var j = tz - reach; j <= tz + reach; j++)
        {
            var dz = Mathf.Max(Mathf.Max(j - z, z - j - 1f), 0f);
            // Everything inside the outermost ring is rock.
            var step = Math.Abs(j - tz) == reach ? 1 : 2 * reach;
            for (var i = tx - reach; i <= tx + reach; i += step)
            {
                if (Rock(i, j)) continue;
                var dx = Mathf.Max(Mathf.Max(i - x, x - i - 1f), 0f);
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
        }
        return Mathf.Sqrt(best);
    }

    /// <summary>A mine or quarry in the rock: footprint 2 wide and 1 deep around <see cref="Centre"/>, turned like the building.</summary>
    public readonly record struct Site(Vector2 Centre, int Rotation, bool Quarry)
    {
        /// <summary>Position in the building's own coordinates: X along the face, Y towards the front edge (0.5).</summary>
        public Vector2 Local(float x, float z)
        {
            var (dx, dz) = (x - Centre.X, z - Centre.Y);
            return (Rotation & 3) switch { 0 => new(dx, dz), 1 => new(dz, -dx), 2 => new(-dx, -dz), _ => new(-dz, dx) };
        }
    }

    private readonly Dictionary<int, Site> _sites = new();

    /// <summary>Counts changes of any mountain (<see cref="MountainModel.Version"/> for one of them).</summary>
    public int Version { get; private set; }

    /// <summary>Opens the mountain for the mines and quarries of the current layout and closes it where one is gone. Keys are
    /// the tiles of the footprints. Returns the tiles whose shape changed.</summary>
    public List<int> SetSites(Dictionary<int, Site> sites)
    {
        var changed = new List<int>();
        foreach (var (i, site) in _sites)
            if (!sites.TryGetValue(i, out var now) || now != site) changed.Add(i);
        foreach (var (i, site) in sites)
            if (!_sites.TryGetValue(i, out var old) || old != site) changed.Add(i);
        if (changed.Count == 0) return changed;
        Version++;
        _sites.Clear();
        foreach (var (i, site) in sites) _sites[i] = site;
        foreach (var number in changed.Select(i => _massif[i]).Distinct())
            Models[number - 1].SetSites(_sites.Where(s => _massif[s.Key] == number).OrderBy(s => s.Key).Select(s => s.Value).Distinct());
        return changed;
    }

    /// <summary>Number of the mountain on a rock tile.</summary>
    public int ModelAt(int tile) => _massif[tile] - 1;

    /// <summary>True inside the portal or on the working floor of a site: what stands there covers the rock behind it.</summary>
    public bool InSite(float x, float z, float above)
    {
        if (_sites.Count == 0 || above > 1.15f || !_sites.TryGetValue(Mathf.FloorToInt(z) * _w + Mathf.FloorToInt(x), out var site)) return false;
        var at = site.Local(x, z);
        return Mathf.Abs(at.X) < 0.8f && at.Y is > -0.1f and < 0.35f;
    }

    /// <summary>Height above the building land at a position in tiles, 0 off the rock. Between the rocks of a reef it is far below.</summary>
    public float Rise(float x, float z)
    {
        var (tx, tz) = (Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        if (!Rock(tx, tz)) return 0f;
        var model = Models[_massif[tz * _w + tx] - 1];
        return model.InSea ? model.Height(x, z) : Mathf.Max(Foot(x, z), model.Height(x, z));
    }
}
