using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-134: the AI plays towards the match goal. A tier goal above the difficulty's limit lifts that limit,
/// a wealth goal makes the AI save from <see cref="WealthSavingShare"/> of the target, and in a military match every
/// level with an attack force keeps a standing army and goes to war. Continuous games, the Economic Skirmish and
/// matches continued after their end keep the usual behaviour.</summary>
public sealed partial class MediumAi
{
    /// <summary>Share of the wealth target from which the AI saves.</summary>
    public const double WealthSavingShare = 0.6;
    /// <summary>Game time before the AI declares war in a military match.</summary>
    public const double MilitaryWarAfterSeconds = 45 * 60;
    /// <summary>Own strength below this share of the enemy's counts as clearly losing.</summary>
    public const double ClearlyLosingRatio = 0.5;
    internal const string MilitaryWarKey = "milWar";
    internal const string MilitaryWarNextKey = "milWarNext";

    private VictoryConditionDefinition? _goal;
    private bool _goalRead;
    private bool? _saving;

    /// <summary>The victory condition the match is still played for, or null.</summary>
    private VictoryConditionDefinition? Goal
    {
        get
        {
            if (_goalRead) return _goal;
            _goalRead = true;
            var victory = _sim.State.Victory;
            if (victory.Continued || victory.IsEnded) return null;
            var def = _sim.Content.FindVictoryCondition(victory.ConditionId);
            _goal = def is null || def.Type == VictoryType.None ? null : def;
            return _goal;
        }
    }

    private VictoryType GoalType => Goal?.Type ?? VictoryType.None;

    /// <summary>Tier order the goal counts, or 0.</summary>
    private int GoalTierOrder =>
        Goal is { Type: VictoryType.SettlerResidents, TierId: { } id } && _sim.Content.FindTier(id) is { } tier ? tier.Order : 0;

    // ---------------------------------------------------------------- wealth

    /// <summary>The treasury holds at least <see cref="WealthSavingShare"/> of the wealth target and the recurring
    /// balance is positive.</summary>
    internal bool SavingForWealth
    {
        get
        {
            if (_saving is { } known) return known;
            var target = _sim.State.Victory.Target;
            var saving = false;
            if (GoalType == VictoryType.Wealth && target > 0 && _player.Treasury >= target * WealthSavingShare)
            {
                var r = FinanceRules.GetRates(_sim, _pid);
                saving = r.Taxes + r.TradeIncome - r.BuildingUpkeep - r.ShipUpkeep - r.MilitaryUpkeep > 0;
            }
            _saving = saving;
            return saving;
        }
    }

    /// <summary>Coin reserve for optional spending: while saving it rises from the difficulty's reserve at
    /// <see cref="WealthSavingShare"/> of the wealth target to the target itself.</summary>
    internal int Reserve
    {
        get
        {
            var reserve = _diff.ReserveCoins;
            if (!SavingForWealth) return reserve;
            var target = _sim.State.Victory.Target;
            if (target <= reserve) return reserve;
            var start = target * WealthSavingShare;
            var share = Math.Clamp((_player.Treasury - start) / (target - start), 0, 1);
            return reserve + (int)((target - reserve) * share);
        }
    }

    /// <summary>The building the home settlement would place next, or null.</summary>
    internal string? NextHomeBuildingId(SettlementState home) => NextHomeBuilding(home, CensusOf(home))?.BuildingId;

