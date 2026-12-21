using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 pipeline step after the pirate waves: the economy of every standing nest (docs/design/PirateSystem.md,
/// "Nest", "Piratensiedlung und exklusive Gebäude", "Bauliste"). Crews in list order. Pirates pay no taxes and no
/// upkeep; everything is paid from the crew treasury and the nest stock (the nest settlement's inventory).
/// <list type="bullet">
/// <item>Once per second: <see cref="PirateCrewState.Workforce"/> (residents of the completed huts),
/// <see cref="PirateCrewState.RumShortage"/> (a hut lacks nest.rumResource) and the throttles (processors on only while
/// their inputs are above the reserve and their outputs below the cap).</item>
/// <item>Every nest.stepSeconds after founding (never on the founding tick): clear own ruins, queue repairs of docked
/// damaged crew ships, then one build-list action: entries in order, skipping those above the stage, already at
/// their count/cap or without a site; the first unaffordable entry stops the list (the nest saves up). The upgrade
/// entry upgrades once the age is reached (and stops the list while unaffordable); before that age it is skipped.
/// Finally, once the stage's towers stand, stock cannons go into docked crew ships, keeping those of the entry the
/// list waits for.</item>
/// <item>Sites: tiles of the nest territory by distance to the Kontor centre (then tile index, rotation), never in the
/// ring around the Kontor; natural-resource and harvest buildings first look for full efficiency. Buildings that need
/// a road get the shortest road (≤ nest.maxRoadTiles, off rivers; plain road on beach tiles too) to the Kontor's
/// network, paid per tile.</item>
/// <item>Upgrade: pays the stage cost, swaps the Kontor to the stage building in place (same id and footprint; hit
/// points from its defense, damage kept), raises the settlement tier (stock capacity) and grows the revier
/// (<see cref="PirateRevier.Recompute"/>).</item>
/// </list></summary>
public sealed class PirateNestSystem : ISimulationSystem
{
    /// <summary>Grown or planted trees a woodcutter site needs in the first (full efficiency) pass.</summary>
    public const int PreferredHarvestTiles = 6;

    private readonly PlacementPreview _preview = new();
    private readonly List<BuildingState> _nestBuildings = [];
    private readonly List<(int Key, int Index, int Rotation)> _candidates = [];
    private readonly Dictionary<int, int> _parent = [];
    private readonly Queue<int> _queue = new();
    private readonly HashSet<int> _footprint = [];
    private readonly List<TilePos> _road = [];

    public string Name => "PirateNests";

    public void Update(GameSimulation sim)
    {
        var state = sim.State;
        if (!state.Match.PiratesEnabled || state.PirateCrews.Count == 0) return;
        var second = SimTime.IsDue(state.Tick, SimConstants.TicksPerSecond);
        var stepTicks = Math.Max(1, SimTime.SecondsToTicks(sim.Content.Pirates.Nest.StepSeconds));
        foreach (var crew in state.PirateCrews)
        {
            if (crew.Status != PirateCrewStatus.Active || crew.NestBuildingId == 0) continue;
            if (!state.Buildings.TryGetValue(crew.NestBuildingId, out var kontor) || kontor.IsRuin) continue;
            if (PirateNestRules.NestSettlement(state, crew) is not { } nest) continue;
            var due = crew.NextNestStepTick != 0 ? crew.NextNestStepTick : crew.NestFoundedTick + stepTicks;
            if (!second && state.Tick < due) continue;
            CollectNestBuildings(sim, nest);
            if (second) Refresh(sim, crew, nest);
            if (state.Tick < due) continue;
            crew.NextNestStepTick = state.Tick + stepTicks;
            Step(sim, crew, nest, kontor);
        }
    }

    private void CollectNestBuildings(GameSimulation sim, SettlementState nest)
    {
        _nestBuildings.Clear();
        foreach (var b in sim.State.Buildings.Values)
            if (b.SettlementId == nest.Id) _nestBuildings.Add(b);
    }

    // ---------------------------------------------------------------- once per second

    private void Refresh(GameSimulation sim, PirateCrewState crew, SettlementState nest)
    {
        var content = sim.Content;
        var rum = content.Pirates.Nest.RumResource;
        var workforce = 0;
        var shortage = false;
        foreach (var b in _nestBuildings)
        {
            if (b.Residence is not { } r || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
            workforce += r.Residents;
            if (r.Residents > 0 && r.NeedSatisfaction.TryGetValue(rum, out var met) && met < content.Balance.NeedMetThreshold) shortage = true;
        }
        crew.Workforce = workforce;
        crew.RumShortage = shortage;

        foreach (var t in content.Pirates.Nest.Throttles)
        {
            var def = content.GetBuilding(t.Building);
            var on = true;
            foreach (var input in def.Recipe!.Inputs)
                if (ConstructionRules.Available(nest, input.Resource) < t.InputReserve) on = false;
            foreach (var output in def.Recipe.Outputs)
                if (ConstructionRules.Available(nest, output.Resource) >= t.OutputCap) on = false;
            foreach (var b in _nestBuildings)
                if (b.DefId == def.Id && !b.IsRuin) b.Enabled = on;
        }
    }

    // ---------------------------------------------------------------- nest step

    private void Step(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor)
    {
        ClearRuins(sim, nest, kontor);
        CollectNestBuildings(sim, nest);
        var kontorDef = sim.Content.GetBuilding(kontor.DefId);
        if (kontorDef.BuildableShips.Count > 0) kontor.Shipyard ??= new ShipyardState();
        RepairBuildings(sim, crew, nest);
        RepairDockedShips(sim, crew, nest, kontor, kontorDef);
        var blocked = RunBuildList(sim, crew, nest, kontor, kontorDef);
        CollectNestBuildings(sim, nest);
        if (CountTowers(sim) >= Stage(sim, crew).MaxTowers)
            MountCannons(sim, crew, nest, kontor, kontorDef, Reserve(blocked, NavalCombatSystem.CannonResourceId));
    }

    /// <summary>Damaged attackable nest buildings (Kontor, towers; ascending id) start a repair paid from the stock and
    /// treasury by the player repair rules (<see cref="BuildingCombatRules.RepairCost"/>); unaffordable ones wait.</summary>
    private void RepairBuildings(GameSimulation sim, PirateCrewState crew, SettlementState nest)
    {
        foreach (var b in _nestBuildings)
        {
            if (b.Damage <= 0 || BuildingCombatRules.IsRepairing(b) || !BuildingCombatRules.IsAttackable(sim, b, out var def)) continue;
            var (coins, goods) = BuildingCombatRules.RepairCost(def, b);
            var cost = new CostDefinition { Coins = coins, Goods = goods };
            if (!CanPay(crew, nest, cost)) continue;
            Pay(crew, nest, cost);
            BuildingCombatRules.StartRepair(def, b);
        }
    }

    /// <summary>The tower the nest builds at its current stage (the latest stage tower up to it).</summary>
    private static string StageTowerId(GameSimulation sim, PirateCrewState crew)
    {
        var p = sim.Content.Pirates;
        var id = p.Nest.TowerBuildingId;
        for (var i = 0; i <= crew.NestStage && i < p.NestStages.Count; i++)
            if (p.NestStages[i].TowerBuildingId is { } t) id = t;
        return id;
    }

    private static bool IsTower(GameSimulation sim, string defId)
    {
        var p = sim.Content.Pirates;
        if (defId == p.Nest.TowerBuildingId) return true;
        foreach (var s in p.NestStages)
            if (s.TowerBuildingId == defId) return true;
        return false;
    }

    private int CountTowers(GameSimulation sim)
    {
        var n = 0;
        foreach (var b in _nestBuildings)
            if (!b.IsRuin && IsTower(sim, b.DefId)) n++;
        return n;
    }

    /// <summary>Cost of reinforcing a tower to <paramref name="to"/>: the build cost difference per good, at least 0.</summary>
    private static CostDefinition ReinforceCost(BuildingDefinition from, BuildingDefinition to)
    {
        var goods = new List<ResourceAmount>();
        foreach (var g in to.BuildCost.Goods)
        {
            var have = 0;
            foreach (var f in from.BuildCost.Goods)
                if (f.Resource == g.Resource) have += f.Amount;
            if (g.Amount > have) goods.Add(new ResourceAmount { Resource = g.Resource, Amount = g.Amount - have });
        }
        return new CostDefinition { Coins = Math.Max(0, to.BuildCost.Coins - from.BuildCost.Coins), Goods = goods };
    }

    /// <summary>First completed tower (ascending id) of another type than the stage tower, or null.</summary>
    private BuildingState? WeakTower(GameSimulation sim, string stageTower)
    {
        foreach (var b in _nestBuildings)
            if (!b.IsRuin && b.Construction == ConstructionState.Completed && b.DefId != stageTower && IsTower(sim, b.DefId)) return b;
        return null;
    }

    private static int Reserve(CostDefinition? cost, string resource)
    {
        var n = 0;
        if (cost is not null)
            foreach (var g in cost.Goods)
                if (g.Resource == resource) n += g.Amount;
        return n;
    }

    private static PirateNestStageDefinition Stage(GameSimulation sim, PirateCrewState crew)
    {
        var stages = sim.Content.Pirates.NestStages;
        return stages[Math.Clamp(crew.NestStage, 0, stages.Count - 1)];
    }

    private int CountNest(string defId)
    {
        var n = 0;
        foreach (var b in _nestBuildings)
            if (b.DefId == defId && !b.IsRuin) n++;
        return n;
    }

    /// <summary>Removes the nest's ruins (not the Kontor) so the sites can be rebuilt.</summary>
    private void ClearRuins(GameSimulation sim, SettlementState nest, BuildingState kontor)
    {
        foreach (var b in _nestBuildings)
        {
            if (!b.IsRuin || b.Id == kontor.Id) continue;
            sim.Grid.RemoveBuilding(b);
            CarrierRules.OnProcessorRemoved(sim, b, nest);
            b.InputStorage.Clear();
            b.OutputStorage.Clear();
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingDemolished, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
        }
        ConstructionRules.RecomputeCapacity(sim, nest);
    }

    private static bool CanPay(PirateCrewState crew, SettlementState nest, CostDefinition cost, int extraCoins = 0)
    {
        if (crew.Treasury < cost.Coins + extraCoins) return false;
        foreach (var g in cost.Goods)
            if (ConstructionRules.Available(nest, g.Resource) < g.Amount) return false;
        return true;
    }

    private static void Pay(PirateCrewState crew, SettlementState nest, CostDefinition cost)
    {
        crew.Treasury -= cost.Coins;
        foreach (var g in cost.Goods) ConstructionRules.RemoveFromInventory(nest, g.Resource, g.Amount);
    }

    /// <summary>Docked (in repair range) damaged crew ships get a repair order at the Kontor, paid from the stock.</summary>
    private static void RepairDockedShips(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor, BuildingDefinition kontorDef)
    {
        var queue = kontor.Shipyard?.Queue;
        if (queue is null) return;
        foreach (var ship in sim.State.Ships.Values)
        {
            if (queue.Count >= sim.Content.Balance.ShipyardMaxQueue) return;
            if (ship.OwnerId != crew.Id || ship.Health <= 0 || sim.Content.FindShip(ship.DefId) is not { } shipDef) continue;
            if (ship.Health >= shipDef.MaxHealth || !FleetRules.InRepairRange(ship, shipDef, kontor, kontorDef) || FleetRules.RepairQueued(sim, ship.Id)) continue;
            var (coins, goods) = FleetRules.RepairCost(ship, shipDef);
            var cost = new CostDefinition { Coins = coins, Goods = goods };
            if (!CanPay(crew, nest, cost)) continue;
            Pay(crew, nest, cost);
            var order = new ShipBuildOrder
            {
                OrderId = sim.State.AllocateEntityId(),
                Kind = ShipyardOrderKind.Repair,
                ShipId = ship.Id,
                ShipDefId = shipDef.Id,
                TotalTicks = FleetRules.RepairTicks(ship, shipDef, kontorDef),
                PaidCoins = coins,
            };
            order.TicksRemaining = order.TotalTicks;
            foreach (var g in goods) order.PaidGoods.Add(new ResourceAmountState { Resource = g.Resource, Amount = g.Amount });
            queue.Add(order);
        }
    }

    /// <summary>Stock cannons above <paramref name="reserve"/> into docked crew ships (ascending id) up to their maxCannons.</summary>
    private static void MountCannons(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor, BuildingDefinition kontorDef,
        int reserve)
    {
        var cannon = NavalCombatSystem.CannonResourceId;
        foreach (var ship in sim.State.Ships.Values)
        {
            var stock = ConstructionRules.Available(nest, cannon) - reserve;
            if (stock <= 0) return;
            if (ship.OwnerId != crew.Id || ship.Health <= 0 || sim.Content.FindShip(ship.DefId) is not { } shipDef) continue;
            if (!FleetRules.InRepairRange(ship, shipDef, kontor, kontorDef)) continue;
            var amount = Math.Min(stock, shipDef.MaxCannons - ship.MountedCannons);
            if (amount <= 0) continue;
            ConstructionRules.RemoveFromInventory(nest, cannon, amount);
            ship.MountedCannons += amount;
        }
    }

    // ---------------------------------------------------------------- build list

    /// <summary>One build-list action; returns the cost of the entry the list stopped at for lack of means (else null).</summary>
    private CostDefinition? RunBuildList(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor, BuildingDefinition kontorDef)
    {
        var p = sim.Content.Pirates;
        var stage = Stage(sim, crew);
        foreach (var entry in p.Nest.BuildList)
        {
            if (entry.MinStage > crew.NestStage + 1) continue;
            if (entry.Upgrade)
            {
                if (crew.NestStage + 1 >= p.NestStages.Count) continue;
                var next = p.NestStages[crew.NestStage + 1];
                if (sim.State.Tick - crew.NestFoundedTick < SimTime.SecondsToTicks(next.MinAgeSeconds)) continue;
                if (next.UpgradeCost is { } cost && !CanPay(crew, nest, cost)) return cost;
                Upgrade(sim, crew, nest, kontor, next);
                return null;
            }
            if (entry.Ship is { } shipId)
            {
                var shipDef = sim.Content.GetShip(shipId);
                var cap = sim.State.Match.PirateMode == PirateMode.Plague ? stage.MaxShipsPlague : stage.MaxShips;
                var wanted = entry.Count > 0 ? Math.Min(entry.Count, cap) : cap;
                if (CountShips(sim, crew, kontor, shipId) >= wanted) continue;
                if (kontor.Shipyard is null || kontor.Shipyard.Queue.Count >= sim.Content.Balance.ShipyardMaxQueue) continue;
                if (!CanPay(crew, nest, shipDef.BuildCost)) return shipDef.BuildCost;
                QueueShip(sim, crew, nest, kontor, kontorDef, shipDef);
                return null;
            }
            var isTower = entry.Building == p.Nest.TowerBuildingId;
            var def = sim.Content.GetBuilding(isTower ? StageTowerId(sim, crew) : entry.Building!);
            var limit = entry.Building == p.Nest.HutBuildingId ? stage.MaxHuts : isTower ? stage.MaxTowers : int.MaxValue;
            var target = entry.Count > 0 ? Math.Min(entry.Count, limit) : limit;
            if ((isTower ? CountTowers(sim) : CountNest(def.Id)) >= target)
            {
                if (!isTower || entry.Count != 0 || WeakTower(sim, def.Id) is not { } weak) continue;
                var reinforce = ReinforceCost(sim.Content.GetBuilding(weak.DefId), def);
                if (!CanPay(crew, nest, reinforce)) return reinforce;
                Pay(crew, nest, reinforce);
                weak.DefId = def.Id;
                sim.Grid.BuildingStateChanged();
                return null;
            }
            if (!CanPay(crew, nest, def.BuildCost)) return def.BuildCost;
            if (TryBuild(sim, crew, nest, kontor, kontorDef, def)) return null;
        }
        return null;
    }

    /// <summary>Summed cost of the open build-list entries (judged by counts and age only; sites are ignored) up to and
    /// including the first one the nest cannot pay on top of the ones before it; null when the list is done. An entry
    /// that is affordable but has no site (e.g. no forest for the woodcutter) thus doesn't hide the next real need.
    /// The fence trip keeps these goods in reserve and buys what is missing.</summary>
    public static CostDefinition? NextPlannedCost(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor)
    {
        CostDefinition? total = null;
        foreach (var cost in OpenEntryCosts(sim, crew, nest, kontor))
        {
            total = total is null ? cost : Add(total, cost);
            if (!CanPay(crew, nest, total)) return total;
        }
        return total;
    }

    private static CostDefinition Add(CostDefinition a, CostDefinition b)
    {
        var goods = new List<ResourceAmount>();
        foreach (var g in a.Goods.Concat(b.Goods))
        {
            var i = goods.FindIndex(x => x.Resource == g.Resource);
            if (i < 0) goods.Add(new ResourceAmount { Resource = g.Resource, Amount = g.Amount });
            else goods[i] = new ResourceAmount { Resource = g.Resource, Amount = goods[i].Amount + g.Amount };
        }
        return new CostDefinition { Coins = a.Coins + b.Coins, Goods = goods };
    }

    /// <summary>Cost of the next item of every open build-list entry, in list order.</summary>
    private static IEnumerable<CostDefinition> OpenEntryCosts(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor)
    {
        var p = sim.Content.Pirates;
        var stage = Stage(sim, crew);
        var counts = new Dictionary<string, int>();
        var towers = 0;
        BuildingState? weak = null;
        var stageTower = StageTowerId(sim, crew);
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != nest.Id || b.IsRuin) continue;
            counts[b.DefId] = counts.GetValueOrDefault(b.DefId) + 1;
            if (!IsTower(sim, b.DefId)) continue;
            towers++;
            if (weak is null && b.Construction == ConstructionState.Completed && b.DefId != stageTower) weak = b;
        }
        foreach (var entry in p.Nest.BuildList)
        {
            if (entry.MinStage > crew.NestStage + 1) continue;
            if (entry.Upgrade)
            {
                if (crew.NestStage + 1 >= p.NestStages.Count) continue;
                var next = p.NestStages[crew.NestStage + 1];
                if (sim.State.Tick - crew.NestFoundedTick < SimTime.SecondsToTicks(next.MinAgeSeconds)) continue;
                yield return next.UpgradeCost ?? new CostDefinition();
                // The list stops at an unaffordable upgrade, so nothing after it is planned yet.
                yield break;
            }
            if (entry.Ship is { } shipId)
            {
                var cap = sim.State.Match.PirateMode == PirateMode.Plague ? stage.MaxShipsPlague : stage.MaxShips;
                var wanted = entry.Count > 0 ? Math.Min(entry.Count, cap) : cap;
                if (CountShips(sim, crew, kontor, shipId) >= wanted) continue;
                yield return sim.Content.GetShip(shipId).BuildCost;
                continue;
            }
            var isTower = entry.Building == p.Nest.TowerBuildingId;
            var def = sim.Content.GetBuilding(isTower ? stageTower : entry.Building!);
            var limit = entry.Building == p.Nest.HutBuildingId ? stage.MaxHuts : isTower ? stage.MaxTowers : int.MaxValue;
            var target = entry.Count > 0 ? Math.Min(entry.Count, limit) : limit;
            if ((isTower ? towers : counts.GetValueOrDefault(def.Id)) < target) yield return def.BuildCost;
            else if (isTower && entry.Count == 0 && weak is not null) yield return ReinforceCost(sim.Content.GetBuilding(weak.DefId), def);
        }
    }

    /// <summary>Crew ships of the type (afloat) plus build orders for it at the Kontor.</summary>
    private static int CountShips(GameSimulation sim, PirateCrewState crew, BuildingState kontor, string shipId)
    {
        var n = 0;
        foreach (var s in sim.State.Ships.Values)
            if (s.OwnerId == crew.Id && s.DefId == shipId && s.Health > 0) n++;
        if (kontor.Shipyard is { } yard)
            foreach (var o in yard.Queue)
                if (o.Kind == ShipyardOrderKind.Build && o.ShipDefId == shipId) n++;
        return n;
    }

    private static void QueueShip(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor,
        BuildingDefinition kontorDef, ShipDefinition shipDef)
    {
        Pay(crew, nest, shipDef.BuildCost);
        var order = new ShipBuildOrder
        {
            OrderId = sim.State.AllocateEntityId(),
            ShipDefId = shipDef.Id,
            TotalTicks = FleetRules.BuildTicks(kontorDef, shipDef),
            PaidCoins = shipDef.BuildCost.Coins,
        };
        order.TicksRemaining = order.TotalTicks;
        foreach (var g in shipDef.BuildCost.Goods) order.PaidGoods.Add(new ResourceAmountState { Resource = g.Resource, Amount = g.Amount });
        kontor.Shipyard!.Queue.Add(order);
    }

    private static void Upgrade(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor, PirateNestStageDefinition next)
    {
        if (next.UpgradeCost is { } cost) Pay(crew, nest, cost);
        kontor.DefId = next.BuildingId;
        crew.NestStage++;
        nest.TradingPostTier = crew.NestStage + 1;
        ConstructionRules.RecomputeCapacity(sim, nest);
        sim.Grid.BuildingStateChanged();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateNestUpgraded, 0) { EntityId = kontor.Id, Value = crew.Id, Message = next.Name });
        PirateRevier.Recompute(sim, crew, sim.Map.GetIslandIndex(nest.IslandId), announce: true);
    }

    // ---------------------------------------------------------------- sites and roads

    private bool TryBuild(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor,
        BuildingDefinition kontorDef, BuildingDefinition def)
    {
        CollectCandidates(sim, nest, kontor, kontorDef, def);
        var picky = def.NaturalResource is not null || def.Harvest is not null;
        for (var pass = picky ? 0 : 1; pass < 2; pass++)
        {
            foreach (var (_, index, rotation) in _candidates)
            {
                var origin = sim.Map.PosOf(index);
                if (!PlacementCheck.CheckFactionBuilding(sim, crew.Id, def, origin, rotation, _preview, crew.Treasury)) continue;
                if (pass == 0 && !FullyEfficient(def)) continue;
                _road.Clear();
                if (def.RequiresRoad && !sim.Grid.IsFootprintConnected(origin, def.Footprint.Width, def.Footprint.Height, rotation, crew.Id)
                    && !FindRoad(sim, crew, nest, kontor, def, origin, rotation)) continue;
                var roadCost = PlacementCheck.RoadCost(sim.Content, RoadKind.Road);
                var roadCoins = roadCost.Coins * _road.Count;
                if (!CanPay(crew, nest, def.BuildCost, roadCoins) || !CanPayRoadGoods(nest, def.BuildCost, roadCost, _road.Count)) continue;
                foreach (var tile in _road)
                {
                    Pay(crew, nest, roadCost);
                    sim.Grid.AddRoad(tile, crew.Id, nest.Id);
                }
                Pay(crew, nest, def.BuildCost);
                ConstructionRules.CreateBuilding(sim, def, crew.Id, nest.Id, origin, rotation);
                return true;
            }
        }
        return false;
    }

    private bool FullyEfficient(BuildingDefinition def)
    {
        if (def.NaturalResource is { } nr && _preview.UsableResourceTiles < Math.Max(1, nr.MinTiles)) return false;
        if (def.Harvest is not null && _preview.HarvestTiles < PreferredHarvestTiles) return false;
        return true;
    }

    private static bool CanPayRoadGoods(SettlementState nest, CostDefinition building, CostDefinition road, int tiles)
    {
        if (tiles == 0) return true;
        foreach (var g in road.Goods)
        {
            var need = g.Amount * tiles;
            foreach (var b in building.Goods)
                if (b.Resource == g.Resource) need += b.Amount;
            if (ConstructionRules.Available(nest, g.Resource) < need) return false;
        }
        return true;
    }

    /// <summary>Origins (and rotations) in the nest territory outside the Kontor ring, nearest to the Kontor first.</summary>
    private void CollectCandidates(GameSimulation sim, SettlementState nest, BuildingState kontor, BuildingDefinition kontorDef, BuildingDefinition def)
    {
        _candidates.Clear();
        var map = sim.Map;
        var (kw, kh) = Footprint.RotatedSize(kontorDef.Footprint.Width, kontorDef.Footprint.Height, kontor.Rotation);
        var (cx, cy) = Footprint.Center(kontor.Origin, kontorDef.Footprint.Width, kontorDef.Footprint.Height, kontor.Rotation);
        var radius = kontorDef.TerritoryRadius + 1;
        var rotations = def.Footprint.Width == def.Footprint.Height ? 1 : 2;
        for (var y = (int)cy - radius; y <= (int)cy + radius; y++)
        for (var x = (int)cx - radius; x <= (int)cx + radius; x++)
        {
            if (!map.InBounds(x, y)) continue;
            var idx = map.Index(x, y);
            if (sim.State.TerritorySettlement[idx] != nest.Id || !sim.Grid.IsFree(idx)) continue;
            for (var rotation = 0; rotation < rotations; rotation++)
            {
                var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
                // Keep a one-tile ring around the Kontor free for its roads.
                if (x + w > kontor.Origin.X - 1 && x < kontor.Origin.X + kw + 1 && y + h > kontor.Origin.Y - 1 && y < kontor.Origin.Y + kh + 1) continue;
                var dx = x + w / 2.0 - cx;
                var dy = y + h / 2.0 - cy;
                _candidates.Add(((int)Math.Round((dx * dx + dy * dy) * 16), idx, rotation));
            }
        }
        _candidates.Sort();
    }

    /// <summary>Shortest road (breadth first, neighbours in <see cref="TilePos.Orthogonal"/> order, starts by tile index)
    /// from the footprint's side to a tile next to the crew's warehouse network; result in <see cref="_road"/>.</summary>
    private bool FindRoad(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor, BuildingDefinition def,
        TilePos origin, int rotation)
    {
        var map = sim.Map;
        var maxTiles = sim.Content.Pirates.Nest.MaxRoadTiles;
        if (maxTiles <= 0) return false;
        // The Kontor origin may be a shore water tile, so the island comes from the settlement.
        var island = map.GetIslandIndex(nest.IslandId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        _footprint.Clear();
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            _footprint.Add(map.Index(origin.X + x, origin.Y + y));

        _parent.Clear();
        _queue.Clear();
        var starts = new SortedSet<int>();
        foreach (var f in _footprint)
        {
            var p = map.PosOf(f);
            foreach (var d in TilePos.Orthogonal)
            {
                var n = new TilePos(p.X + d.X, p.Y + d.Y);
                if (!map.InBounds(n)) continue;
                var ni = map.Index(n);
                if (!_footprint.Contains(ni) && RoadAllowed(sim, nest, island, n)) starts.Add(ni);
            }
        }
        foreach (var s in starts)
        {
            _parent[s] = -1;
            _queue.Enqueue(s);
        }
        var depth = new Dictionary<int, int>();
        foreach (var s in starts) depth[s] = 1;
        while (_queue.Count > 0)
        {
            var idx = _queue.Dequeue();
            var p = map.PosOf(idx);
            if (TouchesNetwork(sim, crew, p))
            {
                _road.Clear();
                for (var i = idx; i >= 0; i = _parent[i]) _road.Add(map.PosOf(i));
                return true;
            }
            if (depth[idx] >= maxTiles) continue;
            foreach (var d in TilePos.Orthogonal)
            {
                var n = new TilePos(p.X + d.X, p.Y + d.Y);
                if (!map.InBounds(n)) continue;
                var ni = map.Index(n);
                if (_parent.ContainsKey(ni) || _footprint.Contains(ni) || !RoadAllowed(sim, nest, island, n)) continue;
                _parent[ni] = idx;
                depth[ni] = depth[idx] + 1;
                _queue.Enqueue(ni);
            }
        }
        return false;
    }

    private static bool RoadAllowed(GameSimulation sim, SettlementState nest, int island, TilePos p)
    {
        var map = sim.Map;
        var idx = map.Index(p);
        var terrain = map.GetTerrain(idx);
        // Pirates lay plain tracks on the beach too (no quays): their Kontor stands on the shore, often beach all round.
        if (!TerrainInfo.IsBuildable(terrain) || TerrainInfo.IsRiver(terrain)) return false;
        return map.GetIslandIndex(idx) == island && sim.Grid.IsFree(idx) && sim.State.TerritorySettlement[idx] == nest.Id
            && !MiningRules.IsReservedEntrance(sim, p);
    }

    /// <summary>True if an orthogonal neighbour is a crew road or warehouse tile in a network with a completed warehouse.</summary>
    private static bool TouchesNetwork(GameSimulation sim, PirateCrewState crew, TilePos p)
    {
        foreach (var d in TilePos.Orthogonal)
        {
            var n = new TilePos(p.X + d.X, p.Y + d.Y);
            var net = sim.Grid.NetworkAt(n);
            if (net <= 0 || !sim.Grid.NetworkHasWarehouse(net)) continue;
            if (sim.Grid.RoadOwner(n) == crew.Id) return true;
            if (sim.Grid.BuildingAt(n) is var id and not 0 && sim.State.Buildings.TryGetValue(id, out var b) && b.OwnerId == crew.Id) return true;
        }
        return false;
    }
}
