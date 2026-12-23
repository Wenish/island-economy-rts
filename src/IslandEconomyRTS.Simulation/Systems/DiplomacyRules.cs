using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-068: authoritative diplomacy rules (GDD §16). Manages treaties, transparent opinion breakdown,
/// triangle diplomacy, alliance call-to-arms, reparations, and AI proposal evaluation.</summary>
public static class DiplomacyRules
{
    public const int BaseOpinion = 50;
    public const int MaxTradeModifier = 25;
    public const int MaxTributeModifier = 25;
    public const int MaxFavorModifier = 30;
    public const int MinProvocationModifier = -50;
    public const int OfferDurationSeconds = 180;
    public const int TributeCooldownSeconds = 60;
    public const int FavorDurationSeconds = 600;
    public const int TradeGoldPerOpinionPoint = 250;

    public readonly record struct OpinionFactor(string Label, int Delta);

    /// <summary>Player-facing labels of the opinion factors, from the viewer's side (also the keys for tooltips).</summary>
    public static class OpinionLabels
    {
        public const string SameTeam = "Same team";
        public const string Base = "Starting value";
        public const string Trade = "Trade between you";
        public const string Tribute = "Tribute and paid demands";
        public const string Favors = "Relief deliveries";
        public const string Treaties = "Treaties made and broken";
        public const string Provocations = "Provocations and refused demands";
        public const string SharedIsland = "Settled on the same island";
        public const string SharedEnemy = "Shared enemy";
        public const string TreatyWithEnemy = "Treaty with their enemy";
    }
    public readonly record struct OpinionBreakdown(int Total, IReadOnlyList<OpinionFactor> Factors);

    /// <summary>Keys of all pairs below this player id, built once: hostility checks need them thousands of times per tick.</summary>
    private const int CachedKeyIds = 32;
    private static readonly string[] CachedKeys = BuildKeys();

    public static string PairKey(int a, int b)
    {
        if (a > b) (a, b) = (b, a);
        return a >= 0 && b < CachedKeyIds ? CachedKeys[a * CachedKeyIds + b] : $"{a}:{b}";
    }

    private static string[] BuildKeys()
    {
        var keys = new string[CachedKeyIds * CachedKeyIds];
        for (var a = 0; a < CachedKeyIds; a++)
        for (var b = 0; b < CachedKeyIds; b++)
            keys[a * CachedKeyIds + b] = $"{a}:{b}";
        return keys;
    }

    public static bool AreFixedTeamAllies(GameSimulation sim, int a, int b)
    {
        if (a == b || a <= 0 || b <= 0) return false;
        if (!sim.State.Players.TryGetValue(a, out var pa) || !sim.State.Players.TryGetValue(b, out var pb))
            return false;
        return pa.Team > 0 && pa.Team == pb.Team;
    }

    /// <summary>Ensures every pair of players has a relation entry (called on new match and after load).</summary>
    public static void EnsureInitialized(GameSimulation sim)
    {
        var ids = sim.State.Players.Keys.ToList();
        for (var i = 0; i < ids.Count; i++)
        for (var j = i + 1; j < ids.Count; j++)
        {
            var a = ids[i];
            var b = ids[j];
            var key = PairKey(a, b);
            if (!sim.State.Diplomacy.TryGetValue(key, out var rel))
            {
                rel = new DiplomaticRelationState
                {
                    PlayerA = a,
                    PlayerB = b,
                    Status = AreFixedTeamAllies(sim, a, b) ? DiplomaticStatus.Alliance : DiplomaticStatus.Peace,
                };
                sim.State.Diplomacy[key] = rel;
            }
            else if (AreFixedTeamAllies(sim, a, b))
            {
                rel.Status = DiplomaticStatus.Alliance;
                rel.PendingOffer = null;
                rel.Reparations = null;
            }
        }
    }

