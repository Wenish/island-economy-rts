using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Content;

/// <summary>All loaded, validated content. Lists keep file order (use them for iteration);
/// dictionaries are for lookup only.</summary>
public sealed class ContentDatabase
{
    private readonly Dictionary<string, TileMap> _tileMaps = new(StringComparer.Ordinal);
    private readonly object _tileMapLock = new();

    public required IReadOnlyList<ResourceDefinition> Resources { get; init; }
    public required IReadOnlyList<FertilityDefinition> Fertilities { get; init; }
    public required IReadOnlyList<NaturalResourceDefinition> NaturalResources { get; init; }
    public required IReadOnlyList<CropDefinition> Crops { get; init; }
    /// <summary>Player population tiers in upgrade order (faction tiers excluded).</summary>
    public required IReadOnlyList<PopulationTierDefinition> Tiers { get; init; }
    /// <summary>DD-069: faction-only tiers (pirates); found by <see cref="FindTier"/> but never offered to players.</summary>
    public IReadOnlyList<PopulationTierDefinition> FactionTiers { get; init; } = [];
    public required IReadOnlyList<BuildingDefinition> Buildings { get; init; }
    public required IReadOnlyList<ShipDefinition> Ships { get; init; }
    public required IReadOnlyList<TraderDefinition> Traders { get; init; }
    public required IReadOnlyList<AiDifficultyDefinition> AiDifficulties { get; init; }
    public required IReadOnlyList<StartingConditionsDefinition> StartingConditions { get; init; }
    public required IReadOnlyList<VictoryConditionDefinition> VictoryConditions { get; init; }
    public required BalanceDefinition Balance { get; init; }
    /// <summary>DD-069: pirate crews and tuning.</summary>
    public required PirateDefinition Pirates { get; init; }
    /// <summary>DD-083: native tribes and tuning.</summary>
    public required NativeDefinition Natives { get; init; }
    public required IReadOnlyList<MapDefinition> Maps { get; init; }
    /// <summary>DD-071: land unit types and shared unit tuning (units.json).</summary>
    public MilitaryDefinition Military { get; init; } = new();
    public IReadOnlyList<UnitDefinition> Units => Military.Units;

    /// <summary>SHA-256 (hex) over all content files; saves and lobbies compare it.</summary>
    public required string ContentHash { get; init; }

    /// <summary>Non-currency resources (stored in inventories), in display order.</summary>
    public IReadOnlyList<ResourceDefinition> Goods => _goods ??= Resources.Where(r => !r.IsCurrency).OrderBy(r => r.Order).ToList();
    private IReadOnlyList<ResourceDefinition>? _goods;

    public ResourceDefinition? FindResource(string id) => Lookup(ref _resourceIndex, Resources, r => r.Id, id);
    public BuildingDefinition? FindBuilding(string id) => Lookup(ref _buildingIndex, Buildings, b => b.Id, id);
    public PopulationTierDefinition? FindTier(string id) => Lookup(ref _tierIndex, Tiers, t => t.Id, id, FactionTiers);
    public ShipDefinition? FindShip(string id) => Lookup(ref _shipIndex, Ships, s => s.Id, id);
    /// <summary>Player unit or DD-083 faction unit by id.</summary>
    public UnitDefinition? FindUnit(string id) => Lookup(ref _unitIndex, Units, u => u.Id, id, Military.FactionUnits);
    public UnitDefinition GetUnit(string id) => FindUnit(id) ?? throw new KeyNotFoundException($"Unknown unit '{id}'.");
    public TraderDefinition? FindTrader(string id) => Lookup(ref _traderIndex, Traders, t => t.Id, id);
    public AiDifficultyDefinition? FindAiDifficulty(string id) => AiDifficulties.FirstOrDefault(a => a.Id == id);
    public StartingConditionsDefinition? FindStartingConditions(string id) => StartingConditions.FirstOrDefault(s => s.Id == id);
    public VictoryConditionDefinition? FindVictoryCondition(string id) => VictoryConditions.FirstOrDefault(v => v.Id == id);
    public NaturalResourceDefinition? FindNaturalResource(string id) => Lookup(ref _naturalIndex, NaturalResources, n => n.Id, id);
    public CropDefinition? FindCrop(string id) => Lookup(ref _cropIndex, Crops, c => c.Id, id);
    /// <summary>The player building that harvests fields of a crop (first in content order), null if there is none.
    /// Its unlock also unlocks the fields (DD-121).</summary>
    public BuildingDefinition? FindCropFarm(string cropId)
    {
        foreach (var b in Buildings)
            if (b.FactionOnly is null && b.Harvest is { Target: HarvestTarget.Field } h && h.Crop == cropId) return b;
        return null;
    }
    public FertilityDefinition? FindFertility(string id) => Fertilities.FirstOrDefault(f => f.Id == id);
    /// <summary>Map by id: embedded maps first, then procedurally generated ones (<see cref="ProceduralMaps"/>,
    /// e.g. "proc_perf_10" or <see cref="ProceduralMaps.IslesMapId(in IslesMapSpec)"/>), generated once and cached.
    /// Generated archipelagos (up to 1000×1000 tiles) live in a small LRU cache (<see cref="IslesCacheTiles"/>);
    /// running simulations keep their own <see cref="TileMap"/> reference, so eviction only costs a regeneration.</summary>
    public MapDefinition? FindMap(string id)
    {
        var map = Maps.FirstOrDefault(m => m.Id == id);
        if (map is not null || !ProceduralMaps.IsProcedural(id)) return map;
        lock (_tileMapLock)
        {
            if (_proceduralMaps.TryGetValue(id, out map))
            {
                Touch(id);
                return map;
            }
            map = ProceduralMaps.TryCreate(id);
            if (map is null) return null;
            if (id.StartsWith(ProceduralMaps.IslesPrefix, StringComparison.Ordinal))
            {
                // Generated archipelagos are checked against this content once; an invalid one counts as unknown.
                // The validator's parsed tile map is kept, so GetTileMap does not parse the map again.
                if (ContentValidator.ValidateMapDefinition(this, map, out var tiles).Count > 0 || tiles is null) return null;
                _tileMaps[id] = tiles;
                _islesLru.AddLast(id);
                _islesTiles += (long)map.Width * map.Height;
                Evict();
            }
            _proceduralMaps[id] = map;
            return map;
        }
    }

