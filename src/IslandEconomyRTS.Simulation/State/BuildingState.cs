using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

public enum ConstructionState
{
    UnderConstruction,
    Completed,
}

public enum ProductionStatus
{
    Idle,
    Producing,
    MissingInput,
    OutputFull,
    NoRoad,
    MissingFertility,
    MissingResource,
    Disabled,
    UnderConstruction,
    /// <summary>DD-049: the building is on fire and produces nothing.</summary>
    Burning,
    /// <summary>DD-049: burned down; only demolishing (free) is possible.</summary>
    Ruin,
    /// <summary>DD-056: the mine's mountain has no ore left (upgrade it or mine elsewhere).</summary>
    Depleted,
    /// <summary>DD-069/DD-083: a pirate or native building the faction's huts cannot staff.</summary>
    NoWorkers,
}

public sealed class BuildingState
{
    public int Id { get; set; }
    public string DefId { get; set; } = "";
    public int OwnerId { get; set; }
    public int SettlementId { get; set; }
    /// <summary>Min-corner tile of the (rotated) footprint.</summary>
    public TilePos Origin { get; set; }
    /// <summary>0–3 in 90° steps.</summary>
    public int Rotation { get; set; }

    public ConstructionState Construction { get; set; } = ConstructionState.Completed;
    public int ConstructionTicksRemaining { get; set; }
    public long PlacedTick { get; set; }

    public bool Enabled { get; set; } = true;
    public bool IsRoadConnected { get; set; }
    public ProductionStatus Status { get; set; } = ProductionStatus.Idle;
    public int ProductionTicks { get; set; }
    /// <summary>0..1 multiplier (e.g. partial natural resource coverage).</summary>
    public double Efficiency { get; set; } = 1.0;

    /// <summary>DD-055: carts do not collect this building's output (processor carriers still fetch it).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PickupBlocked { get; set; }
    /// <summary>DD-055: rolling utilization 0..1 (share of producing time, time constant about five cycles),
    /// updated once per second by the production system.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Utilization { get; set; }
    /// <summary>DD-055: producing ticks in the current second (folded into <see cref="Utilization"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int UtilizationTicks { get; set; }

    public SortedStringMap<int> InputStorage { get; set; } = new();
    public SortedStringMap<int> OutputStorage { get; set; } = new();
    /// <summary>Input amounts already on the way (reserved by transport jobs).</summary>
    public SortedStringMap<int> IncomingReserved { get; set; } = new();
    /// <summary>Output amounts already claimed by transport jobs.</summary>
    public SortedStringMap<int> OutgoingReserved { get; set; } = new();

    /// <summary>Reserved quarry slot. Returning masons can finish even after losing the quarry.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int QuarryId { get; set; }
    /// <summary>From the first tile outside the workshop to the quarry entrance.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<TilePos>? QuarryPath { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TilePos? QuarryTarget { get; set; }
    /// <summary>Oldest dispatch gets first choice when several workshops compete for a slot.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastQuarryDispatchTick { get; set; }

    /// <summary>DD-011 forester/farmer: from the first tile outside the building to the tree or field tile.
    /// Null = worker at home. Phases follow <see cref="Systems.HarvestRules"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<TilePos>? HarvestPath { get; set; }
    /// <summary>True while a forester's current <see cref="HarvestPath"/> trip is planting a tree instead of felling.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HarvestPlanting { get; set; }
    /// <summary>DD-080: when enabled on a forester, automatically plants trees for free on empty tiles in range
    /// when no grown tree is ready to fell (default off).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoPlant { get; set; }

    /// <summary>DD-009 carrier: producer or warehouse the carrier walks to (0 after a cancelled trip).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CarrierSourceId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CarrierResource { get; set; }
    /// <summary>Planned amount on the way out (matches the reservations), carried amount on the way back.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CarrierAmount { get; set; }
    /// <summary>From the first tile outside the processor to the tile next to the source. Null = carrier at home.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<TilePos>? CarrierPath { get; set; }
    /// <summary>Progress ticks of the current leg (0..path length × step ticks).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CarrierTicks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CarrierReturning { get; set; }

    /// <summary>DD-049: ticks since the building caught fire (0 = not burning).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FireTicks { get; set; }
    /// <summary>DD-049: burned down. The ruin keeps its footprint and territory until it is demolished.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsRuin { get; set; }
    /// <summary>DD-049 fire station: burning building the fire cart drives to (0 = none, e.g. returning after the fire
    /// went out).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FireCartTargetId { get; set; }
    /// <summary>DD-049 fire station: road path of the current leg. Null = cart at home.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<TilePos>? FireCartPath { get; set; }
    /// <summary>DD-049 fire station: progress ticks of the current leg.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FireCartTicks { get; set; }
    /// <summary>DD-129 fire station: ticks the cart has worked at the burning target (0 = not there yet).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FireCartWorkTicks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FireCartReturning { get; set; }

    /// <summary>DD-069: hit points lost to ship fire (health = defense maxHealth − Damage; 0 = undamaged). Stored as
    /// damage so new and older buildings start at full health and a stage change keeps the loss.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Damage { get; set; }
    /// <summary>DD-069: remaining ticks before a defensive building can fire again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackCooldownTicks { get; set; }
    /// <summary>DD-069: hit points the running repair restores in total (paid on start).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RepairHealth { get; set; }
    /// <summary>DD-069: duration of the running repair.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RepairTotalTicks { get; set; }
    /// <summary>DD-069: ticks the running repair still takes (0 = no repair).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RepairTicksRemaining { get; set; }