    /// <summary>While saving: only what keeps the existing houses supplied and the settlement running.</summary>
    private SiteRequest? NextEssentialBuilding(SettlementState s, Census c)
    {
        bool Can(string id) => !SiteCoolingDown(s, id) && Unlocked(s, Def(id))
            && _player.Treasury - Def(id).BuildCost.Coins >= _diff.ReserveCoins;
        bool InStock(string id) => Def(id).BuildCost.Goods.All(g => ConstructionRules.Available(s, g.Resource) >= g.Amount);
        var market = c.FirstOf(AiContentIds.Marketplace);

        if (c.Count(AiContentIds.Forester) == 0 && Can(AiContentIds.Forester)) return new SiteRequest(AiContentIds.Forester);
        if (c.Count(AiContentIds.Fisherman) == 0 && Can(AiContentIds.Fisherman)) return new SiteRequest(AiContentIds.Fisherman);
        if (c.Residences < 3 && Can(AiContentIds.PioneerResidence))
            return market is null ? new SiteRequest(AiContentIds.PioneerResidence)
                : new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, market.Origin.Offset(1, 1));
        if (market is null && Can(AiContentIds.Marketplace)) return new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7);

        var food = c.CommittedDemand.GetValueOrDefault(AiContentIds.Food);
        if (food > c.Count(AiContentIds.Fisherman) * c.FoodPerFisher * 0.85 && food > FoodSupply(c)
            && c.Count(AiContentIds.Fisherman) < MaxFishers && Can(AiContentIds.Fisherman))
            return new SiteRequest(AiContentIds.Fisherman);

        if (Can(AiContentIds.Weaver) && Unlocked(s, Def(AiContentIds.SheepFarm)))
        {
            var weavers = c.Count(AiContentIds.Weaver);
            var weaverCloth = weavers * ClothPerWeaverRecipe;
            var woolCloth = WoolCloth(includeConstruction: true);
            if (Math.Min(weaverCloth, woolCloth) < c.CommittedClothDemand + ProcessorDemand(c, AiContentIds.Cloth))
            {
                if (woolCloth <= weaverCloth)
                {
                    if (c.Count(AiContentIds.SheepFarm) < MaxSheepFarms && Can(AiContentIds.SheepFarm) && InStock(AiContentIds.SheepFarm))
                        return Newest(c, AiContentIds.Weaver) is { } weaver
                            ? new SiteRequest(AiContentIds.SheepFarm, SiteFocus.Tile, weaver.Origin, MinResourceShare: MinPastureShare)
                            : new SiteRequest(AiContentIds.SheepFarm, MinResourceShare: MinPastureShare);
                }
                else if (weavers < MaxWeavers && InStock(AiContentIds.Weaver))
                    return Newest(c, AiContentIds.SheepFarm) is { } farm
                        ? new SiteRequest(AiContentIds.Weaver, SiteFocus.Tile, farm.Origin)
                        : new SiteRequest(AiContentIds.Weaver);
            }
        }

        _blocked = false;
        if (NextService(s, c) is { } service) return service;
        if (_blocked || _sim.Map.GetIsland(s.IslandId) is not { } island) return null;

        var deficit = food - FoodSupply(c);
        if (deficit > 0)
            foreach (var head in Model.ChainHeadsOf(AiContentIds.Food))
            {
                if (!ChainFeasible(s, island, head)) continue;
                var rate = AiEconomyModel.RatePerMinute(head, AiContentIds.Food) * ChainEfficiency;
                var have = c.Count(head.Id);
                if (have == 0 && deficit / rate <= AiEconomyModel.Slack) continue;
                if (Chain(s, c, head, Math.Min(MaxChainHeads, have + deficit / rate), null, 0) is { } req) return req;
                if (_blocked) return null;
            }
        foreach (var crop in CropPlan())
        {
            if (crop.SettlementId != s.Id || !ChainFeasible(s, island, crop.Head)) continue;
            if (EssentialCropUnits(c, crop) is > 0 and var units && Chain(s, c, crop.Head, units, null, 0) is { } req) return req;
            if (_blocked) return null;
        }
        foreach (var (good, head) in HomeProcessors(s))
        {
            var demand = CommittedDemandOf(c, good);
            if (demand <= 0 || !Unlocked(s, head) || SiteCoolingDown(s, head.Id) || !ProcessorShort(good, head, demand)) continue;
            if (!Ready(s, head)) return null;
            return market is null ? new SiteRequest(head.Id) : new SiteRequest(head.Id, SiteFocus.Tile, market.Origin);
        }
        return null;
    }

    /// <summary>A service the houses of <paramref name="tier"/> keep from an earlier tier, not one only the next upgrade needs.</summary>
    private bool EssentialService(PopulationTierDefinition tier, NeedDefinition need)
    {
        if (need.RequiredForGrowth || tier.UpgradeToTierId is null) return true;
        foreach (var lower in _sim.Content.Tiers)
        {
            if (lower.Order >= tier.Order || lower.UpgradeToTierId is null) continue;
            foreach (var other in lower.Needs)
                if (other.Kind == NeedKind.Service && other.Target == need.Target) return true;
        }
        return false;
    }

    /// <summary>Chain units of a crop that the existing houses consume.</summary>
    private double EssentialCropUnits(Census home, CropChoice crop)
    {
        var rate = AiEconomyModel.RatePerMinute(crop.Head, crop.Good) * ChainEfficiency;
        var demand = CommittedDemandOf(home, crop.Good);
        return rate <= 0 || demand <= 0 ? 0 : Math.Min(MaxChainHeads, demand / rate);
    }

    /// <summary>Demand of the existing houses for a good, either-or needs included.</summary>
    private double CommittedDemandOf(Census c, string good)
    {
        var demand = c.CommittedDemand.GetValueOrDefault(good);
        foreach (var tier in _sim.Content.Tiers)
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && need.IsEitherOr && need.Targets.Contains(good)
                    && c.CommittedDemand.TryGetValue(need.Target, out var shared))
                    return demand + shared;
        return demand;
    }

    /// <summary>Ships the AI needs while saving: its main ship and one per trade route.</summary>
    private int EssentialShips() => 1 + AiRouteIds().Count;

    // ---------------------------------------------------------------- military

    private bool MilitaryGoal => GoalType == VictoryType.Military;

    /// <summary>In a military match every level that can attack goes for conquest.</summary>
    private bool Conquers => MilitaryGoal && _diff.AttackForceSize > 0 && !_sim.State.Match.PeacefulMode;

    /// <summary>The level keeps a standing army and may attack enemy home islands.</summary>
    private bool StandingArmy => _diff.StandingArmy || Conquers;

    private bool IsTeammate(PlayerState other) =>
        DiplomacyRules.AreFixedTeamAllies(_sim, _pid, other.Id) || (_player.Team != 0 && other.Team == _player.Team);

    private bool ClearlyLosing(int otherId) => AiStrength(_sim, _pid) < AiStrength(_sim, otherId) * ClearlyLosingRatio;

    /// <summary>After <see cref="MilitaryWarAfterSeconds"/> a conquering AI that is at peace declares war on the weakest
    /// opponent. A peace with that opponent holds off the next declaration for the attack cooldown.</summary>
    private void StepMilitaryWar()
    {
        if (!Conquers) return;
        if (_ai.Memory.TryGetValue(MilitaryWarKey, out var tracked))
        {
            var id = (int)tracked;
            if (AtWarWith(id)) return;
            _ai.Memory.Remove(MilitaryWarKey);
            if (_sim.State.Players.TryGetValue(id, out var former) && !former.IsDefeated)
            {
                _ai.Memory[MilitaryWarNextKey] = Tick + SimTime.SecondsToTicks(_diff.AttackCooldownSeconds);
                return;
            }
        }
        if (Tick < SimTime.SecondsToTicks(MilitaryWarAfterSeconds)) return;
        if (_ai.Memory.TryGetValue(MilitaryWarNextKey, out var next))
        {
            if (Tick < next) return;
            _ai.Memory.Remove(MilitaryWarNextKey);
        }
        foreach (var otherId in _sim.State.Players.Keys)
            if (AtWarWith(otherId)) return;

        var target = WeakestOpponent();
        if (target == 0 || ClearlyLosing(target)) return;
        if (!TryIssue(new DeclareWarCommand(target), $"Fighting for victory: declared war on player {target}.")) return;
        DiplomacyRules.GetRelation(_sim, _pid, target)!.LastAiProposalTick = Tick;
        _ai.Memory[MilitaryWarKey] = target;
    }

    /// <summary>The undefeated opponent with a settlement and the lowest <see cref="AiStrength"/> (ties: lowest id), or 0.</summary>
    internal int WeakestOpponent()
    {
        var best = 0;
        var weakest = double.MaxValue;
        foreach (var (otherId, other) in _sim.State.Players)
        {
            if (otherId == _pid || other.IsDefeated || IsTeammate(other)) continue;
            var settled = false;
            foreach (var s in _sim.State.Settlements.Values)
                if (s.OwnerId == otherId) { settled = true; break; }
            if (!settled) continue;
            var strength = AiStrength(_sim, otherId);
            if (strength >= weakest) continue;
            weakest = strength;
            best = otherId;
        }
        return best;
    }
}
