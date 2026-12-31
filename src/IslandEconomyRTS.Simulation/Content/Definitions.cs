using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Content;

// Content definitions (GDD §28.8). All loaded from embedded JSON (Content/Data/*.json), camelCase.
// Times are in seconds, rates per minute; convert with SimTime in one place.

public sealed record ResourceAmount
{
    public required string Resource { get; init; }
    public required int Amount { get; init; }
}

/// <summary>Coins plus goods. Goods are applied in list order (deterministic).</summary>
public sealed record CostDefinition
{
    public int Coins { get; init; }
    public IReadOnlyList<ResourceAmount> Goods { get; init; } = [];

    public static readonly CostDefinition Free = new();
}

public enum ResourceCategory
{
    Currency,
    Raw,
    Intermediate,
    Consumer,
    Construction,
}

public sealed record ResourceDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required ResourceCategory Category { get; init; }
    /// <summary>Display order in UI lists.</summary>
    public required int Order { get; init; }
    public required string IconId { get; init; }
    /// <summary>Coins are global per player, not stored in island inventories.</summary>
    public bool IsCurrency { get; init; }
    /// <summary>DD-083: false for internal goods (native bast) that no trader, trade menu, ship or cart may move
    /// between owners.</summary>
    public bool Tradable { get; init; } = true;
}

public sealed record FertilityDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
}

/// <summary>A natural resource derived from terrain around a building (e.g. forest tiles, fish in water).</summary>
public sealed record NaturalResourceDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<TerrainType> Terrains { get; init; }
}

/// <summary>A crop that is planted as fields (DD-011). Fields need the crop's fertility on the island; crop farms
/// harvest ripe fields of their crop.</summary>
public sealed record CropDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Island fertility required to plant the field.</summary>
    public required string Fertility { get; init; }
    /// <summary>Good a harvested field yields.</summary>
    public required string Resource { get; init; }
    /// <summary>Time from planting/harvest until the field is ripe.</summary>
    public required double GrowthSeconds { get; init; }
    public required CostDefinition PlantCost { get; init; }
}

public enum HarvestTarget
{
    Tree,
    Field,
}

/// <summary>DD-011: the building's worker walks to a grown tree / ripe field within <see cref="Radius"/>,
/// works for <see cref="WorkSeconds"/> and carries the recipe output back.</summary>
public sealed record HarvestDefinition
{
    public required HarvestTarget Target { get; init; }
    /// <summary>Field crop id (crops.json); only for <see cref="HarvestTarget.Field"/>.</summary>
    public string? Crop { get; init; }
    /// <summary>Euclidean radius in tiles around the footprint.</summary>
    public required int Radius { get; init; }
    public required double WorkSeconds { get; init; }
}

public enum NeedKind
{
    Good,
    Service,
}

public sealed record NeedDefinition
{
    /// <summary>Separator of the alternatives in the key of an either-or need.</summary>
    public const char AlternativeSeparator = '|';

    private readonly string? _target;

    public required NeedKind Kind { get; init; }
    /// <summary>Resource id for <see cref="NeedKind.Good"/>, service id for <see cref="NeedKind.Service"/>. For an
    /// either-or need (<see cref="Targets"/>) it is the alternatives joined with '|' (e.g. "spices|tobacco_products"),
    /// which is also its key in <c>ResidenceState.NeedSatisfaction</c>.</summary>
    public string Target
    {
        get => _target ?? string.Join(AlternativeSeparator, Targets);
        init => _target = value;
    }
    /// <summary>DD-040 either-or good need: met if any of these goods is supplied; consumption takes from the
    /// alternatives in list order. Empty for a single-target need (then <see cref="Target"/> is set in JSON).</summary>
    public IReadOnlyList<string> Targets { get; init; } = [];
    public bool IsEitherOr => Targets.Count > 0;
    /// <summary>True if <see cref="Target"/> was given explicitly in the content (validation only).</summary>
    public bool HasExplicitTarget => _target is not null;
    /// <summary>Goods only: consumption per resident per minute.</summary>
    public double ConsumptionPerResidentPerMinute { get; init; }
    /// <summary>Happiness points (0–100 scale) contributed when fulfilled.</summary>
    public required int HappinessWeight { get; init; }
    public required bool RequiredForGrowth { get; init; }
    public required bool RequiredForUpgrade { get; init; }
}

public sealed record PopulationTierDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Order { get; init; }
    /// <summary>Points one resident of this tier adds to the player's score.</summary>
    public int ScorePerResident { get; init; } = 1;
    public required string ResidenceBuildingId { get; init; }
    public required int MaxResidentsPerResidence { get; init; }
    public required int InitialResidents { get; init; }
    public required double TaxPerResidentPerMinute { get; init; }
    public required IReadOnlyList<NeedDefinition> Needs { get; init; }
    public required int BaseHappiness { get; init; }
    public required int MinHappinessForGrowth { get; init; }
    public required int GrowthPerInterval { get; init; }
    public required int DeclinePerInterval { get; init; }
    /// <summary>Unmet growth needs are tolerated this long before residents leave.</summary>
    public required double DeclineToleranceSeconds { get; init; }
    /// <summary>DD-047: an entry requirement (a requiredForUpgrade need of the tier that upgrades into this one)
    /// may stay unmet this long before the residence downgrades one tier. Ignored for tiers nothing upgrades into.</summary>
    public double DowngradeToleranceSeconds { get; init; }
    public string? UpgradeToTierId { get; init; }
    public UpgradeRequirementDefinition? Upgrade { get; init; }
    /// <summary>DD-069: "pirates" = a faction tier (pirate huts): listed in <see cref="ContentDatabase.FactionTiers"/>,
    /// not in the player tiers, never upgrades.</summary>
    public string? FactionOnly { get; init; }
}

