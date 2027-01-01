using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Content;

/// <summary>Cross-reference and sanity checks for loaded content. Returns human-readable errors.</summary>
public static class ContentValidator
{
    public static List<string> Validate(ContentDatabase db)
    {
        var e = new List<string>();

        CheckUnique(e, "resource", db.Resources.Select(r => r.Id));
        CheckUnique(e, "fertility", db.Fertilities.Select(r => r.Id));
        CheckUnique(e, "natural resource", db.NaturalResources.Select(r => r.Id));
        CheckUnique(e, "crop", db.Crops.Select(r => r.Id));
        CheckUnique(e, "tier", db.Tiers.Concat(db.FactionTiers).Select(r => r.Id));
        CheckUnique(e, "building", db.Buildings.Select(r => r.Id));
        CheckUnique(e, "ship", db.Ships.Select(r => r.Id));
        CheckUnique(e, "trader", db.Traders.Select(r => r.Id));
        CheckUnique(e, "ai difficulty", db.AiDifficulties.Select(r => r.Id));
        CheckUnique(e, "starting conditions", db.StartingConditions.Select(r => r.Id));
        CheckUnique(e, "victory condition", db.VictoryConditions.Select(r => r.Id));
        CheckUnique(e, "map", db.Maps.Select(r => r.Id));

        var goods = db.Resources.Where(r => !r.IsCurrency).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var tradable = db.Resources.Where(r => !r.IsCurrency && r.Tradable).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        if (db.Resources.Count(r => r.IsCurrency) != 1) e.Add("Exactly one currency resource is required.");
        if (db.Resources.Any(r => r.IsCurrency && !r.Tradable)) e.Add("The currency must be tradable.");

        void CheckGood(string ctx, string id)
        {
            if (!goods.Contains(id)) e.Add($"{ctx}: unknown good '{id}'.");
        }

        void CheckAmounts(string ctx, IEnumerable<ResourceAmount> list, bool allowZero = false)
        {
            foreach (var a in list)
            {
                CheckGood(ctx, a.Resource);
                if (a.Amount < 0 || (!allowZero && a.Amount == 0)) e.Add($"{ctx}: invalid amount {a.Amount} for '{a.Resource}'.");
            }
        }

        void CheckCost(string ctx, CostDefinition c)
        {
            if (c.Coins < 0) e.Add($"{ctx}: negative coins.");
            CheckAmounts(ctx, c.Goods);
            if (c.Goods.Select(g => g.Resource).Distinct().Count() != c.Goods.Count) e.Add($"{ctx}: duplicate goods.");
        }

        foreach (var c in db.Crops)
        {
            var ctx = $"crop '{c.Id}'";
            if (db.FindFertility(c.Fertility) is null) e.Add($"{ctx}: unknown fertility '{c.Fertility}'.");
            CheckGood(ctx, c.Resource);
            if (c.GrowthSeconds <= 0) e.Add($"{ctx}: growthSeconds must be > 0.");
            CheckCost(ctx + " plantCost", c.PlantCost);
        }

        var services = db.Buildings.Where(b => b.ServiceId is not null).SelectMany(b => b.ExtraServiceIds.Prepend(b.ServiceId!))
            .ToHashSet(StringComparer.Ordinal);
        var tierIds = db.Tiers.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var factionTierIds = db.FactionTiers.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        if (!services.Contains(db.Balance.GoodsSupplyServiceId))
            e.Add($"balance: goodsSupplyServiceId '{db.Balance.GoodsSupplyServiceId}' is provided by no building.");

        foreach (var t in db.Tiers.Concat(db.FactionTiers))
        {
            var ctx = $"tier '{t.Id}'";
            var res = db.FindBuilding(t.ResidenceBuildingId);
            if (res is null) e.Add($"{ctx}: unknown residence building '{t.ResidenceBuildingId}'.");
            else if (res.ResidenceTierId != t.Id) e.Add($"{ctx}: residence building '{res.Id}' has residenceTierId '{res.ResidenceTierId}'.");
            else if (res.FactionOnly != t.FactionOnly) e.Add($"{ctx}: residence building '{res.Id}' must have the tier's factionOnly.");
            if (t.FactionOnly is not null)
            {
                if (!IsKnownFaction(t.FactionOnly)) e.Add($"{ctx}: unknown factionOnly '{t.FactionOnly}'.");
                if (t.UpgradeToTierId is not null || t.Upgrade is not null || t.TaxPerResidentPerMinute != 0)
                    e.Add($"{ctx}: faction tiers pay no taxes and never upgrade.");
                if (t.Needs.Any(n => n.Kind == NeedKind.Service)) e.Add($"{ctx}: faction tiers have only goods needs.");
            }
            else if (t.UpgradeToTierId is not null && factionTierIds.Contains(t.UpgradeToTierId))
                e.Add($"{ctx}: a player tier cannot upgrade into a faction tier.");
            if (t.MaxResidentsPerResidence <= 0) e.Add($"{ctx}: maxResidentsPerResidence must be > 0.");
            if (t.InitialResidents < 0 || t.InitialResidents > t.MaxResidentsPerResidence) e.Add($"{ctx}: invalid initialResidents.");
            if (t.TaxPerResidentPerMinute < 0) e.Add($"{ctx}: negative tax.");
            if (t.ScorePerResident < 1) e.Add($"{ctx}: scorePerResident must be >= 1.");
            if (t.Needs.Select(n => n.Target).Distinct(StringComparer.Ordinal).Count() != t.Needs.Count) e.Add($"{ctx}: duplicate needs.");
            foreach (var n in t.Needs)
            {
                if (n.IsEitherOr)
                {
                    if (n.HasExplicitTarget) e.Add($"{ctx}: either-or need '{n.Target}' cannot also set target.");
                    if (n.Kind != NeedKind.Good) e.Add($"{ctx}: either-or need '{n.Target}' must be a good need.");
                    if (n.Targets.Count < 2 || n.Targets.Distinct(StringComparer.Ordinal).Count() != n.Targets.Count)
                        e.Add($"{ctx}: either-or need '{n.Target}' needs at least two distinct goods.");
                    foreach (var alt in n.Targets) CheckGood(ctx + " need", alt);
                    CheckConsumption(e, ctx, n);
                    continue;
                }
                if (!n.HasExplicitTarget || string.IsNullOrEmpty(n.Target)) { e.Add($"{ctx}: need without target or targets."); continue; }
                if (n.Kind == NeedKind.Good)
                {
                    CheckGood(ctx + " need", n.Target);
                    CheckConsumption(e, ctx, n);
                }
                else if (!services.Contains(n.Target)) e.Add($"{ctx}: no building provides service '{n.Target}'.");
            }
            if (t.UpgradeToTierId is not null)
            {
                if (!tierIds.Contains(t.UpgradeToTierId)) e.Add($"{ctx}: unknown upgrade tier '{t.UpgradeToTierId}'.");
                if (t.Upgrade is null) e.Add($"{ctx}: upgradeToTierId set but no upgrade requirements.");
                else CheckCost(ctx + " upgrade", t.Upgrade.Cost);
                // DD-047: the upgraded tier must tolerate at least one population interval of supply gaps.
                if (db.FindTier(t.UpgradeToTierId) is { } next && next.DowngradeToleranceSeconds <= db.Balance.PopulationIntervalSeconds)
                    e.Add($"tier '{next.Id}': downgradeToleranceSeconds must be longer than the population interval.");
            }
            if (t.DowngradeToleranceSeconds < 0) e.Add($"{ctx}: negative downgradeToleranceSeconds.");
        }

        var shipIds = db.Ships.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var b in db.Buildings)
        {
            var ctx = $"building '{b.Id}'";
            if (b.Footprint.Width is < 1 or > 7 || b.Footprint.Height is < 1 or > 7) e.Add($"{ctx}: footprint must be 1..7 tiles per side.");
            CheckCost(ctx + " buildCost", b.BuildCost);
            if (b.BuildTimeSeconds < 0 || b.UpkeepPerMinute < 0) e.Add($"{ctx}: negative build time or upkeep.");
            if (b.IdleUpkeepPerMinute is { } idle && (idle < 0 || idle > b.UpkeepPerMinute))
                e.Add($"{ctx}: idleUpkeepPerMinute must be between 0 and upkeepPerMinute.");
            if (b.Recipe is { } r)
            {
                CheckAmounts(ctx + " recipe", r.Inputs);
                CheckAmounts(ctx + " recipe", r.Outputs);
                if (r.Outputs.Count == 0) e.Add($"{ctx}: recipe without outputs.");
                if (r.CycleSeconds <= 0) e.Add($"{ctx}: recipe cycleSeconds must be > 0.");
                if (r.Inputs.Any(a => a.Amount > b.InputCapacity) || r.Outputs.Any(a => a.Amount > b.OutputCapacity))
                    e.Add($"{ctx}: storage too small for one production cycle.");
                if (r.Inputs.DistinctBy(a => a.Resource).Count() != r.Inputs.Count ||
                    r.Outputs.DistinctBy(a => a.Resource).Count() != r.Outputs.Count)
                    e.Add($"{ctx}: duplicate goods in recipe.");
            }
            if (b.RequiredFertility is not null && db.FindFertility(b.RequiredFertility) is null)
                e.Add($"{ctx}: unknown fertility '{b.RequiredFertility}'.");
            if (b.QuarryRange < 0 || b.QuarrySlots < 0)
                e.Add($"{ctx}: quarry range and capacity cannot be negative.");
            if (b.QuarrySlots > 0 && (b.Footprint.Width != 2 || b.Footprint.Height != 1 || b.Recipe is not null
                || b.Mining is not null || b.NaturalResource is not null || b.RequiresRoad))
                e.Add($"{ctx}: a quarry must be a 2x1 rock footprint without independent production or road access.");
            if (b.QuarryRange > 0 && (b.IsMountainSite || b.NaturalResource is not null || b.Recipe is not { Inputs.Count: 0 }
                || b.Recipe.CycleSeconds <= 2L * b.QuarryRange || !db.Buildings.Any(site => site.QuarrySlots > 0)))
                e.Add($"{ctx}: workshop requires a quarry and enough cycle time for the return trip and extraction.");
            if (b.Workers < 0) e.Add($"{ctx}: workers cannot be negative.");
            if (b.IsResidence && b.Workers != 0) e.Add($"{ctx}: residences have residents, not workers.");
            if (b.Category is BuildingCategory.Production or BuildingCategory.Public && b.QuarrySlots == 0 && b.Workers <= 0)
                e.Add($"{ctx}: production and public buildings need workers (DD-032).");
            if (b.FetchRadius < 0) e.Add($"{ctx}: fetchRadius cannot be negative.");
            if (b.FetchRadius > 0 && (b.Recipe is not { Inputs.Count: > 0 } || b.InputCapacity <= 0 || b.QuarryRange > 0 || b.Mining is not null))
                e.Add($"{ctx}: fetchRadius requires a recipe with inputs and cannot be combined with quarryRange or mining.");
            if (b.Mining is { } mining)
            {
                if (b.NaturalResource is not null) e.Add($"{ctx}: mining cannot use a radius resource.");
                if (mining.Deposit == DepositKind.None || b.Footprint.Width != 2 || b.Footprint.Height != 1)
                    e.Add($"{ctx}: a mine needs a deposit kind and must occupy a 2x1 mountain footprint.");
                var walk = SimTime.SecondsToTicks(mining.WalkSeconds);
                if (walk <= 0 || b.Recipe is null || SimTime.SecondsToTicks(b.Recipe.CycleSeconds) <= 2L * walk)
                    e.Add($"{ctx}: mining needs positive walking time and time to extract before returning.");
                if (mining.ReserveBonus < 0 || mining.MaxPerMountain < 0)
                    e.Add($"{ctx}: mining reserveBonus and maxPerMountain cannot be negative.");
            }
            if (b.UpgradesTo is { } upTo)
            {
                // DD-056: in-place upgrades swap definitions on the same tiles.
                if (db.FindBuilding(upTo) is not { } target) e.Add($"{ctx}: unknown upgradesTo '{upTo}'.");
                else if (target.Id == b.Id || target.Footprint != b.Footprint || b.Mining is null
                    || target.Mining?.Deposit != b.Mining.Deposit)
                    e.Add($"{ctx}: upgradesTo must name another mine of the same deposit and footprint.");
            }
            if (b.RequiresRiver && (b.RequiresCoast || b.IsMountainSite))
                e.Add($"{ctx}: requiresRiver cannot be combined with requiresCoast or a mountain site.");
            if (b.BeachAllowed && (b.RequiresCoast || b.RequiresRiver || b.IsMountainSite))
                e.Add($"{ctx}: beachAllowed cannot be combined with requiresCoast, requiresRiver or a mountain site.");
            if (b.NaturalResource is { } nr)
            {
                if (db.FindNaturalResource(nr.Resource) is null) e.Add($"{ctx}: unknown natural resource '{nr.Resource}'.");
                if (nr.Radius <= 0 || nr.MinTiles <= 0) e.Add($"{ctx}: natural resource radius/minTiles must be > 0.");
            }
            if (b.Harvest is { } hv)
            {
                if (b.NaturalResource is not null || b.Mining is not null || b.QuarryRange > 0 || b.FetchRadius > 0)
                    e.Add($"{ctx}: harvest cannot be combined with naturalResource, mining, quarryRange or fetchRadius.");
                if (hv.Radius <= 0) e.Add($"{ctx}: harvest radius must be > 0.");
                if (hv.WorkSeconds <= 0) e.Add($"{ctx}: harvest workSeconds must be > 0.");
                if (b.Recipe is not { Inputs.Count: 0, Outputs.Count: > 0 } || hv.WorkSeconds >= b.Recipe.CycleSeconds)
                    e.Add($"{ctx}: harvest needs a recipe without inputs whose cycle is longer than the work time.");
                if (hv.Target == HarvestTarget.Tree && hv.Crop is not null) e.Add($"{ctx}: tree harvest cannot name a crop.");
                if (hv.Target == HarvestTarget.Field)
                {
                    var crop = hv.Crop is null ? null : db.FindCrop(hv.Crop);
                    if (crop is null) e.Add($"{ctx}: field harvest references unknown crop '{hv.Crop}'.");
                    else
                    {
                        if (crop.Fertility != b.RequiredFertility)
                            e.Add($"{ctx}: crop '{crop.Id}' fertility '{crop.Fertility}' differs from requiredFertility '{b.RequiredFertility}'.");
                        if (b.Recipe is { } hr && !hr.Outputs.Any(o => o.Resource == crop.Resource))
                            e.Add($"{ctx}: recipe does not output crop resource '{crop.Resource}'.");
                    }
                }
            }
            if (b.ServiceId is not null && b.ServiceRadius <= 0) e.Add($"{ctx}: service without serviceRadius.");
            // DD-063 special buildings.
            if (b.ExtraServiceIds.Count > 0 && (b.ServiceId is null || b.ExtraServiceIds.Contains(b.ServiceId)
                || b.ExtraServiceIds.Distinct(StringComparer.Ordinal).Count() != b.ExtraServiceIds.Count || b.ExtraServiceIds.Any(string.IsNullOrWhiteSpace)))
                e.Add($"{ctx}: extraServiceIds need a serviceId and must be distinct from it and each other.");
            if (b.MaxPerPlayer < 0 || b.MaxPerSettlement < 0) e.Add($"{ctx}: maxPerPlayer and maxPerSettlement cannot be negative.");
            if (b.SiegePoints < 0) e.Add($"{ctx}: siegePoints cannot be negative.");
            if (b.RequiresTriumphCredit && (!b.Placeable || b.IsSettlementCore))
                e.Add($"{ctx}: requiresTriumphCredit needs a placeable, non-core building.");
            if (b.TaxTolerance is { } tt && (!tierIds.Contains(tt.TierId) || tt.Happiness is <= 0 or > 100 || tt.DurationSeconds <= 0))
                e.Add($"{ctx}: taxTolerance needs a known tier, happiness in (0,100] and durationSeconds > 0.");
            if (b.Unlock is { } u)
            {
                if (!tierIds.Contains(u.TierId)) e.Add($"{ctx}: unlock references unknown tier '{u.TierId}'.");
                if (u.MinResidents < 0) e.Add($"{ctx}: negative unlock residents.");
            }
            if (b.ResidenceTierId is not null && !tierIds.Contains(b.ResidenceTierId) && !factionTierIds.Contains(b.ResidenceTierId))
                e.Add($"{ctx}: unknown residence tier '{b.ResidenceTierId}'.");
            foreach (var s in b.BuildableShips)
            {
                if (!shipIds.Contains(s)) e.Add($"{ctx}: unknown buildable ship '{s}'.");
                else if (b.FactionOnly is not null && db.FindShip(s)!.FactionOnly != b.FactionOnly) e.Add($"{ctx}: a faction shipyard builds only its faction's ships ('{s}').");
            }
            foreach (var (s, factor) in b.ShipBuildTimeFactors)
                if (!b.BuildableShips.Contains(s) || factor <= 0) e.Add($"{ctx}: shipBuildTimeFactors needs a buildable ship and a factor > 0 ('{s}').");
            if (b.FleetLimitBonus < 0) e.Add($"{ctx}: fleetLimitBonus cannot be negative.");
            if (b.Defense is { } d)
            {
                if (d.MaxHealth <= 0) e.Add($"{ctx}: defense maxHealth must be > 0.");
                if (d.Range < 0 || d.Damage < 0 || (d.Range > 0) != (d.Damage > 0))
                    e.Add($"{ctx}: defense range and damage must both be 0 or both be > 0.");
                if (d.CanFire && d.CooldownSeconds <= 0) e.Add($"{ctx}: defense cooldownSeconds must be > 0.");
                if (d.RepairSeconds < 0) e.Add($"{ctx}: defense repairSeconds cannot be negative.");
                if (d.RepairCost is { } rc) CheckCost(ctx + " defense repairCost", rc);
            }
            // DD-071 castles, gates and healing buildings.
            if (b.TrainsUnits != (b.UnitsPerOrder > 0) || b.TrainsUnits != (b.TrainSecondsPerUnit > 0) || b.UnitsPerOrder < 0 || b.TrainSecondsPerUnit < 0)
                e.Add($"{ctx}: trainsUnits needs unitsPerOrder > 0 and trainSecondsPerUnit > 0 (and only then).");
            if (b.TrainsUnits && (b.Defense is null || b.FactionOnly is not null)) e.Add($"{ctx}: a castle needs defense and cannot be a faction building.");
            if (b.Gate && (b.Defense is null || b.IsWarehouse || b.TrainsUnits)) e.Add($"{ctx}: a gate needs defense and is no warehouse or castle.");
            if (b.Gate && b.Footprint.Width % 2 == 0) e.Add($"{ctx}: a gate needs an odd width, its passage is the middle column.");
            if (b.RuinPassable && (b.Defense is null || b.IsWarehouse || b.TrainsUnits)) e.Add($"{ctx}: ruinPassable is for wall pieces with defense, no warehouse or castle.");
            if (b.FactionOnly is not null)
            {
                if (!IsKnownFaction(b.FactionOnly)) e.Add($"{ctx}: unknown factionOnly '{b.FactionOnly}'.");
                if (b.Placeable || b.IsSettlementCore) e.Add($"{ctx}: faction buildings are not placeable and no settlement core.");
            }
            if (b.FactionOnly is null && BuildingGoods(b).Any(g => !tradable.Contains(g)))
                e.Add($"{ctx}: player buildings cannot use non-tradable goods.");
            if (b.IsSettlementCore && !b.IsWarehouse) e.Add($"{ctx}: settlement core must be a warehouse.");
            if (b.IsSettlementCore && b.TerritoryRadius <= 0) e.Add($"{ctx}: settlement core needs a territory radius.");
            if (b.MinTerritoryTiles < 0 || b.MinTerritoryTiles > b.Footprint.Width * b.Footprint.Height)
                e.Add($"{ctx}: minTerritoryTiles must be between 0 and the footprint area.");
            if (b.MinTerritoryTiles > 0 && b.TerritoryRadius <= 0) e.Add($"{ctx}: minTerritoryTiles needs a territory radius.");
            if (string.IsNullOrWhiteSpace(b.VisualId)) e.Add($"{ctx}: visualId missing.");
        }
        if (db.Buildings.Count(b => b.IsSettlementCore) != 1) e.Add("Exactly one settlement core building (Trading Post) is required.");