    public static DiplomaticRelationState? GetRelation(GameSimulation sim, int a, int b)
    {
        if (a == b || a <= 0 || b <= 0) return null;
        var key = PairKey(a, b);
        if (sim.State.Diplomacy.TryGetValue(key, out var rel)) return rel;
        if (!sim.State.Players.ContainsKey(a) || !sim.State.Players.ContainsKey(b)) return null;
        rel = new DiplomaticRelationState
        {
            PlayerA = Math.Min(a, b),
            PlayerB = Math.Max(a, b),
            Status = AreFixedTeamAllies(sim, a, b) ? DiplomaticStatus.Alliance : DiplomaticStatus.Peace,
        };
        sim.State.Diplomacy[key] = rel;
        return rel;
    }

    public static DiplomaticStatus GetStatus(GameSimulation sim, int a, int b)
    {
        if (a == b) return DiplomaticStatus.Alliance;
        if (a <= 0 || b <= 0) return DiplomaticStatus.Peace;
        if (AreFixedTeamAllies(sim, a, b)) return DiplomaticStatus.Alliance;
        return GetRelation(sim, a, b)?.Status ?? DiplomaticStatus.Peace;
    }

    /// <summary>True when two distinct players are at War. DD-069: a pirate crew is hostile to every other crew and
    /// to every player who pays it no tribute. DD-083: a native tribe is hostile only to the players at war with it
    /// (per tribe). The neutral owner 0 is never hostile.</summary>
    public static bool AreHostile(GameSimulation sim, int a, int b)
    {
        if (a == b || a == SimConstants.NoPlayer || b == SimConstants.NoPlayer) return false;
        if (SimConstants.IsNative(a)) return sim.State.FindNativeTribe(a)?.IsAtWarWith(b) == true;
        if (SimConstants.IsNative(b)) return sim.State.FindNativeTribe(b)?.IsAtWarWith(a) == true;
        var pirateA = SimConstants.IsPirate(a);
        var pirateB = SimConstants.IsPirate(b);
        if (pirateA && pirateB) return sim.State.FindPirateCrew(a) is not null && sim.State.FindPirateCrew(b) is not null;
        if (pirateA) return PirateRules.IsHostileToPlayer(sim, a, b);
        if (pirateB) return PirateRules.IsHostileToPlayer(sim, b, a);
        if (a < 0 || b < 0) return false;
        return GetStatus(sim, a, b) == DiplomaticStatus.War;
    }

    /// <summary>DD-069: whether <paramref name="attackerOwnerId"/> may fire at <paramref name="target"/>: owners are
    /// hostile and, for a pirate attacker, the ship is not under a white flag and not visiting its nest unarmed
    /// (<see cref="PirateVisitRules.IsParleying"/>).</summary>
    public static bool CanAttackShip(GameSimulation sim, int attackerOwnerId, ShipState target) =>
        AreHostile(sim, attackerOwnerId, target.OwnerId)
        && !(SimConstants.IsPirate(attackerOwnerId)
             && (target.IsSurrendered(sim.State.Tick) || PirateVisitRules.IsParleying(sim, attackerOwnerId, target)));

    /// <summary>True when <paramref name="a"/> may trade at <paramref name="b"/>'s settlements
    /// (own settlement, neutral trader, TradeAgreement, Alliance, or fixed team). DD-083: native villages have no
    /// trade menu; they only barter.</summary>
    public static bool CanTrade(GameSimulation sim, int a, int b)
    {
        if (a == b) return true;
        if (SimConstants.IsNative(a) || SimConstants.IsNative(b)) return false;
        if (a <= 0 || b <= 0) return true;
        var status = GetStatus(sim, a, b);
        return status is DiplomaticStatus.TradeAgreement or DiplomaticStatus.Alliance;
    }