public sealed record UpgradeRequirementDefinition
{
    public required int MinResidents { get; init; }
    public required int MinHappiness { get; init; }
    public required CostDefinition Cost { get; init; }
}

public enum BuildingCategory
{
    Infrastructure,
    Residence,
    Production,
    Public,
    Storage,
    Maritime,
    /// <summary>DD-071: castles, walls, gates and palisades.</summary>
    Military,
}

public sealed record FootprintDefinition
{
    public required int Width { get; init; }
    public required int Height { get; init; }
}

public sealed record RecipeDefinition
{
    public IReadOnlyList<ResourceAmount> Inputs { get; init; } = [];
    public required IReadOnlyList<ResourceAmount> Outputs { get; init; }
    public required double CycleSeconds { get; init; }
}

public sealed record MiningRequirement
{
    /// <summary>Ore the mine needs under its tile (surveyed mountain with this deposit).</summary>
    public required DepositKind Deposit { get; init; }
    /// <summary>One-way walking time within the recipe cycle.</summary>
    public required double WalkSeconds { get; init; }
    /// <summary>DD-056: every cycle takes its output from the mountain's ore reserve; at 0 the mine is depleted.</summary>
    public bool Finite { get; init; }
    /// <summary>DD-056: share of the mountain's original reserve added once per mountain when a mine is upgraded
    /// into this building.</summary>
    public double ReserveBonus { get; init; }
    /// <summary>DD-056: an upgrade into this building needs the mountain's reserve to be exhausted.</summary>
    public bool RequiresDepleted { get; init; }
    /// <summary>DD-056: mines of this deposit kind one mountain holds at most (all players). 0 = no limit.</summary>
    public int MaxPerMountain { get; init; }
}

public sealed record NaturalResourceRequirement
{
    public required string Resource { get; init; }
    /// <summary>Euclidean radius in tiles around the footprint.</summary>
    public required int Radius { get; init; }
    /// <summary>Minimum matching tiles for full efficiency; fewer reduce efficiency, zero blocks.</summary>
    public required int MinTiles { get; init; }
}

public sealed record UnlockRequirement
{
    public required string TierId { get; init; }
    /// <summary>Residents of that tier (or higher) the settlement needs.</summary>
    public required int MinResidents { get; init; }
}

/// <summary>DD-069: hit points and optional guns of a building that can be attacked by ships (towers, pirate
/// trading posts). Range and damage 0 = the building has hit points but does not fire.</summary>
public sealed record DefenseDefinition
{
    public required int MaxHealth { get; init; }
    /// <summary>Firing range in tiles, measured from the footprint edge to the ship.</summary>
    public double Range { get; init; }
    /// <summary>Damage per shot.</summary>
    public int Damage { get; init; }
    public double CooldownSeconds { get; init; } = 3.0;
    /// <summary>Cost of repairing from 0 to full health; a repair pays the missing-health share (rounded up).
    /// Null = the building's build cost.</summary>
    public CostDefinition? RepairCost { get; init; }
    /// <summary>Time of a full repair; a repair takes the missing-health share. 0 = the building's build time.</summary>
    public double RepairSeconds { get; init; }

    public bool CanFire => Range > 0 && Damage > 0;
}