        foreach (var s in db.Ships)
        {
            var ctx = $"ship '{s.Id}'";
            CheckCost(ctx + " buildCost", s.BuildCost);
            if (s.RepairCost is { } repair) CheckCost(ctx + " repairCost", repair);
            if (s.FactionOnly is not null)
            {
                if (s.FactionOnly != PirateFaction) e.Add($"{ctx}: unknown factionOnly '{s.FactionOnly}'.");
                if (s.ShipyardBuildingId is not null) e.Add($"{ctx}: faction ships have no player shipyard.");
                if (db.Buildings.Any(b => b.FactionOnly is null && b.BuildableShips.Contains(s.Id))) e.Add($"{ctx}: a player shipyard lists a faction ship.");
            }
            else if (s.ShipyardBuildingId is null || db.FindBuilding(s.ShipyardBuildingId) is not { } yard)
                e.Add($"{ctx}: unknown shipyard '{s.ShipyardBuildingId}'.");
            else if (!yard.BuildableShips.Contains(s.Id)) e.Add($"{ctx}: shipyard '{yard.Id}' does not list it.");
            if (s.CargoSlots <= 0 || s.SlotCapacity <= 0 || s.MaxSpeed <= 0 || s.MaxHealth <= 0) e.Add($"{ctx}: invalid stats.");
            if (s.Acceleration <= 0 || s.TurnRateDegreesPerSecond <= 0 || s.DockingRange < 1.5 || s.LoadUnitsPerSecond <= 0 || s.BuildTimeSeconds < 0)
                e.Add($"{ctx}: invalid movement/docking stats.");
            if (s.HullBeam <= 0 || s.HullLength < s.HullBeam) e.Add($"{ctx}: hullLength must be at least hullBeam, both > 0.");
            if (s.Sight < 0 || s.IdleChaseDistance < 0 || (s.Sight > 0) != (s.IdleChaseDistance > 0)
                || (s.Sight > 0 && (s.MaxCannons <= 0 || s.Sight < s.AttackRange)))
                e.Add($"{ctx}: sight and idleChaseDistance belong together, need cannons and sight >= attackRange.");
            if (s.UnitCapacity < 0 || (s.FactionOnly is not null && s.UnitCapacity != 0)) e.Add($"{ctx}: unitCapacity must be >= 0 (0 for faction ships).");
            if (s.Unlock is { } shipUnlock && (!tierIds.Contains(shipUnlock.TierId) || shipUnlock.MinResidents < 0))
                e.Add($"{ctx}: invalid unlock '{shipUnlock.TierId}'.");
        }

