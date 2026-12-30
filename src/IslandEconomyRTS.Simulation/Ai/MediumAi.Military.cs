using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-075/DD-133 (docs/design/MilitarySystem.md, "KI"): the AI defends with the same commands as a human and,
/// at war, attacks through <see cref="ManageOffense"/>.
/// <list type="bullet">
/// <item>Alert: at war with a player, or threatened (hostile land units on an own island or within
/// <see cref="ThreatRadius"/> tiles of an own Trading Post, hostile ships with troops aboard within that radius, capture
/// progress of someone else on an own Trading Post). The alert holds <see cref="AlertHoldSeconds"/> after the last
/// threat. Nothing military happens in peaceful mode.</item>
/// <item>While alerted: a castle on the home island once unlocked and affordable, and a garrison of
/// <see cref="GarrisonTarget"/> units trained there (musketeers alternate with infantry once unlocked and armed).
/// Without own sword production the main ship buys swords at the trader (<see cref="SwordsToBuy"/>).</item>
/// <item>Always (when it has units): units below <see cref="HealBelowFraction"/> HP go to heal, the garrison of an
/// island attack-moves against the hostile unit nearest to a threatened own Trading Post, and idle units without a
/// threat return next to their island's castle. Units of an attack force are left to the offense.</item>
/// </list></summary>
public sealed partial class MediumAi
{
    public const string CastleId = "castle";
    public const string InfantryId = "infantry";
    public const string MusketeerId = "musketeer";
    public const string SwordsId = "swords";
    /// <summary>Tiles around an own Trading Post in which hostile units or troop ships count as a threat.</summary>
    public const double ThreatRadius = 20;
    /// <summary>How long the AI stays alerted after the last threat.</summary>
    public const double AlertHoldSeconds = 180;
    public const int GarrisonBase = 4;
    public const int GarrisonResidentsPerUnit = 150;
    public const int GarrisonMax = 16;
    public const double HealBelowFraction = 0.4;
    /// <summary>Idle units farther than this from their castle walk back next to it.</summary>
    public const double ReturnDistance = 6;
    /// <summary>Units already attack-moving to within this many tiles of the threat point are not re-ordered.</summary>
    private const double RetargetDistance = 6;
    /// <summary>At most this many units' worth of swords per trader trip.</summary>
    private const int SwordUnitsPerTrip = 5;
    private const string AlertKey = "milAlert";
    private const string ThreatSeenKey = "milThreat";

    private readonly record struct Threat(int SettlementId, int Island, double X, double Y);

    /// <summary>One military turn (Develop phase, before the main ship's errands so a sword purchase can start).</summary>
    internal void ManageMilitary(SettlementState home)
    {
        if (_sim.State.Match.PeacefulMode || _sim.Content.FindUnit(InfantryId) is null)
        {
            ClearOffense();
            return;
        }
        var threats = FindThreats(out var nearby);
        var war = AtWar();
        var alarmed = war || threats.Count > 0 || nearby;
        var reacted = ReactionReady(alarmed);
        if (alarmed && reacted)
        {
            if (!Alerted())
                Log(threats.Count > 0 ? "Hostile troops on our island: raising a garrison."
                    : nearby ? "Hostile troops near our islands: raising a garrison." : "At war: raising a garrison.");
            _ai.Memory[AlertKey] = Tick;
        }

        ManageOffense(home);
        var force = OffenseUnitIds();
        var units = new List<UnitState>();
        foreach (var u in _sim.State.Units.Values)
            if (u.OwnerId == _pid) units.Add(u);
        if (units.Count > 0)
        {
            var healing = SendWoundedToHeal(units, force);
            var busy = reacted ? Defend(threats, units, healing, force) : [];
            ReturnToCastle(units, healing, busy, threats, force);
        }

        ManageWarships(home);
        if (!war && !Alerted() && !OffenseRunning()) DismissSurplus(units);

        if (!KeepsArmy()) return;
        if (EnsureCastle(home) is { } castle) TrainGarrison(castle);
    }

