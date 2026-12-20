namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-068: diplomatic relationship tier between two players (GDD §16.1).</summary>
public enum DiplomaticStatus
{
    War,
    Peace,
    TradeAgreement,
    Alliance,
}

/// <summary>DD-068: kind of pending diplomatic offer between two players.</summary>
public enum DiplomaticOfferKind
{
    /// <summary>Standard treaty proposal (Peace, TradeAgreement, or Alliance).</summary>
    TreatyProposal,
    /// <summary>AI counteroffer: accepts the requested treaty in exchange for <see cref="DiplomaticOfferState.GoldAmount"/>.</summary>
    CounterOffer,
    /// <summary>Tribute demand: pay <see cref="DiplomaticOfferState.GoldAmount"/> or suffer treaty downgrade / war.</summary>
    Ultimatum,
    /// <summary>Winning-side peace offer: immediate Peace in exchange for ongoing war reparations.</summary>
    ReparationsPeace,
}

/// <summary>DD-068: an active diplomatic proposal, counteroffer, ultimatum, or reparations peace offer.</summary>
public sealed class DiplomaticOfferState
{
    public int ProposerId { get; set; }
    public int TargetId { get; set; }
    public DiplomaticOfferKind Kind { get; set; }
    public DiplomaticStatus ProposedStatus { get; set; } = DiplomaticStatus.Peace;
    /// <summary>Upfront gold demanded (for CounterOffer or Ultimatum).</summary>
    public int GoldAmount { get; set; }
    /// <summary>Ongoing gold per minute (for ReparationsPeace).</summary>
    public int ReparationsGoldPerMinute { get; set; }
    /// <summary>Duration in ticks for war reparations.</summary>
    public long ReparationsDurationTicks { get; set; }
    public long CreatedTick { get; set; }
    public long ExpiresTick { get; set; }
}

/// <summary>DD-068: ongoing war reparations paid over time from a defeated player to the victor.</summary>
public sealed class WarReparationsState
{
    public int PayerId { get; set; }
    public int ReceiverId { get; set; }
    public int GoldPerMinute { get; set; }
    public long RemainingTicks { get; set; }
}

/// <summary>DD-068: goods relief delivery requested by an AI player at one of its Kontors.</summary>
public sealed class DiplomaticFavorState
{
    public int RequesterId { get; set; }
    public int TargetPlayerId { get; set; }
    public int SettlementId { get; set; }
    public string ResourceId { get; set; } = "";
    public int Amount { get; set; }
    public int GoldReward { get; set; }
    public int OpinionReward { get; set; }
    public long CreatedTick { get; set; }
    public long ExpiresTick { get; set; }
}

/// <summary>DD-068: diplomatic state between a canonical pair of players (PlayerA &lt; PlayerB).</summary>
public sealed class DiplomaticRelationState
{
    public int PlayerA { get; set; }
    public int PlayerB { get; set; }
    public DiplomaticStatus Status { get; set; } = DiplomaticStatus.Peace;
    public long LastStatusChangeTick { get; set; }
    public long LastTributeTick { get; set; }
    public long LastAiProposalTick { get; set; }

    /// <summary>Explicit stored opinion modifiers (added to base 50 + dynamic triangle/island factors).</summary>
    public int TradeModifier { get; set; }
    public int TributeModifier { get; set; }
    public int FavorModifier { get; set; }
    public int ProvocationModifier { get; set; }
    public int TreatyModifier { get; set; }
    /// <summary>Accumulated trade gold value toward the next +1 trade opinion point.</summary>
    public int TradeGoldRemainder { get; set; }

    public DiplomaticOfferState? PendingOffer { get; set; }
    public WarReparationsState? Reparations { get; set; }
    public DiplomaticFavorState? ActiveFavor { get; set; }
}
