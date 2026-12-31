using System.Globalization;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-133: stages of an AI attack, stored as <c>offStage</c> in <see cref="AiState.Memory"/>.</summary>
public enum OffenseStage
{
    Idle,
    Gather,
    Embark,
    Land,
    Siege,
    Return,
}

/// <summary>DD-133: at war the AI gathers an attack force, brings it to an enemy Trading Post over land or by troop
/// transport, destroys blocking towers and castles and captures the settlement. Warships escort the transport.
/// All attack state lives in <see cref="AiState.Memory"/>.</summary>
public sealed partial class MediumAi
{
    public const string TransportId = "troop_transport";
    public const string WarshipId = "small_warship";
    public const string CavalryId = "cavalry";
    public const string CannoneerId = "cannoneer";
    /// <summary>The force turns back below this share of its starting size.</summary>
    public const double RetreatFraction = 0.4;
    public const double SiegeSeconds = 360;
    /// <summary>A phase without progress for this long is abandoned.</summary>
    public const double PhaseHangSeconds = 180;
    private const double WarshipEngageRadius = 16;
    private const double EscortDistance = 8;
    private const double PatrolDistance = 10;
    private const int LandingSearchRadius = 24;
    private const int WarshipMinCannons = 4;

    internal const string OffStageKey = "offStage";
    internal const string OffTargetKey = "offTarget";
    internal const string OffShipKey = "offShip";
    internal const string OffSinceKey = "offSince";
    internal const string OffCooldownKey = "offCooldown";
    internal const string OffStartKey = "offStart";
    /// <summary>DD-159: the wall piece the warships shoot down so that the transport can land.</summary>
    internal const string OffBreachKey = "offBreach";
    internal const string OffUnitPrefix = "offUnit:";
    private const string MilBuyKey = "milBuy";
    private const double MilBuySeconds = 120;

    internal OffenseStage Stage => OffenseStageOf(_ai);

    internal static OffenseStage OffenseStageOf(AiState ai) =>
        ai.Memory.TryGetValue(OffStageKey, out var s) ? (OffenseStage)s : OffenseStage.Idle;

    /// <summary>An attack is being gathered, carried out or brought home.</summary>
    internal bool OffenseRunning() => OffenseRunning(_ai);

    internal static bool OffenseRunning(AiState ai) => OffenseStageOf(ai) != OffenseStage.Idle;

    private static string OffUnitKey(int id) => OffUnitPrefix + id.ToString(CultureInfo.InvariantCulture);

    private long Off(string key) => _ai.Memory.TryGetValue(key, out var v) ? v : 0;

    private void SetStage(OffenseStage stage)
    {
        _ai.Memory[OffStageKey] = (long)stage;
        _ai.Memory[OffSinceKey] = Tick;
    }

    private bool TryIssue(IGameCommand command, string? what = null) => _sim.Validate(_pid, command).Success && Issue(command, what);