    /// <summary>Transparent opinion breakdown (0..100) with explicit +/- reasons for UI tooltips and AI.</summary>
    public static OpinionBreakdown GetOpinionBreakdown(GameSimulation sim, int viewerId, int otherId)
    {
        if (viewerId == otherId || AreFixedTeamAllies(sim, viewerId, otherId))
            return new OpinionBreakdown(100, [new OpinionFactor(OpinionLabels.SameTeam, 100)]);

        var rel = GetRelation(sim, viewerId, otherId);
        if (rel is null) return new OpinionBreakdown(BaseOpinion, [new OpinionFactor(OpinionLabels.Base, BaseOpinion)]);

        var factors = new List<OpinionFactor> { new(OpinionLabels.Base, BaseOpinion) };
        var sum = BaseOpinion;

        Add(OpinionLabels.Trade, rel.TradeModifier);
        Add(OpinionLabels.Tribute, rel.TributeModifier);
        Add(OpinionLabels.Favors, rel.FavorModifier);
        Add(OpinionLabels.Treaties, rel.TreatyModifier);
        Add(OpinionLabels.Provocations, rel.ProvocationModifier);

        // Dynamic: shared island tension
        if (SharesIsland(sim, viewerId, otherId))
            Add(OpinionLabels.SharedIsland, -15);

        // Dynamic: triangle diplomacy (common enemies +, trading/allying with enemies -)
        var commonEnemyBonus = 0;
        var enemyFriendPenalty = 0;
        foreach (var thirdId in sim.State.Players.Keys)
        {
            if (thirdId == viewerId || thirdId == otherId) continue;
            var otherToThird = GetStatus(sim, otherId, thirdId);
            var viewerToThird = GetStatus(sim, viewerId, thirdId);
            if (otherToThird == DiplomaticStatus.War && viewerToThird == DiplomaticStatus.War)
                commonEnemyBonus += 15;
            else if (otherToThird == DiplomaticStatus.War && viewerToThird == DiplomaticStatus.Alliance)
                enemyFriendPenalty -= 20;
            else if (otherToThird == DiplomaticStatus.War && viewerToThird == DiplomaticStatus.TradeAgreement)
                enemyFriendPenalty -= 10;
        }
        Add(OpinionLabels.SharedEnemy, Math.Min(30, commonEnemyBonus));
        Add(OpinionLabels.TreatyWithEnemy, Math.Max(-30, enemyFriendPenalty));

        return new OpinionBreakdown(Math.Clamp(sum, 0, 100), factors);

        void Add(string label, int delta)
        {
            if (delta == 0) return;
            factors.Add(new OpinionFactor(label, delta));
            sum += delta;
        }
    }

    public static int GetOpinion(GameSimulation sim, int a, int b) => GetOpinionBreakdown(sim, a, b).Total;

    public static bool SharesIsland(GameSimulation sim, int a, int b)
    {
        HashSet<string>? islandsA = null;
        foreach (var s in sim.State.Settlements.Values)
            if (s.OwnerId == a) (islandsA ??= new(StringComparer.Ordinal)).Add(s.IslandId);
        if (islandsA is null) return false;
        foreach (var s in sim.State.Settlements.Values)
            if (s.OwnerId == b && islandsA.Contains(s.IslandId)) return true;
        return false;
    }

