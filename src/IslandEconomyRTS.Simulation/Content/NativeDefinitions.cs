using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Content;

// DD-083: native tuning (Content/Data/natives.json). Spec: docs/design/NativeSystem.md. All values are starting
// values; times in seconds, distances in tiles, fractions 0..1.

/// <summary>How many tribes a match gets: settleable islands that are no start island, no trader islet and at
/// least <see cref="MinSizeClass"/> are candidates; count = candidates / divisor of the lobby mode, at least
/// <see cref="Min"/>, at most <see cref="MaxCandidateShare"/> of the candidates (and at most
/// <see cref="Core.SimConstants.MaxNativeTribes"/>).</summary>
public sealed record NativeCountDefinition
{
    public required int FewDivisor { get; init; }
    public required int NormalDivisor { get; init; }
    public required int ManyDivisor { get; init; }
    public required int Min { get; init; }
    public required double MaxCandidateShare { get; init; }
    public required IslandSizeClass MinSizeClass { get; init; }
}

/// <summary>Fair village sites (ranking like PirateNestRules: home distance with relaxing tiers, then spread, then
/// coastal chief hut; ties by island index).</summary>
public sealed record NativeSiteDefinition
{
    /// <summary>Preferred minimum distance of a village island from every home island.</summary>
    public required double MinDistanceFromHomes { get; init; }
    /// <summary>Lower home distances tried one after another (descending); after them any candidate is taken.</summary>
    public IReadOnlyList<double> RelaxedHomeDistances { get; init; } = [];
    /// <summary>A chief hut whose footprint lies within this distance of navigable sea counts as coastal (barter by ship).</summary>
    public required int CoastalChiefHutMaxWaterDistance { get; init; }
    /// <summary>The whole village footprint stays within this distance of the island's coast, so it never splits the island.</summary>
    public required int MaxCoastDistance { get; init; }
}

/// <summary>The good a tribe offers, chosen by the island fertility (tobacco north, spices south). The village makes it
/// itself from <see cref="FieldBuildingId"/> (and <see cref="ProcessorBuildingId"/> when the field yields a raw good).</summary>
public sealed record NativeOfferDefinition
{
    /// <summary>Island fertility that selects this offer and that the field needs.</summary>
    public required string Fertility { get; init; }
    /// <summary>The traded good (tobacco_products or spices).</summary>
    public required string Resource { get; init; }
    public required string FieldBuildingId { get; init; }
    public string? ProcessorBuildingId { get; init; }
}

/// <summary>One building of the fixed start village.</summary>
public sealed record NativeBuildingCountDefinition
{
    public required string Building { get; init; }
    public required int Count { get; init; }
}

/// <summary>One entry of the village build list, processed in order (NativeVillageSystem). <see cref="Count"/> 0 =
/// up to <see cref="NativeVillageDefinition.MaxHuts"/> (huts only). <see cref="OfferField"/> and
/// <see cref="OfferProcessor"/> stand for the offer's field and processor building.</summary>
public sealed record NativeBuildStepDefinition
{
    public string? Building { get; init; }
    public bool OfferField { get; init; }
    public bool OfferProcessor { get; init; }
    public int Count { get; init; }
    /// <summary>Built instead (one more than any other entry asks for) while <see cref="Building"/> has no site, e.g. a
    /// second fishing hut when the island has no hunting ground in reach.</summary>
    public string? Alternative { get; init; }
}

/// <summary>A workshop the village switches off to protect its stock: enabled only while every recipe input is in
/// stock at least <see cref="InputReserve"/> and every output below <see cref="OutputCap"/>.</summary>
public sealed record NativeThrottleDefinition
{
    public required string Building { get; init; }
    public required int InputReserve { get; init; }
    public required int OutputCap { get; init; }
}

/// <summary>Village layout and economy (only workers and island resources produce goods; DD-083).</summary>
public sealed record NativeVillageDefinition
{
    /// <summary>Village warehouse, trade point, territory centre and defense (its territoryRadius blocks building).</summary>
    public required string ChiefHutBuildingId { get; init; }
    /// <summary>Residence of the natives tier.</summary>
    public required string HutBuildingId { get; init; }
    public required int StartHuts { get; init; }
    public required int MaxHuts { get; init; }
    /// <summary>Capacity per good of the village stock.</summary>
    public required int StorageCapacity { get; init; }
    /// <summary>Start buildings besides the chief hut and the huts (the offer field and processor are added by placement).</summary>
    public required IReadOnlyList<NativeBuildingCountDefinition> StartBuildings { get; init; }
    /// <summary>The documented start endowment; afterwards only what the village produces or trades.</summary>
    public required IReadOnlyList<ResourceAmount> StartStock { get; init; }
    /// <summary>The village acts (builds, replaces ruins, repairs) once per this interval.</summary>
    public required double StepSeconds { get; init; }
    /// <summary>Longest footpath the village lays to connect a new building to its chief hut.</summary>
    public required int MaxPathTiles { get; init; }
    /// <summary>Goods a native building may cost (build and repair); the village makes them itself.</summary>
    public required IReadOnlyList<string> BuildGoods { get; init; }
    public required IReadOnlyList<NativeBuildStepDefinition> BuildList { get; init; }
    /// <summary>Stock the build list, repairs and warriors never spend (food for the residents).</summary>
    public IReadOnlyList<ResourceAmount> StockReserve { get; init; } = [];
    /// <summary>Crop fields the workers of one field building plant (free, only labour) and keep harvesting.</summary>
    public required int FieldsPerFieldBuilding { get; init; }
    public IReadOnlyList<NativeThrottleDefinition> Throttles { get; init; } = [];
}

