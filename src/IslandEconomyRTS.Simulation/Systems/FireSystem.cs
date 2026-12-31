using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Position of a fire station's cart for rendering (tile coordinates, tile centre = +0.5).
/// <paramref name="Extinguishing"/>: it stands at the target and puts the fire out (DD-129).</summary>
public sealed record FireCartWalker(double X, double Y, bool Returning, int TargetId, bool Extinguishing = false);

/// <summary>DD-049 fire (GDD §19.1–19.2, Anno 1602).
/// <list type="bullet">
/// <item>Ignition: every balance.fireCheckIntervalSeconds, only while <see cref="MatchConfig.DisastersEnabled"/>, each
/// eligible residence (ascending id) catches fire with fireIgnitionChancePerBuildingPerMinute scaled to the
/// interval, drawn from <see cref="GameState.DisasterRng"/> (no other system draws from it). DD-051 only permits
/// outbreaks after the owner has unlocked the fire station and the building's settlement meets that unlock locally.
/// Non-residences (production, public buildings) never ignite at random; they only catch fire by spread (DD-081).
/// DD-083: residences of a player under a native curse use the chance × natives curse.fireChanceFactor.</item>
/// <item>Eligible: completed, not burning, not a ruin, not infrastructure (Trading Post), not a warehouse
/// (marketplace). Roads, bridges, quays and fields are no buildings and never burn.</item>
/// <item>Spread: when a fire is fireSpreadSeconds old it ignites every eligible building with a footprint tile in
/// the 8-neighbourhood of its footprint (any owner, ascending id).</item>
/// <item>Burn-down: at fireBurnDownSeconds the building becomes a ruin (<see cref="BuildingState.IsRuin"/>):
/// residents, stored goods and walkers are lost, it is disabled for good, costs no upkeep, provides no service
/// and keeps its footprint and territory until demolished (free, nothing returned).</item>
/// <item>Fire station: completed, enabled, road-connected, not a ruin; covers burning buildings of its owner with
/// at least one tile in its reach (<see cref="ServiceReach"/>) which share a road network (like <see cref="PopulationRules.IsCovered(GameSimulation, BuildingState, string)"/>).
/// Its single cart (once per second while at home) drives over the road network at carrier speed to the nearest
/// covered burning building not yet targeted by another cart (ties: ascending id) and works there for
/// fireExtinguishSeconds. Meanwhile the fire neither ages, spreads nor burns the building down. Then it goes straight
/// on to the covered fire nearest to the cart, and home only when none is left (DD-129). A cart on its way home, or
/// whose target stopped burning, looks for a fire at the next tile; a cart whose road was cut is back home at once.</item>
/// </list></summary>
public static class FireRules
{
    public static bool IsBurning(BuildingState b) => b.FireTicks > 0;

    public static bool CanBurn(BuildingDefinition def, BuildingState b) =>
        b.Construction == ConstructionState.Completed && !b.IsRuin && b.FireTicks == 0 && IsFlammable(def);

    /// <summary>Kinds of buildings that can burn at all.</summary>
    public static bool IsFlammable(BuildingDefinition def) =>
        def.Category != BuildingCategory.Infrastructure && !def.IsWarehouse && !def.IsSettlementCore;

    /// <summary>The building that provides balance.fireStationServiceId (first in content order), or null.</summary>
    public static BuildingDefinition? FireStationDefinition(ContentDatabase content)
    {
        foreach (var def in content.Buildings)
            if (def.ServiceId == content.Balance.FireStationServiceId) return def;
        return null;
    }

    /// <summary>DD-051: random outbreak eligibility includes the station unlock and that settlement's own population.
    /// DD-081: only residences ignite at random.</summary>
    public static bool CanRandomlyIgnite(GameSimulation sim, BuildingDefinition def, BuildingState b) =>
        def.IsResidence && CanBurn(def, b) &&
        FireStationDefinition(sim.Content) is { } station &&
        ConstructionRules.IsUnlockedInSettlement(sim, b.OwnerId, b.SettlementId, station);

    public static int SpreadTicks(GameSimulation sim) => Math.Max(1, SimTime.SecondsToTicks(sim.Content.Balance.FireSpreadSeconds));

