using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-069: where a crew stands in its wave cycle.</summary>
public enum PirateCrewStatus
{
    /// <summary>Not arrived yet; the wave system sends it once the activation thresholds are met.</summary>
    Waiting,
    /// <summary>A wave or nest of the crew is on the map.</summary>
    Active,
    /// <summary>Fully destroyed; returns at <see cref="PirateCrewState.NextWaveTick"/>.</summary>
    Returning,
    /// <summary>Fully destroyed as often as <see cref="MatchConfig.PirateReturnLimit"/> allows; never returns.</summary>
    Defeated,
}

/// <summary>DD-070: reason code of <see cref="SimEventType.PirateNoNestSite"/> (append only: saved and sent).</summary>
public enum PirateNoSiteReason
{
    None,
    /// <summary>No unsettled settleable island is left (other crews' nest and site islands count as taken).</summary>
    NoFreeIsland,
    /// <summary>Free islands exist, but none has a valid Kontor site.</summary>
    NoValidSite,
    /// <summary>Sites exist, but their quay water is not navigable sea the wave could sail in.</summary>
    NoReachableWater,
}

/// <summary>DD-069: a timed agreement between a player and one crew (tribute: no attacks on the payer; contract:
/// the crew prefers <see cref="TargetPlayerId"/>).</summary>
public sealed class PirateContractState
{
    public int PlayerId { get; set; }
    /// <summary>Contract target (0 for tribute).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int TargetPlayerId { get; set; }
    /// <summary>Last tick (exclusive) the agreement is in force.</summary>
    public long ExpiresTick { get; set; }
}

/// <summary>DD-069: one pirate crew, a system-driven faction (not a <see cref="PlayerState"/>). Its owner id is
/// <see cref="Id"/> (-1 .. -4); ships and buildings of the crew carry it as OwnerId.</summary>
public sealed class PirateCrewState
{
    /// <summary>Negative owner id (-1 for the first crew).</summary>
    public int Id { get; set; }
    /// <summary>Crew definition id in pirates.json (name, colour, emblem).</summary>
    public string DefId { get; set; } = "";
    public PirateCrewStatus Status { get; set; } = PirateCrewStatus.Waiting;

    /// <summary>Crew coins (only from the wave start cargo, plunder, bounties and real trades).</summary>
    public int Treasury { get; set; }
    /// <summary>Goods held by the crew outside its nest (unused so far: the nest stock is the nest settlement's
    /// inventory, see <see cref="NestBuildingId"/>).</summary>
    public SortedStringMap<int> Stock { get; set; } = new();

    /// <summary>Nest Kontor building id (0 = no nest).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NestBuildingId { get; set; }
    /// <summary>0-based nest stage (pirates.json nestStages).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NestStage { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NestFoundedTick { get; set; }
    /// <summary>Residents of the completed nest huts; staffs the crew's buildings with workers in ascending id
    /// (PirateNestSystem refreshes it once per second).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Workforce { get; set; }
    /// <summary>The huts lack rum: the crew's production runs at half speed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RumShortage { get; set; }
    /// <summary>Tick of the nest's next build-list step (0 = founding tick + stepSeconds).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NextNestStepTick { get; set; }

    /// <summary>Revier centre (nest, or the wave's anchor before founding); only valid while <see cref="HasRevier"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasRevier { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RevierX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RevierY { get; set; }
    /// <summary>DD-070: island indices of the revier, nest (or site) island first (PirateRevier); null without a revier
    /// or in saves from before DD-070 (recomputed on load). Replaced as a whole, never edited in place.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<int>? RevierIslands { get; set; }
    /// <summary>DD-070: why the last arrival found no nest site (None after a successful arrival); shown in F8.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PirateNoSiteReason NoSiteReason { get; set; }

    /// <summary>Times the crew was fully destroyed (Limited returns).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DefeatCount { get; set; }
    /// <summary>Earliest tick of the next wave (0 = decided by the activation thresholds).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NextWaveTick { get; set; }
    /// <summary>Tick the last wave of this crew arrived (staggering of further crews).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastWaveTick { get; set; }
    /// <summary>Debug spawn: the wave system sends this crew's wave on its next run, ignoring all thresholds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ArrivalRequested { get; set; }

    /// <summary>Chosen nest site (Kontor origin and rotation) the founder ship sails to; only valid while
    /// <see cref="HasSite"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasSite { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SiteX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SiteY { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SiteRotation { get; set; }
    /// <summary>Crew ship carrying the Kontor material to the site (0 = none chosen).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FounderShipId { get; set; }
    /// <summary>Earliest tick the founder may pick a new site after the current one failed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NextSiteSearchTick { get; set; }

    /// <summary>Owner of the last raided settlement: on equal targets the next raid goes to the next player id (round robin).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RaidCursorPlayerId { get; set; }
    /// <summary>Earliest tick of the crew's next raid start (raid.cooldownSeconds after the previous one).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NextRaidTick { get; set; }
    /// <summary>DD-070: earliest tick of the next raid on a home island per owner (player id → tick,
    /// raid.homeRaidCooldownSeconds after the previous home raid start); null until the first home raid.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedDictionary<int, long>? NextHomeRaidTicks { get; set; }

    /// <summary>Damage players dealt to the crew's buildings since the nest was founded (player id → hit points);
    /// the top damager gets the bounty.</summary>
    public SortedDictionary<int, int> DamageByPlayer { get; set; } = new();

    /// <summary>Active tributes (one per paying player).</summary>
    public List<PirateContractState> Tributes { get; set; } = [];
    /// <summary>Active contracts against other players.</summary>
    public List<PirateContractState> Contracts { get; set; } = [];

    /// <summary>Islands the crew's ships have seen (island id → tick), like <see cref="PlayerState.ExploredIslands"/>.</summary>
    public SortedStringMap<long> ExploredIslands { get; set; } = new();

    public bool HasTributeFrom(int playerId, long tick)
    {
        foreach (var t in Tributes)
            if (t.PlayerId == playerId && t.ExpiresTick > tick) return true;
        return false;
    }
}
