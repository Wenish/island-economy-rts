namespace IslandEconomyRTS.Simulation.Content;

// DD-069: pirate tuning (Content/Data/pirates.json). Spec: docs/design/PirateSystem.md. All values are starting
// values; times in seconds, distances in tiles, fractions 0..1.

/// <summary>One pirate crew identity. Crews take part in file order: the first gets owner id -1, the next -2, ...</summary>
public sealed record PirateCrewDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Flag and sail colour as "#RRGGBB".</summary>
    public required string Color { get; init; }
    /// <summary>Emblem id for the client (flag, nest marker).</summary>
    public required string Emblem { get; init; }
}

/// <summary>Crew count for maps whose longer side is at least <see cref="MinMapSide"/> tiles.</summary>
public sealed record PirateCrewCountDefinition
{
    public required int MinMapSide { get; init; }
    public required int Crews { get; init; }
}

/// <summary>When the first wave comes and how waves of further crews are staggered.</summary>
public sealed record PirateActivationDefinition
{
    /// <summary>Some player must have at least this many residents.</summary>
    public required int MinResidents { get; init; }
    /// <summary>... and at least this much game time must have passed.</summary>
    public required double MinSeconds { get; init; }
    /// <summary>Each further crew arrives at least this long after the previous one.</summary>
    public required double StaggerSeconds { get; init; }
    /// <summary>A destroyed crew returns at the earliest this long after its full destruction.</summary>
    public required double ReturnDelaySeconds { get; init; }
}

/// <summary>One wave: ships and the documented start cargo (the only goods and coins pirates get from nothing).
/// <see cref="Cargo"/> cannons are mounted on the pirate ships first (<see cref="MountedCannonsPerShip"/> each);
/// the rest of the cargo travels in the settler ship.</summary>
public sealed record PirateWaveDefinition
{
    public required string PirateShipId { get; init; }
    public required string SettlerShipId { get; init; }
    public required int PirateShips { get; init; }
    public required int SettlerShips { get; init; }
    public required int MountedCannonsPerShip { get; init; }
    public required IReadOnlyList<ResourceAmount> Cargo { get; init; }
    public required int Treasury { get; init; }
}

/// <summary>Fair nest site rules (DD-070 relaxation ladder, docs/design/PirateRevier.md "Robuste Nestplatzwahl").</summary>
public sealed record PirateNestSiteDefinition
{
    /// <summary>Preferred minimum distance from every home island.</summary>
    public required double MinDistanceFromHomes { get; init; }
    /// <summary>Lower home distances tried one after another when no site keeps <see cref="MinDistanceFromHomes"/>
    /// (descending); after them any free island is taken.</summary>
    public IReadOnlyList<double> RelaxedHomeDistances { get; init; } = [45, 30];
}

/// <summary>DD-070 natural reviers (docs/design/PirateRevier.md): island waters from <see cref="World.SeaZones"/>,
/// grown from the nest island over neighbouring zones, nearest island centre first, within the stage's water budget
/// and reach.</summary>
public sealed record PirateRevierDefinition
{
    /// <summary>Water farther than this from every island is open sea (no zone, never in a revier).</summary>
    public int ZoneMaxDistance { get; init; } = 30;
    /// <summary>Water tiles of a stage-I revier (the nest island's zone always counts, even beyond it).</summary>
    public int WaterBudget { get; init; } = 25000;
    /// <summary>Budget multiplier per nest stage (index 0 = stage I); the last applies to higher stages.</summary>
    public IReadOnlyList<double> StageBudgetFactors { get; init; } = [1.0, 1.35, 1.75];
    /// <summary>Largest distance of an added island's centre from the nest per stage (tiles).</summary>
    public IReadOnlyList<double> StageMaxReach { get; init; } = [95, 120, 150];
}

/// <summary>What happens when a nest falls.</summary>
public sealed record PirateDestructionDefinition
{
    /// <summary>The bounty receiver's ships within this distance of the nest Kontor footprint take the nest goods
    /// (free cargo space, valuable goods first); the rest is lost.</summary>
    public required double LootShipRadius { get; init; }
}