    /// <summary>DD-133: castle and garrison are kept while alerted, always with a standing army, and during an attack.</summary>
    private bool KeepsArmy() => Alerted() || StandingArmy || OffenseRunning();

    /// <summary>DD-133: levels other than the default one react to a threat after <see cref="AiDifficultyDefinition.ReactionDelaySeconds"/>.</summary>
    private bool ReactionReady(bool alarmed)
    {
        if (!alarmed)
        {
            _ai.Memory.Remove(ThreatSeenKey);
            return true;
        }
        if (_diff.Id == _sim.Content.Balance.DefaultAiDifficultyId || _diff.ReactionDelaySeconds <= 0) return true;
        if (Alerted())
        {
            _ai.Memory.Remove(ThreatSeenKey);
            return true;
        }
        if (!_ai.Memory.TryGetValue(ThreatSeenKey, out var since))
        {
            _ai.Memory[ThreatSeenKey] = Tick;
            return false;
        }
        if (Tick - since < SimTime.SecondsToTicks(_diff.ReactionDelaySeconds)) return false;
        _ai.Memory.Remove(ThreatSeenKey);
        return true;
    }

    private bool Alerted() => _ai.Memory.TryGetValue(AlertKey, out var at) && Tick - at < SimTime.SecondsToTicks(AlertHoldSeconds);

    /// <summary>At war with another player (read only; relations are not created here).</summary>
    private bool AtWar()
    {
        foreach (var rel in _sim.State.Diplomacy.Values)
            if (rel.Status == DiplomaticStatus.War && (rel.PlayerA == _pid || rel.PlayerB == _pid)) return true;
        return false;
    }

