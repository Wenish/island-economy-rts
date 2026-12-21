using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-070 island waters (docs/design/PirateRevier.md, "Seezonen"): every navigable map water tile belongs to
/// the nearest island (8-neighbour steps over navigable water from the island's coast, at most
/// <see cref="MaxDistance"/>); ties go to the lower island index. Island tiles belong to their own zone at distance 0;
/// water farther away, unreachable water and other land belong to no zone (open sea). Two islands are neighbours when
/// their zones touch orthogonally. Derived from the immutable map once per (map, max distance) and cached; never saved.
/// No randomness: a pure function of the map.</summary>
public sealed class SeaZones
{
    public const int DefaultMaxDistance = 30;

    private static readonly ConditionalWeakTable<TileMap, Dictionary<int, SeaZones>> Cache = new();

    private readonly TileMap _map;
    /// <summary>Island index + 1 per tile; 0 = no zone.</summary>
    private readonly ushort[] _zone;
    /// <summary>Steps from the island per tile (0 on island tiles); only meaningful where <see cref="_zone"/> != 0.</summary>
    private readonly ushort[] _distance;
    private readonly int[][] _waterTiles;
    private readonly int[][] _neighbours;
    private readonly (double X, double Y)[] _centres;

    public int MaxDistance { get; }
    public int IslandCount => _waterTiles.Length;

    /// <summary>The zones of <paramref name="map"/> (computed on first use per max distance).</summary>
    public static SeaZones For(TileMap map, int maxDistance = DefaultMaxDistance)
    {
        var byDistance = Cache.GetValue(map, _ => []);
        lock (byDistance)
        {
            if (!byDistance.TryGetValue(maxDistance, out var zones))
                byDistance[maxDistance] = zones = new SeaZones(map, maxDistance);
            return zones;
        }
    }

    internal SeaZones(TileMap map, int maxDistance)
    {
        if (maxDistance < 1 || maxDistance >= ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(maxDistance));
        if (map.Islands.Count >= ushort.MaxValue) throw new ArgumentException("Too many islands for sea zones.", nameof(map));
        _map = map;
        MaxDistance = maxDistance;
        var n = map.TileCount;
        var islands = map.Islands.Count;
        _zone = new ushort[n];
        _distance = new ushort[n];
        Flood(map, maxDistance);
        _waterTiles = CollectWaterTiles(islands, n);
        _neighbours = CollectNeighbours(islands);
        _centres = new (double, double)[islands];
        for (var i = 0; i < islands; i++)
        {
            var tiles = map.IslandTileIndices(i);
            double sx = 0, sy = 0;
            foreach (var t in tiles)
            {
                sx += t % map.Width + 0.5;
                sy += t / map.Width + 0.5;
            }
            _centres[i] = tiles.Length == 0 ? (map.Islands[i].Anchor.X + 0.5, map.Islands[i].Anchor.Y + 0.5) : (sx / tiles.Length, sy / tiles.Length);
        }
    }