public sealed record BuildingDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public required BuildingCategory Category { get; init; }
    public required FootprintDefinition Footprint { get; init; }
    public required CostDefinition BuildCost { get; init; }
    public required double BuildTimeSeconds { get; init; }
    public required double UpkeepPerMinute { get; init; }
    /// <summary>DD-055: upkeep while disabled (Anno "Ruhekosten"; shipyards also while their queue is empty).
    /// Null = <see cref="UpkeepPerMinute"/> × balance.disabledUpkeepFraction.</summary>
    public double? IdleUpkeepPerMinute { get; init; }
    public int InputCapacity { get; init; }
    public int OutputCapacity { get; init; }
    public RecipeDefinition? Recipe { get; init; }
    public string? RequiredFertility { get; init; }
    public MiningRequirement? Mining { get; init; }
    /// <summary>Concurrent visiting stonemasons accepted by a quarry.</summary>
    public int QuarrySlots { get; init; }
    /// <summary>Maximum walk from a workshop to the entrance of a quarry, in tiles.</summary>
    public int QuarryRange { get; init; }
    public bool IsMountainSite => Mining is not null || QuarrySlots > 0;
    /// <summary>DD-009: square catchment (Chebyshev distance to the footprint) in which the building's carrier
    /// fetches its recipe inputs on foot. 0 = inputs are delivered by carts.</summary>
    public int FetchRadius { get; init; }
    public NaturalResourceRequirement? NaturalResource { get; init; }
    /// <summary>DD-011 walking harvest of trees or fields (replaces <see cref="NaturalResource"/>).</summary>
    public HarvestDefinition? Harvest { get; init; }
    public required bool RequiresRoad { get; init; }
    /// <summary>Footprint must touch water (at least one footprint tile orthogonally adjacent to water).</summary>
    public bool RequiresCoast { get; init; }
    /// <summary>DD-158: may also stand on beach tiles, which DD-015 otherwise keeps for coastal buildings (walls, gates, towers).
    /// Unlike <see cref="RequiresCoast"/> it needs no water.</summary>
    public bool BeachAllowed { get; init; }
    /// <summary>DD-038: at least one tile orthogonally next to the footprint is normal land (grass or forest, no beach)
    /// of the same island on which a normal road can be built (free, or already the player's road).</summary>
    public bool RequiresLandAccess { get; init; }
    /// <summary>DD-057: at least one tile orthogonally next to the footprint is a river tile (water mill).</summary>
    public bool RequiresRiver { get; init; }
    /// <summary>False for buildings only created by other means (Trading Post via FoundSettlement, upgrades).</summary>
    public bool Placeable { get; init; } = true;
    /// <summary>DD-056: building an own completed one can be upgraded into in place (instant; the target's build cost
    /// and unlock apply; id, storage and settings are kept).</summary>
    public string? UpgradesTo { get; init; }
    /// <summary>Settlement core (Trading Post): created by FoundSettlementCommand.</summary>
    public bool IsSettlementCore { get; init; }
    /// <summary>Warehouse: road networks containing it count as connected; carts start here.</summary>
    public bool IsWarehouse { get; init; }
    /// <summary>DD-074: land units of the owner and its allies may walk through the gate, DD-161: so do carts and workers of the owner,
    /// and roads may run through it. The passage is the middle column (<see cref="World.Footprint.IsPassage"/>).</summary>
    public bool Gate { get; init; }
    /// <summary>DD-159: the ruin of this wall piece is a breach that land units of every player walk through. All other ruins
    /// keep blocking their footprint.</summary>
    public bool RuinPassable { get; init; }
    /// <summary>DD-071: castle that trains land units (<see cref="UnitsPerOrder"/>, <see cref="TrainSecondsPerUnit"/>).</summary>
    public bool TrainsUnits { get; init; }
    /// <summary>DD-071: most units one training order of this castle may hold.</summary>
    public int UnitsPerOrder { get; init; }
    public double TrainSecondsPerUnit { get; init; }
    /// <summary>DD-071: own land units can enter it to heal (doctor, castles).</summary>
    public bool Heals { get; init; }
    public int CartCount { get; init; }
    public int TerritoryRadius { get; init; }
    /// <summary>DD-106: footprint tiles that must lie in the player's own territory; the others may be unclaimed, never
    /// foreign (Marketplace). 0 = the whole footprint.</summary>
    public int MinTerritoryTiles { get; init; }
    /// <summary>Service provided (e.g. "marketplace"), referenced by tier needs.</summary>
    public string? ServiceId { get; init; }
    /// <summary>DD-063: further services provided in the same radius (the cathedral also serves as a chapel).</summary>
    public IReadOnlyList<string> ExtraServiceIds { get; init; } = [];
    public int ServiceRadius { get; init; }
    public UnlockRequirement? Unlock { get; init; }
    /// <summary>DD-063: buildable only after the player reached balance.monumentUnlock.</summary>
    public bool RequiresMonumentUnlock { get; init; }
    /// <summary>DD-063: completed or unfinished buildings of this kind a player may own (ruins excluded); 0 = no limit.</summary>
    public int MaxPerPlayer { get; init; }
    /// <summary>DD-077: completed or unfinished buildings of this kind a player may own (ruins excluded) are limited to
    /// <see cref="State.PlayerState.TriumphalArchCredits"/> (triumphal arch).</summary>
    public bool RequiresTriumphCredit { get; init; }
    /// <summary>DD-077: score points per completed building in the "Siege" component.</summary>
    public int SiegePoints { get; init; }
    /// <summary>DD-063: temporary tax tolerance granted to the owner on completion.</summary>
    public TaxToleranceDefinition? TaxTolerance { get; init; }
    public string? ResidenceTierId { get; init; }
    public int StorageCapacityBonus { get; init; }
    public IReadOnlyList<string> BuildableShips { get; init; } = [];
    /// <summary>DD-060: build (and repair) time multiplier per ship id at this shipyard; missing = 1.</summary>
    public IReadOnlyDictionary<string, double> ShipBuildTimeFactors { get; init; } = new Dictionary<string, double>();
    /// <summary>DD-060: each completed own building of this kind raises the owner's fleet limit by this much
    /// (harbour office), up to balance.fleetLimitMax.</summary>
    public int FleetLimitBonus { get; init; }
    public int MaxPerSettlement { get; init; }
    /// <summary>DD-032: fixed worker count of a completed building. Only adds to the displayed total population;
    /// production, unlocks, taxes and victory ignore it. Residences have none.</summary>
    public int Workers { get; init; }
    /// <summary>DD-069: hit points and guns; null = the building cannot be attacked by ships.</summary>
    public DefenseDefinition? Defense { get; init; }
    /// <summary>DD-069: "pirates" = only pirate crews own it (players and AI never place it).</summary>
    public string? FactionOnly { get; init; }
    public required string VisualId { get; init; }

    public bool IsResidence => ResidenceTierId is not null;

    public bool ProvidesService(string serviceId) =>
        ServiceId is not null && (ServiceId == serviceId || ExtraServiceIds.Contains(serviceId));
}

