using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-068: declares war on <see cref="TargetPlayerId"/>. Rejected in PeacefulMode or against fixed team allies.</summary>
[GameCommand("declareWar")]
public sealed record DeclareWarCommand(int TargetPlayerId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (TargetPlayerId == playerId || !sim.State.Players.ContainsKey(TargetPlayerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"player {TargetPlayerId}");
        if (sim.State.Match.PeacefulMode)
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, "peaceful mode is enabled");
        if (DiplomacyRules.AreFixedTeamAllies(sim, playerId, TargetPlayerId))
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, "cannot declare war on a team ally");
        if (DiplomacyRules.GetStatus(sim, playerId, TargetPlayerId) == DiplomaticStatus.War)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "already at war");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) =>
        DiplomacyRules.SetStatus(sim, playerId, TargetPlayerId, DiplomaticStatus.War, playerId);
}

/// <summary>DD-068: proposes a treaty (Peace, TradeAgreement, or Alliance) to <see cref="TargetPlayerId"/>.</summary>
[GameCommand("proposeDiplomacy")]
public sealed record ProposeDiplomacyCommand(int TargetPlayerId, DiplomaticStatus ProposedStatus) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (TargetPlayerId == playerId || !sim.State.Players.ContainsKey(TargetPlayerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"player {TargetPlayerId}");
        if (ProposedStatus == DiplomaticStatus.War)
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, "use declareWar for war");
        if (DiplomacyRules.AreFixedTeamAllies(sim, playerId, TargetPlayerId))
            return CommandResult.Fail(CommandRejectReason.InvalidState, "already fixed team allies");
        var current = DiplomacyRules.GetStatus(sim, playerId, TargetPlayerId);
        if (ProposedStatus <= current)
            return CommandResult.Fail(CommandRejectReason.InvalidState, $"already at {current}");
        if (ProposedStatus == DiplomaticStatus.Alliance && current != DiplomaticStatus.TradeAgreement)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "Alliance requires an existing Trade Agreement");
        if (ProposedStatus == DiplomaticStatus.TradeAgreement && current == DiplomaticStatus.War)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "make Peace before proposing a Trade Agreement");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var rel = DiplomacyRules.GetRelation(sim, playerId, TargetPlayerId);
        if (rel is null) return;
        var target = sim.State.Players[TargetPlayerId];
        if (target.IsAi)
        {
            DiplomacyRules.EvaluateAiProposal(sim, playerId, TargetPlayerId, ProposedStatus);
            return;
        }

        rel.PendingOffer = new DiplomaticOfferState
        {
            ProposerId = playerId,
            TargetId = TargetPlayerId,
            Kind = DiplomaticOfferKind.TreatyProposal,
            ProposedStatus = ProposedStatus,
            CreatedTick = sim.State.Tick,
            ExpiresTick = sim.State.Tick + SimTime.SecondsToTicks(DiplomacyRules.OfferDurationSeconds),
        };
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.DiplomacyOfferReceived, TargetPlayerId)
        {
            EntityId = playerId,
            Message = ProposedStatus.ToString(),
        });
    }
}

/// <summary>DD-068: accepts or declines a pending diplomatic offer, counteroffer, ultimatum, or reparations peace.</summary>
[GameCommand("respondDiplomacy")]
public sealed record RespondDiplomacyCommand(int ProposerPlayerId, bool Accept) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var rel = DiplomacyRules.GetRelation(sim, playerId, ProposerPlayerId);
        if (rel?.PendingOffer is not { } offer || offer.ProposerId != ProposerPlayerId || offer.TargetId != playerId)
            return CommandResult.Fail(CommandRejectReason.NotFound, "no pending offer from this player");
        if (Accept && offer.GoldAmount > 0 && sim.State.Players[playerId].Treasury < offer.GoldAmount)
            return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var rel = DiplomacyRules.GetRelation(sim, playerId, ProposerPlayerId);
        if (rel?.PendingOffer is not { } offer) return;

        if (!Accept)
        {
            if (offer.Kind == DiplomaticOfferKind.Ultimatum)
                DiplomacyRules.ApplyUltimatumFailure(sim, rel, offer);
            else
                rel.PendingOffer = null;
            return;
        }

        if (offer.GoldAmount > 0)
        {
            FinanceRules.Book(sim, playerId, FinanceCategory.TradeExpense, offer.GoldAmount);
            FinanceRules.Book(sim, offer.ProposerId, FinanceCategory.TradeIncome, offer.GoldAmount);
        }

        switch (offer.Kind)
        {
            case DiplomaticOfferKind.TreatyProposal:
            case DiplomaticOfferKind.CounterOffer:
                DiplomacyRules.SetStatus(sim, playerId, offer.ProposerId, offer.ProposedStatus, offer.ProposerId);
                break;
            case DiplomaticOfferKind.Ultimatum:
                rel.PendingOffer = null;
                rel.TributeModifier = Math.Min(DiplomacyRules.MaxTributeModifier, rel.TributeModifier + 8);
                break;
            case DiplomaticOfferKind.ReparationsPeace:
                DiplomacyRules.SetStatus(sim, playerId, offer.ProposerId, DiplomaticStatus.Peace, offer.ProposerId);
                rel.Reparations = new WarReparationsState
                {
                    PayerId = playerId,
                    ReceiverId = offer.ProposerId,
                    GoldPerMinute = offer.ReparationsGoldPerMinute,
                    RemainingTicks = offer.ReparationsDurationTicks,
                };
                break;
        }
    }
}