        // DD-071 land units.
        var mil = db.Military;
        CheckUnique(e, "unit", db.Units.Concat(mil.FactionUnits).Select(u => u.Id));
        if (db.Units.Count == 0) e.Add("units: at least one unit type is required.");
        foreach (var u in db.Units)
            if (u.FactionOnly is not null) e.Add($"unit '{u.Id}': faction units belong in factionUnits.");
        foreach (var u in mil.FactionUnits)
        {
            if (!IsKnownFaction(u.FactionOnly)) e.Add($"unit '{u.Id}': factionUnits need a known factionOnly.");
            if (u.Unlock is not null || u.Cost.Coins != 0) e.Add($"unit '{u.Id}': faction units have no unlock and cost no coins.");
        }
        if (mil.MaxUnitsPerPlayer <= 0 || mil.TurnRateDegreesPerSecond <= 0) e.Add("units: invalid maxUnitsPerPlayer or turnRateDegreesPerSecond.");
        if (db.Units.Count > 0 && mil.FormationSpacing < 2 * db.Units.Max(u => u.Radius))
            e.Add("units: formationSpacing must be at least twice the largest unit radius.");
        if (mil.TrainingQueueMax <= 0 || mil.HealCapacityPerBuilding <= 0 || mil.HealPercentPerSecond <= 0 || mil.HealEnterDistance <= 0)
            e.Add("units: trainingQueueMax, healCapacityPerBuilding, healPercentPerSecond and healEnterDistance must be > 0.");
        if (mil.DismissWeaponRefundFraction is < 0 or > 1) e.Add("units: dismissWeaponRefundFraction must be in [0, 1].");
        if (mil.TowerUpkeepFreeCount < 0 || mil.TowerUpkeepStepFraction < 0) e.Add("units: tower upkeep scaling cannot be negative.");
        if (mil.IdleChaseDistance <= 0) e.Add("units: idleChaseDistance must be > 0.");
        if (mil.ShipVsUnitMultiplier < 0) e.Add("units: shipVsUnitMultiplier cannot be negative.");
        var ball = mil.Cannonball;
        if (ball.Speed <= 0 || ball.MinFlightSeconds < 0 || ball.MaxBroadsideBalls <= 0 || ball.BroadsideSpread < 0
            || ball.FullDamageRadius < 0 || ball.SplashRadius <= ball.FullDamageRadius || ball.EdgeDamageFraction is < 0 or > 1)
            e.Add("units: invalid cannonball (speed and maxBroadsideBalls > 0, splashRadius > fullDamageRadius >= 0, edgeDamageFraction in [0, 1]).");
        if (mil.CaptureRadius <= 0 || mil.CaptureBaseRate <= 0 || mil.CaptureRatePerExtraUnit < 0 || mil.CaptureMaxRate < mil.CaptureBaseRate)
            e.Add("units: captureRadius and captureBaseRate must be > 0, captureRatePerExtraUnit >= 0, captureMaxRate >= captureBaseRate.");
        if (mil.CaptureDefenderRadius < 0 || mil.CaptureDefenseBuildingRadius < 0 || mil.CaptureDecayPerSecond < 0)
            e.Add("units: capture blocking radii and captureDecayPerSecond cannot be negative.");
        if (db.FindBuilding(mil.TowerBuildingId) is not { Defense.CanFire: true, FactionOnly: null })
            e.Add($"units: towerBuildingId '{mil.TowerBuildingId}' must be a firing player building.");
        foreach (var u in db.Units.Concat(mil.FactionUnits))
        {
            var ctx = $"unit '{u.Id}'";
            CheckCost(ctx + " cost", u.Cost);
            if (u.MaxHealth <= 0 || u.Damage < 0 || u.CooldownSeconds <= 0 || u.Range <= 0 || u.Speed <= 0 || u.UpkeepPerMinute < 0)
                e.Add($"{ctx}: invalid stats.");
            if (u.Radius <= 0 || u.Radius > 0.5) e.Add($"{ctx}: radius must be in (0, 0.5].");
            if (u.Sight < u.Range) e.Add($"{ctx}: sight must be at least the range.");
            if (u.TransportSlots <= 0) e.Add($"{ctx}: transportSlots must be > 0.");
            if (u.VsUnits < 0 || u.VsBuilding < 0 || u.VsShip < 0 || u.VsUnitType.Values.Any(m => m < 0)) e.Add($"{ctx}: negative damage multiplier.");
            foreach (var target in u.VsUnitType.Keys)
                if (db.FindUnit(target) is null) e.Add($"{ctx}: vsUnitType references unknown unit '{target}'.");
            if (u.Unlock is { } unlock && (!tierIds.Contains(unlock.TierId) || unlock.MinResidents < 0))
                e.Add($"{ctx}: invalid unlock '{unlock.TierId}'.");
        }

        foreach (var t in db.Traders)
        {
            var ctx = $"trader '{t.Id}'";
            foreach (var g in t.Goods)
            {
                CheckGood(ctx, g.Resource);
                if (goods.Contains(g.Resource) && !tradable.Contains(g.Resource)) e.Add($"{ctx}: non-tradable good '{g.Resource}'.");
                if (g.BuyPrice <= 0 || g.SellPrice < 0) e.Add($"{ctx}: invalid price for '{g.Resource}'.");
                if (g.SellPrice > g.BuyPrice) e.Add($"{ctx}: sell price above buy price for '{g.Resource}' (arbitrage).");
                if (g.InitialStock < 0 || g.InitialStock > g.MaxStock) e.Add($"{ctx}: invalid stock for '{g.Resource}'.");
            }
            if (t.Goods.Select(g => g.Resource).Distinct().Count() != t.Goods.Count) e.Add($"{ctx}: duplicate goods.");
            if (t.DockSlots <= 0 || t.DockingRange < 1.5) e.Add($"{ctx}: invalid docking.");
        }

        foreach (var s in db.StartingConditions)
        {
            var ctx = $"starting conditions '{s.Id}'";
            var ship = db.FindShip(s.ShipId);
            if (ship is null) e.Add($"{ctx}: unknown ship '{s.ShipId}'.");
            else
            {
                if (s.ShipCargo.Count > ship.CargoSlots) e.Add($"{ctx}: more cargo entries than ship slots.");
                foreach (var c in s.ShipCargo)
                    if (c.Amount > ship.SlotCapacity) e.Add($"{ctx}: cargo '{c.Resource}' {c.Amount} exceeds slot capacity.");
            }
            CheckAmounts(ctx, s.ShipCargo);
            if (s.ShipCargo.Any(c => goods.Contains(c.Resource) && !tradable.Contains(c.Resource))) e.Add($"{ctx}: cargo holds a non-tradable good.");
            if (s.Treasury < 0) e.Add($"{ctx}: negative treasury.");
        }