public sealed record ShipDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>DD-156: hull of the model in tiles (docs/art-direction/ships.md); cannonballs hit this shape.</summary>
    public double HullLength { get; init; } = 2.0;
    public double HullBeam { get; init; } = 0.8;
    public required double MaxSpeed { get; init; }
    public required double Acceleration { get; init; }
    public required double TurnRateDegreesPerSecond { get; init; }
    public required int CargoSlots { get; init; }
    public required int SlotCapacity { get; init; }
    public required int MaxHealth { get; init; }
    public required double UpkeepPerMinute { get; init; }
    public required CostDefinition BuildCost { get; init; }
    /// <summary>DD-060: cost of repairing from 0 to full health; a repair pays the missing-health share
    /// (rounded up). Null = <see cref="BuildCost"/>.</summary>
    public CostDefinition? RepairCost { get; init; }
    public required double BuildTimeSeconds { get; init; }
    /// <summary>Player shipyard that builds it; null only for <see cref="FactionOnly"/> ships.</summary>
    public string? ShipyardBuildingId { get; init; }
    /// <summary>DD-069: "pirates" = only pirate crews own and build it (no player shipyard lists it).</summary>
    public string? FactionOnly { get; init; }
    /// <summary>Max distance in tiles to a warehouse/trader dock for loading and unloading.</summary>
    public required double DockingRange { get; init; }
    public required double LoadUnitsPerSecond { get; init; }
    public required string VisualId { get; init; }
    /// <summary>DD-065: maximum cannons that can be mounted from cargo.</summary>
    public int MaxCannons { get; init; }
    /// <summary>DD-065: naval combat range in tiles.</summary>
    public double AttackRange { get; init; } = 8.0;
    /// <summary>DD-065: damage per mounted cannon per broadside.</summary>
    public int DamagePerCannon { get; init; } = 4;
    /// <summary>DD-065: seconds between broadsides.</summary>
    public double AttackCooldownSeconds { get; init; } = 3.0;
    /// <summary>DD-155: tiles at which the ship goes after hostile ships on its own (0 = never, as for all but warships).</summary>
    public double Sight { get; init; }
    /// <summary>DD-155: tiles an idle Defensive ship sails at most from its post to chase.</summary>
    public double IdleChaseDistance { get; init; }
    /// <summary>DD-072: transport slots for land units (0 = carries no units; cavalry and cannoneers take 2).</summary>
    public int UnitCapacity { get; init; }
    /// <summary>DD-072: population needed before a shipyard may build it (null = always).</summary>
    public UnlockRequirement? Unlock { get; init; }
}

/// <summary>DD-071: formation rank of a land unit (melee in front, ranged behind).</summary>
public enum UnitRole
{
    Melee,
    Ranged,
}

/// <summary>DD-071: a land unit type (units.json).</summary>
public sealed record UnitDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required UnitRole Role { get; init; }
    public required int MaxHealth { get; init; }
    /// <summary>Base damage per attack (multiplied by the target multiplier).</summary>
    public required int Damage { get; init; }
    public required double CooldownSeconds { get; init; }
    /// <summary>Attack range in tiles, from the attacker's centre to the target's edge.</summary>
    public required double Range { get; init; }
    /// <summary>Walking speed in tiles per second (times the tile speed factor).</summary>
    public required double Speed { get; init; }
    /// <summary>DD-074: navigation and separation radius in tiles.</summary>
    public required double Radius { get; init; }
    /// <summary>Automatic target acquisition range in tiles.</summary>
    public required double Sight { get; init; }
    /// <summary>Training cost (weapons from the island inventory, coins from the treasury).</summary>
    public required CostDefinition Cost { get; init; }
    public required double UpkeepPerMinute { get; init; }
    public UnlockRequirement? Unlock { get; init; }
    /// <summary>DD-072: troop places taken on a ship.</summary>
    public required int TransportSlots { get; init; }
    /// <summary>Damage multiplier against units without an entry in <see cref="VsUnitType"/>.</summary>
    public double VsUnits { get; init; } = 1.0;
    /// <summary>Damage multiplier per target unit type id (overrides <see cref="VsUnits"/>).</summary>
    public IReadOnlyDictionary<string, double> VsUnitType { get; init; } = new Dictionary<string, double>();
    /// <summary>Damage multiplier against attackable buildings.</summary>
    public double VsBuilding { get; init; } = 1.0;
    /// <summary>Damage multiplier against ships (only when <see cref="CanAttackShips"/>).</summary>
    public double VsShip { get; init; } = 1.0;
    public bool CanAttackShips { get; init; }
    /// <summary>DD-156: fires cannonballs that do their damage where they land; other units hit at once.</summary>
    public bool FiresCannonballs { get; init; }
    /// <summary>DD-083: "natives" = a faction unit (units.json factionUnits); castles never train it.</summary>
    public string? FactionOnly { get; init; }
    public required string VisualId { get; init; }

    public double MultiplierAgainstUnit(string unitDefId) => VsUnitType.TryGetValue(unitDefId, out var m) ? m : VsUnits;
}

/// <summary>DD-156: cannonballs of units, ships and towers.</summary>
public sealed record CannonballDefinition
{
    /// <summary>Flight speed in tiles per second.</summary>
    public double Speed { get; init; } = 10;
    public double MinFlightSeconds { get; init; } = 0.25;
    /// <summary>Hostile units and ships whose edge is within this distance (tiles) of the impact are hit.</summary>
    public double SplashRadius { get; init; } = 0.5;
    /// <summary>Full damage up to this distance, then falling evenly to <see cref="EdgeDamageFraction"/> at the splash radius.</summary>
    public double FullDamageRadius { get; init; } = 0.1;
    public double EdgeDamageFraction { get; init; } = 0.15;
    /// <summary>The outer balls of a broadside land this far (tiles) to the sides of the target point.</summary>
    public double BroadsideSpread { get; init; } = 0.35;
    /// <summary>A broadside has one ball per two cannons, at most this many. They share its damage.</summary>
    public int MaxBroadsideBalls { get; init; } = 4;
}