    private HashSet<int> OffenseUnitIds()
    {
        var ids = new HashSet<int>();
        if (Stage == OffenseStage.Idle) return ids;
        foreach (var key in _ai.Memory.Keys)
            if (key.StartsWith(OffUnitPrefix, StringComparison.Ordinal)
                && int.TryParse(key.AsSpan(OffUnitPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                ids.Add(id);
        return ids;
    }

    /// <summary>Living units of the force in id order; keys of dead units are dropped.</summary>
    private List<UnitState> OffenseUnits()
    {
        var units = new List<UnitState>();
        foreach (var id in OffenseUnitIds().OrderBy(i => i))
        {
            if (_sim.State.Units.TryGetValue(id, out var u) && u.OwnerId == _pid && u.Health > 0) units.Add(u);
            else _ai.Memory.Remove(OffUnitKey(id));
        }
        return units;
    }

    private void ClearOffense()
    {
        List<string>? stale = null;
        foreach (var key in _ai.Memory.Keys)
            if (key is OffStageKey or OffTargetKey or OffShipKey or OffSinceKey or OffStartKey or OffBreachKey
                || key.StartsWith(OffUnitPrefix, StringComparison.Ordinal))
                (stale ??= []).Add(key);
        if (stale is null) return;
        foreach (var key in stale) _ai.Memory.Remove(key);
    }

    private void EndOffense(string why)
    {
        var ship = OffenseShip();
        var walking = new List<int>();
        foreach (var u in OffenseUnits())
            if (u.IsOnLand && u.BoardShipId != 0 && walking.Count < UnitRules.MaxUnitsPerCommand) walking.Add(u.Id);
        if (walking.Count > 0) TryIssue(new StopUnitsCommand(walking));
        ClearOffense();
        _ai.Memory.Remove(LandWarHoldKey);
        _ai.Memory[OffCooldownKey] = Tick + SimTime.SecondsToTicks(_diff.AttackCooldownSeconds);
        Log(why);
        if (ship is not null && ship.EmbarkedCount == 0 && Settlement(_ai.HomeSettlementId) is { } home && ship.DockedAtId != home.Id)
            TryIssue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
    }

    private ShipState? OffenseShip() =>
        _ai.Memory.TryGetValue(OffShipKey, out var id) && _sim.State.Ships.TryGetValue((int)id, out var ship)
        && ship.OwnerId == _pid && ship.Health > 0 ? ship : null;

    private SettlementState? OffenseTarget() =>
        _ai.Memory.TryGetValue(OffTargetKey, out var id) && _sim.State.Settlements.TryGetValue((int)id, out var s) ? s : null;

    private bool AtWarWith(int other) =>
        other > 0 && other != _pid && _sim.State.Players.TryGetValue(other, out var p) && !p.IsDefeated
        && _sim.State.Diplomacy.TryGetValue(DiplomacyRules.PairKey(_pid, other), out var rel) && rel.Status == DiplomaticStatus.War;

    private bool HasOwnSettlementOn(int island)
    {
        foreach (var s in _sim.State.Settlements.Values)
            if (s.OwnerId == _pid && _sim.Map.GetIslandIndex(s.IslandId) == island) return true;
        return false;
    }

    private int IslandOf(SettlementState s) => _sim.Map.GetIslandIndex(s.IslandId);

    /// <summary>The building the force gathers at and returns to: the home castle, else the home Trading Post.</summary>
    private BuildingState? MusterPoint(SettlementState home)
    {
        var island = IslandOf(home);
        foreach (var b in _sim.State.Buildings.Values)
            if (b.OwnerId == _pid && !b.IsRuin && b.Construction == ConstructionState.Completed
                && _sim.Content.FindBuilding(b.DefId) is { TrainsUnits: true } && _sim.Map.GetIslandIndex(b.Origin) == island)
                return b;
        return _sim.State.Buildings.TryGetValue(home.TradingPostBuildingId, out var post) ? post : null;
    }

    private BuildingState? HomeCastle(SettlementState home) =>
        MusterPoint(home) is { } b && Def(b.DefId).TrainsUnits ? b : null;

    /// <summary>Passable ground next to a building; a Trading Post's origin may lie on water, so its settlement's island counts.</summary>
    private TilePos? Ground(BuildingState b, BuildingDefinition def, int ownerId, int component = 0)
    {
        var island = _sim.State.Settlements.TryGetValue(b.SettlementId, out var s) ? IslandOf(s) : _sim.Map.GetIslandIndex(b.Origin);
        if (island < 0) return null;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var (cx, cy) = UnitRules.FootprintCentre(b, def);
        return LandNavigation.For(_sim).NearestPassable(cx, cy, (Math.Max(w, h) + 1) / 2 + 3, ownerId, island, component);
    }

    private int LandComponentOf(BuildingState b) =>
        Ground(b, Def(b.DefId), _pid) is { } t ? LandNavigation.For(_sim).IslandComponentOf(t) : 0;

    private bool OverLand(BuildingState muster, BuildingState target)
    {
        var a = LandComponentOf(muster);
        return a != 0 && a == LandComponentOf(target);
    }

    // ---------------------------------------------------------------- state machine

    private void ManageOffense(SettlementState home)
    {
        if (_ai.Memory.TryGetValue(OffCooldownKey, out var until) && Tick >= until) _ai.Memory.Remove(OffCooldownKey);
        if (_ai.Memory.TryGetValue(MilBuyKey, out var bought) && Tick - bought >= SimTime.SecondsToTicks(MilBuySeconds)) _ai.Memory.Remove(MilBuyKey);
        var stage = Stage;
        if (stage == OffenseStage.Idle)
        {
            ClearOffense();
            TryStartOffense(home);
            return;
        }

        if (_ai.Memory.ContainsKey(OffShipKey) && OffenseShip() is null)
        {
            EndOffense("The troop transport was lost: attack abandoned.");
            return;
        }
        if (MusterPoint(home) is not { } muster)
        {
            EndOffense("No place to gather: attack abandoned.");
            return;
        }

        var units = OffenseUnits();
        var target = OffenseTarget();
        if (stage != OffenseStage.Return)
        {
            string? back = null;
            if (target is null || !_sim.State.Buildings.ContainsKey(target.TradingPostBuildingId)) back = "The target is gone.";
            else if (target.OwnerId == _pid) back = $"{target.Name} is ours.";
            else if (!AtWarWith(target.OwnerId)) back = $"No longer at war with the owner of {target.Name}.";
            else if (stage != OffenseStage.Gather && units.Count < Off(OffStartKey) * RetreatFraction) back = "Too many losses.";
            else if (stage == OffenseStage.Siege && Tick - Off(OffSinceKey) >= SimTime.SecondsToTicks(SiegeSeconds)) back = "The siege took too long.";
            else if (stage != OffenseStage.Siege && PhaseHangs(home, target)) back = $"The attack got stuck ({stage}).";
            if (back is not null)
            {
                BeginReturn(back);
                stage = Stage;
                if (stage == OffenseStage.Idle) return;
            }
        }
        else if (PhaseHangs(home, target))
        {
            EndOffense("The way home took too long: attack force released.");
            return;
        }

        switch (stage)
        {
            case OffenseStage.Gather: Gather(home, muster, target!); break;
            case OffenseStage.Embark: Embark(target!, units); break;
            case OffenseStage.Land: Land(target!, units); break;
            case OffenseStage.Siege: Siege(target!, units); break;
            case OffenseStage.Return: ReturnHome(muster, units); break;
        }
    }

    private void BeginReturn(string why)
    {
        if (OffenseUnitIds().Count == 0)
        {
            EndOffense(why + " Attack called off.");
            return;
        }
        Log(why + " Bringing the attack force home.");
        SetStage(OffenseStage.Return);
    }

    /// <summary>No progress for <see cref="PhaseHangSeconds"/>, plus the travel time of the way.</summary>
    private bool PhaseHangs(SettlementState home, SettlementState? target)
    {
        var elapsed = Tick - Off(OffSinceKey);
        var limit = PhaseHangSeconds;
        if (Stage != OffenseStage.Gather && target is not null
            && _sim.State.Buildings.TryGetValue(home.TradingPostBuildingId, out var a)
            && _sim.State.Buildings.TryGetValue(target.TradingPostBuildingId, out var b))
        {
            var speed = _sim.Content.FindShip(TransportId)?.MaxSpeed ?? 3;
            var travel = UnitRules.Distance(a.Origin.X, a.Origin.Y, b.Origin.X, b.Origin.Y) / Math.Max(0.5, speed);
            limit += Stage == OffenseStage.Return ? 3 * travel : 1.5 * travel;
        }
        return elapsed > SimTime.SecondsToTicks(limit);
    }

    private void Progress() => _ai.Memory[OffSinceKey] = Tick;

    private void TryStartOffense(SettlementState home)
    {
        if (_diff.AttackForceSize <= 0 || _ai.Memory.ContainsKey(OffCooldownKey)) return;
        if (HomeCastle(home) is not { } castle) return;
        if (ChooseTarget(castle) is not { } target) return;
        _ai.Memory[OffTargetKey] = target.Id;
        SetStage(OffenseStage.Gather);
        Log($"Gathering {_diff.AttackForceSize} units to attack {target.Name}.");
    }

    /// <summary>The enemy's home settlement: its AI home, else its oldest settlement.</summary>
    private int EnemyHomeId(int owner)
    {
        if (_sim.State.AiStates.TryGetValue(owner, out var ai) && _sim.State.Settlements.TryGetValue(ai.HomeSettlementId, out var h)
            && h.OwnerId == owner) return h.Id;
        foreach (var s in _sim.State.Settlements.Values)
            if (s.OwnerId == owner) return s.Id;
        return 0;
    }

    /// <summary>Cheapest enemy Trading Post by distance, defenders on its island and blocking towers or castles.</summary>
    internal SettlementState? ChooseTarget(BuildingState castle)
    {
        var (cx, cy) = UnitRules.FootprintCentre(castle, Def(castle.DefId));
        var wait = SimTime.SecondsToTicks(_diff.AttackDelaySeconds + Math.Max(0, _diff.ReactionDelaySeconds));
        var canSail = FindTransport() is not null || ShipUnlocked(TransportId);
        var caution = StandingArmy ? 1.0 : 2.0;
        var transport = FindTransport();
        var warship = HasArmedWarship();
        SettlementState? best = null;
        var bestScore = double.MaxValue;
        foreach (var s in _sim.State.Settlements.Values)
        {
            if (!AtWarWith(s.OwnerId)) continue;
            var rel = _sim.State.Diplomacy[DiplomacyRules.PairKey(_pid, s.OwnerId)];
            if (Tick - rel.LastStatusChangeTick < wait) continue;
            if (!_sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var kontor)) continue;
            var enemyHome = EnemyHomeId(s.OwnerId) == s.Id;
            if (enemyHome && !StandingArmy) continue;
            var land = OverLand(castle, kontor);
            if (!land && !canSail) continue;
            if (LandComponentOf(kontor) == 0) continue;
            if (!land && transport is not null && !warship && !CanLand(transport, kontor)) continue;

            var island = IslandOf(s);
            var defenders = 0;
            foreach (var u in _sim.State.Units.Values)
                if (u.IsOnLand && IsDefender(u.OwnerId, s.OwnerId) && UnitRules.IslandIndex(_sim, u) == island) defenders++;
            var blockers = BlockingDefenses(kontor).Count;
            var (kx, ky) = UnitRules.FootprintCentre(kontor, Def(kontor.DefId));
            var score = UnitRules.Distance(cx, cy, kx, ky)
                + caution * (defenders * 15 + blockers * 40)
                + (land ? 0 : 40)
                + (enemyHome ? 60 : 0);
            if (score < bestScore) { bestScore = score; best = s; }
        }
        return best;
    }

    private bool IsDefender(int unitOwner, int owner) =>
        unitOwner == owner || (unitOwner > 0 && unitOwner != _pid && DiplomacyRules.GetStatus(_sim, owner, unitOwner) == DiplomaticStatus.Alliance);

    /// <summary>Intact towers and castles of the Trading Post's owner that block its capture.</summary>
    private List<BuildingState> BlockingDefenses(BuildingState kontor)
    {
        var mil = UnitRules.Military(_sim);
        var kontorDef = Def(kontor.DefId);
        var result = new List<BuildingState>();
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != kontor.OwnerId || b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            if (_sim.Content.FindBuilding(b.DefId) is not { } def || !(def.TrainsUnits || def.Id == mil.TowerBuildingId)) continue;
            var (bx, by) = UnitRules.FootprintCentre(b, def);
            if (UnitRules.DistanceToFootprint(bx, by, kontor, kontorDef) <= mil.CaptureDefenseBuildingRadius) result.Add(b);
        }
        return result;
    }

    // ---------------------------------------------------------------- gathering

    private void Gather(SettlementState home, BuildingState muster, SettlementState target)
    {
        var kontor = _sim.State.Buildings[target.TradingPostBuildingId];
        var land = OverLand(muster, kontor);
        ShipState? transport = null;
        if (!land)
        {
            transport = FindTransport();
            if (transport is null)
            {
                if (OrderMilitaryShip(home, TransportId, $"Ordered a troop transport for the attack on {target.Name}.")) Progress();
            }
            else if (!CanLand(transport, kontor) && !HasArmedWarship())
            {
                BeginReturn($"Walls close the shore of {target.Name} and there is no warship to open them.");
                return;
            }
        }
        if (muster.Training is { Count: > 0 } || (_ai.ShipTask == TaskBuy && SwordsToBuy(home) > 0)) Progress();

        var component = LandComponentOf(muster);
        var nav = LandNavigation.For(_sim);
        var ready = new List<UnitState>();
        var onIsland = 0;
        foreach (var u in _sim.State.Units.Values)
        {
            if (u.OwnerId != _pid) continue;
            if (u.IsOnLand && EmbarkPlanner.UnitComponent(_sim, nav, u) != component) continue;
            if (!u.IsOnLand) { onIsland++; continue; }
            onIsland++;
            if (u.HealTargetId != 0 || u.BoardShipId != 0 || u.Health < UnitRules.Def(_sim, u).MaxHealth * HealBelowFraction) continue;
            ready.Add(u);
        }
        var wanted = Math.Min(_diff.AttackForceSize, UnitRules.MaxUnitsPerCommand);
        var spare = onIsland - GarrisonTarget();
        if (spare < wanted || ready.Count < wanted || (!land && transport is null)) return;

        // The newest units march; adaptive armies send their counter units first.
        IEnumerable<UnitState> order = Enumerable.Reverse(ready);
        if (_diff.AdaptiveUnitMix) order = order.OrderBy(u => u.DefId is CavalryId or CannoneerId ? 0 : u.DefId == MusketeerId ? 1 : 2).ThenByDescending(u => u.Id);
        var slots = transport is null ? int.MaxValue : EmbarkRules.Capacity(_sim, transport) - EmbarkRules.UsedSlots(_sim, transport);
        var force = new List<UnitState>();
        foreach (var u in order)
        {
            if (force.Count >= wanted) break;
            var need = UnitRules.Def(_sim, u).TransportSlots;
            if (need > slots) continue;
            slots -= need;
            force.Add(u);
        }
        if (force.Count == 0) return;
        force.Sort(static (a, b) => a.Id.CompareTo(b.Id));
        foreach (var u in force) _ai.Memory[OffUnitKey(u.Id)] = 1;
        _ai.Memory[OffStartKey] = force.Count;
        if (transport is not null) _ai.Memory[OffShipKey] = transport.Id;
        SetStage(land ? OffenseStage.Siege : OffenseStage.Embark);
        Log($"{force.Count} units set off against {target.Name}.");
        _sim.Emit(new SimEvent(Tick, SimEventType.AiInvasionLaunched, target.OwnerId)
            { EntityId = kontor.Id, Value = _pid, Message = target.Name });
        if (land) Siege(target, force);
        else Embark(target, force);
    }

    private ShipState? FindTransport()
    {
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && s.DefId == TransportId && s.Health > 0 && s.EmbarkedCount == 0 && s.TradeRouteId == 0) return s;
        return null;
    }

