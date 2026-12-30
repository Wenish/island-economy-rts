using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-068: periodic AI diplomacy — treaty offers, ultimatums, winning-war reparations peace offers,
/// and goods relief favors. DD-133: ultimatum thresholds per difficulty, land units in the strength of the harder
/// levels, and wars for land.</summary>
public sealed partial class MediumAi
{
    private const int DiplomacyActionCooldownSeconds = 90;
    private static readonly string[] FavorCandidateGoods = ["tools", "bricks", "wood", "food", "cloth", "alcohol"];

    /// <summary>DD-133: strength of a land unit per coin of its upkeep per minute (an infantryman counts like a ship).</summary>
    public const double LandUnitStrengthPerUpkeep = 2;
    /// <summary>DD-133: game time before the AI goes to war for land.</summary>
    public const double LandWarAfterSeconds = 60 * 60;
    /// <summary>DD-133: own strength over the opponent's needed for a war for land.</summary>
    public const double LandWarStrengthRatio = 1.3;
    private const double LandWarCheckSeconds = 60;
    private const double LandWarCooldownSeconds = 600;
    internal const string LandWarKey = "landWar";
    internal const string LandWarNextKey = "landWarNext";
    internal const string LandWarHoldKey = "landWarHold";
    private const double LandWarHoldSeconds = 900;

    /// <summary>DD-133: ultimatum threshold under a trade agreement, scaled with the peace threshold (Medium 25 → 30).</summary>
    internal static int TradeUltimatumOpinion(int ultimatumOpinion) =>
        ultimatumOpinion <= 0 ? 0 : (int)Math.Round(ultimatumOpinion * 30 / 25.0, MidpointRounding.AwayFromZero);

    /// <summary>DD-133: <see cref="DiplomacyRules.ComputeStrength"/> plus the player's land units, scaled by their health.</summary>
    internal static double AiStrength(GameSimulation sim, int playerId)
    {
        var land = 0.0;
        foreach (var u in sim.State.Units.Values)
        {
            if (u.OwnerId != playerId || u.Health <= 0 || sim.Content.FindUnit(u.DefId) is not { } def) continue;
            var weight = def.UpkeepPerMinute > 0 ? def.UpkeepPerMinute * LandUnitStrengthPerUpkeep : def.MaxHealth * 0.1;
            land += weight * Math.Min(1.0, u.Health / (double)Math.Max(1, def.MaxHealth));
        }
        return DiplomacyRules.ComputeStrength(sim, playerId) + land;
    }

    /// <summary>The harder levels weigh land units in their peace decisions; Medium and Easy keep the plain strength.</summary>
    private double DiplomaticStrength(int playerId) =>
        _diff.StandingArmy || _diff.DeclaresWarForLand ? AiStrength(_sim, playerId) : DiplomacyRules.ComputeStrength(_sim, playerId);