    /// <summary>Per own settlement (id order): the hostile land unit on its island nearest to its Trading Post, else
    /// the Trading Post itself while someone else's capture bar is up. <paramref name="nearby"/>: hostile units within
    /// <see cref="ThreatRadius"/> on another island or hostile ships with troops aboard within it.</summary>
    private List<Threat> FindThreats(out bool nearby)
    {
        nearby = false;
        var threats = new List<Threat>();
        var r2 = ThreatRadius * ThreatRadius;
        foreach (var s in _sim.State.Settlements.Values)
        {
            if (s.OwnerId != _pid || !_sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var kontor)) continue;
            var (kx, ky) = UnitRules.FootprintCentre(kontor, Def(kontor.DefId));
            var island = _sim.Map.GetIslandIndex(kontor.Origin);
            UnitState? nearest = null;
            var best = double.MaxValue;
            foreach (var u in _sim.State.Units.Values)
            {
                if (!u.IsOnLand || u.Health <= 0 || !DiplomacyRules.AreHostile(_sim, _pid, u.OwnerId)) continue;
                double dx = u.X - kx, dy = u.Y - ky;
                var d2 = dx * dx + dy * dy;
                if (UnitRules.IslandIndex(_sim, u) != island)
                {
                    if (d2 <= r2) nearby = true;
                    continue;
                }
                if (d2 < best) { best = d2; nearest = u; }
            }
            if (nearest is not null) threats.Add(new Threat(s.Id, island, nearest.X, nearest.Y));
            else if (kontor.CaptureProgress > 0 && kontor.CaptureOwnerId != _pid) threats.Add(new Threat(s.Id, island, kx, ky));
            if (nearby) continue;
            foreach (var ship in _sim.State.Ships.Values)
            {
                if (ship.EmbarkedCount == 0 || !DiplomacyRules.AreHostile(_sim, _pid, ship.OwnerId)) continue;
                double dx = ship.X - kx, dy = ship.Y - ky;
                if (dx * dx + dy * dy <= r2) { nearby = true; break; }
            }
        }
        return threats;
    }

    /// <summary>Units below <see cref="HealBelowFraction"/> HP walk to the nearest own doctor or castle on their island
    /// (one command per building). Returns the ids of units healing or on their way to heal.</summary>
    private HashSet<int> SendWoundedToHeal(List<UnitState> units, HashSet<int> force)
    {
        var healing = new HashSet<int>();
        SortedDictionary<int, List<int>>? orders = null;
        foreach (var u in units)
        {
            if (!u.IsOnLand || u.HealTargetId != 0)
            {
                if (u.HealingAtId != 0 || u.HealTargetId != 0) healing.Add(u.Id);
                continue;
            }
            if (u.Health >= UnitRules.Def(_sim, u).MaxHealth * HealBelowFraction) continue;
            // DD-133: the attack force stays together; wounded units heal once it is home again.
            if (force.Contains(u.Id) || u.BoardShipId != 0) continue;
            var island = UnitRules.IslandIndex(_sim, u);
            if (!HasOwnSettlementOn(island)) continue;
            BuildingState? target = null;
            var best = double.MaxValue;
            foreach (var b in _sim.State.Buildings.Values)
            {
                if (b.OwnerId != _pid || !HealingRules.IsHealingBuilding(_sim, b, _pid, out var def)) continue;
                if (_sim.Map.GetIslandIndex(b.Origin) != island) continue;
                var d = UnitRules.DistanceToFootprint(u.X, u.Y, b, def);
                if (d < best) { best = d; target = b; }
            }
            if (target is null) continue;
            if (!_sim.Validate(_pid, new HealUnitsCommand([u.Id], target.Id)).Success) continue;
            orders ??= new SortedDictionary<int, List<int>>();
            if (!orders.TryGetValue(target.Id, out var ids)) orders[target.Id] = ids = [];
            if (ids.Count < UnitRules.MaxUnitsPerCommand) ids.Add(u.Id);
        }
        if (orders is null) return healing;
        foreach (var (buildingId, ids) in orders)
            if (Issue(new HealUnitsCommand(ids, buildingId), $"Sent {ids.Count} wounded unit(s) to heal at {Def(_sim.State.Buildings[buildingId].DefId).Name} {buildingId}."))
                healing.UnionWith(ids);
        return healing;
    }

    /// <summary>The garrison of each threatened island attack-moves to the threat point (first threat of the island
    /// wins). Units fighting or already heading there are left alone. Returns the ids of units given an order.</summary>
    private HashSet<int> Defend(List<Threat> threats, List<UnitState> units, HashSet<int> healing, HashSet<int> force)
    {
        var busy = new HashSet<int>();
        var islands = new HashSet<int>();
        foreach (var t in threats)
        {
            if (!islands.Add(t.Island)) continue;
            var ids = new List<int>();
            foreach (var u in units)
            {
                if (!u.IsOnLand || healing.Contains(u.Id) || force.Contains(u.Id) || u.BoardShipId != 0
                    || UnitRules.IslandIndex(_sim, u) != t.Island) continue;
                if (LandCombatRules.HasTarget(u)) continue;
                if (u.Orders.Count > 0 && u.Orders[^1] is { Kind: UnitOrderKind.AttackMove or UnitOrderKind.Chase } last
                    && UnitRules.Distance(last.TargetX, last.TargetY, t.X, t.Y) <= RetargetDistance) continue;
                if (ids.Count < UnitRules.MaxUnitsPerCommand) ids.Add(u.Id);
            }
            if (ids.Count == 0) continue;
            var name = Settlement(t.SettlementId)?.Name ?? "";
            if (Issue(new AttackMoveUnitsCommand(ids, t.X, t.Y), $"Sent {ids.Count} unit(s) against the attackers at {name}."))
                busy.UnionWith(ids);
        }
        return busy;
    }

    /// <summary>Idle units on islands without a threat walk back next to the nearest own castle of their island.</summary>
    private void ReturnToCastle(List<UnitState> units, HashSet<int> healing, HashSet<int> busy, List<Threat> threats, HashSet<int> force)
    {
        SortedDictionary<int, List<int>>? orders = null;
        foreach (var u in units)
        {
            if (!u.IsOnLand || u.Orders.Count > 0 || LandCombatRules.HasTarget(u) || u.BoardShipId != 0
                || healing.Contains(u.Id) || busy.Contains(u.Id) || force.Contains(u.Id)) continue;
            var island = UnitRules.IslandIndex(_sim, u);
            if (threats.Any(t => t.Island == island)) continue;
            BuildingState? castle = null;
            var best = double.MaxValue;
            foreach (var b in _sim.State.Buildings.Values)
            {
                if (b.OwnerId != _pid || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
                if (_sim.Content.FindBuilding(b.DefId) is not { TrainsUnits: true } def || _sim.Map.GetIslandIndex(b.Origin) != island) continue;
                var d = UnitRules.DistanceToFootprint(u.X, u.Y, b, def);
                if (d < best) { best = d; castle = b; }
            }
            if (castle is null || best <= ReturnDistance) continue;
            orders ??= new SortedDictionary<int, List<int>>();
            if (!orders.TryGetValue(castle.Id, out var ids)) orders[castle.Id] = ids = [];
            if (ids.Count < UnitRules.MaxUnitsPerCommand) ids.Add(u.Id);
        }
        if (orders is null) return;
        foreach (var (castleId, ids) in orders)
        {
            var castle = _sim.State.Buildings[castleId];
            if (UnitRules.GroundNextTo(_sim, castle, Def(castle.DefId), _pid) is not { } tile) continue;
            var move = new MoveUnitsCommand(ids, tile.X + 0.5, tile.Y + 0.5);
            if (_sim.Validate(_pid, move).Success) Issue(move, $"{ids.Count} idle unit(s) return to the castle.");
        }
    }

    /// <summary>The completed own castle the garrison trains at (home first), or null while there is none. Places a
    /// castle on the home island when it has none (not even a construction site).</summary>
    private BuildingState? EnsureCastle(SettlementState home)
    {
        BuildingState? ready = null;
        var homeHasOne = false;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.IsRuin || _sim.Content.FindBuilding(b.DefId) is not { TrainsUnits: true }) continue;
            if (b.SettlementId == home.Id) homeHasOne = true;
            if (b.Construction != ConstructionState.Completed) continue;
            if (ready is null || (b.SettlementId == home.Id && ready.SettlementId != home.Id)) ready = b;
        }
        if (homeHasOne || _sim.Content.FindBuilding(CastleId) is not { } def) return ready;
        if (!Unlocked(home, def))
        {
            LogThrottled("castlelock", "Alerted, but the castle is not unlocked yet.", 300);
            return ready;
        }
        if (_player.Treasury - def.BuildCost.Coins < _diff.ReserveCoins / 4)
        {
            LogThrottled("castlecoins", "Alerted: not enough coins for a castle.", 120);
            return ready;
        }
        if (!SiteCoolingDown(home, def.Id) && TryBuild(home, new SiteRequest(def.Id)))
            Log($"Alerted: building a castle in {home.Name}.");
        return ready;
    }

    /// <summary>Garrison size: <see cref="GarrisonBase"/> + 1 per <see cref="GarrisonResidentsPerUnit"/> residents of
    /// the player, at most <see cref="GarrisonMax"/>.</summary>
    internal int GarrisonTarget()
    {
        long residents = 0;
        foreach (var b in _sim.State.Buildings.Values)
            if (b.OwnerId == _pid && b.Residence is { } r) residents += r.Residents;
        var size = (int)Math.Min(GarrisonMax, GarrisonBase + residents / GarrisonResidentsPerUnit);
        if (_diff.GarrisonScale == 1.0) return size;
        return Math.Max(1, (int)Math.Round(size * _diff.GarrisonScale, MidpointRounding.AwayFromZero));
    }

    /// <summary>Garrison plus the units an attack needs on top of it.</summary>
    internal int ArmyTarget()
    {
        var extra = Stage switch
        {
            OffenseStage.Idle => 0,
            OffenseStage.Gather => _diff.AttackForceSize,
            _ => OffenseUnitIds().Count,
        };
        return Math.Min(UnitRules.Military(_sim).MaxUnitsPerPlayer, GarrisonTarget() + extra);
    }

    /// <summary>Queues one training order at a time while the garrison (units + queued) is short: musketeers while there
    /// are fewer than infantry (once unlocked and armed), else infantry, else musketeers.</summary>
    private void TrainGarrison(BuildingState castle)
    {
        var missing = ArmyTarget() - UnitRules.CountUnitsWithTraining(_sim.State, _pid);
        if (missing <= 0 || castle.Training is { Count: > 0 } || Settlement(castle.SettlementId) is not { } s) return;
        var infantry = _sim.Content.FindUnit(InfantryId);
        var musketeer = _sim.Content.FindUnit(MusketeerId);
        int infantryCount = 0, musketeerCount = 0;
        foreach (var u in _sim.State.Units.Values)
        {
            if (u.OwnerId != _pid) continue;
            if (u.DefId == InfantryId) infantryCount++;
            else if (u.DefId == MusketeerId) musketeerCount++;
        }
        var order = musketeerCount < infantryCount ? new[] { musketeer, infantry } : new[] { infantry, musketeer };
        if (_diff.AdaptiveUnitMix && CounterUnit() is { } counter) order = [counter, .. order];
        var perOrder = _sim.Content.GetBuilding(castle.DefId).UnitsPerOrder;
        foreach (var unit in order)
        {
            if (unit is null || !UnitRules.IsUnlocked(_sim, _pid, unit)) continue;
            var count = Math.Min(missing, perOrder);
            foreach (var g in unit.Cost.Goods)
                count = Math.Min(count, ConstructionRules.Available(s, g.Resource) / Math.Max(1, g.Amount));
            if (unit.Cost.Coins > 0)
                count = (int)Math.Min(count, Math.Max(0, _player.Treasury - _diff.ReserveCoins / 4) / unit.Cost.Coins);
            if (count <= 0) continue;
            if (Issue(new TrainUnitsCommand(castle.Id, unit.Id, count), $"Training {count} {unit.Name} for the garrison ({missing} missing)."))
                return;
        }
        LogThrottled("noweapons", $"Garrison {missing} short: no weapons or coins to train units.", 120);
    }

    /// <summary>Swords the main ship should buy for the garrison: while alerted, with a castle (or its site) and no own
    /// sword production, enough for up to <see cref="SwordUnitsPerTrip"/> missing infantry, minus the home stock.</summary>
    internal int SwordsToBuy(SettlementState home)
    {
        if (_sim.State.Match.PeacefulMode || !KeepsArmy() || _sim.Content.FindUnit(InfantryId) is not { } infantry) return 0;
        var per = 0;
        foreach (var g in infantry.Cost.Goods)
            if (g.Resource == SwordsId) per += g.Amount;
        if (per == 0) return 0;
        var missing = ArmyTarget() - UnitRules.CountUnitsWithTraining(_sim.State, _pid);
        if (missing <= 0) return 0;
        var hasCastle = false;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.IsRuin || _sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            if (def.TrainsUnits) hasCastle = true;
            else if (b.Construction == ConstructionState.Completed && def.Recipe is { } recipe && recipe.Outputs.Any(o => o.Resource == SwordsId))
                return 0;
        }
        if (!hasCastle) return 0;
        var perTrip = Stage == OffenseStage.Gather ? SwordUnitsPerTrip + _diff.AttackForceSize : SwordUnitsPerTrip;
        return Math.Max(0, Math.Min(missing, perTrip) * per - ConstructionRules.Available(home, SwordsId));
    }
}