    public static int BurnDownTicks(GameSimulation sim) => Math.Max(2, SimTime.SecondsToTicks(sim.Content.Balance.FireBurnDownSeconds));

    /// <summary>DD-129: how long a fire cart works at a fire.</summary>
    public static int ExtinguishTicks(GameSimulation sim) => Math.Max(1, SimTime.SecondsToTicks(sim.Content.Balance.FireExtinguishSeconds));

    /// <summary>Sets an eligible building on fire. Gameplay only ignites through the seeded check and spread; tests and
    /// dev scenarios may call this directly. Returns false if the building cannot burn.</summary>
    internal static bool Ignite(GameSimulation sim, BuildingState b)
    {
        var def = sim.Content.FindBuilding(b.DefId);
        if (def is null || !CanBurn(def, b)) return false;
        b.FireTicks = 1;
        b.Status = ProductionStatus.Burning;
        sim.Grid.BuildingConditionChanged();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingCaughtFire, b.OwnerId) { EntityId = b.Id, Message = def.Id });
        return true;
    }

    internal static void Extinguish(GameSimulation sim, BuildingState b, int stationId)
    {
        b.FireTicks = 0;
        b.Status = ProductionStatus.Idle; // re-evaluated by the production system next tick
        sim.Grid.BuildingConditionChanged();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.FireExtinguished, b.OwnerId) { EntityId = b.Id, Value = stationId, Message = b.DefId });
    }

    /// <summary>Turns a burning building into a ruin (see class summary).</summary>
    internal static void BurnDown(GameSimulation sim, BuildingState b)
    {
        MakeRuin(sim, b);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.BuildingBurnedDown, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
    }

    /// <summary>Turns a building into a ruin without an event (burn-down, DD-059 residence decay).</summary>
    internal static void MakeRuin(GameSimulation sim, BuildingState b)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        sim.State.Settlements.TryGetValue(b.SettlementId, out var settlement);
        // Walkers: the carrier's reservations at its source are released, goods it carries go home (like demolish).
        CarrierRules.OnProcessorRemoved(sim, b, settlement);
        if (def.Harvest is not null) HarvestRules.Release(b);
        if (def.QuarryRange > 0) QuarryRules.Release(b);
        ClearCart(b);
        b.FireTicks = 0;
        b.IsRuin = true;
        b.Enabled = false;
        b.Status = ProductionStatus.Ruin;
        b.ProductionTicks = 0;
        b.InputStorage.Clear();
        b.OutputStorage.Clear();
        // Deliveries on the way return their cargo (logistics skips ruins). Outgoing reservations stay: carts and
        // carriers heading here release them on arrival/cancel and find nothing.
        b.IncomingReserved.Clear();
        if (b.Residence is { } r)
        {
            r.Residents = 0;
            r.PlagueTicks = 0;
            r.PlagueImmuneTicks = 0;
            r.AutoUpgrade = false;
            r.UpgradeEligible = false;
            r.UnhappyTicks = 0;
            r.EmptyTicks = 0;
        }
        if (def.StorageCapacityBonus != 0 && settlement is not null) ConstructionRules.RecomputeCapacity(sim, settlement);
        if (def.Gate && b.GateClosed) sim.Grid.BuildingStateChanged(); // DD-161: the road below is open again
        else sim.Grid.BuildingConditionChanged();
    }

    internal static void ClearCart(BuildingState station)
    {
        station.FireCartPath = null;
        station.FireCartTargetId = 0;
        station.FireCartTicks = 0;
        station.FireCartWorkTicks = 0;
        station.FireCartReturning = false;
    }

    /// <summary>True if <paramref name="station"/> is a working fire station that covers <paramref name="target"/>.</summary>
    public static bool Covers(GameSimulation sim, BuildingState station, BuildingState target)
    {
        var def = sim.Content.FindBuilding(station.DefId);
        var tdef = sim.Content.FindBuilding(target.DefId);
        if (def is null || tdef is null || def.ServiceId != sim.Content.Balance.FireStationServiceId) return false;
        if (station.OwnerId != target.OwnerId || station.IsRuin || !station.Enabled ||
            station.Construction != ConstructionState.Completed) return false;
        if (def.RequiresRoad && !station.IsRoadConnected) return false;
        if (!ServiceReach.Touches(def, station.Origin, station.Rotation, tdef, target.Origin, target.Rotation)) return false;
        return EconomyUtil.ShareNetwork(sim, def, station, tdef, target);
    }

    /// <summary>Ticks of one leg of the fire cart (carrier speed, at least one tick).</summary>
    public static int LegTicks(GameSimulation sim, List<TilePos> path) => Math.Max(1, (path.Count - 1) * CarrierRules.StepTicks(sim));

    /// <summary>Current fire cart position for the client, or null while the cart is at home.</summary>
    public static FireCartWalker? GetFireCart(GameSimulation sim, BuildingState station, double behind = 0)
    {
        if (station.FireCartPath is not { Count: > 0 } path) return null;
        var leg = LegTicks(sim, path);
        // The first tick of work is the tick of the arrival. A leg starts where the cart stood before.
        var t = Math.Max(0, station.FireCartTicks + Math.Max(0, station.FireCartWorkTicks - 1) - behind);
        var outward = Math.Clamp(station.FireCartReturning ? leg - t : t, 0, leg);
        var extinguishing = station.FireCartWorkTicks > 0;
        if (path.Count == 1) return new FireCartWalker(path[0].X + 0.5, path[0].Y + 0.5, station.FireCartReturning, station.FireCartTargetId, extinguishing);
        var pos = outward / leg * (path.Count - 1);
        var i = Math.Min(path.Count - 2, (int)Math.Floor(pos));
        var f = pos - i;
        var a = path[i];
        var b = path[i + 1];
        return new FireCartWalker(a.X + 0.5 + (b.X - a.X) * f, a.Y + 0.5 + (b.Y - a.Y) * f, station.FireCartReturning, station.FireCartTargetId, extinguishing);
    }
}