    /// <summary>DD-071 castle: training orders, worked off in order (null = none).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<UnitTrainingOrder>? Training { get; set; }
    /// <summary>DD-071 gate: closed for everyone, its owner included (default open).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool GateClosed { get; set; }
    /// <summary>DD-073 Trading Post: capture progress 0..100 of <see cref="CaptureOwnerId"/> (0 = none).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CaptureProgress { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CaptureOwnerId { get; set; }

    /// <summary>Set only for residences.</summary>
    public ResidenceState? Residence { get; set; }

    /// <summary>Set only for shipyards.</summary>
    public ShipyardState? Shipyard { get; set; }
}

/// <summary>Aggregated population of one residence (GDD §28.9).</summary>
public sealed class ResidenceState
{
    public string TierId { get; set; } = "";
    public int Residents { get; set; }
    public int MaxResidents { get; set; }
    /// <summary>0–100.</summary>
    public int Happiness { get; set; }
    /// <summary>Need target → satisfaction 0..1 (last population interval).</summary>
    public SortedStringMap<double> NeedSatisfaction { get; set; } = new();
    /// <summary>Fractional consumption carried between intervals per good.</summary>
    public SortedStringMap<double> ConsumptionRemainder { get; set; } = new();
    public bool AutoUpgrade { get; set; }
    /// <summary>Ticks the residence has had unmet growth needs (decline after tier tolerance).</summary>
    public int UnmetNeedsTicks { get; set; }
    /// <summary>DD-047: ticks an entry requirement of the current tier has been unmet (downgrade after the tier's
    /// downgradeToleranceSeconds). Reset when all entry requirements are met again.</summary>
    public int UnmetEntryTicks { get; set; }
    public bool UpgradeEligible { get; set; }
    /// <summary>DD-049: ticks since the plague broke out in this residence (0 = healthy).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PlagueTicks { get; set; }
    /// <summary>DD-050: ticks of plague immunity left after the plague ended (0 = can be infected).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PlagueImmuneTicks { get; set; }
    /// <summary>DD-059: ticks happiness has stayed below balance.emigrationHappinessThreshold (0 = content).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int UnhappyTicks { get; set; }
    /// <summary>DD-059: ticks the residence has been empty (decays to a ruin after balance.residenceDecaySeconds).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int EmptyTicks { get; set; }
}

public sealed class ShipyardState
{
    public List<ShipBuildOrder> Queue { get; set; } = [];
}

/// <summary>DD-060. Append new values at the end.</summary>
public enum ShipyardOrderKind
{
    Build = 0,
    Repair = 1,
}

public sealed class ShipBuildOrder
{
    public int OrderId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ShipyardOrderKind Kind { get; set; }
    /// <summary>Ship being repaired (Repair orders only).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ShipId { get; set; }
    public string ShipDefId { get; set; } = "";
    public int TicksRemaining { get; set; }
    public int TotalTicks { get; set; }
    /// <summary>Coins actually paid (for cancel refunds).</summary>
    public int PaidCoins { get; set; }
    public List<ResourceAmountState> PaidGoods { get; set; } = [];
}

/// <summary>DD-071: one training order of a castle. The cost of all its units was paid when it was queued; a cancel
/// refunds the units not yet trained.</summary>
public sealed class UnitTrainingOrder
{
    public string UnitDefId { get; set; } = "";
    /// <summary>Units still to train (the current one included).</summary>
    public int Remaining { get; set; }
    /// <summary>Ticks until the current unit is ready (0 = ready, waiting for free ground next to the castle).</summary>
    public int TicksRemaining { get; set; }
    public int TicksPerUnit { get; set; }
    public int CoinsPerUnit { get; set; }
    public List<ResourceAmountState> GoodsPerUnit { get; set; } = [];
}

public sealed class ResourceAmountState
{
    public string Resource { get; set; } = "";
    public int Amount { get; set; }
}

/// <summary>Kind of a road tile (DD-015, DD-016, DD-058). All kinds count as road in every network; they differ in
/// terrain rule, cost, unlock and speed. Append new values at the end.</summary>
public enum RoadKind : byte
{
    /// <summary>Normal road: buildable land except beach (balance.roadCost).</summary>
    Road = 0,
    /// <summary>Kai (quay): walkway on beach tiles only (balance.quayCost).</summary>
    Quay = 1,
    /// <summary>Wooden bridge: river tiles only (balance.bridgeCost, DD-016).</summary>
    Bridge = 2,
    /// <summary>DD-058: paved road on normal land (balance.pavedRoad).</summary>
    Paved = 3,
    /// <summary>DD-058: plazas on normal land (balance.plaza1..plaza3); same rules, different pattern.</summary>
    Plaza1 = 4,
    Plaza2 = 5,
    Plaza3 = 6,
    /// <summary>DD-093: stone bridge of a paved road (balance.stoneBridgeCost), as fast as the paved road.</summary>
    PavedBridge = 7,
    /// <summary>DD-093: stone bridge of the plazas (balance.stoneBridgeCost), as fast as a plaza.</summary>
    PlazaBridge = 8,
}

public sealed class RoadState
{
    public TilePos Tile { get; set; }
    public int OwnerId { get; set; }
    public int SettlementId { get; set; }
    public RoadKind Kind { get; set; }
}