/// <summary>DD-071/DD-074: units.json, shared land unit tuning plus the unit types.</summary>
public sealed record MilitaryDefinition
{
    /// <summary>Land units a player may own at most (training and embarked units included).</summary>
    public int MaxUnitsPerPlayer { get; init; } = 99;
    /// <summary>Distance between formation slots in tiles.</summary>
    public double FormationSpacing { get; init; } = 0.9;
    public double TurnRateDegreesPerSecond { get; init; } = 540;
    /// <summary>Training orders one castle may queue.</summary>
    public int TrainingQueueMax { get; init; } = 5;
    /// <summary>Share of the maximum hit points healed per second inside a doctor or castle, in percent.</summary>
    public double HealPercentPerSecond { get; init; } = 4;
    /// <summary>Units one healing building holds at once.</summary>
    public int HealCapacityPerBuilding { get; init; } = 8;
    /// <summary>A healing unit enters when it stands within this distance (tiles) of the building's footprint.</summary>
    public double HealEnterDistance { get; init; } = 2.5;
    /// <summary>Share of the weapons (rounded down) a dismissed unit returns to the island in own territory.</summary>
    public double DismissWeaponRefundFraction { get; init; } = 0.5;
    /// <summary>DD-076: building whose upkeep rises when a player owns more than <see cref="TowerUpkeepFreeCount"/>.</summary>
    public string TowerBuildingId { get; init; } = "watchtower";
    public int TowerUpkeepFreeCount { get; init; } = 8;
    /// <summary>DD-076: upkeep surcharge on all towers per tower above <see cref="TowerUpkeepFreeCount"/>.</summary>
    public double TowerUpkeepStepFraction { get; init; } = 0.1;
    /// <summary>DD-154: a defensive unit chases an automatic target at most this far (tiles) from its post, then returns.</summary>
    public double IdleChaseDistance { get; init; } = 8;
    /// <summary>Share of a ship broadside's damage that hits a land unit.</summary>
    public double ShipVsUnitMultiplier { get; init; } = 0.5;
    public CannonballDefinition Cannonball { get; init; } = new();
    /// <summary>DD-073 capture: attacking units within this distance (tiles) of a Trading Post's footprint count.</summary>
    public double CaptureRadius { get; init; } = 4;
    /// <summary>Capture points per second for the first unit, each further unit adds <see cref="CaptureRatePerExtraUnit"/>,
    /// capped at <see cref="CaptureMaxRate"/> (progress runs 0..100).</summary>
    public double CaptureBaseRate { get; init; } = 1.0;
    public double CaptureRatePerExtraUnit { get; init; } = 0.5;
    public double CaptureMaxRate { get; init; } = 4;
    /// <summary>Defending (owner or allied) units within this distance of the footprint block the capture.</summary>
    public double CaptureDefenderRadius { get; init; } = 6;
    /// <summary>An intact defending tower or castle within this distance of the footprint blocks the capture.</summary>
    public double CaptureDefenseBuildingRadius { get; init; } = 12;
    /// <summary>Capture points lost per second while blocked or without attackers.</summary>
    public double CaptureDecayPerSecond { get; init; } = 2;
    public IReadOnlyList<UnitDefinition> Units { get; init; } = [];
    /// <summary>DD-083: units only factions own (native warriors); found by <see cref="ContentDatabase.FindUnit"/>
    /// but never listed in <see cref="ContentDatabase.Units"/>.</summary>
    public IReadOnlyList<UnitDefinition> FactionUnits { get; init; } = [];
}

public sealed record TraderGoodDefinition
{
    public required string Resource { get; init; }
    /// <summary>Price the player pays per unit when buying from the trader.</summary>
    public required int BuyPrice { get; init; }
    /// <summary>Price the player receives per unit when selling to the trader.</summary>
    public required int SellPrice { get; init; }
    public required int InitialStock { get; init; }
    public required int MaxStock { get; init; }
    public required double RestockPerMinute { get; init; }
    public bool PlayerCanSell { get; init; } = true;
}

public sealed record TraderDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required double DockingRange { get; init; }
    /// <summary>Ships that can trade at the same time; others wait in a FIFO queue.</summary>
    public int DockSlots { get; init; } = 3;
    public required IReadOnlyList<TraderGoodDefinition> Goods { get; init; }
}

