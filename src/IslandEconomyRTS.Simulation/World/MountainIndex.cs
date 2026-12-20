using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-056: one ore mountain (the rock flooded from one deposit marker). <see cref="Key"/> is the marker's
/// tile index: stable across saves, it keys the mountain's ore reserve in the game state.</summary>
public sealed record Mountain(int Key, string IslandId, DepositKind Kind, IReadOnlyList<int> Tiles);

/// <summary>Ore mountains of a <see cref="TileMap"/> and the mountain under each tile. Derived from the immutable
/// map once and cached per map; mountains and their tiles keep map order (deterministic).</summary>
public sealed class MountainIndex
{
    private static readonly ConditionalWeakTable<TileMap, MountainIndex> Cache = new();

    private readonly Dictionary<int, Mountain> _byTile = [];
    private readonly Dictionary<int, Mountain> _byKey = [];

    public IReadOnlyList<Mountain> All { get; }

    private MountainIndex(TileMap map)
    {
        var all = new List<Mountain>();
        foreach (var island in map.Islands)
        {
            foreach (var marker in island.IronDeposits) Add(map, island.Id, marker, DepositKind.Iron, all);
            foreach (var marker in island.GoldDeposits) Add(map, island.Id, marker, DepositKind.Gold, all);
        }
        All = all;
    }

    public static MountainIndex For(TileMap map) => Cache.GetValue(map, m => new MountainIndex(m));

    /// <summary>Mountain the tile belongs to, or null on plain rock and elsewhere.</summary>
    public Mountain? At(TilePos p, TileMap map) => map.InBounds(p) ? _byTile.GetValueOrDefault(map.Index(p)) : null;

    public Mountain? ByKey(int key) => _byKey.GetValueOrDefault(key);

    private void Add(TileMap map, string islandId, TilePos marker, DepositKind kind, List<Mountain> all)
    {
        if (!map.InBounds(marker) || map.DepositAt(marker) != kind || _byTile.ContainsKey(map.Index(marker))) return;
        var tiles = new List<int>();
        var pending = new Stack<TilePos>();
        pending.Push(marker);
        var seen = new HashSet<int> { map.Index(marker) };
        while (pending.TryPop(out var tile))
        {
            tiles.Add(map.Index(tile));
            foreach (var d in TilePos.Orthogonal)
            {
                var next = tile.Offset(d.X, d.Y);
                if (!map.InBounds(next) || map.DepositAt(next) != kind || !seen.Add(map.Index(next))) continue;
                pending.Push(next);
            }
        }
        tiles.Sort();
        var mountain = new Mountain(map.Index(marker), islandId, kind, tiles);
        all.Add(mountain);
        _byKey[mountain.Key] = mountain;
        foreach (var t in tiles) _byTile[t] = mountain;
    }
}