/// <summary>Village growth: slow on own production, clearly faster when the luxury needs are fully met.</summary>
public sealed record NativeGrowthDefinition
{
    /// <summary>Goods needs of the natives tier whose supply speeds up growth (cloth, alcohol); barter accepts them.</summary>
    public required IReadOnlyList<string> LuxuryGoods { get; init; }
    /// <summary>Growth time of one further hut while only food is met (no luxury goods at all).</summary>
    public required double SlowHutIntervalSeconds { get; init; }
    /// <summary>... and while every luxury good is fully covered. In between the speed follows the product of the
    /// luxury coverages (NativeVillageRules.LuxurySupply, GrowthPerSecond).</summary>
    public required double FastHutIntervalSeconds { get; init; }
    /// <summary>Documented target: own luxury production covers about this share of a full village's need.</summary>
    public required double OwnLuxuryShare { get; init; }
    /// <summary>Barter demand of a luxury good = (consumption − own production) over this horizon − stock.</summary>
    public required double DemandHorizonSeconds { get; init; }
}

/// <summary>One friendship tier per player and tribe (index 0 = Fremd).</summary>
public sealed record NativeFriendshipTierDefinition
{
    public required string Name { get; init; }
    /// <summary>Traded tons (delivered plus picked up) needed for this tier.</summary>
    public required double MinTons { get; init; }
    /// <summary>Tons of the tribe's good credited per delivered ton of cloth or alcohol (1.5 → 2.0).</summary>
    public required double CreditPerDeliveredTon { get; init; }
}

/// <summary>Barter by ship, market cart and automatic routes.</summary>
public sealed record NativeTradeDefinition
{
    /// <summary>Goods the tribe accepts (credit in its own good).</summary>
    public required IReadOnlyList<string> AcceptedGoods { get; init; }
    public required IReadOnlyList<NativeFriendshipTierDefinition> FriendshipTiers { get; init; }
    /// <summary>Friendship points per traded ton.</summary>
    public required double FriendshipPerTon { get; init; }
    /// <summary>A ship barters when it is within its docking range plus this margin of a coastal chief hut.</summary>
    public required double ShipRangeMargin { get; init; }
    /// <summary>A passing ship within this distance of the chief hut discovers the village.</summary>
    public required double DiscoveryRadius { get; init; }
}

/// <summary>Curse on the player who destroys a chief hut.</summary>
public sealed record NativeCurseDefinition
{
    public required double DurationSeconds { get; init; }
    /// <summary>Production factor of farms and plantations on the cursed island during the drought.</summary>
    public required double DroughtFactor { get; init; }
    /// <summary>Besides field harvesters and buildings with a required fertility, buildings working these natural
    /// resources (grazing farms) count as farms for the drought.</summary>
    public IReadOnlyList<string> DroughtNaturalResources { get; init; } = [];
    /// <summary>With disasters on: fire and plague chance multipliers for the cursed player.</summary>
    public required double FireChanceFactor { get; init; }
    public required double PlagueChanceFactor { get; init; }
    /// <summary>The gold deposits on the tribe's island disappear.</summary>
    public required bool RemoveGoldDeposits { get; init; }
}

/// <summary>Peaceful relocation asked by a friendly player.</summary>
public sealed record NativeRelocationDefinition
{
    /// <summary>Index into <see cref="NativeTradeDefinition.FriendshipTiers"/> the player needs (Freund).</summary>
    public required int MinFriendshipTier { get; init; }
    /// <summary>Paid into the tribe stock; the tribe rebuilds with normal build costs.</summary>
    public required IReadOnlyList<ResourceAmount> Cost { get; init; }
}

/// <summary>A few weak village defenders.</summary>
public sealed record NativeWarriorDefinition
{
    /// <summary>Faction unit (units.json factionUnits).</summary>
    public required string UnitId { get; init; }
    public required int Start { get; init; }
    public required int Max { get; init; }
    /// <summary>Residents a replacement warrior takes from the huts (the goods are the unit's cost).</summary>
    public required int ResidentsPerWarrior { get; init; }
    /// <summary>At most one replacement per this interval.</summary>
    public required double ReplacementSeconds { get; init; }
}

public sealed record NativeDefinition
{
    /// <summary>Tribe names in owner-id order (-10 gets the first); repeated with a number when more tribes exist.</summary>
    public required IReadOnlyList<string> TribeNames { get; init; }
    /// <summary>Banner colour as "#RRGGBB".</summary>
    public required string Color { get; init; }
    public required NativeCountDefinition Count { get; init; }
    public required NativeSiteDefinition Site { get; init; }
    public required IReadOnlyList<NativeOfferDefinition> Offers { get; init; }
    public required NativeVillageDefinition Village { get; init; }
    public required NativeGrowthDefinition Growth { get; init; }
    public required NativeTradeDefinition Trade { get; init; }
    public required NativeCurseDefinition Curse { get; init; }
    public required NativeRelocationDefinition Relocation { get; init; }
    public required NativeWarriorDefinition Warriors { get; init; }

    public NativeOfferDefinition? FindOffer(string fertility) => Offers.FirstOrDefault(o => o.Fertility == fertility);
}