    internal void StepDiplomacy()
    {
        StepMilitaryWar();
        StepLandWar();
        var cooldownTicks = SimTime.SecondsToTicks(DiplomacyActionCooldownSeconds);
        var ultimatum = _diff.UltimatumOpinion;
        var tradeUltimatum = TradeUltimatumOpinion(ultimatum);
        foreach (var otherId in _sim.State.Players.Keys)
        {
            if (otherId == _pid || DiplomacyRules.AreFixedTeamAllies(_sim, _pid, otherId)) continue;
            var rel = DiplomacyRules.GetRelation(_sim, _pid, otherId);
            if (rel is null || rel.PendingOffer is not null) continue;
            if (rel.LastAiProposalTick > 0 && Tick - rel.LastAiProposalTick < cooldownTicks) continue;

            var opinion = DiplomacyRules.GetOpinion(_sim, _pid, otherId);
            var myStrength = DiplomaticStrength(_pid);
            var otherStrength = DiplomaticStrength(otherId);
            var other = _sim.State.Players[otherId];

            if (rel.Status == DiplomaticStatus.War && MilitaryGoal)
            {
                // DD-134: a military match is fought out unless the AI is clearly losing.
                if (!other.IsDefeated && ClearlyLosing(otherId)
                    && TryIssue(new ProposeDiplomacyCommand(otherId, DiplomaticStatus.Peace), $"Clearly losing: asked player {otherId} for peace."))
                    rel.LastAiProposalTick = Tick;
            }
            else if (rel.Status == DiplomaticStatus.War)
            {
                // Winning the war: offer Peace with War Reparations so the losing side can rebuild
                if (myStrength > otherStrength * 1.4 && myStrength >= 30 && !other.IsAi && !OffenseRunning() && !LandWarPending(otherId))
                {
                    var goldPerMin = Math.Clamp((int)(myStrength * 2), 60, 300);
                    rel.PendingOffer = new DiplomaticOfferState
                    {
                        ProposerId = _pid,
                        TargetId = otherId,
                        Kind = DiplomaticOfferKind.ReparationsPeace,
                        ProposedStatus = DiplomaticStatus.Peace,
                        ReparationsGoldPerMinute = goldPerMin,
                        ReparationsDurationTicks = SimTime.SecondsToTicks(300),
                        CreatedTick = Tick,
                        ExpiresTick = Tick + SimTime.SecondsToTicks(DiplomacyRules.OfferDurationSeconds),
                    };
                    rel.LastAiProposalTick = Tick;
                    _sim.Emit(new SimEvent(Tick, SimEventType.DiplomacyOfferReceived, otherId)
                    {
                        EntityId = _pid,
                        Value = goldPerMin,
                        Message = DiplomaticOfferKind.ReparationsPeace.ToString(),
                    });
                    Log($"Offered reparations peace ({goldPerMin}g/min) to player {otherId}.");
                    continue;
                }

                // Losing the war: propose Peace
                if (myStrength < otherStrength * 0.7)
                {
                    _sim.ExecuteNow(_pid, new ProposeDiplomacyCommand(otherId, DiplomaticStatus.Peace));
                    rel.LastAiProposalTick = Tick;
                    continue;
                }
            }
            else if (rel.Status == DiplomaticStatus.Peace)
            {
                if (opinion >= 60)
                {
                    _sim.ExecuteNow(_pid, new ProposeDiplomacyCommand(otherId, DiplomaticStatus.TradeAgreement));
                    rel.LastAiProposalTick = Tick;
                    continue;
                }

                if (ultimatum > 0 && opinion <= ultimatum && !_sim.State.Match.PeacefulMode && !other.IsAi)
                {
                    IssueUltimatum(rel, otherId, 1000);
                    continue;
                }

                if (rel.ActiveFavor is null && opinion >= 35 && !other.IsAi)
                    TryPostGoodsFavor(rel, otherId);
            }
            else if (rel.Status == DiplomaticStatus.TradeAgreement)
            {
                if (tradeUltimatum > 0 && opinion <= tradeUltimatum && !other.IsAi)
                {
                    IssueUltimatum(rel, otherId, 750);
                    continue;
                }

                if (opinion >= 82 && !Conquers)
                {
                    _sim.ExecuteNow(_pid, new ProposeDiplomacyCommand(otherId, DiplomaticStatus.Alliance));
                    rel.LastAiProposalTick = Tick;
                    continue;
                }

                if (rel.ActiveFavor is null && !other.IsAi)
                    TryPostGoodsFavor(rel, otherId);
            }
        }
    }