/// <summary>One nest stage (index 0 = stage I). Upgrading to a stage needs its age and pays its cost from the
/// crew's stock and treasury.</summary>
public sealed record PirateNestStageDefinition
{
    public required string Name { get; init; }
    /// <summary>Nest age (since founding) needed to upgrade to this stage; 0 for stage I.</summary>
    public required double MinAgeSeconds { get; init; }
    /// <summary>Cost of upgrading to this stage (null only for stage I).</summary>
    public CostDefinition? UpgradeCost { get; init; }
    /// <summary>Nest Kontor building of this stage (swapped in place on upgrade; stage I = nestBuildingId). Its
    /// defense sets the hit points (and guns) of the Kontor, its visual the model.</summary>
    public required string BuildingId { get; init; }
    /// <summary>Tower the nest builds from this stage on (null = nest.towerBuildingId). Existing weaker towers are
    /// reinforced to it in place for the difference of the build costs.</summary>
    public string? TowerBuildingId { get; init; }
    /// <summary>Capacity per good of the nest stock.</summary>
    public required int StorageCapacity { get; init; }
    public required int MaxHuts { get; init; }
    public required int MaxTowers { get; init; }
    /// <summary>Pirate ships (wave pirateShipId, settler ships excluded) plus queued builds the crew may own.</summary>
    public required int MaxShips { get; init; }
    public required int MaxShipsPlague { get; init; }
}

/// <summary>One entry of the nest build list, processed in order (docs/design/PirateSystem.md "Bauliste").
/// Exactly one of <see cref="Building"/>, <see cref="Ship"/> or <see cref="Upgrade"/>.</summary>
public sealed record PirateBuildStepDefinition
{
    /// <summary>Pirate building to place.</summary>
    public string? Building { get; init; }
    /// <summary>Pirate ship to build at the nest Kontor.</summary>
    public string? Ship { get; init; }
    /// <summary>Upgrade the nest to the next stage once its age allows it.</summary>
    public bool Upgrade { get; init; }
    /// <summary>Wanted count of the building in the nest (or of ships); 0 = up to the stage cap (huts, towers, ships).</summary>
    public int Count { get; init; }
    /// <summary>1-based nest stage from which the entry applies.</summary>
    public int MinStage { get; init; } = 1;
}

/// <summary>A processor the nest switches off to protect its stock: enabled only while every recipe input is in
/// stock at least <see cref="InputReserve"/> and every output below <see cref="OutputCap"/>.</summary>
public sealed record PirateThrottleDefinition
{
    public required string Building { get; init; }
    public required int InputReserve { get; init; }
    public required int OutputCap { get; init; }
}

/// <summary>Nest economy (PirateNestSystem).</summary>
public sealed record PirateNestDefinition
{
    /// <summary>Residence counted against the stage's maxHuts.</summary>
    public required string HutBuildingId { get; init; }
    /// <summary>Tower counted against the stage's maxTowers.</summary>
    public required string TowerBuildingId { get; init; }
    /// <summary>Hut need whose shortage halves the crew's production speed ("ohne Rum").</summary>
    public required string RumResource { get; init; }
    /// <summary>The nest acts (builds, upgrades, repairs, mounts cannons) once per this interval after founding.</summary>
    public required double StepSeconds { get; init; }
    /// <summary>Longest road the nest lays to connect a new building to its Kontor.</summary>
    public required int MaxRoadTiles { get; init; }
    public required IReadOnlyList<PirateBuildStepDefinition> BuildList { get; init; }
    public IReadOnlyList<PirateThrottleDefinition> Throttles { get; init; } = [];
}

/// <summary>Raid rules.</summary>
public sealed record PirateRaidDefinition
{
    public required double WarningDistance { get; init; }
    public required double PlunderSeconds { get; init; }
    /// <summary>Share of each good taken (fitting the cargo, valuable goods first).</summary>
    public required double PlunderShare { get; init; }
    /// <summary>An armed own or allied ship this close to the Kontor aborts the raid.</summary>
    public required double AbortArmedShipRadius { get; init; }
    /// <summary>A crew starts its next raid at the earliest this long after the previous one started.</summary>
    public double CooldownSeconds { get; init; } = 300;
    /// <summary>DD-070: after raiding a player's home island the crew leaves that player's home islands alone this long.</summary>
    public double HomeRaidCooldownSeconds { get; init; } = 720;
}

/// <summary>Pirate ship behaviour.</summary>
public sealed record PirateBehaviourDefinition
{
    /// <summary>Sight radius of pirate ships (and for player sightings).</summary>
    public required double SightRadius { get; init; }
    /// <summary>Below this share of max health a ship retreats to the nest for repair.</summary>
    public required double RetreatHealthFraction { get; init; }
    /// <summary>A surrendered ship is untouchable by pirates for this long.</summary>
    public required double SurrenderImmunitySeconds { get; init; }
    /// <summary>Each pirate ship decides (patrol, hunt, raid, return) once per this interval, staggered by ship id.</summary>
    public double DecisionSeconds { get; init; } = 1;
    /// <summary>Leash: a hunt ends once the target or the hunter is this far beyond the revier radius.</summary>
    public double LeashMargin { get; init; } = 8;
    /// <summary>Patrol points lie within this share of the revier radius.</summary>
    public double PatrolRadiusFactor { get; init; } = 0.7;
    /// <summary>A lightly damaged ship (above the retreat share) at the nest waits this long for a repair before it
    /// patrols again; below the retreat share it waits until repaired.</summary>
    public double RepairWaitSeconds { get; init; } = 20;
    /// <summary>A player may strike colours (surrenderShip) while a hostile pirate ship is within its attack range plus
    /// this margin.</summary>
    public double SurrenderRangeMargin { get; init; } = 4;
}

