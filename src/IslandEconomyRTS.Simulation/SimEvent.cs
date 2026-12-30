using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Simulation;

/// <summary>Kinds of feedback events for UI/network. Append new values at the end.</summary>
public enum SimEventType
{
    CommandRejected,
    GameSpeedChanged,
    SettlementFounded,
    BuildingPlaced,
    BuildingCompleted,
    BuildingDemolished,
    ResidenceUpgraded,
    ShipBuilt,
    ShipArrived,
    TradeExecuted,
    RouteWarning,
    MatchEnded,
    Notification,
    /// <summary>DD-034: EntityId = Trading Post building, Value = new tier (1-based), Message = tier name.</summary>
    TradingPostUpgraded,
    /// <summary>DD-047: EntityId = residence, Message = new residence building id.</summary>
    ResidenceDowngraded,
    /// <summary>DD-049: EntityId = building that caught fire.</summary>
    BuildingCaughtFire,
    /// <summary>DD-049: EntityId = building whose fire was put out, Value = fire station id (0 = none).</summary>
    FireExtinguished,
    /// <summary>DD-049: EntityId = building that became a ruin.</summary>
    BuildingBurnedDown,
    /// <summary>DD-049: EntityId = residence where the plague broke out or spread to.</summary>
    PlagueOutbreak,
    /// <summary>DD-049: EntityId = residence that is healthy again.</summary>
    PlagueEnded,
    /// <summary>DD-059: EntityId = unhappy residence, Value = residents that left this interval.</summary>
    ResidentsEmigrated,
    /// <summary>DD-059: EntityId = residence that stood empty too long and became a ruin.</summary>
    ResidenceDecayed,
    /// <summary>DD-060: EntityId = repaired ship, Value = shipyard.</summary>
    ShipRepaired,
    /// <summary>DD-061: a foreign ship traded at a settlement's offers. PlayerId = settlement owner, EntityId =
    /// settlement, Message = good, Value = units the settlement sold (negative: bought).</summary>
    SettlementTradeExecuted,
    /// <summary>DD-061: a ship changed hands. Emitted for the seller (Value = +price) and the buyer (Value = -price);
    /// EntityId = ship.</summary>
    ShipSold,
    /// <summary>DD-062: a market cart was removed with its cargo because its Marketplace or Trading Post is gone.
    /// EntityId = cart, Value = home building.</summary>
    MarketCartLost,
    /// <summary>DD-063: the player may now build the monument.</summary>
    MonumentUnlocked,
    /// <summary>DD-064: the mountain under the player's finite mine ran out of ore. EntityId = mine, Message = its
    /// building id.</summary>
    MineDepleted,
    /// <summary>DD-065: a ship was hit (DD-156: per cannonball). EntityId = attacker ship or unit, Value = target ship,
    /// Message = damage dealt.</summary>
    ShipAttacked,
    /// <summary>DD-065: a ship was sunk in naval combat. EntityId = destroyed ship, Value = attacker ship (DD-069: or
    /// defensive building), Message = ship defId.</summary>
    ShipDestroyed,
    /// <summary>DD-068: diplomatic status between two players changed. EntityId = other player id, Message = new status.</summary>
    DiplomacyChanged,
    /// <summary>DD-068: a diplomatic proposal, counteroffer, ultimatum, or reparations offer arrived. EntityId = proposer id, Message = kind.</summary>
    DiplomacyOfferReceived,
    /// <summary>DD-068: tribute was sent between players. EntityId = other player id, Value = gold amount.</summary>
    DiplomacyTributeSent,
    /// <summary>DD-068: an AI posted a goods relief favor. EntityId = requester id, Value = settlement id, Message = resource id.</summary>
    DiplomacyFavorPosted,
    /// <summary>DD-068: a goods relief favor was delivered. EntityId = requester id, Value = gold reward, Message = resource id.</summary>
    DiplomacyFavorCompleted,
    /// <summary>DD-069: a building was hit. PlayerId = building owner, EntityId = building, Value = attacker
    /// ship, Message = damage dealt.</summary>
    BuildingAttacked,
    /// <summary>DD-069: a defensive building hit a ship. PlayerId = building owner, EntityId = building,
    /// Value = target ship, Message = damage dealt.</summary>
    BuildingFired,
    /// <summary>DD-069: a building lost all hit points and became a ruin. PlayerId = building owner, EntityId =
    /// building, Value = attacker ship, Message = building defId.</summary>
    BuildingDestroyed,
    /// <summary>DD-069: a building repair finished. EntityId = building, Message = building defId.</summary>
    BuildingRepaired,
    // DD-069 pirate events: Value = crew owner id (-1 .. -4) for all of them; PlayerId = concerned player (0 = all).
    /// <summary>A crew's wave entered the map. EntityId = settler ship; Message = "return" for a returning crew.</summary>
    PirateWaveArrived,
    /// <summary>A pirate ship is closing in on the player's Kontor. EntityId = targeted settlement.</summary>
    PirateRaidWarning,
    /// <summary>A Kontor was plundered. EntityId = settlement, Message = plundered goods summary.</summary>
    PirateRaid,
    /// <summary>A crew founded its nest. EntityId = nest Kontor building.</summary>
    PirateNestFounded,
    /// <summary>A nest was destroyed. EntityId = nest Kontor building; Message = bounty receiver player id.</summary>
    PirateNestDestroyed,
    /// <summary>The player's knowledge of a crew changed (rumor, exact revier, reset). Message = intel level.</summary>
    PirateIntelUpdated,
    /// <summary>The player paid tribute to a crew. EntityId = paying ship.</summary>
    PirateTributePaid,
    /// <summary>Someone (anonymous) hired a crew against the player.</summary>
    PiratesHiredAgainstYou,
    /// <summary>Two crews fought within sight of the player. EntityId = losing ship; Message = other crew id.</summary>
    PirateCrewClash,
    /// <summary>A crew's wave was fully destroyed. Message = "returns" (it comes back at NextWaveTick) or "final"
    /// (defeated for good, its revier disappears).</summary>
    PirateWaveDefeated,
    /// <summary>A crew's nest reached a new stage. Value = crew id, EntityId = nest Kontor, Message = stage name.</summary>
    PirateNestUpgraded,
    /// <summary>A raid on the player's Kontor was called off (armed ship or tower nearby). EntityId = settlement.</summary>
    PirateRaidAborted,
    /// <summary>Pirates took the cargo of the player's surrendered ship. EntityId = victim ship, Message = goods summary.</summary>
    PirateShipPlundered,
    /// <summary>The player's ship struck its colours (surrenderShip or "Bei Piraten ergeben"). EntityId = ship,
    /// Message = "manual" or "auto".</summary>
    PirateShipSurrendered,
    /// <summary>The player attacked a crew it paid tribute to; the protection is gone.</summary>
    PirateTributeVoided,
    /// <summary>A crew ship or tower sank the player's ship (emitted after its ShipDestroyed). EntityId = sunk ship,
    /// Message = "shipDefId;cargo summary" (summary as PirateShipPlundered, may be empty).</summary>
    PirateShipSunk,
    /// <summary>DD-070: a crew's revier grew (nest stage upgrade). EntityId = nest Kontor, Message = revier island count.</summary>
    PirateRevierExpanded,
    /// <summary>DD-070: a crew due to arrive found no nest site and keeps waiting. Message = <see cref="State.PirateNoSiteReason"/> name.</summary>
    PirateNoNestSite,
    /// <summary>DD-071: a castle finished a land unit. EntityId = new unit, Value = castle, Message = unit defId.</summary>
    UnitTrained,
    /// <summary>DD-071: a land unit was hit. PlayerId = attacker owner, EntityId = attacker (unit, ship or tower),
    /// Value = target unit, Message = damage dealt. Units hitting buildings or ships emit BuildingAttacked/ShipAttacked
    /// with the unit as attacker.</summary>
    UnitAttacked,
    /// <summary>DD-071: a land unit died. PlayerId = its owner, EntityId = unit, Value = killer (unit, ship or tower),
    /// Message = unit defId.</summary>
    UnitKilled,
    /// <summary>DD-072: a ship has no transport slots left for the units walking to board it; they stop. PlayerId =
    /// owner, EntityId = ship, Value = units that stopped.</summary>
    EmbarkShipFull,
    /// <summary>DD-073: the player captured a Trading Post and took its settlement. PlayerId = conqueror, EntityId =
    /// settlement, Value = previous owner, Message = settlement name.</summary>
    SettlementConquered,
    /// <summary>DD-073: the player lost a settlement to a capture. PlayerId = previous owner, EntityId = settlement,
    /// Value = conqueror, Message = settlement name.</summary>
    SettlementLost,
    /// <summary>DD-073: the player has no settlement, ship or land unit left and is defeated. PlayerId = EntityId =
    /// defeated player.</summary>
    PlayerDefeated,
    /// <summary>DD-077: the player earned a triumphal arch for a defeated opponent it conquered a settlement from.
    /// PlayerId = conqueror, EntityId = defeated player, Value = the conqueror's credits now.</summary>
    TriumphalArchUnlocked,
    /// <summary>DD-083: a ship (or the first barter) of the player found a native village. PlayerId = finder, EntityId =
    /// village settlement, Value = tribe id, Message = tribe name.</summary>
    NativeVillageDiscovered,
    /// <summary>DD-083: a confirmed attack started a war with exactly this tribe. PlayerId = attacker, EntityId = village
    /// settlement, Value = tribe id, Message = tribe name.</summary>
    NativeWarDeclared,
    /// <summary>DD-083: the chief hut fell; the tribe and its territory are gone and the destroyer is cursed.
    /// PlayerId = destroyer (0 = unknown, no curse), EntityId = the destroyer's drought settlement (0 = none),
    /// Value = tribe id, Message = tribe name.</summary>
    NativeVillageDestroyed,
    /// <summary>DD-083: a friendly player paid the tribe to move. PlayerId = payer, EntityId = village settlement,
    /// Value = tribe id, Message = target island id.</summary>
    NativeRelocationRequested,
    /// <summary>DD-083: the tribe rebuilt its chief hut at the new site and freed the old territory. PlayerId = payer,
    /// EntityId = new chief hut, Value = tribe id, Message = new island id.</summary>
    NativeVillageRelocated,
    /// <summary>UI rebuild gap decision 1: the host chose Keep playing after the match ended. PlayerId = host.</summary>
    MatchContinued,
    /// <summary>DD-133: an AI attack force set off against the player's Trading Post. PlayerId = attacked player,
    /// EntityId = Trading Post building, Value = attacking player, Message = settlement name.</summary>
    AiInvasionLaunched,
    /// <summary>DD-156: a cannoneer, ship or tower fired its cannons (one event per broadside). PlayerId = shooter's owner, EntityId =
    /// shooter, Value = target aimed at. Hits follow when the balls land (UnitAttacked, ShipAttacked, BuildingFired, BuildingAttacked).</summary>
    CannonFired,
}

/// <summary>Transient per-tick feedback (not part of the saved state). <see cref="PlayerId"/> is the
/// player the event concerns (0 = everyone).</summary>
public sealed record SimEvent(long Tick, SimEventType Type, int PlayerId)
{
    public int EntityId { get; init; }
    public CommandRejectReason Reason { get; init; }
    public string? Message { get; init; }
    public string? CommandType { get; init; }
    public long CommandSequence { get; init; }
    public long Value { get; init; }
}