public sealed record AiDifficultyDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Short description shown in the match setup.</summary>
    public string Description { get; init; } = "";
    /// <summary>A difficulty that is not implemented plays as the default one (Medium).</summary>
    public required bool Implemented { get; init; }
    public required double DecisionIntervalSeconds { get; init; }
    public required int MaxParallelConstructions { get; init; }
    public required int TargetTaxRatePercent { get; init; }
    public required int ReserveCoins { get; init; }
    public required int SecondSettlementMinResidents { get; init; }
    public required double ReactionDelaySeconds { get; init; }

    // DD-133: the defaults below are Medium's behaviour.
    /// <summary>Highest population tier order the AI plans for and upgrades to.</summary>
    public int MaxTierOrder { get; init; } = 4;
    /// <summary>Most production islands founded after the home island (0 = unlimited).</summary>
    public int MaxProductionIslands { get; init; }
    public bool BuildsSecondCity { get; init; } = true;
    /// <summary>Trade ships built on top of the usual fleet.</summary>
    public int ExtraTradeShips { get; init; }
    /// <summary>Lowers a tier's tax below 70 happiness and raises it above 85, up to the target rate.</summary>
    public bool AdaptiveTaxes { get; init; }
    /// <summary>Opinion at or below which the AI sends an ultimatum (0 = never).</summary>
    public int UltimatumOpinion { get; init; } = 25;
    public bool DeclaresWarForLand { get; init; }
    public bool StandingArmy { get; init; }
    public double GarrisonScale { get; init; } = 1.0;
    public double AttackDelaySeconds { get; init; } = 300;
    /// <summary>Units of an attack force (0 = no offense).</summary>
    public int AttackForceSize { get; init; } = 6;
    public double AttackCooldownSeconds { get; init; } = 600;
    public int Warships { get; init; }
    public bool AdaptiveUnitMix { get; init; }
}

public sealed record StartingConditionsDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Treasury { get; init; }
    public required string ShipId { get; init; }
    /// <summary>One entry per cargo slot.</summary>
    public required IReadOnlyList<ResourceAmount> ShipCargo { get; init; }
}

/// <summary>DD-134. Append new values at the end.</summary>
public enum VictoryType
{
    None,
    SettlerResidents,
    Population,
    Wealth,
    Score,
    Military,
}

public sealed record VictoryConditionDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required VictoryType Type { get; init; }
    public int DefaultTarget { get; init; }
    /// <summary>DD-134: lowest allowed target (0 together with <see cref="MaxTarget"/> 0 = no range).</summary>
    public int MinTarget { get; init; }
    /// <summary>DD-134: highest allowed target.</summary>
    public int MaxTarget { get; init; }
    /// <summary>DD-134: step of the target stepper in the match setup.</summary>
    public int TargetStep { get; init; }
    /// <summary>DD-134: what the target counts, e.g. "coins".</summary>
    public string Unit { get; init; } = "";
    /// <summary><see cref="VictoryType.SettlerResidents"/>: residents of this tier or higher count as progress.</summary>
    public string? TierId { get; init; }
    public string Description { get; init; } = "";

    /// <summary>DD-134: the condition ends the match once a player reaches a target value.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasTarget => Type is not (VictoryType.None or VictoryType.Military);

    /// <summary>DD-134: <see cref="MinTarget"/> and <see cref="MaxTarget"/> bound the target.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasTargetRange => MinTarget != 0 || MaxTarget != 0;
}

public sealed record TaxRateDefinition
{
    public required int MinPercent { get; init; }
    public required int MaxPercent { get; init; }
    public required int DefaultPercent { get; init; }
    public required int StepPercent { get; init; }
    /// <summary>Happiness change per percent above (negative) or below (positive) the default rate.</summary>
    public required double HappinessPerPercent { get; init; }
}

/// <summary>DD-028/DD-034: one Trading Post tier (index 0 = tier I). The tier sets the base storage capacity per good
/// of the settlement; storage extensions add their bonus on top.</summary>
public sealed record TradingPostTierDefinition
{
    public required string Name { get; init; }
    /// <summary>Base capacity per good and island at this tier.</summary>
    public required int StorageCapacity { get; init; }
    /// <summary>Cost of upgrading from the previous tier (null only for tier I).</summary>
    public CostDefinition? UpgradeCost { get; init; }
    /// <summary>Residents of a tier (or higher) over all of the player's islands needed to upgrade to this tier.</summary>
    public UnlockRequirement? Unlock { get; init; }
    /// <summary>DD-061: goods the settlement's trade menu can list at this tier.</summary>
    public int TradeOfferSlots { get; init; }
}

/// <summary>DD-058: a road surface on normal land beyond the plain road (paved road, plazas). Carts and carriers
/// move <see cref="SpeedFactor"/> times faster between two tiles of a fast surface.</summary>
public sealed record RoadTypeDefinition
{
    public required string Name { get; init; }
    /// <summary>Cost per new tile, also when it replaces another land road.</summary>
    public required CostDefinition Cost { get; init; }
    public required double SpeedFactor { get; init; }
    /// <summary>Residents of a tier (or higher) over all of the player's islands needed to build it.</summary>
    public UnlockRequirement? Unlock { get; init; }
}

/// <summary>DD-062: market cart values (balance.marketCart).</summary>
public sealed record MarketCartDefinition
{
    /// <summary>Paid when the cart is requested (coins from the treasury, goods from the home settlement).</summary>
    public CostDefinition Cost { get; init; } = new() { Coins = 50 };
    public int CargoSlots { get; init; } = 2;
    public int SlotCapacity { get; init; } = 10;
    /// <summary>Speed on plain roads; paved roads and plazas multiply it like for carts (DD-058).</summary>
    public double SpeedTilesPerSecond { get; init; } = 2.0;
    /// <summary>Speed factor on open land without a road.</summary>
    public double OffRoadSpeedFactor { get; init; } = 0.6;
    /// <summary>Max Chebyshev distance in tiles between the cart and a warehouse footprint to load or trade there.</summary>
    public int TradeRange { get; init; } = 2;
    /// <summary>DD-083: units per second a route cart loads or unloads at a stop (the stay after the transfer).</summary>
    public double LoadUnitsPerSecond { get; init; } = 5.0;
}

