using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>The complete authoritative match state. Plain serializable data: everything here goes into
/// save games and network snapshots. Entities live in <see cref="SortedDictionary{TKey,TValue}"/> keyed by
/// id so iteration is always in ascending id order (determinism). Derived caches (tile occupancy, road
/// networks, paths) are NOT stored here; <see cref="GameSimulation"/> rebuilds them after load.</summary>
public sealed class GameState
{
    /// <summary>Simulation ticks advanced so far (not incremented while paused).</summary>
    public long Tick { get; set; }

    /// <summary>Next id handed out by <see cref="AllocateEntityId"/>. Shared by all entity kinds.</summary>
    public int NextEntityId { get; set; } = 1;

    public SimRandom Rng { get; set; } = new();

    /// <summary>DD-049: separate stream for fire and plague so their draws never shift the main <see cref="Rng"/>.
    /// Seeded by <see cref="GameSimulation"/> (also for older saves that lack it); untouched while disasters are off.</summary>
    public SimRandom DisasterRng { get; set; } = new();

    /// <summary>DD-069: separate stream for all pirate decisions (seeded by <see cref="GameSimulation"/>, also for
    /// older saves that lack it).</summary>
    public SimRandom PirateRng { get; set; } = new();

    /// <summary>DD-125: separate stream for the roaming Free Trader ships (seeded by <see cref="GameSimulation"/>, also
    /// for older saves that lack it).</summary>
    public SimRandom TraderRng { get; set; } = new();

    /// <summary>DD-069: pirate crews in id order -1, -2, ... (iterate in list order).</summary>
    public List<PirateCrewState> PirateCrews { get; set; } = [];

    /// <summary>DD-083: native tribes in id order -10, -11, ... (iterate in list order). Saves without the field load
    /// with none.</summary>
    public List<NativeTribeState> NativeTribes { get; set; } = [];

    /// <summary>Current game speed multiplier; 0 = paused. Allowed values: balance.gameSpeeds.</summary>
    public int Speed { get; set; } = 1;

    public MatchConfig Match { get; set; } = new();

    public string MapId { get; set; } = "";
    public string ContentHash { get; set; } = "";

    public SortedIdMap<PlayerState> Players { get; set; } = new();
    public SortedIdMap<SettlementState> Settlements { get; set; } = new();
    public SortedIdMap<BuildingState> Buildings { get; set; } = new();

    /// <summary>Road tiles keyed by tile index (Y * width + X).</summary>
    public SortedIdMap<RoadState> Roads { get; set; } = new();

    /// <summary>Per-tile owning settlement id (0 = unclaimed), length = map width * height.
    /// First owner keeps a tile (contested tiles are not overwritten). Serialized run-length encoded (save format 8,
    /// protocol 11); plain arrays of older saves still load.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(Save.RunLengthIntArrayConverter))]
    public int[] TerritorySettlement { get; set; } = [];

    /// <summary>Tile indices of forest tiles whose trees were cleared by construction (buildings/roads) or by
    /// clearing a planted tree. Such tiles only get a tree again by planting one (DD-011).</summary>
    public SortedSet<int> ClearedForestTiles { get; set; } = [];

    /// <summary>Planted trees, crop fields and felled natural trees keyed by tile index (DD-011). Natural forest
    /// terrain without an entry (and not in <see cref="ClearedForestTiles"/>) is a grown tree.</summary>
    public SortedIdMap<VegetationState> Vegetation { get; set; } = new();

    public SortedIdMap<ShipState> Ships { get; set; } = new();
    public SortedIdMap<TradeRouteState> TradeRoutes { get; set; } = new();
    public SortedIdMap<TransportJobState> TransportJobs { get; set; } = new();
    public SortedIdMap<CartState> Carts { get; set; } = new();

    /// <summary>Neutral traders keyed by entity id.</summary>
    public SortedIdMap<TraderState> Traders { get; set; } = new();

    /// <summary>DD-100: recent trades per good at Trading Post offers, oldest first (<see cref="Systems.MarketRules"/>).
    /// Saves without the field load with none.</summary>
    public SortedStringMap<List<MarketTradeState>> Market { get; set; } = new();

    /// <summary>DD-068: diplomatic relations keyed by canonical pair "minId:maxId".</summary>
    public SortedStringMap<DiplomaticRelationState> Diplomacy { get; set; } = new();

    /// <summary>AI controller state keyed by player id.</summary>
    public SortedIdMap<AiState> AiStates { get; set; } = new();

    public VictoryState Victory { get; set; } = new();

    /// <summary>DD-056: ore reserves of mountains keyed by their deposit marker's tile index
    /// (<see cref="World.Mountain.Key"/>). A mountain without an entry still holds its full original reserve, so
    /// saves from before format 12 start with full mountains.</summary>
    public SortedIdMap<MineReserveState> MineReserves { get; set; } = new();

    /// <summary>DD-062: player-steered market carts keyed by entity id. Saves without the field load with none.</summary>
    public SortedIdMap<MarketCartState> MarketCarts { get; set; } = new();

    /// <summary>DD-071: land units keyed by entity id. Saves without the field load with none.</summary>
    public SortedIdMap<UnitState> Units { get; set; } = new();

    /// <summary>DD-156: cannonballs in the air keyed by entity id. Saves without the field load with none.</summary>
    public SortedIdMap<CannonballState> Cannonballs { get; set; } = new();

    /// <summary>The grid changed since the logistics system last re-synchronised carts and jobs (set by
    /// <see cref="World.GridIndex"/>, cleared by the logistics system). Saved so a game saved between a grid change
    /// and the next tick (paused game, scenario setup) resynchronises after loading exactly like the original.</summary>
    public bool LogisticsResyncPending { get; set; }

    public int AllocateEntityId() => NextEntityId++;

    /// <summary>DD-069: the crew with owner id <paramref name="ownerId"/>, or null.</summary>
    public PirateCrewState? FindPirateCrew(int ownerId)
    {
        foreach (var crew in PirateCrews)
            if (crew.Id == ownerId) return crew;
        return null;
    }

    /// <summary>DD-083: the tribe with owner id <paramref name="ownerId"/>, or null.</summary>
    public NativeTribeState? FindNativeTribe(int ownerId)
    {
        foreach (var tribe in NativeTribes)
            if (tribe.Id == ownerId) return tribe;
        return null;
    }
}