        var topTierOrder = db.Tiers.Count == 0 ? 0 : db.Tiers.Max(t => t.Order);
        var taxRule = db.Balance.TaxRate;
        foreach (var a in db.AiDifficulties)
        {
            var ctx = $"ai difficulty '{a.Id}'";
            if (string.IsNullOrWhiteSpace(a.Name)) e.Add($"{ctx}: name required.");
            if (a.DecisionIntervalSeconds <= 0) e.Add($"{ctx}: decisionIntervalSeconds must be > 0.");
            if (a.MaxParallelConstructions < 1) e.Add($"{ctx}: maxParallelConstructions must be >= 1.");
            if (a.TargetTaxRatePercent < taxRule.MinPercent || a.TargetTaxRatePercent > taxRule.MaxPercent
                || taxRule.StepPercent > 0 && (a.TargetTaxRatePercent - taxRule.MinPercent) % taxRule.StepPercent != 0)
                e.Add($"{ctx}: targetTaxRatePercent must be a valid tax rate.");
            if (a.ReserveCoins < 0) e.Add($"{ctx}: reserveCoins cannot be negative.");
            if (a.SecondSettlementMinResidents < 0) e.Add($"{ctx}: secondSettlementMinResidents cannot be negative.");
            if (a.ReactionDelaySeconds < 0) e.Add($"{ctx}: reactionDelaySeconds cannot be negative.");
            if (a.MaxTierOrder < 0 || a.MaxTierOrder > topTierOrder) e.Add($"{ctx}: maxTierOrder must be in [0,{topTierOrder}].");
            if (a.MaxProductionIslands < 0) e.Add($"{ctx}: maxProductionIslands cannot be negative.");
            if (a.ExtraTradeShips < 0) e.Add($"{ctx}: extraTradeShips cannot be negative.");
            if (a.UltimatumOpinion is < 0 or > 100) e.Add($"{ctx}: ultimatumOpinion must be in [0,100].");
            if (a.GarrisonScale <= 0 || a.GarrisonScale > 5) e.Add($"{ctx}: garrisonScale must be in (0,5].");
            if (a.AttackDelaySeconds < 0) e.Add($"{ctx}: attackDelaySeconds cannot be negative.");
            if (a.AttackForceSize < 0) e.Add($"{ctx}: attackForceSize cannot be negative.");
            if (a.AttackCooldownSeconds < 0) e.Add($"{ctx}: attackCooldownSeconds cannot be negative.");
            if (a.Warships < 0) e.Add($"{ctx}: warships cannot be negative.");
        }

        foreach (var v in db.VictoryConditions)
        {
            if (v.HasTarget)
            {
                if (v.DefaultTarget <= 0) e.Add($"victory '{v.Id}': target must be > 0.");
                if (v.HasTargetRange)
                {
                    if (v.MinTarget <= 0 || v.MaxTarget < v.MinTarget) e.Add($"victory '{v.Id}': needs 0 < minTarget <= maxTarget.");
                    else if (v.DefaultTarget < v.MinTarget || v.DefaultTarget > v.MaxTarget)
                        e.Add($"victory '{v.Id}': defaultTarget must be in [{v.MinTarget},{v.MaxTarget}].");
                }
                if (v.TargetStep < 0) e.Add($"victory '{v.Id}': targetStep cannot be negative.");
            }
            else if (v.DefaultTarget != 0 || v.HasTargetRange || v.TargetStep != 0)
                e.Add($"victory '{v.Id}': this type has no target.");
            if (v.Type == VictoryType.SettlerResidents && (v.TierId is null || db.FindTier(v.TierId) is null))
                e.Add($"victory '{v.Id}': unknown tierId '{v.TierId}'.");
        }

        var bal = db.Balance;
        if (bal.GameSpeeds.Count == 0 || bal.GameSpeeds.Any(s => s < 0) || !bal.GameSpeeds.Contains(0))
            e.Add("balance: gameSpeeds must be non-negative and contain 0 (pause).");
        if (!bal.GameSpeeds.Contains(bal.DefaultGameSpeed) || bal.DefaultGameSpeed == 0) e.Add("balance: defaultGameSpeed invalid.");
        if (bal.PopulationIntervalSeconds <= 0 || bal.FinanceIntervalSeconds <= 0 || bal.TraderRestockIntervalSeconds <= 0)
            e.Add("balance: intervals must be > 0.");
        if (bal.TraderRestStockShare is <= 0 or > 1 || bal.TraderSurplusDrainFactor is < 0 or > 1)
            e.Add("balance: traderRestStockShare must be in (0,1] and traderSurplusDrainFactor in [0,1].");
        if (bal.SmallMountainReserve <= 0 || bal.LargeMountainReserve < bal.SmallMountainReserve || bal.LargeMountainMinTiles <= 0)
            e.Add("balance: mountain reserves must be > 0 (large ≥ small) and largeMountainMinTiles > 0.");
        if (bal.BrownSoilGrowthFactor < 1) e.Add("balance: brownSoilGrowthFactor must be ≥ 1.");
        if (bal.TradingPostTiers.Count == 0) e.Add("balance: tradingPostTiers must not be empty.");
        for (var i = 0; i < bal.TradingPostTiers.Count; i++)
        {
            var t = bal.TradingPostTiers[i];
            var ctx = $"balance tradingPostTiers[{i}]";
            if (t.StorageCapacity <= 0) e.Add($"{ctx}: storageCapacity must be > 0.");
            if (i > 0 && t.StorageCapacity <= bal.TradingPostTiers[i - 1].StorageCapacity) e.Add($"{ctx}: storageCapacity must grow with the tier.");
            if (t.TradeOfferSlots < 0 || (i > 0 && t.TradeOfferSlots < bal.TradingPostTiers[i - 1].TradeOfferSlots))
                e.Add($"{ctx}: tradeOfferSlots must be >= 0 and must not shrink with the tier.");
            if (i == 0)
            {
                if (t.UpgradeCost is not null || t.Unlock is not null) e.Add($"{ctx}: the first tier has no upgradeCost or unlock.");
                continue;
            }
            if (t.UpgradeCost is null) e.Add($"{ctx}: upgradeCost required.");
            else CheckCost(ctx + " upgradeCost", t.UpgradeCost);
            if (t.Unlock is { } u)
            {
                if (db.FindTier(u.TierId) is null) e.Add($"{ctx}: unknown unlock tierId '{u.TierId}'.");
                if (u.MinResidents < 0) e.Add($"{ctx}: unlock minResidents must be >= 0.");
            }
        }
        CheckCost("balance roadCost", bal.RoadCost);
        CheckCost("balance quayCost", bal.QuayCost);
        CheckCost("balance bridgeCost", bal.BridgeCost);
        CheckCost("balance stoneBridgeCost", bal.StoneBridgeCost);
        // DD-058 paved road and plazas.
        foreach (var (key, rt) in new[] { ("pavedRoad", bal.PavedRoad), ("plaza1", bal.Plaza1), ("plaza2", bal.Plaza2), ("plaza3", bal.Plaza3) })
        {
            var ctx = "balance " + key;
            if (string.IsNullOrWhiteSpace(rt.Name)) e.Add($"{ctx}: name required.");
            CheckCost(ctx + " cost", rt.Cost);
            if (rt.SpeedFactor is < 1 or > 2.5) e.Add($"{ctx}: speedFactor must be in [1,2.5].");
            if (rt.Unlock is { } u)
            {
                if (db.FindTier(u.TierId) is null) e.Add($"{ctx}: unknown unlock tierId '{u.TierId}'.");
                if (u.MinResidents < 0) e.Add($"{ctx}: unlock minResidents must be >= 0.");
            }
        }
        CheckCost("balance treePlantCost", bal.TreePlantCost);
        if (bal.TreeGrowthSeconds <= 0) e.Add("balance: treeGrowthSeconds must be > 0.");
        // DD-049 fire and plague.
        if (bal.FireCheckIntervalSeconds <= 0 || bal.PlagueCheckIntervalSeconds <= 0)
            e.Add("balance: fire and plague check intervals must be > 0.");
        if (bal.FireIgnitionChancePerBuildingPerMinute is < 0 or > 1 || bal.PlagueOutbreakChancePerResidencePerMinute is < 0 or > 1
            || bal.PlagueSpreadChance is < 0 or > 1 || bal.PlagueResidentLossFraction is < 0 or > 1)
            e.Add("balance: fire and plague chances and the plague resident loss must be in [0,1].");
        if (bal.FireSpreadSeconds <= 0 || bal.FireBurnDownSeconds <= bal.FireSpreadSeconds)
            e.Add("balance: fireSpreadSeconds must be > 0 and shorter than fireBurnDownSeconds.");
        if (bal.FireExtinguishSeconds <= 0) e.Add("balance: fireExtinguishSeconds must be > 0.");
        if (bal.PlagueSpreadRadius < 0 || bal.PlagueHealSecondsWithDoctor <= 0 || bal.PlagueDurationSeconds <= bal.PlagueHealSecondsWithDoctor)
            e.Add("balance: plague spread radius must be >= 0, heal time > 0 and the duration longer than the heal time.");
        if (bal.PlagueImmunitySeconds < 0) e.Add("balance: plagueImmunitySeconds must be >= 0.");
        if (bal.PlagueHappinessPenalty is < 0 or > 100) e.Add("balance: plagueHappinessPenalty must be in [0,100].");
        // DD-059 emigration and decay.
        if (bal.EmigrationHappinessThreshold is < 0 or > 100 || bal.EmigrationDelaySeconds < 0
            || bal.EmigrationFractionPerInterval is < 0 or > 1 || bal.ResidenceDecaySeconds <= 0)
            e.Add("balance: emigration threshold must be in [0,100], delay >= 0, fraction in [0,1] and residenceDecaySeconds > 0.");
        if (!services.Contains(bal.FireStationServiceId)) e.Add($"balance: fireStationServiceId '{bal.FireStationServiceId}' is provided by no building.");
        if (!services.Contains(bal.DoctorServiceId)) e.Add($"balance: doctorServiceId '{bal.DoctorServiceId}' is provided by no building.");
        if (bal.DebtLimit > 0) e.Add("balance: debtLimit must be <= 0.");
        if (bal.TaxRate.MinPercent > bal.TaxRate.DefaultPercent || bal.TaxRate.DefaultPercent > bal.TaxRate.MaxPercent)
            e.Add("balance: tax rate default outside min/max.");
        foreach (var f in new[] { bal.DemolishRefundFraction, bal.RoadRemoveRefundFraction, bal.ShipBuildCancelRefundFraction })
            if (f is < 0 or > 1) e.Add("balance: refund fractions must be in [0,1].");
        if (bal.CarrierSpeedTilesPerSecond <= 0 || bal.CarrierCapacity <= 0) e.Add("balance: carrier speed and capacity must be > 0.");
        if (bal.HarbourDockSlots <= 0 || bal.ShipyardMaxQueue <= 0 || bal.ShipUpkeepIntervalSeconds <= 0) e.Add("balance: harbour/shipyard/ship upkeep settings must be > 0.");
        if (bal.FleetLimitBase <= 0 || bal.FleetLimitMax < bal.FleetLimitBase) e.Add("balance: fleetLimitBase must be > 0 and <= fleetLimitMax.");
        if (bal.ShipFullLoadSlowdown is < 0 or >= 1) e.Add("balance: shipFullLoadSlowdown must be in [0,1).");
        if (bal.TradeOfferMinPriceFactor is <= 0 or > 1 || bal.TradeOfferMaxPriceFactor < 1)
            e.Add("balance: tradeOfferMinPriceFactor must be in (0,1] and tradeOfferMaxPriceFactor >= 1.");
        if (bal.MarketRateTons <= 0 || bal.MarketRateMinutes <= 0) e.Add("balance: marketRateTons and marketRateMinutes must be > 0.");
        // DD-062 market cart.
        var mc = bal.MarketCart;
        CheckCost("balance marketCart cost", mc.Cost);
        if (mc.CargoSlots is < 1 or > 8 || mc.SlotCapacity <= 0 || mc.SpeedTilesPerSecond <= 0
            || mc.OffRoadSpeedFactor is <= 0 or > 1 || mc.TradeRange is < 1 or > 8 || mc.LoadUnitsPerSecond <= 0)
            e.Add("balance: marketCart needs cargoSlots in [1,8], slotCapacity > 0, speed > 0, offRoadSpeedFactor in (0,1], tradeRange in [1,8] and loadUnitsPerSecond > 0.");
        // DD-063 monument unlock.
        var mu = bal.MonumentUnlock;
        if (db.FindTier(mu.TierId) is null || mu.MinResidents < 0 || mu.MinHappiness is < 0 or > 100 || mu.Seconds < 0)
            e.Add("balance: monumentUnlock needs a known tierId, minResidents >= 0, minHappiness in [0,100] and seconds >= 0.");
        if (db.FindStartingConditions(bal.DefaultStartingConditionsId) is null) e.Add("balance: unknown defaultStartingConditionsId.");
        if (db.FindVictoryCondition(bal.DefaultVictoryConditionId) is null) e.Add("balance: unknown defaultVictoryConditionId.");
        if (db.FindAiDifficulty(bal.DefaultAiDifficultyId) is null) e.Add("balance: unknown defaultAiDifficultyId.");

