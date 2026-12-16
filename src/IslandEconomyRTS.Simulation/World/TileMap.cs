using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Immutable per-tile terrain and island assignment built from a <see cref="MapDefinition"/>.
/// Tile index = Y * Width + X. Island index refers to <see cref="Islands"/>; -1 = no island
/// (water or detached rock reefs).</summary>
public sealed class TileMap
{
    private readonly TerrainType[] _terrain;
    private readonly short[] _island;
    private readonly bool[] _iron;
    private readonly Dictionary<string, int> _islandIndexById;

    public MapDefinition Definition { get; }
    public string Id => Definition.Id;
    public int Width { get; }
    public int Height { get; }
    public int TileCount => Width * Height;
    public IReadOnlyList<IslandDefinition> Islands => Definition.Islands;

    private TileMap(MapDefinition definition, TerrainType[] terrain, short[] island)
    {
        Definition = definition;
        Width = definition.Width;
        Height = definition.Height;
        _terrain = terrain;
        _island = island;
        _iron = new bool[terrain.Length];
        _islandIndexById = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < definition.Islands.Count; i++) _islandIndexById[definition.Islands[i].Id] = i;
    }

    /// <summary>Parses terrain rows and assigns islands by flood fill. Throws <see cref="FormatException"/>
    /// on malformed data (dimension mismatch, unknown char, anchor not on land, overlapping islands).</summary>
    public static TileMap FromDefinition(MapDefinition def)
    {
        if (def.Width <= 0 || def.Height <= 0) throw new FormatException($"Map '{def.Id}': invalid size.");
        if (def.Rows.Count != def.Height)
            throw new FormatException($"Map '{def.Id}': {def.Rows.Count} rows, expected {def.Height}.");

        var terrain = new TerrainType[def.Width * def.Height];
        for (var y = 0; y < def.Height; y++)
        {
            var row = def.Rows[y];
            if (row.Length != def.Width)
                throw new FormatException($"Map '{def.Id}': row {y} has length {row.Length}, expected {def.Width}.");
            for (var x = 0; x < def.Width; x++)
            {
                if (!def.Legend.TryGetValue(row[x].ToString(), out var t))
                    throw new FormatException($"Map '{def.Id}': unknown terrain char '{row[x]}' at ({x},{y}).");
                terrain[y * def.Width + x] = t;
            }
        }

        var island = new short[terrain.Length];
        Array.Fill(island, (short)-1);
        var stack = new Stack<int>();
        for (var i = 0; i < def.Islands.Count; i++)
        {
            var isl = def.Islands[i];
            var a = isl.Anchor;
            if (a.X < 0 || a.Y < 0 || a.X >= def.Width || a.Y >= def.Height)
                throw new FormatException($"Map '{def.Id}': island '{isl.Id}' anchor out of bounds.");
            var start = a.Y * def.Width + a.X;
            if (TerrainInfo.IsWater(terrain[start]))
                throw new FormatException($"Map '{def.Id}': island '{isl.Id}' anchor {a} is water.");
            if (island[start] >= 0)
                throw new FormatException($"Map '{def.Id}': island '{isl.Id}' overlaps island '{def.Islands[island[start]].Id}'.");

            island[start] = (short)i;
            stack.Push(start);
            while (stack.Count > 0)
            {
                var idx = stack.Pop();
                var x = idx % def.Width;
                var y = idx / def.Width;
                foreach (var d in TilePos.Orthogonal)
                {
                    var nx = x + d.X;
                    var ny = y + d.Y;
                    if (nx < 0 || ny < 0 || nx >= def.Width || ny >= def.Height) continue;
                    var n = ny * def.Width + nx;
                    if (island[n] >= 0 || TerrainInfo.IsWater(terrain[n])) continue;
                    island[n] = (short)i;
                    stack.Push(n);
                }
            }
        }

        var map = new TileMap(def, terrain, island);
        foreach (var isl in def.Islands)
        foreach (var marker in isl.IronDeposits)
            map.MarkIronMountain(isl, marker);
        return map;
    }

    public bool HasIron(TilePos p) => InBounds(p) && _iron[Index(p)];

    public IReadOnlyList<TilePos> IronDeposits(string islandId) => GetIsland(islandId)?.IronDeposits ?? [];

    private void MarkIronMountain(IslandDefinition island, TilePos marker)
    {
        if (GetIsland(marker) != island || GetTerrain(marker) != TerrainType.Rock)
            throw new FormatException($"Map '{Id}': iron deposit {marker} must be on rock on '{island.Id}'.");
        if (HasIron(marker))
            throw new FormatException($"Map '{Id}': multiple deposits on the same mountain at {marker}.");

        var pending = new Stack<TilePos>();
        pending.Push(marker);
        _iron[Index(marker)] = true;
        while (pending.TryPop(out var tile))
        {
            foreach (var delta in TilePos.Orthogonal)
            {
                var next = tile.Offset(delta.X, delta.Y);
                if (!InBounds(next) || HasIron(next) || GetTerrain(next) != TerrainType.Rock) continue;
                _iron[Index(next)] = true;
                pending.Push(next);
            }
        }
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public bool InBounds(TilePos p) => InBounds(p.X, p.Y);

    public int Index(TilePos p) => p.Y * Width + p.X;
    public int Index(int x, int y) => y * Width + x;
    public TilePos PosOf(int index) => new(index % Width, index / Width);

    public TerrainType GetTerrain(TilePos p) => _terrain[Index(p)];
    public TerrainType GetTerrain(int x, int y) => _terrain[Index(x, y)];
    public TerrainType GetTerrain(int index) => _terrain[index];

    public bool IsWater(TilePos p) => InBounds(p) && TerrainInfo.IsWater(GetTerrain(p));
    public bool IsLand(TilePos p) => InBounds(p) && TerrainInfo.IsLand(GetTerrain(p));
    public bool IsNavigable(int x, int y) => InBounds(x, y) && TerrainInfo.IsNavigable(GetTerrain(x, y));
    public bool IsBuildable(TilePos p) => InBounds(p) && TerrainInfo.IsBuildable(GetTerrain(p));

    /// <summary>Island index of a tile, or -1.</summary>
    public int GetIslandIndex(TilePos p) => InBounds(p) ? _island[Index(p)] : -1;
    public int GetIslandIndex(int index) => _island[index];

    /// <summary>Island definition of a tile, or null for water/reefs.</summary>
    public IslandDefinition? GetIsland(TilePos p)
    {
        var i = GetIslandIndex(p);
        return i >= 0 ? Definition.Islands[i] : null;
    }

    public IslandDefinition? GetIsland(string islandId) =>
        _islandIndexById.TryGetValue(islandId, out var i) ? Definition.Islands[i] : null;

    public int GetIslandIndex(string islandId) => _islandIndexById.TryGetValue(islandId, out var i) ? i : -1;

    public bool IslandHasFertility(TilePos p, string fertilityId)
    {
        var isl = GetIsland(p);
        return isl is not null && isl.Fertilities.Contains(fertilityId, StringComparer.Ordinal);
    }

    /// <summary>Land tile orthogonally adjacent to water (or the map edge counts as no water).</summary>
    public bool IsCoastal(TilePos p)
    {
        if (!IsLand(p)) return false;
        foreach (var d in TilePos.Orthogonal)
        {
            var n = new TilePos(p.X + d.X, p.Y + d.Y);
            if (IsWater(n)) return true;
        }
        return false;
    }

    /// <summary>All tile positions of an island in row-major order.</summary>
    public List<TilePos> GetIslandTiles(int islandIndex)
    {
        var result = new List<TilePos>();
        for (var i = 0; i < _island.Length; i++)
            if (_island[i] == islandIndex) result.Add(PosOf(i));
        return result;
    }

    /// <summary>Counts tiles whose terrain is in <paramref name="terrains"/> within a Euclidean radius of
    /// <paramref name="center"/> (tile centres).</summary>
    public int CountTerrainInRadius(TilePos center, int radius, IReadOnlyList<TerrainType> terrains)
    {
        var count = 0;
        var r2 = radius * radius;
        for (var y = center.Y - radius; y <= center.Y + radius; y++)
        for (var x = center.X - radius; x <= center.X + radius; x++)
        {
            if (!InBounds(x, y)) continue;
            var dx = x - center.X;
            var dy = y - center.Y;
            if (dx * dx + dy * dy > r2) continue;
            var t = GetTerrain(x, y);
            for (var k = 0; k < terrains.Count; k++)
                if (terrains[k] == t) { count++; break; }
        }
        return count;
    }
}