    /// <summary>Layered multi-source BFS. All tiles of distance d are dequeued before any of d + 1, so a tile's zone is
    /// final (lowest island index among its equally near islands) before it spreads further.</summary>
    private void Flood(TileMap map, int maxDistance)
    {
        int w = map.Width, h = map.Height, n = map.TileCount;
        var zones = _zone;
        var distances = _distance;
        // Per tile: 0 = land outside islands, 1 = navigable water, 2 + island index = island tile.
        var cell = new int[n];
        for (var i = 0; i < n; i++)
        {
            var island = map.GetIslandIndex(i);
            cell[i] = island >= 0 ? island + 2 : TerrainInfo.IsNavigable(map.GetTerrain(i)) ? 1 : 0;
        }
        var dx = new int[8];
        var dy = new int[8];
        var offset = new int[8];
        for (var k = 0; k < 8; k++)
        {
            dx[k] = TilePos.AllNeighbours[k].X;
            dy[k] = TilePos.AllNeighbours[k].Y;
            offset[k] = dy[k] * w + dx[k];
        }

        // Seeds: island tiles touching navigable water (distance 0). Island tiles are zoned in the same pass.
        var queue = new int[n];
        int head = 0, tail = 0;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = y * w + x;
            var c = cell[i];
            if (c < 2) continue;
            zones[i] = (ushort)(c - 1);
            var interior = x > 0 && y > 0 && x < w - 1 && y < h - 1;
            for (var k = 0; k < 8; k++)
            {
                if (!interior && (x + dx[k] < 0 || y + dy[k] < 0 || x + dx[k] >= w || y + dy[k] >= h)) continue;
                if (cell[i + offset[k]] != 1) continue;
                queue[tail++] = i;
                break;
            }
        }
        while (head < tail)
        {
            var i = queue[head++];
            var next = distances[i] + 1;
            if (next > maxDistance) continue;
            int y = i / w, x = i - y * w;
            var interior = x > 0 && y > 0 && x < w - 1 && y < h - 1;
            var zone = zones[i];
            for (var k = 0; k < 8; k++)
            {
                if (!interior && (x + dx[k] < 0 || y + dy[k] < 0 || x + dx[k] >= w || y + dy[k] >= h)) continue;
                var j = i + offset[k];
                if (cell[j] != 1) continue;
                var z = zones[j];
                if (z == 0)
                {
                    zones[j] = zone;
                    distances[j] = (ushort)next;
                    queue[tail++] = j;
                }
                else if (zone < z && distances[j] == next) zones[j] = zone;
            }
        }
    }

    private int[][] CollectWaterTiles(int islands, int n)
    {
        var counts = new int[islands];
        for (var i = 0; i < n; i++)
            if (_zone[i] != 0 && _distance[i] > 0) counts[_zone[i] - 1]++;
        var result = new int[islands][];
        for (var k = 0; k < islands; k++) result[k] = new int[counts[k]];
        Array.Clear(counts);
        for (var i = 0; i < n; i++)
        {
            if (_zone[i] == 0 || _distance[i] == 0) continue;
            var k = _zone[i] - 1;
            result[k][counts[k]++] = i;
        }
        return result;
    }

    private int[][] CollectNeighbours(int islands)
    {
        int w = _map.Width, h = _map.Height;
        var touching = new HashSet<(int, int)>();
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var a = _zone[y * w + x];
            if (a == 0) continue;
            if (x + 1 < w && _zone[y * w + x + 1] is var r && r != 0 && r != a) touching.Add((Math.Min(a, r) - 1, Math.Max(a, r) - 1));
            if (y + 1 < h && _zone[(y + 1) * w + x] is var b && b != 0 && b != a) touching.Add((Math.Min(a, b) - 1, Math.Max(a, b) - 1));
        }
        var lists = new List<int>[islands];
        for (var k = 0; k < islands; k++) lists[k] = [];
        foreach (var (a, b) in touching)
        {
            lists[a].Add(b);
            lists[b].Add(a);
        }
        var result = new int[islands][];
        for (var k = 0; k < islands; k++)
        {
            lists[k].Sort();
            result[k] = lists[k].ToArray();
        }
        return result;
    }

    /// <summary>Island index whose zone contains the tile, or -1 (open sea, other land, out of bounds).</summary>
    public int ZoneAt(TilePos p) => _map.InBounds(p) ? _zone[_map.Index(p)] - 1 : -1;
    public int ZoneAt(int tileIndex) => _zone[tileIndex] - 1;

    /// <summary>Steps from the tile to its zone's island (0 on island tiles), or -1 without a zone.</summary>
    public int DistanceAt(TilePos p) => _map.InBounds(p) ? DistanceAt(_map.Index(p)) : -1;
    public int DistanceAt(int tileIndex) => _zone[tileIndex] == 0 ? -1 : _distance[tileIndex];

    /// <summary>Islands whose zones touch the island's zone, ascending island index.</summary>
    public ReadOnlySpan<int> Neighbours(int island) => Valid(island) ? _neighbours[island] : ReadOnlySpan<int>.Empty;

    /// <summary>Navigable water tile indices of the island's zone, row-major ascending (patrol sampling).</summary>
    public ReadOnlySpan<int> WaterTiles(int island) => Valid(island) ? _waterTiles[island] : ReadOnlySpan<int>.Empty;

    public int WaterTileCount(int island) => Valid(island) ? _waterTiles[island].Length : 0;

    /// <summary>Mean of the island's tile centres (tile units).</summary>
    public (double X, double Y) IslandCentre(int island) => _centres[island];

    private bool Valid(int island) => island >= 0 && island < _waterTiles.Length;
}