        ValidatePirates(db, e, CheckCost, CheckAmounts);
        ValidateNatives(db, e, tradable, CheckAmounts);

        foreach (var m in db.Maps) ValidateMap(db, m, e);

        return e;
    }

    /// <summary>DD-069: <see cref="ShipDefinition.FactionOnly"/> value of pirate content.</summary>
    public const string PirateFaction = "pirates";

    private static void ValidatePirates(ContentDatabase db, List<string> e, Action<string, CostDefinition> checkCost,
        Action<string, IEnumerable<ResourceAmount>, bool> checkAmounts)
    {
        var p = db.Pirates;
        CheckUnique(e, "pirate crew", p.Crews.Select(c => c.Id));
        if (p.Crews.Count is < 1 or > SimConstants.MaxPirateCrews)
            e.Add($"pirates: 1 to {SimConstants.MaxPirateCrews} crews are required.");
        foreach (var c in p.Crews)
        {
            if (string.IsNullOrWhiteSpace(c.Name) || string.IsNullOrWhiteSpace(c.Emblem)) e.Add($"pirate crew '{c.Id}': name and emblem are required.");
            if (!IsHexColor(c.Color)) e.Add($"pirate crew '{c.Id}': color must be \"#RRGGBB\".");
        }

        if (p.CrewCounts.Count == 0 || p.CrewCounts[0].MinMapSide != 0) e.Add("pirates: crewCounts must start at minMapSide 0.");
        for (var i = 0; i < p.CrewCounts.Count; i++)
        {
            var cc = p.CrewCounts[i];
            if (cc.Crews < 1 || cc.Crews > p.Crews.Count) e.Add($"pirates: crewCounts[{i}] crews must be in [1, crew definitions].");
            if (i > 0 && (cc.MinMapSide <= p.CrewCounts[i - 1].MinMapSide || cc.Crews < p.CrewCounts[i - 1].Crews))
                e.Add("pirates: crewCounts must ascend by minMapSide with non-decreasing crews.");
        }
        if (p.PlagueExtraCrews < 0) e.Add("pirates: plagueExtraCrews cannot be negative.");

        var a = p.Activation;
        if (a.MinResidents < 0 || a.MinSeconds < 0 || a.StaggerSeconds < 0 || a.ReturnDelaySeconds < 0)
            e.Add("pirates: activation values cannot be negative.");

        var w = p.Wave;
        var pirateShip = db.FindShip(w.PirateShipId);
        var settlerShip = db.FindShip(w.SettlerShipId);
        if (pirateShip?.FactionOnly != PirateFaction) e.Add($"pirates: wave pirateShipId '{w.PirateShipId}' must be a pirate ship.");
        if (settlerShip?.FactionOnly != PirateFaction) e.Add($"pirates: wave settlerShipId '{w.SettlerShipId}' must be a pirate ship.");
        if (w.PirateShips < 0 || w.SettlerShips < 1 || w.Treasury < 0 || w.MountedCannonsPerShip < 0)
            e.Add("pirates: wave needs pirateShips >= 0, settlerShips >= 1, treasury >= 0 and mountedCannonsPerShip >= 0.");
        checkAmounts("pirates wave cargo", w.Cargo, false);
        if (w.Cargo.Select(c => c.Resource).Distinct().Count() != w.Cargo.Count) e.Add("pirates: wave cargo has duplicate goods.");
        var cannons = w.Cargo.Where(c => c.Resource == "cannons").Sum(c => c.Amount);
        var mounted = w.PirateShips * w.MountedCannonsPerShip;
        if (mounted > cannons) e.Add("pirates: wave mounts more cannons than its cargo holds.");
        if (pirateShip is not null && w.MountedCannonsPerShip > pirateShip.MaxCannons) e.Add("pirates: mountedCannonsPerShip exceeds the pirate ship's maxCannons.");
        if (settlerShip is not null)
        {
            var slots = 0;
            foreach (var c in w.Cargo)
            {
                var amount = c.Resource == "cannons" ? c.Amount - mounted : c.Amount;
                if (amount > 0) slots += (amount + settlerShip.SlotCapacity - 1) / settlerShip.SlotCapacity;
            }
            if (slots > settlerShip.CargoSlots * w.SettlerShips) e.Add("pirates: wave cargo does not fit the settler ships.");
        }

        if (p.NestSite.MinDistanceFromHomes < 0) e.Add("pirates: nestSite minDistanceFromHomes cannot be negative.");
        for (var i = 0; i < p.NestSite.RelaxedHomeDistances.Count; i++)
        {
            var d = p.NestSite.RelaxedHomeDistances[i];
            var previous = i == 0 ? p.NestSite.MinDistanceFromHomes : p.NestSite.RelaxedHomeDistances[i - 1];
            if (d < 0 || d >= previous) e.Add("pirates: nestSite relaxedHomeDistances must be >= 0 and descend below minDistanceFromHomes.");
        }
        var rv = p.Revier;
        if (rv.ZoneMaxDistance is < 1 or > 1000) e.Add("pirates: revier zoneMaxDistance must be in [1, 1000].");
        if (rv.WaterBudget <= 0) e.Add("pirates: revier waterBudget must be > 0.");
        if (rv.StageBudgetFactors.Count == 0 || rv.StageBudgetFactors.Any(f => f <= 0)
            || rv.StageBudgetFactors.Zip(rv.StageBudgetFactors.Skip(1)).Any(x => x.Second < x.First))
            e.Add("pirates: revier stageBudgetFactors must be non-empty, > 0 and non-decreasing.");
        if (rv.StageMaxReach.Count == 0 || rv.StageMaxReach.Any(r => r <= 0)
            || rv.StageMaxReach.Zip(rv.StageMaxReach.Skip(1)).Any(x => x.Second < x.First))
            e.Add("pirates: revier stageMaxReach must be non-empty, > 0 and non-decreasing.");
        var nest = db.FindBuilding(p.NestBuildingId);
        var core = db.Buildings.FirstOrDefault(x => x.IsSettlementCore);
        if (nest is null || nest.FactionOnly != PirateFaction || nest.Defense is null || !nest.IsWarehouse || nest.TerritoryRadius <= 0)
            e.Add($"pirates: nestBuildingId '{p.NestBuildingId}' must be a pirate warehouse with defense and territory.");
        else if (core is not null && nest.Footprint != core.Footprint)
            e.Add("pirates: the nest building needs the Trading Post footprint (same founding rules).");
        if (p.Destruction.LootShipRadius < 0) e.Add("pirates: destruction lootShipRadius cannot be negative.");
        if (p.RevierRadius <= 0) e.Add("pirates: revierRadius must be > 0.");

        if (p.NestStages.Count == 0) e.Add("pirates: nestStages must not be empty.");
        for (var i = 0; i < p.NestStages.Count; i++)
        {
            var s = p.NestStages[i];
            var ctx = $"pirates nest stage {i + 1} '{s.Name}'";
            if (string.IsNullOrWhiteSpace(s.Name)) e.Add($"{ctx}: name is required.");
            if (i == 0 && (s.UpgradeCost is not null || s.MinAgeSeconds != 0)) e.Add($"{ctx}: stage I has no upgrade cost and minAgeSeconds 0.");
            if (i > 0 && s.UpgradeCost is null) e.Add($"{ctx}: needs an upgradeCost.");
            if (s.UpgradeCost is { } cost) checkCost(ctx + " upgradeCost", cost);
            if (s.StorageCapacity <= 0 || s.MaxHuts < 0 || s.MaxTowers < 0 || s.MaxShips < 0 || s.MaxShipsPlague < s.MaxShips)
                e.Add($"{ctx}: needs storageCapacity > 0, caps >= 0 and maxShipsPlague >= maxShips.");
            var kontor = db.FindBuilding(s.BuildingId);
            if (i == 0 && s.BuildingId != p.NestBuildingId) e.Add($"{ctx}: stage I building must be the nestBuildingId.");
            if (kontor is null || kontor.FactionOnly != PirateFaction || kontor.Defense is null || !kontor.IsWarehouse
                || kontor.TerritoryRadius <= 0 || (nest is not null && (kontor.Footprint != nest.Footprint || kontor.TerritoryRadius != nest.TerritoryRadius)))
                e.Add($"{ctx}: building '{s.BuildingId}' must be a pirate warehouse with defense and the nest building's footprint and territory.");
            if (i > 0)
            {
                var prev = p.NestStages[i - 1];
                var prevHealth = db.FindBuilding(prev.BuildingId)?.Defense?.MaxHealth ?? 0;
                if (s.MinAgeSeconds < prev.MinAgeSeconds || (kontor?.Defense?.MaxHealth ?? 0) < prevHealth || s.StorageCapacity < prev.StorageCapacity
                    || s.MaxHuts < prev.MaxHuts || s.MaxTowers < prev.MaxTowers || s.MaxShips < prev.MaxShips || s.MaxShipsPlague < prev.MaxShipsPlague)
                    e.Add($"{ctx}: stages must not shrink compared to the previous stage.");
            }
        }
        if (p.NestStages.Select(s => s.BuildingId).Distinct(StringComparer.Ordinal).Count() != p.NestStages.Count)
            e.Add("pirates: every nest stage needs its own building.");

        var n = p.Nest;
        var stageTowerHealth = db.FindBuilding(n.TowerBuildingId)?.Defense?.MaxHealth ?? 0;
        foreach (var s in p.NestStages)
        {
            if (s.TowerBuildingId is not { } towerId) continue;
            var st = db.FindBuilding(towerId);
            if (st is null || st.FactionOnly != PirateFaction || st.Defense is not { CanFire: true } || p.NestStages.Any(x => x.BuildingId == towerId))
                e.Add($"pirates nest stage '{s.Name}': towerBuildingId '{towerId}' must be a firing pirate building other than a nest Kontor.");
            else if (st.Defense.MaxHealth < stageTowerHealth)
                e.Add($"pirates nest stage '{s.Name}': towerBuildingId '{towerId}' must not be weaker than the previous stage's tower.");
            else stageTowerHealth = st.Defense.MaxHealth;
        }
        var hut = db.FindBuilding(n.HutBuildingId);
        if (hut is null || hut.FactionOnly != PirateFaction || hut.ResidenceTierId is null) e.Add($"pirates: nest hutBuildingId '{n.HutBuildingId}' must be a pirate residence.");
        else if (db.FindTier(hut.ResidenceTierId)?.Needs.Any(x => x.Kind == NeedKind.Good && x.Target == n.RumResource) != true)
            e.Add($"pirates: nest rumResource '{n.RumResource}' must be a goods need of the hut's tier.");
        var tower = db.FindBuilding(n.TowerBuildingId);
        if (tower is null || tower.FactionOnly != PirateFaction || tower.Defense is not { CanFire: true }) e.Add($"pirates: nest towerBuildingId '{n.TowerBuildingId}' must be a firing pirate building.");
        if (n.StepSeconds <= 0 || n.MaxRoadTiles < 0) e.Add("pirates: nest stepSeconds must be > 0 and maxRoadTiles >= 0.");
        if (n.BuildList.Count == 0) e.Add("pirates: nest buildList must not be empty.");
        if (n.BuildList.Count(x => x.Upgrade) > 1) e.Add("pirates: nest buildList has more than one upgrade entry.");
        for (var i = 0; i < n.BuildList.Count; i++)
        {
            var x = n.BuildList[i];
            var ctx = $"pirates nest buildList[{i}]";
            if ((x.Building is not null ? 1 : 0) + (x.Ship is not null ? 1 : 0) + (x.Upgrade ? 1 : 0) != 1)
                e.Add($"{ctx}: needs exactly one of building, ship or upgrade.");
            if (x.Count < 0 || x.MinStage < 1 || x.MinStage > p.NestStages.Count) e.Add($"{ctx}: count >= 0 and minStage in 1..{p.NestStages.Count}.");
            if (x.Building is not null)
            {
                var bd = db.FindBuilding(x.Building);
                if (bd is null || bd.FactionOnly != PirateFaction || p.NestStages.Any(s => s.BuildingId == x.Building))
                    e.Add($"{ctx}: '{x.Building}' must be a pirate building other than a nest Kontor.");
                else if (x.Count == 0 && x.Building != n.HutBuildingId && x.Building != n.TowerBuildingId)
                    e.Add($"{ctx}: count 0 (up to the stage cap) only works for the hut and the tower.");
            }
            if (x.Ship is not null && (db.FindShip(x.Ship) is not { } sd || sd.FactionOnly != PirateFaction
                || p.NestStages.Any(s => db.FindBuilding(s.BuildingId)?.BuildableShips.Contains(x.Ship) != true)))
                e.Add($"{ctx}: '{x.Ship}' must be a pirate ship every nest Kontor can build.");
        }
        foreach (var t in n.Throttles)
        {
            if (db.FindBuilding(t.Building) is not { Recipe: not null } tb || tb.FactionOnly != PirateFaction)
                e.Add($"pirates: nest throttle '{t.Building}' must be a pirate production building.");
            if (t.InputReserve < 0 || t.OutputCap <= 0) e.Add($"pirates: nest throttle '{t.Building}' needs inputReserve >= 0 and outputCap > 0.");
        }

        var r = p.Raid;
        if (r.WarningDistance < 0 || r.PlunderSeconds <= 0 || r.PlunderShare is <= 0 or > 1 || r.AbortArmedShipRadius < 0 || r.CooldownSeconds < 0)
            e.Add("pirates: raid needs plunderSeconds > 0, plunderShare in (0,1] and non-negative distances and cooldown.");
        if (r.HomeRaidCooldownSeconds < r.CooldownSeconds) e.Add("pirates: raid homeRaidCooldownSeconds must be >= cooldownSeconds.");
        var b = p.Behaviour;
        if (b.SightRadius <= 0 || b.RetreatHealthFraction is < 0 or >= 1 || b.SurrenderImmunitySeconds < 0)
            e.Add("pirates: behaviour needs sightRadius > 0, retreatHealthFraction in [0,1) and surrenderImmunitySeconds >= 0.");
        if (b.DecisionSeconds <= 0 || b.LeashMargin < 0 || b.PatrolRadiusFactor is <= 0 or > 1 || b.RepairWaitSeconds < 0)
            e.Add("pirates: behaviour needs decisionSeconds > 0, leashMargin >= 0, patrolRadiusFactor in (0,1] and repairWaitSeconds >= 0.");
        var cl = p.Clash;
        if (cl.HealthFloorFraction is <= 0 or >= 1 || cl.ImmunitySeconds < 0 || cl.NotifyRadius < 0)
            e.Add("pirates: clash needs healthFloorFraction in (0,1) and non-negative immunity/notify values.");
        if (p.Fence.SurplusValueThreshold <= 0 || p.Fence.NestSalePriceFactor is <= 0 or > 1)
            e.Add("pirates: fence needs surplusValueThreshold > 0 and nestSalePriceFactor in (0,1].");
        if (p.Fence.ReturnFireSeconds < 0) e.Add("pirates: fence needs returnFireSeconds >= 0.");
        foreach (var s in p.Fence.SafetyStock)
            if (db.FindResource(s.Resource) is not { IsCurrency: false } || s.Amount <= 0)
                e.Add($"pirates: fence safety stock '{s.Resource}' must be a known good with amount > 0.");
        if (p.Tribute.BaseCoins < 0 || p.Tribute.CoinsPerResident < 0 || p.Tribute.DurationSeconds <= 0)
            e.Add("pirates: tribute needs non-negative prices and durationSeconds > 0.");
        if (p.Contract.Coins < 0 || p.Contract.DurationSeconds <= 0) e.Add("pirates: contract needs coins >= 0 and durationSeconds > 0.");
        if (p.Intel.RumorRadiusFactor < 1 || p.Intel.SurveyRadius <= 0) e.Add("pirates: intel needs rumorRadiusFactor >= 1 and surveyRadius > 0.");
        if (b.SurrenderRangeMargin < 0) e.Add("pirates: behaviour needs surrenderRangeMargin >= 0.");
        if (p.Visit.ParleyRadius < 0) e.Add("pirates: visit needs parleyRadius >= 0.");
    }

    /// <summary>DD-083: <see cref="BuildingDefinition.FactionOnly"/> value of native content.</summary>
    public const string NativeFaction = "natives";

    private static bool IsKnownFaction(string? faction) => faction is PirateFaction or NativeFaction;

    /// <summary>Goods a building costs (build and repair) or consumes and produces.</summary>
    private static IEnumerable<string> BuildingGoods(BuildingDefinition b) =>
        b.BuildCost.Goods.Select(g => g.Resource)
            .Concat(b.Defense?.RepairCost?.Goods.Select(g => g.Resource) ?? [])
            .Concat(b.Recipe?.Inputs.Select(g => g.Resource) ?? [])
            .Concat(b.Recipe?.Outputs.Select(g => g.Resource) ?? []);

    /// <summary>DD-083: natives.json and the native faction content. The village is a closed economy: everything it
    /// builds with, consumes or offers comes out of a native building.</summary>
    private static void ValidateNatives(ContentDatabase db, List<string> e, HashSet<string> tradable,
        Action<string, IEnumerable<ResourceAmount>, bool> checkAmounts)
    {
        var n = db.Natives;
        var nativeBuildings = db.Buildings.Where(b => b.FactionOnly == NativeFaction).ToList();
        var produced = nativeBuildings.SelectMany(b => b.Recipe?.Outputs.Select(o => o.Resource) ?? [])
            .ToHashSet(StringComparer.Ordinal);
        bool IsNative(string id) => db.FindBuilding(id)?.FactionOnly == NativeFaction;

        if (n.TribeNames.Count == 0 || n.TribeNames.Any(string.IsNullOrWhiteSpace)) e.Add("natives: tribeNames must be non-empty names.");
        if (!IsHexColor(n.Color)) e.Add("natives: color must be \"#RRGGBB\".");

        var c = n.Count;
        if (c.ManyDivisor < 1 || c.NormalDivisor < c.ManyDivisor || c.FewDivisor < c.NormalDivisor)
            e.Add("natives: count divisors must be >= 1 with fewDivisor >= normalDivisor >= manyDivisor.");
        if (c.Min < 0 || c.MaxCandidateShare is <= 0 or > 1) e.Add("natives: count needs min >= 0 and maxCandidateShare in (0,1].");

        var s = n.Site;
        if (s.MinDistanceFromHomes < 0) e.Add("natives: site minDistanceFromHomes cannot be negative.");
        for (var i = 0; i < s.RelaxedHomeDistances.Count; i++)
        {
            var previous = i == 0 ? s.MinDistanceFromHomes : s.RelaxedHomeDistances[i - 1];
            if (s.RelaxedHomeDistances[i] < 0 || s.RelaxedHomeDistances[i] >= previous)
                e.Add("natives: site relaxedHomeDistances must be >= 0 and descend below minDistanceFromHomes.");
        }
        if (s.CoastalChiefHutMaxWaterDistance < 1 || s.MaxCoastDistance < s.CoastalChiefHutMaxWaterDistance)
            e.Add("natives: site needs coastalChiefHutMaxWaterDistance >= 1 and maxCoastDistance >= it.");

        var v = n.Village;
        var chief = db.FindBuilding(v.ChiefHutBuildingId);
        if (chief is null || chief.FactionOnly != NativeFaction || !chief.IsWarehouse || chief.Defense is null
            || chief.TerritoryRadius is < 1 or > 8 || chief.MaxPerSettlement != 1)
            e.Add($"natives: chiefHutBuildingId '{v.ChiefHutBuildingId}' must be a native warehouse with defense, territoryRadius 1..8 and maxPerSettlement 1.");
        var hut = db.FindBuilding(v.HutBuildingId);
        var tier = hut?.ResidenceTierId is { } tierId ? db.FindTier(tierId) : null;
        if (hut is null || hut.FactionOnly != NativeFaction || tier?.FactionOnly != NativeFaction)
            e.Add($"natives: hutBuildingId '{v.HutBuildingId}' must be a residence of a native tier.");
        if (v.StartHuts < 1 || v.MaxHuts < v.StartHuts) e.Add("natives: village needs startHuts >= 1 and maxHuts >= startHuts.");
        if (v.StorageCapacity <= 0 || v.StepSeconds <= 0 || v.MaxPathTiles < 0)
            e.Add("natives: village needs storageCapacity > 0, stepSeconds > 0 and maxPathTiles >= 0.");
        foreach (var b in v.StartBuildings)
            if (!IsNative(b.Building) || b.Building == v.ChiefHutBuildingId || b.Building == v.HutBuildingId || b.Count < 1)
                e.Add($"natives: start building '{b.Building}' must be another native building with count >= 1.");
        checkAmounts("natives village startStock", v.StartStock, false);
        if (v.StartStock.Any(a => a.Amount > v.StorageCapacity)) e.Add("natives: startStock exceeds the village storageCapacity.");
        if (v.BuildGoods.Count == 0) e.Add("natives: village buildGoods must not be empty.");
        foreach (var g in v.BuildGoods)
            if (!produced.Contains(g)) e.Add($"natives: build good '{g}' is produced by no native building.");
        for (var i = 0; i < v.BuildList.Count; i++)
        {
            var x = v.BuildList[i];
            var ctx = $"natives village buildList[{i}]";
            if ((x.Building is not null ? 1 : 0) + (x.OfferField ? 1 : 0) + (x.OfferProcessor ? 1 : 0) != 1)
                e.Add($"{ctx}: needs exactly one of building, offerField or offerProcessor.");
            if (x.Building is not null && (!IsNative(x.Building) || x.Building == v.ChiefHutBuildingId))
                e.Add($"{ctx}: '{x.Building}' must be a native building other than the chief hut.");
            if (x.Count < 0 || (x.Count == 0 && x.Building != v.HutBuildingId)) e.Add($"{ctx}: count >= 0 (0 only for the hut).");
            if (x.Alternative is not null && (!IsNative(x.Alternative) || x.Alternative == v.ChiefHutBuildingId
                || x.Alternative == v.HutBuildingId || x.Alternative == x.Building))
                e.Add($"{ctx}: alternative '{x.Alternative}' must be another native workshop.");
        }
        if (v.BuildList.Count == 0) e.Add("natives: village buildList must not be empty.");
        checkAmounts("natives village stockReserve", v.StockReserve, false);
        if (v.StockReserve.Any(a => a.Amount > v.StorageCapacity)) e.Add("natives: stockReserve exceeds the village storageCapacity.");
        if (v.FieldsPerFieldBuilding < 1) e.Add("natives: village fieldsPerFieldBuilding must be >= 1.");
        foreach (var th in v.Throttles)
            if (db.FindBuilding(th.Building) is not { Recipe: not null } tb || tb.FactionOnly != NativeFaction || th.InputReserve < 0 || th.OutputCap < 1)
                e.Add($"natives: throttle '{th.Building}' must be a native production building with inputReserve >= 0 and outputCap >= 1.");

        // Native buildings cost only goods the village makes itself, never coins.
        foreach (var b in nativeBuildings)
        {
            var costs = b.BuildCost.Goods.Concat(b.Defense?.RepairCost?.Goods ?? []);
            if (b.BuildCost.Coins != 0 || b.Defense?.RepairCost?.Coins > 0 || costs.Any(g => !v.BuildGoods.Contains(g.Resource)))
                e.Add($"natives: building '{b.Id}' may only cost the village buildGoods.");
            foreach (var input in b.Recipe?.Inputs ?? [])
                if (!produced.Contains(input.Resource)) e.Add($"natives: building '{b.Id}' input '{input.Resource}' is produced by no native building.");
            if (b.UpkeepPerMinute != 0) e.Add($"natives: building '{b.Id}' has no upkeep.");
        }

        if (n.Offers.Count == 0) e.Add("natives: offers must not be empty.");
        if (n.Offers.Select(o => o.Fertility).Distinct(StringComparer.Ordinal).Count() != n.Offers.Count) e.Add("natives: one offer per fertility.");
        foreach (var o in n.Offers)
        {
            var ctx = $"natives offer '{o.Resource}'";
            if (db.FindFertility(o.Fertility) is null) e.Add($"{ctx}: unknown fertility '{o.Fertility}'.");
            if (!tradable.Contains(o.Resource)) e.Add($"{ctx}: the offered good must be tradable.");
            var field = db.FindBuilding(o.FieldBuildingId);
            var fieldOut = field?.Recipe?.Outputs.Select(x => x.Resource).ToList() ?? [];
            if (field is null || field.FactionOnly != NativeFaction || field.RequiredFertility != o.Fertility || fieldOut.Count == 0)
            {
                e.Add($"{ctx}: fieldBuildingId '{o.FieldBuildingId}' must be a producing native building that needs fertility '{o.Fertility}'.");
                continue;
            }
            if (o.ProcessorBuildingId is null)
            {
                if (!fieldOut.Contains(o.Resource)) e.Add($"{ctx}: the field must produce the offered good (or name a processor).");
                continue;
            }
            var proc = db.FindBuilding(o.ProcessorBuildingId);
            if (proc is null || proc.FactionOnly != NativeFaction || proc.Recipe is not { } pr
                || !pr.Inputs.All(x => fieldOut.Contains(x.Resource)) || !pr.Outputs.Any(x => x.Resource == o.Resource))
                e.Add($"{ctx}: processorBuildingId '{o.ProcessorBuildingId}' must be a native building turning the field's good into the offered good.");
        }

        if (tier is not null)
        {
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && !produced.Contains(need.Target))
                    e.Add($"natives: tier need '{need.Target}' is produced by no native building.");
        }
        var g2 = n.Growth;
        foreach (var lux in g2.LuxuryGoods)
            if (tier?.Needs.Any(x => x.Kind == NeedKind.Good && x.Target == lux) != true)
                e.Add($"natives: growth luxury good '{lux}' must be a goods need of the native tier.");
        if (g2.LuxuryGoods.Count == 0 || g2.FastHutIntervalSeconds <= 0 || g2.SlowHutIntervalSeconds < g2.FastHutIntervalSeconds
            || g2.OwnLuxuryShare is <= 0 or > 1 || g2.DemandHorizonSeconds <= 0)
            e.Add("natives: growth needs luxuryGoods, fastHutIntervalSeconds > 0, slowHutIntervalSeconds >= it, ownLuxuryShare in (0,1] and demandHorizonSeconds > 0.");

        var t = n.Trade;
        if (t.AcceptedGoods.Count == 0) e.Add("natives: trade acceptedGoods must not be empty.");
        foreach (var g in t.AcceptedGoods)
        {
            if (!tradable.Contains(g)) e.Add($"natives: accepted good '{g}' must be tradable.");
            if (tier?.Needs.Any(x => x.Kind == NeedKind.Good && x.Target == g) != true) e.Add($"natives: accepted good '{g}' must be a goods need of the native tier.");
            if (n.Offers.Any(o => o.Resource == g)) e.Add($"natives: accepted good '{g}' cannot also be offered.");
        }
        if (t.FriendshipTiers.Count == 0 || t.FriendshipTiers[0].MinTons != 0) e.Add("natives: friendshipTiers must start at minTons 0.");
        for (var i = 0; i < t.FriendshipTiers.Count; i++)
        {
            var f = t.FriendshipTiers[i];
            if (string.IsNullOrWhiteSpace(f.Name) || f.CreditPerDeliveredTon <= 0) e.Add($"natives: friendshipTiers[{i}] needs a name and creditPerDeliveredTon > 0.");
            if (i > 0 && (f.MinTons <= t.FriendshipTiers[i - 1].MinTons || f.CreditPerDeliveredTon < t.FriendshipTiers[i - 1].CreditPerDeliveredTon))
                e.Add("natives: friendshipTiers must ascend by minTons with non-decreasing creditPerDeliveredTon.");
        }
        if (t.FriendshipPerTon <= 0 || t.ShipRangeMargin < 0 || t.DiscoveryRadius <= 0)
            e.Add("natives: trade needs friendshipPerTon > 0, shipRangeMargin >= 0 and discoveryRadius > 0.");

        var cu = n.Curse;
        if (cu.DurationSeconds <= 0 || cu.DroughtFactor is < 0 or > 1 || cu.FireChanceFactor < 1 || cu.PlagueChanceFactor < 1)
            e.Add("natives: curse needs durationSeconds > 0, droughtFactor in [0,1] and chance factors >= 1.");
        foreach (var nr in cu.DroughtNaturalResources)
            if (db.FindNaturalResource(nr) is null) e.Add($"natives: curse droughtNaturalResources '{nr}' is no natural resource.");

        var r = n.Relocation;
        if (r.MinFriendshipTier < 0 || r.MinFriendshipTier >= t.FriendshipTiers.Count) e.Add("natives: relocation minFriendshipTier must index a friendship tier.");
        checkAmounts("natives relocation cost", r.Cost, false);
        if (r.Cost.Any(a => !tradable.Contains(a.Resource))) e.Add("natives: relocation cost must use tradable goods.");
        if (r.Cost.Any(a => a.Amount > v.StorageCapacity)) e.Add("natives: relocation cost exceeds the village storageCapacity.");

        var w = n.Warriors;
        var warrior = db.FindUnit(w.UnitId);
        if (warrior is null || warrior.FactionOnly != NativeFaction) e.Add($"natives: warriors unitId '{w.UnitId}' must be a native faction unit.");
        else if (warrior.Cost.Goods.Any(g => !v.BuildGoods.Contains(g.Resource))) e.Add("natives: the warrior may only cost the village buildGoods.");
        if (w.Start < 0 || w.Max < w.Start || w.ResidentsPerWarrior < 1 || w.ReplacementSeconds <= 0)
            e.Add("natives: warriors need 0 <= start <= max, residentsPerWarrior >= 1 and replacementSeconds > 0.");
    }

    private static bool IsHexColor(string s) =>
        s.Length == 7 && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit);

    /// <summary>Validates one map against the content (used for procedurally generated maps).</summary>
    public static List<string> ValidateMapDefinition(ContentDatabase db, MapDefinition m) => ValidateMapDefinition(db, m, out _);

    /// <summary>Validates <paramref name="m"/> and hands out the parsed tile map (null if it does not parse), so
    /// callers that cache it do not parse large generated maps twice.</summary>
    public static List<string> ValidateMapDefinition(ContentDatabase db, MapDefinition m, out TileMap? tiles)
    {
        var e = new List<string>();
        tiles = ValidateMap(db, m, e);
        return e;
    }

    private static TileMap? ValidateMap(ContentDatabase db, MapDefinition m, List<string> e)
    {
        var ctx = $"map '{m.Id}'";
        TileMap map;
        try
        {
            map = TileMap.FromDefinition(m);
        }
        catch (FormatException ex)
        {
            e.Add(ex.Message);
            return null;
        }

        CheckUnique(e, ctx + " island", m.Islands.Select(i => i.Id));
        foreach (var isl in m.Islands)
        {
            foreach (var f in isl.Fertilities)
                if (db.FindFertility(f) is null) e.Add($"{ctx}: island '{isl.Id}' unknown fertility '{f}'.");
            foreach (var r in isl.Resources)
                if (db.FindNaturalResource(r.Id) is null) e.Add($"{ctx}: island '{isl.Id}' unknown resource '{r.Id}'.");
        }

        // Every land tile except detached rock reefs must belong to a defined island.
        for (var i = 0; i < map.TileCount; i++)
        {
            var t = map.GetTerrain(i);
            if (TerrainInfo.IsLand(t) && t != TerrainType.Rock && map.GetIslandIndex(i) < 0)
            {
                e.Add($"{ctx}: land tile {map.PosOf(i)} belongs to no island.");
                break;
            }
        }

        // DD-018: every lake (generated archipelagos and Four Isles) has at least MinLake tiles.
        ValidateRivers(map, ctx, e, MinLake);

        // DD-019: solo maps (one start) are valid; the match setup checks the player count against the starts.
        if (m.StartPositions.Count < 1) e.Add($"{ctx}: at least 1 start position required.");
        if (m.StartPositions.Select(s => s.Index).Distinct().Count() != m.StartPositions.Count) e.Add($"{ctx}: duplicate start indices.");
        foreach (var s in m.StartPositions)
        {
            if (!map.IsWater(s.ShipSpawn)) e.Add($"{ctx}: start {s.Index} ship spawn {s.ShipSpawn} is not water.");
            if (map.GetIsland(s.HomeIslandId) is not { Settleable: true }) e.Add($"{ctx}: start {s.Index} home island '{s.HomeIslandId}' invalid.");
        }
        foreach (var t in m.Traders)
        {
            if (db.FindTrader(t.TraderId) is null) e.Add($"{ctx}: unknown trader '{t.TraderId}'.");
            if (!map.IsWater(t.Dock)) e.Add($"{ctx}: trader dock {t.Dock} is not water.");
            if (t.IslandId is not null && map.GetIsland(t.IslandId) is null) e.Add($"{ctx}: trader island '{t.IslandId}' unknown.");
        }
        return map;
    }

    /// <summary>DD-016/DD-166 river shape rules: one tile wide (no 2×2 block), off the map border, never next to an iron mountain
    /// (mine entrances). Every river end (river tile with at most one orthogonal river neighbour) touches the sea, a plain mountain
    /// or a lake, and at least one end is a source: a lake or a plain mountain. Every river reaches the sea, or it runs into a lake
    /// that another river drains to the sea. Every lake feeds a river and has at least <paramref name="minLake"/> tiles.</summary>
    private static void ValidateRivers(TileMap map, string ctx, List<string> e, int minLake)
    {
        // Number of the river or lake of a tile, from 1.
        var body = new int[map.TileCount];
        var bodies = 0;
        var rivers = new List<(TilePos At, bool ReachesSea, HashSet<TilePos> LakeTiles)>();
        var drained = new HashSet<int>();
        var stack = new Stack<TilePos>();
        for (var i = 0; i < map.TileCount; i++)
        {
            var terrain = map.GetTerrain(i);
            if (terrain is not (TerrainType.River or TerrainType.Lake)) continue;
            var p = map.PosOf(i);
            if (p.X == 0 || p.Y == 0 || p.X == map.Width - 1 || p.Y == map.Height - 1)
            {
                e.Add($"{ctx}: {(terrain == TerrainType.Lake ? "lake" : "river")} tile {p} on the map border.");
                return;
            }
            foreach (var d in TilePos.Orthogonal)
                if (map.HasIron(p.Offset(d.X, d.Y))) e.Add($"{ctx}: {(terrain == TerrainType.Lake ? "lake" : "river")} tile {p} touches an iron mountain.");
            if (terrain == TerrainType.Lake)
            {
                if (body[i] == 0) ValidateLake(map, ctx, e, p, body, ++bodies, stack, minLake);
                continue;
            }
            if (IsRiver(map, p.Offset(1, 0)) && IsRiver(map, p.Offset(0, 1)) && IsRiver(map, p.Offset(1, 1)))
                e.Add($"{ctx}: river wider than one tile at {p}.");
            if (body[i] == 0) rivers.Add(ValidateRiver(map, ctx, e, p, body, ++bodies, stack));
        }

        foreach (var river in rivers.Where(r => r.ReachesSea))
            foreach (var t in river.LakeTiles) drained.Add(body[map.Index(t)]);
        foreach (var river in rivers)
            if (!river.ReachesSea && !river.LakeTiles.Any(t => drained.Contains(body[map.Index(t)])))
                e.Add($"{ctx}: river at {river.At} does not reach the sea.");
    }

    /// <summary>Checks the ends of one river (4-connected) and gives the lake tiles at its ends.</summary>
    private static (TilePos At, bool ReachesSea, HashSet<TilePos> LakeTiles) ValidateRiver(TileMap map, string ctx, List<string> e, TilePos start,
        int[] body, int number, Stack<TilePos> stack)
    {
        var reachesSea = false;
        var spring = false;
        var lakeTiles = new HashSet<TilePos>();
        body[map.Index(start)] = number;
        stack.Push(start);
        while (stack.TryPop(out var t))
        {
            var riverNeighbours = 0;
            bool sea = false, mountain = false;
            TilePos? lake = null;
            foreach (var d in TilePos.Orthogonal)
            {
                var n = t.Offset(d.X, d.Y);
                if (map.IsWater(n)) sea = true;
                else if (IsTerrain(map, n, TerrainType.Lake)) lake = n;
                else if (IsTerrain(map, n, TerrainType.Rock) && !map.HasIron(n)) mountain = true;
                if (!IsRiver(map, n)) continue;
                riverNeighbours++;
                if (body[map.Index(n)] != 0) continue;
                body[map.Index(n)] = number;
                stack.Push(n);
            }
            reachesSea |= sea;
            if (riverNeighbours > 1) continue;
            if (lake is { } l) lakeTiles.Add(l);
            spring |= mountain;
            if (!sea && !mountain && lake is null) e.Add($"{ctx}: river ends at {t} without sea, mountain or lake.");
        }
        if (!spring && lakeTiles.Count == 0) e.Add($"{ctx}: river at {start} has no source (lake or mountain without iron).");
        return (start, reachesSea, lakeTiles);
    }

    /// <summary>DD-018 smallest lake on any map.</summary>
    public const int MinLake = 12;

    /// <summary>A lake (4-connected) must touch a river and have at least <paramref name="minLake"/> tiles.</summary>
    private static void ValidateLake(TileMap map, string ctx, List<string> e, TilePos start, int[] body, int number, Stack<TilePos> stack, int minLake)
    {
        var feedsRiver = false;
        var size = 0;
        body[map.Index(start)] = number;
        stack.Push(start);
        while (stack.TryPop(out var t))
        {
            size++;
            foreach (var d in TilePos.Orthogonal)
            {
                var n = t.Offset(d.X, d.Y);
                if (IsRiver(map, n)) feedsRiver = true;
                if (!IsTerrain(map, n, TerrainType.Lake) || body[map.Index(n)] != 0) continue;
                body[map.Index(n)] = number;
                stack.Push(n);
            }
        }
        if (!feedsRiver) e.Add($"{ctx}: lake at {start} has no river.");
        if (size < minLake) e.Add($"{ctx}: lake at {start} has {size} tiles (minimum {minLake}).");
    }

    private static bool IsRiver(TileMap map, TilePos p) => IsTerrain(map, p, TerrainType.River);

    private static bool IsTerrain(TileMap map, TilePos p, TerrainType t) => map.InBounds(p) && map.GetTerrain(p) == t;

    /// <summary>DD-048: good needs consume; only upgrade-only needs (not required for growth, Anno's "one unit to
    /// upgrade") may consume nothing. Negative rates are always invalid.</summary>
    private static void CheckConsumption(List<string> e, string ctx, NeedDefinition n)
    {
        var rate = n.ConsumptionPerResidentPerMinute;
        if (rate < 0 || rate == 0 && (n.RequiredForGrowth || !n.RequiredForUpgrade))
            e.Add($"{ctx}: good need '{n.Target}' needs a consumption rate (only upgrade-only needs may consume nothing).");
    }

    private static void CheckUnique(List<string> e, string kind, IEnumerable<string> ids)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id)) e.Add($"Empty {kind} id.");
            else if (!seen.Add(id)) e.Add($"Duplicate {kind} id '{id}'.");
        }
    }
}