/// <summary>Pipeline step: fire (after population, before finance). See <see cref="FireRules"/>.</summary>
public sealed class FireSystem : ISimulationSystem
{
    private readonly RoadPathfinder _paths = new();
    private readonly List<BuildingState> _burning = [];
    private readonly List<BuildingState> _stations = [];
    private readonly List<int> _neighbours = [];
    private readonly HashSet<int> _targeted = [];
    private readonly HashSet<int> _extinguishing = [];
    private readonly HashSet<int> _fireEligibleSettlements = [];
    private readonly HashSet<int> _cursed = [];

    public string Name => "Fire";

    public void Update(GameSimulation sim)
    {
        var state = sim.State;
        var balance = sim.Content.Balance;
        var stationService = balance.FireStationServiceId;

        // Snapshot (ascending id) before anything changes this tick; buildings ignited now start next tick.
        _burning.Clear();
        _stations.Clear();
        foreach (var b in state.Buildings.Values)
        {
            if (b.FireTicks > 0) _burning.Add(b);
            if (b.FireCartPath is not null ||
                b.Construction == ConstructionState.Completed && !b.IsRuin && sim.Content.FindBuilding(b.DefId)?.ServiceId == stationService)
                _stations.Add(b);
        }

        // 1. Fire carts move and dispatch (they act on fires that are still burning this tick).
        UpdateStations(sim);

        // 2. Burning buildings age, spread and burn down.
        var spread = FireRules.SpreadTicks(sim);
        var burnDown = FireRules.BurnDownTicks(sim);
        foreach (var b in _burning)
        {
            if (b.FireTicks <= 0 || !state.Buildings.ContainsKey(b.Id)) continue; // extinguished this tick
            b.Status = ProductionStatus.Burning;
            if (_extinguishing.Contains(b.Id)) continue; // DD-129: the fire holds still while a cart works on it
            b.FireTicks++;
            if (b.FireTicks == spread) Spread(sim, b);
            if (b.FireTicks >= burnDown) FireRules.BurnDown(sim, b);
        }

        // 3. Random ignition (only with disasters on; the only consumer of the disaster RNG for fire).
        if (!state.Match.DisastersEnabled) return;
        var interval = Math.Max(1, SimTime.SecondsToTicks(balance.FireCheckIntervalSeconds));
        if (!SimTime.IsDue(state.Tick, interval)) return;
        var chance = balance.FireIgnitionChancePerBuildingPerMinute * interval / SimConstants.TicksPerMinute;
        if (chance <= 0) return;
        var fireStation = FireRules.FireStationDefinition(sim.Content);
        if (fireStation is null) return;
        _fireEligibleSettlements.Clear();
        foreach (var settlement in state.Settlements.Values)
            if (!SimConstants.IsPirate(settlement.OwnerId) && ConstructionRules.IsUnlockedInSettlement(sim, settlement.OwnerId, settlement.Id, fireStation))
                _fireEligibleSettlements.Add(settlement.Id);
        if (_fireEligibleSettlements.Count == 0) return;
        // DD-083: a native curse raises the chance for the cursed player.
        Natives.NativeConflictRules.CollectCursedPlayers(sim, _cursed);
        var cursedChance = chance * sim.Content.Natives.Curse.FireChanceFactor;
        _neighbours.Clear();
        foreach (var b in state.Buildings.Values)
        {
            var def = sim.Content.FindBuilding(b.DefId);
            if (def is null || !def.IsResidence || !_fireEligibleSettlements.Contains(b.SettlementId) || !FireRules.CanBurn(def, b)) continue;
            if (state.DisasterRng.Chance(_cursed.Contains(b.OwnerId) ? cursedChance : chance)) _neighbours.Add(b.Id);
        }
        foreach (var id in _neighbours) FireRules.Ignite(sim, state.Buildings[id]);
    }

