using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-068: periodic AI diplomacy — treaty offers, ultimatums, winning-war reparations peace offers,
/// and goods relief favors.</summary>
public sealed partial class MediumAi
{
    private const int DiplomacyActionCooldownSeconds = 90;
    private static readonly string[] FavorCandidateGoods = ["tools", "bricks", "wood", "food", "cloth", "alcohol"];

    private void StepDiplomacy()
    {
        var cooldownTicks = SimTime.SecondsToTicks(DiplomacyActionCooldownSeconds);
        foreach (var otherId in _sim.State.Players.Keys)
        {
            if (otherId == _pid || DiplomacyRules.AreFixedTeamAllies(_sim, _pid, otherId)) continue;
            var rel = DiplomacyRules.GetRelation(_sim, _pid, otherId);
            if (rel is null || rel.PendingOffer is not null) continue;
            if (rel.LastAiProposalTick > 0 && Tick - rel.LastAiProposalTick < cooldownTicks) continue;

            var opinion = DiplomacyRules.GetOpinion(_sim, _pid, otherId);
            var myStrength = DiplomacyRules.ComputeStrength(_sim, _pid);
            var otherStrength = DiplomacyRules.ComputeStrength(_sim, otherId);
            var other = _sim.State.Players[otherId];

            if (rel.Status == DiplomaticStatus.War)
            {
                // Winning the war: offer Peace with War Reparations so the losing side can rebuild
                if (myStrength > otherStrength * 1.4 && myStrength >= 30 && !other.IsAi)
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

                if (opinion <= 25 && !_sim.State.Match.PeacefulMode && !other.IsAi)
                {
                    IssueUltimatum(rel, otherId, 1000);
                    continue;
                }

                if (rel.ActiveFavor is null && opinion >= 35 && !other.IsAi)
                    TryPostGoodsFavor(rel, otherId);
            }
            else if (rel.Status == DiplomaticStatus.TradeAgreement)
            {
                if (opinion <= 30 && !other.IsAi)
                {
                    IssueUltimatum(rel, otherId, 750);
                    continue;
                }

                if (opinion >= 82)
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