/// <summary>DD-063: buildings with <see cref="BuildingDefinition.RequiresMonumentUnlock"/> become buildable once the
/// player had at least <see cref="MinResidents"/> residents of <see cref="TierId"/> or higher, living in residences
/// with happiness ≥ <see cref="MinHappiness"/>, continuously for <see cref="Seconds"/> (checked every population
/// interval). Once reached, it stays unlocked.</summary>
public sealed record MonumentUnlockDefinition
{
    public string TierId { get; init; } = "citizens";
    public int MinResidents { get; init; } = 200;
    public int MinHappiness { get; init; } = 70;
    public double Seconds { get; init; } = 1800;
}

/// <summary>DD-063: completing the building grants its owner a temporary bonus that cancels up to
/// <see cref="Happiness"/> points of the tax happiness penalty of <see cref="TierId"/>; it decays linearly to 0
/// over <see cref="DurationSeconds"/>. Several grants stack.</summary>
public sealed record TaxToleranceDefinition
{
    public required string TierId { get; init; }
    public required double Happiness { get; init; }
    public required double DurationSeconds { get; init; }
}

public sealed record BalanceDefinition
{
    public required IReadOnlyList<int> GameSpeeds { get; init; }
    public required int DefaultGameSpeed { get; init; }
    public required double PopulationIntervalSeconds { get; init; }
    public required double FinanceIntervalSeconds { get; init; }
    public required double FinanceReportWindowSeconds { get; init; }
    public required double TraderRestockIntervalSeconds { get; init; }
    /// <summary>DD-104: share of maxStock a neutral trader's stock returns to by itself.</summary>
    public double TraderRestStockShare { get; init; } = 0.5;
    /// <summary>DD-104: speed at which stock above that share drains, as a share of restockPerMinute.</summary>
    public double TraderSurplusDrainFactor { get; init; } = 0.5;
    /// <summary>DD-034: Trading Post tiers I..IV in order; a new settlement starts at the first.</summary>
    public required IReadOnlyList<TradingPostTierDefinition> TradingPostTiers { get; init; }
    public required CostDefinition RoadCost { get; init; }
    /// <summary>Cost of one Kai (quay) tile on beach (DD-015).</summary>
    public required CostDefinition QuayCost { get; init; }
    /// <summary>Cost of one wooden bridge tile on a river (DD-016).</summary>
    public required CostDefinition BridgeCost { get; init; }
    /// <summary>DD-093: cost of one stone bridge tile, built where a paved road or plaza crosses a river.</summary>
    public required CostDefinition StoneBridgeCost { get; init; }
    /// <summary>DD-058: paved road (State.RoadKind.Paved).</summary>
    public required RoadTypeDefinition PavedRoad { get; init; }
    /// <summary>DD-058: plazas I-III (State.RoadKind.Plaza1..Plaza3).</summary>
    public required RoadTypeDefinition Plaza1 { get; init; }
    public required RoadTypeDefinition Plaza2 { get; init; }
    public required RoadTypeDefinition Plaza3 { get; init; }
    public required double DemolishRefundFraction { get; init; }
    public required double RoadRemoveRefundFraction { get; init; }
    public required double ShipBuildCancelRefundFraction { get; init; }
    /// <summary>Ships that can be docked at one Trading Post at the same time; others wait in a FIFO queue.</summary>
    public int HarbourDockSlots { get; init; } = 2;
    /// <summary>Max orders in one shipyard queue.</summary>
    public int ShipyardMaxQueue { get; init; } = 5;
    /// <summary>DD-060: ships a player may own (plus queued build orders) without harbour offices.</summary>
    public int FleetLimitBase { get; init; } = 4;
    /// <summary>DD-060: upper bound of the fleet limit including all harbour office bonuses.</summary>
    public int FleetLimitMax { get; init; } = 20;
    /// <summary>DD-060: a fully loaded ship sails this fraction slower (linear in the cargo fill).</summary>
    public double ShipFullLoadSlowdown { get; init; } = 0.2;
    /// <summary>Interval at which ship upkeep is charged (upkeep itself is per minute).</summary>
    public double ShipUpkeepIntervalSeconds { get; init; } = 10;
    /// <summary>Treasury may go negative down to this value (recoverable debt).</summary>
    public required int DebtLimit { get; init; }
    public required TaxRateDefinition TaxRate { get; init; }
    public required double CartSpeedTilesPerSecond { get; init; }
    public required int CartCapacity { get; init; }
    /// <summary>DD-009: walking speed of processor carriers and the fire cart. DD-092: as in Anno 1602, like the carts.</summary>
    public double CarrierSpeedTilesPerSecond { get; init; } = 1.1;
    /// <summary>DD-009: goods one carrier brings back per trip.</summary>
    public int CarrierCapacity { get; init; } = 4;
    /// <summary>Ticks between transport job assignment passes for idle carts.</summary>
    public int CartAssignIntervalTicks { get; init; } = 5;
    /// <summary>Upkeep multiplier for disabled buildings (SetBuildingEnabled).</summary>
    public double DisabledUpkeepFraction { get; init; } = 0.25;
    /// <summary>DD-056: ore reserve (t) of a small iron mountain.</summary>
    public int SmallMountainReserve { get; init; } = 80;
    /// <summary>DD-056: ore reserve (t) of a large iron mountain.</summary>
    public int LargeMountainReserve { get; init; } = 240;
    /// <summary>DD-056: rock tiles from which a mountain counts as large.</summary>
    public int LargeMountainMinTiles { get; init; } = 28;
    /// <summary>A need counts as met (growth/upgrade) when its satisfaction is at least this value.</summary>
    public double NeedMetThreshold { get; init; } = 0.99;
    /// <summary>DD-033: service whose coverage delivers goods to residences (the Marketplace). Residences outside
    /// every provider of this service get no goods, as if the goods were missing.</summary>
    public string GoodsSupplyServiceId { get; init; } = "marketplace";
    public required double FoundSettlementMaxShipDistance { get; init; }
    /// <summary>DD-011: cost of planting one tree.</summary>
    public required CostDefinition TreePlantCost { get; init; }
    /// <summary>DD-011: time from planting/felling until a tree is grown.</summary>
    public required double TreeGrowthSeconds { get; init; }
    /// <summary>DD-057: crop fields on brown soil take this many times their growthSeconds (trees are unaffected).</summary>
    public double BrownSoilGrowthFactor { get; init; } = 1.5;
    /// <summary>DD-049: interval of the random fire ignition check.</summary>
    public double FireCheckIntervalSeconds { get; init; } = 10;
    /// <summary>DD-049, DD-081: chance per eligible residence and minute to catch fire (scaled to the check interval). Only residences ignite at random.</summary>
    public double FireIgnitionChancePerBuildingPerMinute { get; init; } = 0.001;
    /// <summary>DD-049: a burning building ignites its neighbours after this time.</summary>
    public double FireSpreadSeconds { get; init; } = 30;
    /// <summary>DD-049: a burning building becomes a ruin after this time.</summary>
    public double FireBurnDownSeconds { get; init; } = 60;
    /// <summary>DD-129: a fire cart works this long at a burning building. The fire holds still meanwhile.</summary>
    public double FireExtinguishSeconds { get; init; } = 5;
    /// <summary>DD-049: service id of the fire station (dispatches fire carts within its serviceRadius).</summary>
    public string FireStationServiceId { get; init; } = "fire_station";
    /// <summary>DD-049: interval of the plague outbreak, spread and healing checks.</summary>
    public double PlagueCheckIntervalSeconds { get; init; } = 10;
    /// <summary>DD-049: chance per uncovered residence and minute of a plague outbreak (scaled to the check interval).</summary>
    public double PlagueOutbreakChancePerResidencePerMinute { get; init; } = 0.0003;
    /// <summary>DD-049: infected residences infect uncovered residences within this distance in tiles.</summary>
    public int PlagueSpreadRadius { get; init; } = 6;
    /// <summary>DD-049/DD-050: chance per check that an infected residence infects one uncovered neighbour.</summary>
    public double PlagueSpreadChance { get; init; } = 0.05;
    /// <summary>DD-049: infected residences in doctor coverage heal after this time.</summary>
    public double PlagueHealSecondsWithDoctor { get; init; } = 20;
    /// <summary>DD-049: without a doctor the plague ends in a residence after this time.</summary>
    public double PlagueDurationSeconds { get; init; } = 240;
    /// <summary>DD-050: after the plague ends a residence cannot be infected again for this time.</summary>
    public double PlagueImmunitySeconds { get; init; } = 900;
    /// <summary>DD-049: happiness penalty of an infected residence.</summary>
    public int PlagueHappinessPenalty { get; init; } = 20;
    /// <summary>DD-049: fraction of residents an infected residence loses per population interval.</summary>
    public double PlagueResidentLossFraction { get; init; } = 0.1;
    /// <summary>DD-049: service id of the doctor (protects and heals residences in its serviceRadius).</summary>
    public string DoctorServiceId { get; init; } = "doctor";
    /// <summary>DD-059: residents start to emigrate once a residence's happiness stayed below this value.</summary>
    public int EmigrationHappinessThreshold { get; init; } = 30;
    /// <summary>DD-059: how long happiness must stay below the threshold before residents emigrate.</summary>
    public double EmigrationDelaySeconds { get; init; } = 120;
    /// <summary>DD-059: share of the residents (rounded up, at least 1) that emigrates per population interval.</summary>
    public double EmigrationFractionPerInterval { get; init; } = 0.1;
    /// <summary>DD-059: a residence without residents for this long decays to a ruin.</summary>
    public double ResidenceDecaySeconds { get; init; } = 300;
    /// <summary>DD-061: lowest trade offer price as a share of the neutral trader's sell price (what it pays players).</summary>
    public double TradeOfferMinPriceFactor { get; init; } = 0.5;
    /// <summary>DD-061: highest trade offer price as a multiple of the neutral trader's buy price (what players pay it).</summary>
    public double TradeOfferMaxPriceFactor { get; init; } = 2.0;
    /// <summary>DD-100: the market rate is the average price of this many units traded last.</summary>
    public int MarketRateTons { get; init; } = 100;
    /// <summary>DD-100: trades older than this many game minutes no longer count for the market rate.</summary>
    public double MarketRateMinutes { get; init; } = 30;
    /// <summary>DD-062: the player-steered market cart of a Marketplace or Trading Post.</summary>
    public MarketCartDefinition MarketCart { get; init; } = new();
    /// <summary>DD-063: condition that unlocks the monument.</summary>
    public MonumentUnlockDefinition MonumentUnlock { get; init; } = new();
    public required string DefaultStartingConditionsId { get; init; }
    public required string DefaultVictoryConditionId { get; init; }
    public required string DefaultAiDifficultyId { get; init; }
}