    private void Spread(GameSimulation sim, BuildingState b)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        var (w, h) = EconomyUtil.Size(def, b);
        _neighbours.Clear();
        for (var y = b.Origin.Y - 1; y <= b.Origin.Y + h; y++)
        for (var x = b.Origin.X - 1; x <= b.Origin.X + w; x++)
        {
            var tile = new TilePos(x, y);
            if (!sim.Map.InBounds(tile)) continue;
            var id = sim.Grid.BuildingAt(tile);
            if (id != 0 && id != b.Id && !_neighbours.Contains(id)) _neighbours.Add(id);
        }
        _neighbours.Sort();
        foreach (var id in _neighbours)
            if (sim.State.Buildings.TryGetValue(id, out var other)) FireRules.Ignite(sim, other);
    }

    private void UpdateStations(GameSimulation sim)
    {
        _extinguishing.Clear();
        if (_stations.Count == 0) return;
        _targeted.Clear();
        foreach (var s in _stations)
            if (s.FireCartPath is not null && !s.FireCartReturning && s.FireCartTargetId != 0) _targeted.Add(s.FireCartTargetId);

        var dispatch = SimTime.IsDue(sim.State.Tick, SimConstants.TicksPerSecond);
        foreach (var s in _stations)
        {
            if (s.FireCartPath is not null)
            {
                Step(sim, s);
                continue;
            }
            if (dispatch) TryDispatch(sim, s);
        }
        foreach (var s in _stations)
            if (s.FireCartWorkTicks > 0) _extinguishing.Add(s.FireCartTargetId);
    }

    /// <summary>Sends the cart to the nearest open fire, from the station or from the road tile <paramref name="from"/>
    /// where it stands. False if there is none.</summary>
    private bool TryDispatch(GameSimulation sim, BuildingState station, TilePos? from = null)
    {
        if (_burning.Count == 0) return false;
        var def = sim.Content.GetBuilding(station.DefId);
        var (sw, sh) = EconomyUtil.Size(def, station);
        // Doubled coordinates of the centre.
        var (cx, cy) = from is { } tile ? (2 * tile.X + 1, 2 * tile.Y + 1) : (2 * station.Origin.X + sw, 2 * station.Origin.Y + sh);
        var network = from is { } at ? sim.Grid.NetworkAt(at) : 0;
        BuildingState? best = null;
        var bestDist = long.MaxValue;
        foreach (var b in _burning)
        {
            if (b.FireTicks <= 0 || _targeted.Contains(b.Id) || !FireRules.Covers(sim, station, b)) continue;
            var tdef = sim.Content.GetBuilding(b.DefId);
            if (from is not null && !EconomyUtil.TouchesNetwork(sim, tdef, b, network)) continue;
            var (tw, th) = EconomyUtil.Size(tdef, b);
            long dx = cx - (2 * b.Origin.X + tw);
            long dy = cy - (2 * b.Origin.Y + th);
            var d = dx * dx + dy * dy;
            if (d >= bestDist) continue; // ascending id: the first of equal distance wins
            best = b;
            bestDist = d;
        }
        if (best is null) return false;
        List<TilePos>? path = from is { } stand
            ? _paths.ToBuilding(sim, station.OwnerId, stand, best) is { Length: > 0 } way ? [.. way] : null
            : FindPath(sim, station, start => _paths.ToBuilding(sim, station.OwnerId, start, best));
        if (path is null) return false;
        station.FireCartTargetId = best.Id;
        station.FireCartPath = path;
        station.FireCartTicks = 0;
        station.FireCartWorkTicks = 0;
        station.FireCartReturning = false;
        _targeted.Add(best.Id);
        return true;
    }

    /// <summary>Way home from the road tile where the cart stands. The path starts at the station and is driven backwards.</summary>
    private void SendHome(GameSimulation sim, BuildingState station, TilePos from)
    {
        var path = FindPath(sim, station, start => _paths.ToTile(sim, station.OwnerId, start, from));
        FireRules.ClearCart(station);
        if (path is null) return; // cut off: back home at once
        station.FireCartPath = path;
        station.FireCartReturning = true;
    }

    /// <summary>First road path that <paramref name="search"/> finds from a network tile next to the station.</summary>
    private static List<TilePos>? FindPath(GameSimulation sim, BuildingState station, Func<TilePos, TilePos[]?> search)
    {
        var def = sim.Content.GetBuilding(station.DefId);
        foreach (var start in Footprint.AdjacentTiles(station.Origin, def.Footprint.Width, def.Footprint.Height, station.Rotation))
        {
            if (!sim.Map.InBounds(start) || !RoadPathfinder.IsNode(sim, sim.Map.Index(start), station.OwnerId)) continue;
            if (search(start) is { Length: > 0 } path) return [.. path];
        }
        return null;
    }

    private static bool PathValid(GameSimulation sim, List<TilePos> path, int ownerId)
    {
        foreach (var t in path)
            if (!sim.Map.InBounds(t) || !RoadPathfinder.IsNode(sim, sim.Map.Index(t), ownerId)) return false;
        return true;
    }

    private void Step(GameSimulation sim, BuildingState station)
    {
        var path = station.FireCartPath!;
        if (path.Count == 0 || !PathValid(sim, path, station.OwnerId))
        {
            FireRules.ClearCart(station); // cut off: back home at once
            return;
        }
        // The cart only changes its way in the middle of a tile, or it would jump.
        var walked = station.FireCartTicks / CarrierRules.StepTicks(sim);
        var onTile = path.Count == 1 || station.FireCartTicks % CarrierRules.StepTicks(sim) == 0;
        var here = path.Count == 1 ? path[0] : path[station.FireCartReturning ? path.Count - 1 - walked : walked];
        if (station.FireCartReturning)
        {
            if (!onTile || !TryDispatch(sim, station, here))
            {
                if (++station.FireCartTicks >= FireRules.LegTicks(sim, path)) FireRules.ClearCart(station);
                return;
            }
        }
        else if (!sim.State.Buildings.TryGetValue(station.FireCartTargetId, out var aim) || aim.FireTicks <= 0)
        {
            station.FireCartWorkTicks = 0;
            if (!onTile)
            {
                station.FireCartTicks++;
                return;
            }
            if (!TryDispatch(sim, station, here))
            {
                SendHome(sim, station, here);
                return;
            }
        }

        path = station.FireCartPath!;
        var leg = FireRules.LegTicks(sim, path);
        if (station.FireCartTicks < leg && ++station.FireCartTicks < leg) return;
        if (++station.FireCartWorkTicks <= FireRules.ExtinguishTicks(sim)) return;
        FireRules.Extinguish(sim, sim.State.Buildings[station.FireCartTargetId], station.Id);
        if (!TryDispatch(sim, station, path[^1])) SendHome(sim, station, path[^1]);
    }
}