    private bool ShipUnlocked(string shipId) =>
        _sim.Content.FindShip(shipId) is { } def
        && (def.Unlock is not { } u || ConstructionRules.PlayerResidentsAtOrAbove(_sim, _pid, u.TierId) >= u.MinResidents);

    private int QueuedShips(string shipId)
    {
        var n = 0;
        foreach (var b in _sim.State.Buildings.Values)
            if (b.OwnerId == _pid && b.Shipyard is { } yard)
                foreach (var o in yard.Queue)
                    if (o.Kind == ShipyardOrderKind.Build && o.ShipDefId == shipId) n++;
        return n;
    }

    /// <summary>Orders a military ship at a home shipyard. True while the ship or its shipyard is on the way.</summary>
    private bool OrderMilitaryShip(SettlementState home, string shipId, string log)
    {
        if (_sim.Content.FindShip(shipId) is not { } ship || !ShipUnlocked(shipId)) return false;
        if (QueuedShips(shipId) > 0) return true;
        BuildingState? yard = null;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.SettlementId != home.Id || b.IsRuin) continue;
            if (_sim.Content.FindBuilding(b.DefId) is not { } def || !def.BuildableShips.Contains(shipId)) continue;
            if (b.Construction != ConstructionState.Completed) return true;
            yard ??= b;
        }
        if (yard is null)
        {
            if (_sim.Content.FindBuilding(AiContentIds.Shipyard) is not { } yardDef || !Unlocked(home, yardDef)
                || SiteCoolingDown(home, yardDef.Id) || _player.Treasury < yardDef.BuildCost.Coins + _diff.ReserveCoins / 2) return false;
            return TryBuild(home, new SiteRequest(yardDef.Id));
        }
        if (yard.Shipyard is not { Queue.Count: 0 }) return true;
        if (FleetRules.FleetCount(_sim, _pid) >= FleetRules.FleetLimit(_sim, _pid))
        {
            var census = CensusOf(home);
            ManageHarbourOffice(home, census);
            return census.Buildings.Any(b => b.DefId == AiContentIds.HarbourOffice && b.Construction != ConstructionState.Completed);
        }
        var cmd = new BuildShipCommand(yard.Id, shipId);
        var check = _sim.Validate(_pid, cmd);
        if (check.Success && _player.Treasury - ship.BuildCost.Coins >= _diff.ReserveCoins / 4) return Issue(cmd, log);
        if (check.Reason == CommandRejectReason.InsufficientResources)
            foreach (var g in ship.BuildCost.Goods)
                if (ConstructionRules.Available(home, g.Resource) < g.Amount) _ai.Memory["short:" + g.Resource] = Tick;
        return false;
    }

    /// <summary>DD-133 adaptive mix: the counter unit the army lacks most against its enemies.</summary>
    internal UnitDefinition? CounterUnit()
    {
        var focus = OffenseTarget()?.OwnerId ?? 0;
        int cannoneers = 0, cavalry = 0, towers = 0;
        foreach (var u in _sim.State.Units.Values)
        {
            if (focus != 0 ? u.OwnerId != focus : !AtWarWith(u.OwnerId)) continue;
            if (u.DefId == CannoneerId) cannoneers++;
            else if (u.DefId == CavalryId) cavalry++;
        }
        var towerId = UnitRules.Military(_sim).TowerBuildingId;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.DefId != towerId || b.IsRuin) continue;
            if (focus != 0 ? b.OwnerId == focus : AtWarWith(b.OwnerId)) towers++;
        }
        int own = 0, ownCavalry = 0, ownMusketeers = 0, ownCannoneers = 0;
        foreach (var u in _sim.State.Units.Values)
        {
            if (u.OwnerId != _pid) continue;
            own++;
            if (u.DefId == CavalryId) ownCavalry++;
            else if (u.DefId == MusketeerId) ownMusketeers++;
            else if (u.DefId == CannoneerId) ownCannoneers++;
        }
        var cap = Math.Max(2, (own + 1) / 2);
        UnitDefinition? best = null;
        var bestGap = 0;
        void Consider(string id, int want, int have)
        {
            var gap = Math.Min(want, cap) - have;
            if (gap <= bestGap || _sim.Content.FindUnit(id) is not { } def || !UnitRules.IsUnlocked(_sim, _pid, def)) return;
            bestGap = gap;
            best = def;
        }
        Consider(CavalryId, cannoneers, ownCavalry);
        Consider(MusketeerId, cavalry, ownMusketeers);
        Consider(CannoneerId, towers * 2, ownCannoneers);
        return best;
    }

    /// <summary>Goods a trader trip should bring for an attack or the warships: missing ship materials and counter weapons.</summary>
    private List<(string Resource, int Amount)> MilitaryGoodsToBuy(SettlementState home)
    {
        var goods = new List<(string, int)>();
        if (_sim.State.Match.PeacefulMode) return goods;
        void Add(string resource, int amount)
        {
            if (amount > 0 && !goods.Any(g => g.Item1 == resource)) goods.Add((resource, amount));
        }
        if (Stage == OffenseStage.Gather && OffenseTarget() is { } target && MusterPoint(home) is { } muster
            && _sim.State.Buildings.TryGetValue(target.TradingPostBuildingId, out var kontor)
            && !OverLand(muster, kontor) && FindTransport() is null && QueuedShips(TransportId) == 0
            && _sim.Content.FindShip(TransportId) is { } transport)
            foreach (var g in transport.BuildCost.Goods) Add(g.Resource, g.Amount - ConstructionRules.Available(home, g.Resource));
        if (_diff.AdaptiveUnitMix && KeepsArmy() && CounterUnit() is { } counter && ArmyTarget() > UnitRules.CountUnitsWithTraining(_sim.State, _pid))
            foreach (var g in counter.Cost.Goods)
                if (g.Resource != SwordsId) Add(g.Resource, g.Amount * 3 - ConstructionRules.Available(home, g.Resource));
        return goods;
    }

    // ---------------------------------------------------------------- transport

    private void Embark(SettlementState target, List<UnitState> units)
    {
        if (OffenseShip() is not { } ship) return;
        var ashore = units.Where(u => u.IsOnLand).ToList();
        if (ashore.Count == 0)
        {
            if (ship.EmbarkedCount == 0) { EndOffense("Nobody boarded the transport: attack abandoned."); return; }
            SetStage(OffenseStage.Land);
            Land(target, units);
            return;
        }
        if (ship.EmbarkPoint is not null && ashore.All(u => u.BoardShipId == ship.Id)) return;
        var free = EmbarkRules.Capacity(_sim, ship) - EmbarkRules.UsedSlots(_sim, ship);
        var ids = new List<int>();
        foreach (var u in ashore)
        {
            var need = UnitRules.Def(_sim, u).TransportSlots;
            if (need > free) { _ai.Memory.Remove(OffUnitKey(u.Id)); continue; }
            free -= need;
            ids.Add(u.Id);
        }
        if (ids.Count > 0) TryIssue(new EmbarkUnitsCommand(ids, ship.Id), $"{ids.Count} units board the troop transport.");
    }

    private void Land(SettlementState target, List<UnitState> units)
    {
        if (OffenseShip() is not { } ship) return;
        if (ship.EmbarkedCount == 0)
        {
            SetStage(OffenseStage.Siege);
            Siege(target, units);
            return;
        }
        if (ship.DisembarkPoint is not null) return;
        var kontor = _sim.State.Buildings[target.TradingPostBuildingId];
        if (LandingSite(ship, kontor) is { } site
            && TryIssue(new DisembarkUnitsCommand(ship.Id, site.X + 0.5, site.Y + 0.5), $"Sailing to land near {target.Name}."))
        {
            _ai.Memory.Remove(OffBreachKey);
            return;
        }

        // DD-159: no way ashore. The warships shoot one wall piece after the other until a landing place opens.
        if (!HasArmedWarship() || BreachTarget(ship, kontor) is not { } wall)
        {
            BeginReturn($"No way ashore at {target.Name}.");
            return;
        }
        if (Off(OffBreachKey) == wall.Id) return;
        _ai.Memory[OffBreachKey] = wall.Id;
        Progress();
        Log($"The warships open a breach in the {Def(wall.DefId).Name} at {target.Name}.");
    }

    /// <summary>A warship with cannons that this AI commands (levels without warships leave theirs alone).</summary>
    private bool HasArmedWarship()
    {
        if (_diff.Warships <= 0) return false;
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && s.DefId == WarshipId && s.Health > 0 && s.MountedCannons > 0) return true;
        return false;
    }

    /// <summary>Some landing place leads to the Trading Post without passing a wall.</summary>
    private bool CanLand(ShipState ship, BuildingState kontor) =>
        Ground(kontor, Def(kontor.DefId), _pid) is { } g && EmbarkPlanner.FindLandingPoint(_sim, ship, g.X + 0.5, g.Y + 0.5, out _) is not null;

    /// <summary>DD-159: the wall piece the warships have to shoot next to open a way from the sea to the Trading Post.</summary>
    internal BuildingState? BreachTarget(ShipState ship, BuildingState kontor)
    {
        var water = WaterNavigation.For(_sim);
        var sea = EmbarkPlanner.ShipComponent(water, ship);
        if (sea == 0) return null;
        var range = Math.Max(2, (int)(_sim.Content.FindShip(WarshipId)?.AttackRange ?? 0));
        return WallOnTheWay(kontor, AtSea, wall => water.NearestNavigable(wall.Origin, range, sea) is not null);

        bool AtSea(TilePos t)
        {
            foreach (var d in TilePos.AllNeighbours)
            {
                var w = new TilePos(t.X + d.X, t.Y + d.Y);
                if (water.IsNavigable(w) && water.ComponentOf(w) == sea) return true;
            }
            return false;
        }
    }

    /// <summary>DD-159: the hostile wall piece to destroy next so that a way to the Trading Post opens: spreads out from the Trading Post
    /// over free ground and passes as few wall pieces as possible until it meets a tile that is an <paramref name="end"/>. The outermost
    /// piece of that way comes first. Of the ways with equally few pieces the nearest one outside the range of towers wins.
    /// Null = no such way, or no wall on it.</summary>
    private BuildingState? WallOnTheWay(BuildingState kontor, Func<TilePos, bool> end, Func<BuildingState, bool>? canHit = null)
    {
        var land = LandNavigation.For(_sim);
        var def = Def(kontor.DefId);
        if (Ground(kontor, def, _pid) is not { } start) return null;
        var island = _sim.Map.GetIslandIndex(start);
        var (kx, ky) = UnitRules.FootprintCentre(kontor, def);
        int cx = (int)kx, cy = (int)ky;
        var towers = HostileTowers();

        // Tile → outermost wall piece on the way from the Trading Post (0 = none).
        var way = new Dictionary<TilePos, int> { [start] = 0 };
        var open = new List<TilePos> { start };
        while (open.Count > 0)
        {
            for (var i = 0; i < open.Count; i++)
                foreach (var d in TilePos.Orthogonal)
                    if (New(open[i], d) is { } n && land.IsPassable(n, _pid) && way.TryAdd(n, way[open[i]])) open.Add(n);

            BuildingState? best = null;
            var bestScore = double.MaxValue;
            foreach (var t in open)
            {
                if (way[t] == 0 || !end(t)) continue;
                var score = UnitRules.DistanceToFootprint(t.X + 0.5, t.Y + 0.5, kontor, def) + TowerThreat(towers, t, t);
                if (score >= bestScore) continue;
                var wall = _sim.State.Buildings[way[t]];
                if (canHit?.Invoke(wall) == false) continue;
                bestScore = score;
                best = wall;
            }
            if (best is not null) return best;

            var next = new List<TilePos>();
            foreach (var t in open)
                foreach (var d in TilePos.Orthogonal)
                    if (New(t, d) is { } n && _sim.State.Buildings.TryGetValue(_sim.Grid.BuildingAt(n), out var b)
                        && BuildingCombatRules.IsAttackable(_sim, b, out var wallDef) && wallDef.RuinPassable
                        && DiplomacyRules.AreHostile(_sim, _pid, b.OwnerId) && way.TryAdd(n, b.Id)) next.Add(n);
            open = next;
        }
        return null;

        TilePos? New(TilePos t, TilePos d)
        {
            var n = new TilePos(t.X + d.X, t.Y + d.Y);
            return Math.Max(Math.Abs(n.X - cx), Math.Abs(n.Y - cy)) <= LandingSearchRadius && _sim.Map.InBounds(n)
                && _sim.Map.GetIslandIndex(n) == island && !way.ContainsKey(n) ? n : null;
        }
    }

    private List<(BuildingState B, BuildingDefinition D, double Range)> HostileTowers()
    {
        var towers = new List<(BuildingState, BuildingDefinition, double)>();
        foreach (var b in _sim.State.Buildings.Values)
            if (BuildingCombatRules.IsAttackable(_sim, b, out var d) && d.Defense is { Range: > 0, Damage: > 0 } defense
                && DiplomacyRules.AreHostile(_sim, _pid, b.OwnerId))
                towers.Add((b, d, defense.Range));
        return towers;
    }

    /// <summary>Penalty of a landing place (land and water tile) in the range of towers.</summary>
    private static double TowerThreat(List<(BuildingState B, BuildingDefinition D, double Range)> towers, TilePos land, TilePos water)
    {
        var score = 0.0;
        foreach (var (b, d, range) in towers)
        {
            var dist = Math.Min(UnitRules.DistanceToFootprint(land.X + 0.5, land.Y + 0.5, b, d), UnitRules.DistanceToFootprint(water.X + 0.5, water.Y + 0.5, b, d));
            if (dist <= range + 1) score += 100 + (range + 1 - dist) * 10;
        }
        return score;
    }

    /// <summary>Coastal land near the Trading Post, outside the range of hostile towers where possible.</summary>
    internal TilePos? LandingSite(ShipState ship, BuildingState kontor)
    {
        var land = LandNavigation.For(_sim);
        var water = WaterNavigation.For(_sim);
        var component = LandComponentOf(kontor);
        var sea = EmbarkPlanner.ShipComponent(water, ship);
        if (component == 0 || sea == 0) return null;
        var def = Def(kontor.DefId);
        var (kx, ky) = UnitRules.FootprintCentre(kontor, def);
        var towers = HostileTowers();

        TilePos? best = null;
        var bestScore = double.MaxValue;
        int cx = (int)kx, cy = (int)ky;
        for (var y = cy - LandingSearchRadius; y <= cy + LandingSearchRadius; y++)
        for (var x = cx - LandingSearchRadius; x <= cx + LandingSearchRadius; x++)
        {
            var w = new TilePos(x, y);
            if (!water.IsNavigable(w) || water.ComponentOf(w) != sea) continue;
            if (EmbarkPlanner.LandNeighbour(land, w, _pid, component, kx, ky) is not { } l) continue;
            var score = UnitRules.DistanceToFootprint(l.X + 0.5, l.Y + 0.5, kontor, def) + TowerThreat(towers, l, w);
            if (score < bestScore) { bestScore = score; best = l; }
        }
        return best ?? Ground(kontor, def, _pid, component);
    }

    // ---------------------------------------------------------------- siege

    private void Siege(SettlementState target, List<UnitState> units)
    {
        var kontor = _sim.State.Buildings[target.TradingPostBuildingId];
        var def = Def(kontor.DefId);
        var component = LandComponentOf(kontor);
        var nav = LandNavigation.For(_sim);
        var force = units.Where(u => u.IsOnLand && EmbarkPlanner.UnitComponent(_sim, nav, u) == component).ToList();
        if (force.Count == 0) return;
        double fx = force.Average(u => u.X), fy = force.Average(u => u.Y);

        BuildingState? blocker = null;
        var best = double.MaxValue;
        foreach (var b in BlockingDefenses(kontor))
        {
            var d = UnitRules.DistanceToFootprint(fx, fy, b, Def(b.DefId));
            if (d < best) { best = d; blocker = b; }
        }
        if (blocker is not null)
        {
            var ids = force.Where(u => u.AttackTargetBuildingId != blocker.Id).Select(u => u.Id).ToList();
            if (ids.Count > 0)
                TryIssue(new AttackBuildingUnitsCommand(ids, blocker.Id), $"Attacking the {Def(blocker.DefId).Name} guarding {target.Name}.");
            return;
        }

        var mil = UnitRules.Military(_sim);
        UnitState? defender = null;
        best = double.MaxValue;
        foreach (var u in _sim.State.Units.Values)
        {
            if (!u.IsOnLand || u.Health <= 0 || !IsDefender(u.OwnerId, target.OwnerId) || !DiplomacyRules.AreHostile(_sim, _pid, u.OwnerId)) continue;
            if (UnitRules.DistanceToFootprint(u.X, u.Y, kontor, def) > mil.CaptureDefenderRadius) continue;
            var d = UnitRules.Distance(fx, fy, u.X, u.Y);
            if (d < best) { best = d; defender = u; }
        }
        if (defender is not null)
        {
            var ids = force.Where(u => !LandCombatRules.HasTarget(u)
                && UnitRules.DistanceToFootprint(u.X, u.Y, kontor, def) <= mil.CaptureDefenderRadius + 2).Select(u => u.Id).ToList();
            if (ids.Count > 0 && TryIssue(new AttackUnitCommand(ids, defender.Id))) force = force.Where(u => !ids.Contains(u.Id)).ToList();
        }

        if (Ground(kontor, def, _pid, component) is not { } ground) return;
        double gx = ground.X + 0.5, gy = ground.Y + 0.5;

        // DD-159: a hostile gate connects both sides but lets nobody through. Units attack walls only on command.
        var lead = force[0];
        if (nav.FindPath(lead.X, lead.Y, gx, gy, _pid, 0) is not [.., var arrival] || arrival != (gx, gy))
        {
            if (WallOnTheWay(kontor, t => t == lead.Tile) is not { } wall) return;
            var free = force.Where(u => !LandCombatRules.HasTarget(u)).Select(u => u.Id).ToList();
            if (free.Count > 0)
                TryIssue(new AttackBuildingUnitsCommand(free, wall.Id), $"Breaking through the {Def(wall.DefId).Name} at {target.Name}.");
            return;
        }

        var march = new List<int>();
        foreach (var u in force)
        {
            if (LandCombatRules.HasTarget(u)) continue;
            if (u.Orders.Count > 0 && u.Orders[^1] is { Kind: UnitOrderKind.AttackMove } last
                && UnitRules.DistanceToFootprint(last.TargetX, last.TargetY, kontor, def) <= mil.CaptureRadius) continue;
            if (u.Orders.Count == 0 && UnitRules.DistanceToFootprint(u.X, u.Y, kontor, def) <= mil.CaptureRadius * 0.75) continue;
            march.Add(u.Id);
        }
        if (march.Count > 0) TryIssue(new AttackMoveUnitsCommand(march, gx, gy, Formation: false));
    }

    // ---------------------------------------------------------------- return

    private void ReturnHome(BuildingState muster, List<UnitState> units)
    {
        if (units.Count == 0) { EndOffense("The attack force is gone."); return; }
        var def = Def(muster.DefId);
        var component = LandComponentOf(muster);
        if (Ground(muster, def, _pid, component) is not { } ground) return;
        double gx = ground.X + 0.5, gy = ground.Y + 0.5;
        var nav = LandNavigation.For(_sim);
        var ship = OffenseShip();

        var abroad = new List<UnitState>();
        var walk = new List<int>();
        var home = 0;
        foreach (var u in units)
        {
            if (u.EmbarkedShipId != 0) continue;
            if (!u.IsOnLand) { home++; continue; }
            if (EmbarkPlanner.UnitComponent(_sim, nav, u) != component) { abroad.Add(u); continue; }
            if (UnitRules.DistanceToFootprint(u.X, u.Y, muster, def) <= ReturnDistance) { home++; continue; }
            if (u.Orders.Count > 0 && u.Orders[^1] is { Kind: UnitOrderKind.Move } last && u.BoardShipId == 0
                && UnitRules.DistanceToFootprint(last.TargetX, last.TargetY, muster, def) <= ReturnDistance) continue;
            walk.Add(u.Id);
        }
        if (walk.Count > 0) TryIssue(new MoveUnitsCommand(walk, gx, gy));
        if (home == units.Count) { EndOffense("The attack force is back home."); return; }
        if (ship is null)
        {
            if (abroad.Count > 0) EndOffense("No transport to bring the attack force home.");
            return;
        }

        if (abroad.Count > 0)
        {
            var free = EmbarkRules.Capacity(_sim, ship) - EmbarkRules.UsedSlots(_sim, ship);
            if (free > 0)
            {
                if (ship.EmbarkPoint is not null && abroad.All(u => u.BoardShipId == ship.Id)) return;
                var area = EmbarkPlanner.UnitComponent(_sim, nav, abroad[0]);
                var ids = new List<int>();
                foreach (var u in abroad)
                {
                    if (EmbarkPlanner.UnitComponent(_sim, nav, u) != area) continue;
                    var need = UnitRules.Def(_sim, u).TransportSlots;
                    if (need > free) continue;
                    free -= need;
                    ids.Add(u.Id);
                }
                if (ids.Count > 0 && TryIssue(new EmbarkUnitsCommand(ids, ship.Id), $"Picking up {ids.Count} units for the way home.")) return;
            }
        }
        if (ship.EmbarkedCount > 0 && ship.DisembarkPoint is null)
            TryIssue(new DisembarkUnitsCommand(ship.Id, gx, gy), "Sailing the attack force home.");
    }

    // ---------------------------------------------------------------- warships

    private int WarshipCount()
    {
        var n = QueuedShips(WarshipId);
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && s.DefId == WarshipId) n++;
        return n;
    }

    /// <summary>Cannons the warships still need from the home stock.</summary>
    private int WarshipCannonNeed()
    {
        if (_diff.Warships <= 0 || _sim.Content.FindShip(WarshipId) is not { } def) return 0;
        var need = 0;
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && s.DefId == WarshipId) need += Math.Max(0, def.MaxCannons - s.MountedCannons);
        return need + Math.Max(0, _diff.Warships - WarshipCount() + QueuedShips(WarshipId)) * WarshipMinCannons;
    }

    private void ManageWarships(SettlementState home)
    {
        if (_diff.Warships <= 0 || _sim.Content.FindShip(WarshipId) is not { } def) return;
        var stock = ConstructionRules.Available(home, NavalCombatSystem.CannonResourceId);
        if (WarshipCount() < _diff.Warships && stock >= WarshipMinCannons
            && _player.Treasury - def.BuildCost.Coins >= Reserve)
            OrderMilitaryShip(home, WarshipId, "Ordered a warship.");

        var escort = Stage is OffenseStage.Embark or OffenseStage.Land or OffenseStage.Siege or OffenseStage.Return ? OffenseShip() : null;
        var breach = Stage == OffenseStage.Land && _sim.State.Buildings.TryGetValue((int)Off(OffBreachKey), out var wall)
            && BuildingCombatRules.IsAttackable(_sim, wall, out _) ? wall : null;
        foreach (var ship in _sim.State.Ships.Values.Where(s => s.OwnerId == _pid && s.DefId == WarshipId && s.Health > 0).ToList())
        {
            if (ship.EmbarkedCount > 0) continue;
            stock = ConstructionRules.Available(home, NavalCombatSystem.CannonResourceId);
            var room = def.MaxCannons - ship.MountedCannons;
            var cargo = ship.CargoAmount(NavalCombatSystem.CannonResourceId);
            if (room > 0 && (cargo > 0 || stock > 0) && (ship.MountedCannons < WarshipMinCannons || escort is null))
            {
                if (ship.DockedAtId == home.Id || cargo >= room)
                {
                    var mount = Math.Min(room, cargo + (ship.DockedAtId == home.Id ? stock : 0));
                    if (mount > 0) TryIssue(new MountCannonsCommand(ship.Id, mount), $"Armed warship {ship.Id} with {mount} cannons.");
                }
                else if (stock > 0)
                {
                    if (!(ship.Orders.Count > 0 && ship.Orders[0] is { Kind: ShipOrderKind.DockAtSettlement } o && o.TargetId == home.Id))
                        TryIssue(new MoveShipCommand([ship.Id], 0, 0, home.Id), $"Warship {ship.Id} docks to take on cannons.");
                    continue;
                }
            }
            if (ship.MountedCannons == 0) continue;

            if (NearbyEnemyShip(ship, escort) is { } enemy)
            {
                if (ship.AttackTargetShipId != enemy.Id && !(ship.AttackTargetShipId != 0 && _sim.State.Ships.ContainsKey(ship.AttackTargetShipId)
                    && ship.Orders.Count > 0 && ship.Orders[0].Kind == ShipOrderKind.AttackShip))
                    TryIssue(new AttackShipCommand([ship.Id], enemy.Id), $"Warship {ship.Id} engages an enemy ship.");
                continue;
            }
            if (ship.Orders.Count > 0 && ship.Orders[0].Kind == ShipOrderKind.AttackShip) TryIssue(new StopShipCommand([ship.Id]));

            if (breach is not null)
            {
                if (ship.AttackTargetBuildingId != breach.Id || ship.Orders is not [{ Kind: ShipOrderKind.AttackBuilding }, ..])
                    TryIssue(new AttackBuildingCommand([ship.Id], breach.Id));
                continue;
            }

            if (escort is not null)
            {
                var (tx, ty) = escort.Orders.Count > 0 ? (escort.Orders[0].TargetX, escort.Orders[0].TargetY) : (escort.X, escort.Y);
                if (ship.Orders.Count > 0 && ship.Orders[0] is { Kind: ShipOrderKind.Move } m
                    && UnitRules.Distance(m.TargetX, m.TargetY, tx, ty) <= EscortDistance) continue;
                if (ship.Orders.Count == 0 && UnitRules.Distance(ship.X, ship.Y, tx, ty) <= EscortDistance) continue;
                TryIssue(new MoveShipCommand([ship.Id], tx, ty, Formation: false));
                continue;
            }
            PatrolHome(ship, home);
        }
    }

    private ShipState? NearbyEnemyShip(ShipState ship, ShipState? escort)
    {
        ShipState? best = null;
        var bestD = WarshipEngageRadius;
        foreach (var s in _sim.State.Ships.Values)
        {
            if (s.Health <= 0 || s.OwnerId == _pid || !DiplomacyRules.CanAttackShip(_sim, _pid, s)) continue;
            var d = UnitRules.Distance(ship.X, ship.Y, s.X, s.Y);
            if (escort is not null) d = Math.Min(d, UnitRules.Distance(escort.X, escort.Y, s.X, s.Y));
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    private void PatrolHome(ShipState ship, SettlementState home)
    {
        if (MaritimeRules.SettlementDockTile(_sim, home) is not { } dock) return;
        double dx = dock.X + 0.5, dy = dock.Y + 0.5;
        if (ship.Orders.Count > 0 && ship.Orders[0].Kind == ShipOrderKind.Pursue) return; // DD-155: patrols on after the fight
        if (ship.Orders.Count > 0 && ship.Orders[0].Kind == ShipOrderKind.Patrol
            && ship.Orders.Any(o => UnitRules.Distance(o.TargetX, o.TargetY, dx, dy) <= PatrolDistance * 2)) return;
        var water = WaterNavigation.For(_sim);
        var sea = EmbarkPlanner.ShipComponent(water, ship);
        if (sea == 0) return;
        var here = UnitRules.Distance(ship.X, ship.Y, dx, dy);
        if (here > PatrolDistance * 1.5 || ship.DockedAtId != 0)
        {
            if (ship.Orders.Count > 0 && ship.Orders[0] is { Kind: ShipOrderKind.Move } m
                && UnitRules.Distance(m.TargetX, m.TargetY, dx, dy) <= PatrolDistance * 1.5) return;
            if (WaterNear(water, sea, dx, dy, PatrolDistance / 2) is { } near)
                TryIssue(new MoveShipCommand([ship.Id], near.X + 0.5, near.Y + 0.5, Formation: false));
            return;
        }
        if (WaterNear(water, sea, ship.X, ship.Y, PatrolDistance) is { } far)
            TryIssue(new PatrolShipCommand([ship.Id], far.X + 0.5, far.Y + 0.5));
    }

    /// <summary>A water tile about <paramref name="distance"/> away in one of eight directions.</summary>
    private static TilePos? WaterNear(WaterNavigation water, int sea, double x, double y, double distance)
    {
        for (var k = 0; k < 8; k++)
        {
            var a = k * Math.PI / 4;
            var t = WaterNavigation.TileAt(x + Math.Cos(a) * distance, y + Math.Sin(a) * distance);
            if (water.IsNavigable(t) && water.ComponentOf(t) == sea) return t;
        }
        return water.NearestNavigable(WaterNavigation.TileAt(x, y), 4, sea);
    }

    // ---------------------------------------------------------------- after the war

    /// <summary>After a war, units above the garrison are dismissed while the running balance is negative.</summary>
    private void DismissSurplus(List<UnitState> units)
    {
        var last = _player.Finance.LastWindow;
        if (last.Taxes + last.TradeIncome - last.BuildingUpkeep - last.ShipUpkeep - last.MilitaryUpkeep >= 0) return;
        var surplus = units.Count - GarrisonTarget();
        if (surplus <= 0) return;
        var ids = new List<int>();
        for (var i = units.Count - 1; i >= 0 && ids.Count < surplus && ids.Count < UnitRules.MaxUnitsPerCommand; i--)
        {
            var u = units[i];
            if (!u.IsOnLand || u.BoardShipId != 0 || LandCombatRules.HasTarget(u)) continue;
            ids.Add(u.Id);
        }
        if (ids.Count > 0) TryIssue(new DismissUnitsCommand(ids), $"Balance negative: dismissed {ids.Count} surplus unit(s).");
    }
}
