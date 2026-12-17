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
    public required IReadOnlyList<PopulationTierDefinition> Tiers { get; init; }
    public required IReadOnlyList<BuildingDefinition> Buildings { get; init; }
    public required IReadOnlyList<ShipDefinition> Ships { get; init; }
    public required IReadOnlyList<TraderDefinition> Traders { get; init; }
    public required IReadOnlyList<AiDifficultyDefinition> AiDifficulties { get; init; }
    public required IReadOnlyList<StartingConditionsDefinition> StartingConditions { get; init; }
    public required IReadOnlyList<VictoryConditionDefinition> VictoryConditions { get; init; }
    public required BalanceDefinition Balance { get; init; }
    public required IReadOnlyList<MapDefinition> Maps { get; init; }

    /// <summary>SHA-256 (hex) over all content files; saves and lobbies compare it.</summary>
    public required string ContentHash { get; init; }

    /// <summary>Non-currency resources (stored in inventories), in display order.</summary>
    public IReadOnlyList<ResourceDefinition> Goods => _goods ??= Resources.Where(r => !r.IsCurrency).OrderBy(r => r.Order).ToList();
    private IReadOnlyList<ResourceDefinition>? _goods;

    public ResourceDefinition? FindResource(string id) => Resources.FirstOrDefault(r => r.Id == id);
    public BuildingDefinition? FindBuilding(string id) => Lookup(ref _buildingIndex, Buildings, b => b.Id, id);
    public PopulationTierDefinition? FindTier(string id) => Tiers.FirstOrDefault(t => t.Id == id);
    public ShipDefinition? FindShip(string id) => Ships.FirstOrDefault(s => s.Id == id);
    public TraderDefinition? FindTrader(string id) => Traders.FirstOrDefault(t => t.Id == id);
    public AiDifficultyDefinition? FindAiDifficulty(string id) => AiDifficulties.FirstOrDefault(a => a.Id == id);
    public StartingConditionsDefinition? FindStartingConditions(string id) => StartingConditions.FirstOrDefault(s => s.Id == id);
    public VictoryConditionDefinition? FindVictoryCondition(string id) => VictoryConditions.FirstOrDefault(v => v.Id == id);
    public NaturalResourceDefinition? FindNaturalResource(string id) => NaturalResources.FirstOrDefault(n => n.Id == id);
    public CropDefinition? FindCrop(string id) => Crops.FirstOrDefault(c => c.Id == id);
    public FertilityDefinition? FindFertility(string id) => Fertilities.FirstOrDefault(f => f.Id == id);
    /// <summary>Map by id: embedded maps first, then procedurally generated ones (<see cref="ProceduralMaps"/>,
    /// e.g. "proc_perf_10" or <see cref="ProceduralMaps.IslesMapId"/>), generated once and cached.</summary>
    public MapDefinition? FindMap(string id)
    {
        var map = Maps.FirstOrDefault(m => m.Id == id);
        if (map is not null || !ProceduralMaps.IsProcedural(id)) return map;
        lock (_tileMapLock)
        {
            if (_proceduralMaps.TryGetValue(id, out map)) return map;
            map = ProceduralMaps.TryCreate(id);
            // Generated archipelagos are checked against this content once; an invalid one counts as unknown.
            if (map is not null && id.StartsWith(ProceduralMaps.IslesPrefix, StringComparison.Ordinal)
                && ContentValidator.ValidateMapDefinition(this, map).Count > 0) map = null;
            if (map is not null) _proceduralMaps[id] = map;
            return map;
        }
    }

    private readonly Dictionary<string, MapDefinition> _proceduralMaps = new(StringComparer.Ordinal);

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
            if (_tileMaps.TryGetValue(mapId, out var map)) return map;
            var def = FindMap(mapId) ?? throw new KeyNotFoundException($"Unknown map '{mapId}'.");
            map = TileMap.FromDefinition(def);
            _tileMaps[mapId] = map;
            return map;
        }
    }

    private Dictionary<string, BuildingDefinition>? _buildingIndex;

    private static T? Lookup<T>(ref Dictionary<string, T>? index, IReadOnlyList<T> list, Func<T, string> key, string id)
        where T : class
    {
        index ??= list.ToDictionary(key, StringComparer.Ordinal);
        return index.TryGetValue(id, out var v) ? v : null;
    }
}