    /// <summary>Tile budget of the generated-archipelago cache (about 8 maps of 1000×1000); at least the 4 most
    /// recently used maps always stay.</summary>
    public const long IslesCacheTiles = 8_000_000;
    private const int IslesCacheMinMaps = 4;

    private readonly Dictionary<string, MapDefinition> _proceduralMaps = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _islesLru = new();
    private long _islesTiles;

    private void Touch(string id)
    {
        var node = _islesLru.Find(id);
        if (node is null) return;
        _islesLru.Remove(node);
        _islesLru.AddLast(node);
    }

    private void Evict()
    {
        while (_islesLru.Count > IslesCacheMinMaps && _islesTiles > IslesCacheTiles)
        {
            var oldest = _islesLru.First!.Value;
            _islesLru.RemoveFirst();
            if (_proceduralMaps.Remove(oldest, out var def)) _islesTiles -= (long)def.Width * def.Height;
            _tileMaps.Remove(oldest);
        }
    }

    public bool IsGood(string resourceId) => FindResource(resourceId) is { IsCurrency: false };

    public BuildingDefinition GetBuilding(string id) =>
        FindBuilding(id) ?? throw new KeyNotFoundException($"Unknown building '{id}'.");

    public ShipDefinition GetShip(string id) => FindShip(id) ?? throw new KeyNotFoundException($"Unknown ship '{id}'.");

    public PopulationTierDefinition GetTier(string id) => FindTier(id) ?? throw new KeyNotFoundException($"Unknown tier '{id}'.");

    /// <summary>The building that is the settlement core (Trading Post).</summary>
    public BuildingDefinition SettlementCoreBuilding => Buildings.First(b => b.IsSettlementCore);

    /// <summary>Parsed tile map, cached per map id (thread-safe; TileMap is immutable).</summary>
    public TileMap GetTileMap(string mapId)
    {
        lock (_tileMapLock)
        {
            if (_tileMaps.TryGetValue(mapId, out var map))
            {
                Touch(mapId);
                return map;
            }
            var def = FindMap(mapId) ?? throw new KeyNotFoundException($"Unknown map '{mapId}'.");
            if (_tileMaps.TryGetValue(mapId, out map)) return map;
            map = TileMap.FromDefinition(def);
            _tileMaps[mapId] = map;
            return map;
        }
    }

    private Dictionary<string, BuildingDefinition>? _buildingIndex;
    private Dictionary<string, ResourceDefinition>? _resourceIndex;
    private Dictionary<string, PopulationTierDefinition>? _tierIndex;
    private Dictionary<string, ShipDefinition>? _shipIndex;
    private Dictionary<string, UnitDefinition>? _unitIndex;
    private Dictionary<string, TraderDefinition>? _traderIndex;
    private Dictionary<string, NaturalResourceDefinition>? _naturalIndex;
    private Dictionary<string, CropDefinition>? _cropIndex;

    /// <summary>Lookup by id through an index built on first use; these run in the simulation's inner loops. On equal
    /// ids the first entry wins, <paramref name="list"/> before <paramref name="second"/>.</summary>
    private static T? Lookup<T>(ref Dictionary<string, T>? index, IReadOnlyList<T> list, Func<T, string> key, string id,
        IReadOnlyList<T>? second = null)
        where T : class
    {
        if (id is null) return null;
        return (index ??= BuildIndex(list, second, key)).TryGetValue(id, out var v) ? v : null;
    }

    private static Dictionary<string, T> BuildIndex<T>(IReadOnlyList<T> list, IReadOnlyList<T>? second, Func<T, string> key)
    {
        var index = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in list) index.TryAdd(key(item), item);
        foreach (var item in second ?? []) index.TryAdd(key(item), item);
        return index;
    }
}