/// <summary>Player visits at a nest ("Am Nest"): tribute, contracts and fence goods need an own ship without mounted
/// cannons within its docking range (+ arrival radius) of the nest Kontor. Players never dock at a nest.</summary>
public sealed record PirateVisitDefinition
{
    /// <summary>Parley: the crew (ships and towers) does not fire at an unarmed player ship within this distance of its
    /// nest Kontor, or sailing to a point that close.</summary>
    public double ParleyRadius { get; init; } = 10;
}

/// <summary>Crew-vs-crew fights: nobody is sunk.</summary>
public sealed record PirateClashDefinition
{
    /// <summary>Damage between crews stops at this share of max health; the loser surrenders.</summary>
    public required double HealthFloorFraction { get; init; }
    public required double ImmunitySeconds { get; init; }
    /// <summary>Players within this distance get a clash notification.</summary>
    public required double NotifyRadius { get; init; }
}

/// <summary>Fence trips to the Free Trader.</summary>
public sealed record PirateFenceDefinition
{
    /// <summary>A trip starts when the surplus is worth at least this much (what the nearest trader pays for it).</summary>
    public required int SurplusValueThreshold { get; init; }
    /// <summary>Price factor of the nest's fence goods relative to the trader price.</summary>
    public required double NestSalePriceFactor { get; init; }
    /// <summary>A ship on a fence trip fires only at ships of an owner that hit it within this time.</summary>
    public double ReturnFireSeconds { get; init; } = 15;
    /// <summary>Stock the crew always keeps on top of the reserve for its next build-list item and a full ship repair.</summary>
    public IReadOnlyList<ResourceAmount> SafetyStock { get; init; } = [];
}

/// <summary>Tribute paid at the nest.</summary>
public sealed record PirateTributeDefinition
{
    public required int BaseCoins { get; init; }
    public required int CoinsPerResident { get; init; }
    public required double DurationSeconds { get; init; }
}

/// <summary>Contract against another player.</summary>
public sealed record PirateContractDefinition
{
    public required int Coins { get; init; }
    public required double DurationSeconds { get; init; }
}

/// <summary>Player intel per crew.</summary>
public sealed record PirateIntelDefinition
{
    /// <summary>Rumor circle radius as a multiple of the revier radius (always contains the revier).</summary>
    public required double RumorRadiusFactor { get; init; }
    /// <summary>A ship this close to the nest island learns the exact revier.</summary>
    public required double SurveyRadius { get; init; }
}

public sealed record PirateDefinition
{
    public required IReadOnlyList<PirateCrewDefinition> Crews { get; init; }
    /// <summary>Crew count by map side (ascending <see cref="PirateCrewCountDefinition.MinMapSide"/>, first is 0).</summary>
    public required IReadOnlyList<PirateCrewCountDefinition> CrewCounts { get; init; }
    public required int PlagueExtraCrews { get; init; }
    public required PirateActivationDefinition Activation { get; init; }
    public required PirateWaveDefinition Wave { get; init; }
    public required PirateNestSiteDefinition NestSite { get; init; }
    /// <summary>Nest Kontor building (factionOnly pirates, same footprint as the player Trading Post), founded from
    /// a pirate ship's cargo for its build cost.</summary>
    public required string NestBuildingId { get; init; }
    public required PirateDestructionDefinition Destruction { get; init; }
    /// <summary>Circle radius of reviers without <see cref="State.PirateCrewState.RevierIslands"/> (fallback) and the
    /// scale of the circle-based ship rules not yet switched to <see cref="Revier"/>.</summary>
    public required double RevierRadius { get; init; }
    public PirateRevierDefinition Revier { get; init; } = new();
    public required IReadOnlyList<PirateNestStageDefinition> NestStages { get; init; }
    public required PirateNestDefinition Nest { get; init; }
    public required PirateRaidDefinition Raid { get; init; }
    public required PirateBehaviourDefinition Behaviour { get; init; }
    public required PirateClashDefinition Clash { get; init; }
    public required PirateFenceDefinition Fence { get; init; }
    public required PirateTributeDefinition Tribute { get; init; }
    public required PirateContractDefinition Contract { get; init; }
    public required PirateIntelDefinition Intel { get; init; }
    public PirateVisitDefinition Visit { get; init; } = new();

    public PirateCrewDefinition? FindCrew(string id) => Crews.FirstOrDefault(c => c.Id == id);
}