    /// <summary>DD-133: with a full home island and no free island left, a clearly stronger AI goes to war for land.
    /// Humans get an ultimatum first; other AIs get a declaration of war. One such war at a time.</summary>
    private void StepLandWar()
    {
        if (_ai.Memory.TryGetValue(LandWarKey, out var tracked))
        {
            var id = (int)tracked;
            var current = DiplomacyRules.GetRelation(_sim, _pid, id);
            if (current is not null && _sim.State.Players.TryGetValue(id, out var p) && !p.IsDefeated
                && (current.Status == DiplomaticStatus.War
                    || current.PendingOffer is { Kind: DiplomaticOfferKind.Ultimatum } offer && offer.ProposerId == _pid))
                return;
            _ai.Memory.Remove(LandWarKey);
            _ai.Memory.Remove(LandWarHoldKey);
            _ai.Memory[LandWarNextKey] = Tick + SimTime.SecondsToTicks(LandWarCooldownSeconds);
            return;
        }
        if (!_diff.DeclaresWarForLand || _diff.AttackForceSize <= 0 || _sim.State.Match.PeacefulMode || MilitaryGoal) return;
        if (Tick < SimTime.SecondsToTicks(LandWarAfterSeconds)) return;
        if (_ai.Memory.TryGetValue(LandWarNextKey, out var next) && Tick < next) return;
        if (_ai.ShipTask is TaskColony or TaskCity) return;
        if (Settlement(_ai.HomeSettlementId) is not { } home || HomeCastle(home) is not { } castle) return;
        if (UnitRules.CountUnits(_sim.State, _pid) == 0 || !HomeIslandFull(home)) return;

        _ai.Memory[LandWarNextKey] = Tick + SimTime.SecondsToTicks(LandWarCheckSeconds);
        var target = LandWarTarget(castle);
        if (target == 0 || FreeIslandInReach(home)) return;

        var rel = DiplomacyRules.GetRelation(_sim, _pid, target)!;
        if (_sim.State.Players[target].IsAi)
        {
            if (!TryIssue(new DeclareWarCommand(target), $"No land left: declared war on player {target}.")) return;
            rel.LastAiProposalTick = Tick;
        }
        else
        {
            // A refused ultimatum only leads to war from Peace.
            if (rel.Status == DiplomaticStatus.TradeAgreement && !TryIssue(new CancelTreatyCommand(target))) return;
            Log($"No land left: threatening player {target} with war.");
            IssueUltimatum(rel, target, 1000);
        }
        _ai.Memory[LandWarKey] = target;
        _ai.Memory[LandWarHoldKey] = Tick + SimTime.SecondsToTicks(LandWarHoldSeconds);
        _ai.Memory.Remove(LandWarNextKey);
    }

    /// <summary>A war started for land is fought at least once before the AI offers reparations peace.</summary>
    private bool LandWarPending(int otherId) =>
        _ai.Memory.TryGetValue(LandWarKey, out var id) && id == otherId
        && _ai.Memory.TryGetValue(LandWarHoldKey, out var until) && Tick < until;

    /// <summary>The home town cannot grow its territory and lacks land or sites (the land test of <see cref="CityDue"/>).</summary>
    internal bool HomeIslandFull(SettlementState home)
    {
        if (!SiteCoolingDown(home, AiContentIds.Marketplace) && CensusOf(home).Count(AiContentIds.Marketplace) < MaxMarketplaces)
            return false;
        return LandShort(home) || SiteCoolingDown(home, AiContentIds.PioneerResidence) || EconomyWaitsForSite(home);
    }