    /// <summary>Changes diplomatic status, clears combat targets on peace, handles reparations breach,
    /// emits events, and triggers Alliance Call-to-Arms on War.</summary>
    public static void SetStatus(GameSimulation sim, int a, int b, DiplomaticStatus newStatus, int initiatorId, bool allowCallToArms = true)
    {
        var rel = GetRelation(sim, a, b);
        if (rel is null || rel.Status == newStatus) return;
        if (AreFixedTeamAllies(sim, a, b)) return;
        if (newStatus == DiplomaticStatus.War && sim.State.Match.PeacefulMode) return;

        var oldStatus = rel.Status;
        rel.Status = newStatus;
        rel.LastStatusChangeTick = sim.State.Tick;
        rel.PendingOffer = null;

        if (newStatus == DiplomaticStatus.War)
        {
            rel.ActiveFavor = null;
            if (rel.Reparations is not null)
            {
                rel.Reparations = null;
                rel.ProvocationModifier = Math.Max(MinProvocationModifier, rel.ProvocationModifier - 15);
            }
            rel.TreatyModifier = Math.Max(-30, rel.TreatyModifier - 15);
        }
        else
        {
            if (oldStatus == DiplomaticStatus.War)
                ClearCombatTargets(sim, a, b);
            if (newStatus > oldStatus)
                rel.TreatyModifier = Math.Min(20, rel.TreatyModifier + 5);
            else if (newStatus < oldStatus)
                rel.TreatyModifier = Math.Max(-20, rel.TreatyModifier - 5);
        }

        var msg = newStatus.ToString();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.DiplomacyChanged, a) { EntityId = b, Message = msg });
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.DiplomacyChanged, b) { EntityId = a, Message = msg });

        // Alliance Call-to-Arms: defender's allies join the war against the aggressor
        if (newStatus == DiplomaticStatus.War && allowCallToArms && !sim.State.Match.PeacefulMode)
        {
            var defenderId = initiatorId == a ? b : a;
            var aggressorId = initiatorId == a ? a : b;
            foreach (var allyId in sim.State.Players.Keys)
            {
                if (allyId == defenderId || allyId == aggressorId) continue;
                if (GetStatus(sim, defenderId, allyId) == DiplomaticStatus.Alliance
                    && !AreFixedTeamAllies(sim, allyId, aggressorId)
                    && GetStatus(sim, allyId, aggressorId) != DiplomaticStatus.War)
                {
                    SetStatus(sim, allyId, aggressorId, DiplomaticStatus.War, allyId, allowCallToArms: false);
                }
            }
        }
    }

    public static void ClearCombatTargets(GameSimulation sim, int a, int b)
    {
        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.AttackTargetBuildingId != 0 && sim.State.Buildings.TryGetValue(ship.AttackTargetBuildingId, out var building)
                && ((ship.OwnerId == a && building.OwnerId == b) || (ship.OwnerId == b && building.OwnerId == a)))
                ship.AttackTargetBuildingId = 0;
            if (ship.AttackTargetShipId == 0) continue;
            if (!sim.State.Ships.TryGetValue(ship.AttackTargetShipId, out var target)) continue;
            if ((ship.OwnerId == a && target.OwnerId == b) || (ship.OwnerId == b && target.OwnerId == a))
                ship.AttackTargetShipId = 0;
        }
    }

    /// <summary>Credits active foreign trade toward the pair's trade opinion modifier.</summary>
    public static void RecordTrade(GameSimulation sim, int a, int b, int goldValue)
    {
        if (goldValue <= 0) return;
        var rel = GetRelation(sim, a, b);
        if (rel is null) return;
        rel.TradeGoldRemainder += goldValue;
        var gain = rel.TradeGoldRemainder / TradeGoldPerOpinionPoint;
        if (gain > 0)
        {
            rel.TradeGoldRemainder %= TradeGoldPerOpinionPoint;
            rel.TradeModifier = Math.Min(MaxTradeModifier, rel.TradeModifier + gain);
        }
    }

    /// <summary>Applies a provocation penalty when settling on an island already occupied by another player.</summary>
    public static void RecordSharedIslandProvocation(GameSimulation sim, int settlerId, string islandId)
    {
        var seen = new HashSet<int>();
        foreach (var s in sim.State.Settlements.Values)
        {
            if (s.OwnerId == settlerId || s.IslandId != islandId || !seen.Add(s.OwnerId)) continue;
            var rel = GetRelation(sim, settlerId, s.OwnerId);
            if (rel is null || AreFixedTeamAllies(sim, settlerId, s.OwnerId)) continue;
            rel.ProvocationModifier = Math.Max(MinProvocationModifier, rel.ProvocationModifier - 15);
        }
    }

    /// <summary>Simple combined naval + economic strength metric for AI war/peace evaluation.</summary>
    public static double ComputeStrength(GameSimulation sim, int playerId)
    {
        double naval = 0;
        foreach (var ship in sim.State.Ships.Values)
            if (ship.OwnerId == playerId && ship.Health > 0)
                naval += 10 + ship.MountedCannons * 8;
        var pop = 0;
        foreach (var b in sim.State.Buildings.Values)
            if (b.OwnerId == playerId && b.Construction == ConstructionState.Completed && b.Residence is { } res) pop += res.Residents;
        return naval + pop * 0.25;
    }

    /// <summary>Immediate AI evaluation of a player's treaty proposal: accepts, sends a gold CounterOffer, or rejects.</summary>
    public static void EvaluateAiProposal(GameSimulation sim, int proposerId, int aiId, DiplomaticStatus proposed)
    {
        var rel = GetRelation(sim, proposerId, aiId);
        if (rel is null) return;
        var opinion = GetOpinion(sim, proposerId, aiId);
        var aiStrength = ComputeStrength(sim, aiId);
        var proposerStrength = ComputeStrength(sim, proposerId);

        var (acceptThreshold, counterThreshold, baseGold, goldPerPoint) = proposed switch
        {
            DiplomaticStatus.TradeAgreement => (55, 38, 500, 60),
            DiplomaticStatus.Alliance => (78, 65, 1500, 100),
            DiplomaticStatus.Peace => (aiStrength <= proposerStrength * 1.15 ? 20 : 40, 15, 800, 50),
            _ => (101, 101, 0, 0),
        };

        if (opinion >= acceptThreshold)
        {
            SetStatus(sim, proposerId, aiId, proposed, proposerId);
            return;
        }

        if (opinion >= counterThreshold)
        {
            var demand = Math.Max(100, baseGold + Math.Max(0, acceptThreshold - opinion) * goldPerPoint);
            rel.PendingOffer = new DiplomaticOfferState
            {
                ProposerId = aiId,
                TargetId = proposerId,
                Kind = DiplomaticOfferKind.CounterOffer,
                ProposedStatus = proposed,
                GoldAmount = demand,
                CreatedTick = sim.State.Tick,
                ExpiresTick = sim.State.Tick + SimTime.SecondsToTicks(OfferDurationSeconds),
            };
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.DiplomacyOfferReceived, proposerId)
            {
                EntityId = aiId,
                Value = demand,
                Message = DiplomaticOfferKind.CounterOffer.ToString(),
            });
            return;
        }

        // Flat rejection: notify proposer via Notification
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.Notification, proposerId)
        {
            EntityId = aiId,
            Message = $"{(sim.State.Players.TryGetValue(aiId, out var ai) ? ai.Name : "The other player")} declined your offer of {OfferName(proposed)}.",
        });
    }

    /// <summary>Lower case name of a proposed treaty for messages ("a trade agreement").</summary>
    public static string OfferName(DiplomaticStatus status) => status switch
    {
        DiplomaticStatus.Peace => "peace",
        DiplomaticStatus.TradeAgreement => "a trade agreement",
        DiplomaticStatus.Alliance => "an alliance",
        _ => "war",
    };

    public static void ApplyUltimatumFailure(GameSimulation sim, DiplomaticRelationState rel, DiplomaticOfferState offer)
    {
        rel.PendingOffer = null;
        rel.ProvocationModifier = Math.Max(MinProvocationModifier, rel.ProvocationModifier - 10);
        if (rel.Status is DiplomaticStatus.Alliance or DiplomaticStatus.TradeAgreement)
        {
            SetStatus(sim, offer.ProposerId, offer.TargetId, DiplomaticStatus.Peace, offer.ProposerId);
        }
        else if (rel.Status == DiplomaticStatus.Peace && !sim.State.Match.PeacefulMode)
        {
            SetStatus(sim, offer.ProposerId, offer.TargetId, DiplomaticStatus.War, offer.ProposerId);
        }
    }
}