/// <summary>DD-068: cancels an Alliance or TradeAgreement, returning to Peace.</summary>
[GameCommand("cancelTreaty")]
public sealed record CancelTreatyCommand(int TargetPlayerId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (TargetPlayerId == playerId || !sim.State.Players.ContainsKey(TargetPlayerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"player {TargetPlayerId}");
        if (DiplomacyRules.AreFixedTeamAllies(sim, playerId, TargetPlayerId))
            return CommandResult.Fail(CommandRejectReason.NotAuthorized, "cannot cancel fixed team alliance");
        var current = DiplomacyRules.GetStatus(sim, playerId, TargetPlayerId);
        if (current is not (DiplomaticStatus.TradeAgreement or DiplomaticStatus.Alliance))
            return CommandResult.Fail(CommandRejectReason.InvalidState, "no active treaty to cancel");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) =>
        DiplomacyRules.SetStatus(sim, playerId, TargetPlayerId, DiplomaticStatus.Peace, playerId);
}

/// <summary>DD-068: sends gold tribute to <see cref="TargetPlayerId"/> to improve opinion.</summary>
[GameCommand("sendTribute")]
public sealed record SendTributeCommand(int TargetPlayerId, int GoldAmount) : IGameCommand
{
    public const int MinTribute = 250;
    public const int MaxTribute = 10_000;

    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (TargetPlayerId == playerId || !sim.State.Players.ContainsKey(TargetPlayerId))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"player {TargetPlayerId}");
        if (GoldAmount < MinTribute || GoldAmount > MaxTribute)
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"tribute must be in [{MinTribute},{MaxTribute}]");
        if (sim.State.Players[playerId].Treasury < GoldAmount)
            return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        var rel = DiplomacyRules.GetRelation(sim, playerId, TargetPlayerId);
        var cooldown = SimTime.SecondsToTicks(DiplomacyRules.TributeCooldownSeconds);
        if (rel is not null && rel.LastTributeTick > 0 && sim.State.Tick - rel.LastTributeTick < cooldown)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "tribute cooldown active");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var rel = DiplomacyRules.GetRelation(sim, playerId, TargetPlayerId);
        if (rel is null) return;
        FinanceRules.Book(sim, playerId, FinanceCategory.TradeExpense, GoldAmount);
        FinanceRules.Book(sim, TargetPlayerId, FinanceCategory.TradeIncome, GoldAmount);
        var gain = Math.Clamp(GoldAmount / 150, 2, 12);
        rel.TributeModifier = Math.Min(DiplomacyRules.MaxTributeModifier, rel.TributeModifier + gain);
        rel.LastTributeTick = sim.State.Tick;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.DiplomacyTributeSent, playerId) { EntityId = TargetPlayerId, Value = GoldAmount });
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.DiplomacyTributeSent, TargetPlayerId) { EntityId = playerId, Value = GoldAmount });
    }
}

/// <summary>DD-068: delivers an active goods relief favor from a docked ship to the requesting AI's Kontor.</summary>
[GameCommand("deliverFavor")]
public sealed record DeliverFavorCommand(int ShipId, int TargetPlayerId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, ShipId, out var ship, out _);
        if (!r.Success) return r;
        var rel = DiplomacyRules.GetRelation(sim, playerId, TargetPlayerId);
        if (rel?.ActiveFavor is not { } favor || favor.RequesterId != TargetPlayerId || favor.TargetPlayerId != playerId)
            return CommandResult.Fail(CommandRejectReason.NotFound, "no active favor from this player");
        if (ship.DockedAtId != favor.SettlementId)
            return CommandResult.Fail(CommandRejectReason.NotDocked, "ship must be docked at the requested Kontor");
        if (ship.CargoAmount(favor.ResourceId) < favor.Amount)
            return CommandResult.Fail(CommandRejectReason.CargoEmpty, $"need {favor.Amount} {favor.ResourceId}");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var rel = DiplomacyRules.GetRelation(sim, playerId, TargetPlayerId);
        if (rel?.ActiveFavor is not { } favor) return;
        var ship = sim.State.Ships[ShipId];
        MaritimeRules.RemoveCargo(ship, favor.ResourceId, favor.Amount);
        if (sim.State.Settlements.TryGetValue(favor.SettlementId, out var settlement))
            ConstructionRules.AddToInventory(settlement, favor.ResourceId, favor.Amount);
        FinanceRules.Book(sim, playerId, FinanceCategory.TradeIncome, favor.GoldReward);
        rel.FavorModifier = Math.Min(DiplomacyRules.MaxFavorModifier, rel.FavorModifier + favor.OpinionReward);
        rel.ActiveFavor = null;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.DiplomacyFavorCompleted, playerId)
        {
            EntityId = TargetPlayerId,
            Value = favor.GoldReward,
            Message = favor.ResourceId,
        });
    }
}