    /// <summary>A settleable island without a player settlement within <see cref="ColonyReachTiles"/> of home that
    /// offers enough land and a founding site.</summary>
    internal bool FreeIslandInReach(SettlementState home)
    {
        if (!_sim.State.Buildings.TryGetValue(home.TradingPostBuildingId, out var post)) return false;
        ShipState? ship = null;
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && s.Health > 0) { ship = s; break; }
        var map = _sim.Map;
        for (var i = 0; i < map.Islands.Count; i++)
        {
            var isl = map.Islands[i];
            if (!isl.Settleable) continue;
            if (UnitRules.Distance(post.Origin.X, post.Origin.Y, isl.Anchor.X, isl.Anchor.Y) > ColonyReachTiles) continue;
            var taken = false;
            foreach (var s in _sim.State.Settlements.Values)
                if (s.IslandId == isl.Id && !SimConstants.IsNative(s.OwnerId)) { taken = true; break; }
            if (taken) continue;
            var buildable = 0;
            foreach (var t in map.GetIslandTiles(i))
                if (map.IsBuildable(t) && ++buildable >= MinFreeLand) break;
            if (buildable < MinFreeLand) continue;
            if (ship is null || BestFoundingSite(i, ship, nearShip: false) is not null) return true;
        }
        return false;
    }

    /// <summary>The nearest opponent the AI clearly outmatches and can attack, or 0.</summary>
    private int LandWarTarget(BuildingState castle)
    {
        var mine = AiStrength(_sim, _pid);
        var canSail = FindTransport() is not null || ShipUnlocked(TransportId);
        var (cx, cy) = UnitRules.FootprintCentre(castle, Def(castle.DefId));
        var cooldown = SimTime.SecondsToTicks(DiplomacyActionCooldownSeconds);
        var best = 0;
        var bestDistance = double.MaxValue;
        foreach (var (otherId, other) in _sim.State.Players)
        {
            if (otherId == _pid || other.IsDefeated || DiplomacyRules.AreFixedTeamAllies(_sim, _pid, otherId)) continue;
            var rel = DiplomacyRules.GetRelation(_sim, _pid, otherId);
            if (rel is null || rel.Status is not (DiplomaticStatus.Peace or DiplomaticStatus.TradeAgreement)) continue;
            if (rel.PendingOffer is not null || rel.Reparations is not null) continue;
            if (rel.LastAiProposalTick > 0 && Tick - rel.LastAiProposalTick < cooldown) continue;

            var distance = double.MaxValue;
            foreach (var s in _sim.State.Settlements.Values)
            {
                if (s.OwnerId != otherId || !_sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var kontor)) continue;
                if (!_diff.StandingArmy && EnemyHomeId(otherId) == s.Id) continue;
                if (LandComponentOf(kontor) == 0 || (!canSail && !OverLand(castle, kontor))) continue;
                var (kx, ky) = UnitRules.FootprintCentre(kontor, Def(kontor.DefId));
                distance = Math.Min(distance, UnitRules.Distance(cx, cy, kx, ky));
            }
            if (distance >= bestDistance) continue;

            var theirs = AiStrength(_sim, otherId);
            foreach (var (allyId, ally) in _sim.State.Players)
                if (allyId != otherId && allyId != _pid && !ally.IsDefeated
                    && DiplomacyRules.GetStatus(_sim, otherId, allyId) == DiplomaticStatus.Alliance
                    && !DiplomacyRules.AreFixedTeamAllies(_sim, allyId, _pid))
                    theirs += AiStrength(_sim, allyId);
            if (mine <= 0 || mine < theirs * LandWarStrengthRatio) continue;
            best = otherId;
            bestDistance = distance;
        }
        return best;
    }

    private void IssueUltimatum(DiplomaticRelationState rel, int otherId, int demand)
    {
        rel.PendingOffer = new DiplomaticOfferState
        {
            ProposerId = _pid,
            TargetId = otherId,
            Kind = DiplomaticOfferKind.Ultimatum,
            ProposedStatus = rel.Status,
            GoldAmount = demand,
            CreatedTick = Tick,
            ExpiresTick = Tick + SimTime.SecondsToTicks(DiplomacyRules.OfferDurationSeconds),
        };
        rel.LastAiProposalTick = Tick;
        _sim.Emit(new SimEvent(Tick, SimEventType.DiplomacyOfferReceived, otherId)
        {
            EntityId = _pid,
            Value = demand,
            Message = DiplomaticOfferKind.Ultimatum.ToString(),
        });
        Log($"Issued tribute ultimatum ({demand}g) to player {otherId}.");
    }

    private void TryPostGoodsFavor(DiplomaticRelationState rel, int otherId)
    {
        SettlementState? home = null;
        foreach (var s in _sim.State.Settlements.Values)
            if (s.OwnerId == _pid) { home = s; break; }
        if (home is null) return;

        string? needed = null;
        foreach (var good in FavorCandidateGoods)
        {
            if (home.GetAmount(good) < 10)
            {
                needed = good;
                break;
            }
        }
        if (needed is null) return;

        var amount = 10;
        var reward = amount * 60;
        rel.ActiveFavor = new DiplomaticFavorState
        {
            RequesterId = _pid,
            TargetPlayerId = otherId,
            SettlementId = home.Id,
            ResourceId = needed,
            Amount = amount,
            GoldReward = reward,
            OpinionReward = 12,
            CreatedTick = Tick,
            ExpiresTick = Tick + SimTime.SecondsToTicks(DiplomacyRules.FavorDurationSeconds),
        };
        rel.LastAiProposalTick = Tick;
        _sim.Emit(new SimEvent(Tick, SimEventType.DiplomacyFavorPosted, otherId)
        {
            EntityId = _pid,
            Value = home.Id,
            Message = needed,
        });
        Log($"Posted goods favor ({amount} {needed}) for player {otherId}.");
    }
}
