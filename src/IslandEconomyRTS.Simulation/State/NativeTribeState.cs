using System.Text.Json.Serialization;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-083: where a tribe stands (append only: saved and sent).</summary>
public enum NativeTribeStatus
{
    /// <summary>The village lives on <see cref="NativeTribeState.IslandId"/>.</summary>
    Active,
    /// <summary>A player paid for a peaceful move: the tribe rebuilds at <see cref="NativeTribeState.RelocationIslandId"/>
    /// from its stock while the old village is cleared.</summary>
    Relocating,
    /// <summary>The chief hut was destroyed; the tribe is gone for the rest of the match.</summary>
    Destroyed,
}

/// <summary>DD-083: the vehicle a barter (and later a route) uses (append only: sent in commands).</summary>
public enum TradeVehicle
{
    Ship,
    MarketCart,
}

/// <summary>DD-083: one player's standing with one tribe. War, friendship and credit are per tribe: attacking one tribe
/// never changes another tribe's relation.</summary>
public sealed class NativeRelationState
{
    /// <summary>A ship or cart of the player has seen the village (event "native village discovered").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Discovered { get; set; }
    /// <summary>Friendship points (friendshipPerTon per traded ton); the tier follows natives.json friendshipTiers.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Friendship { get; set; }
    /// <summary>Tons of the tribe's good the player may still pick up (fractions kept, no rounding).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Credit { get; set; }
    /// <summary>Tons of cloth and alcohol delivered so far (statistics, panel).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DeliveredTons { get; set; }
    /// <summary>Tons of the tribe's good picked up so far.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PickedUpTons { get; set; }
    /// <summary>The player attacked this tribe with a confirmed attack: no barter, warriors fight back.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AtWar { get; set; }
    /// <summary>The player destroyed this tribe's chief hut: drought on <see cref="CurseSettlementId"/> until
    /// <see cref="CurseExpiresTick"/> (exclusive); 0 = no curse.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long CurseExpiresTick { get; set; }
    /// <summary>The cursed production settlement of the player.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CurseSettlementId { get; set; }

    public bool IsCursed(long tick) => CurseExpiresTick > tick;
}

/// <summary>DD-083: one native tribe, a system-driven faction (not a <see cref="PlayerState"/>). Its owner id is
/// <see cref="Id"/> (-10, -11, ...); the village settlement, its buildings and warriors carry it as OwnerId. The
/// village stock is the settlement inventory.</summary>
public sealed class NativeTribeState
{
    /// <summary>Negative owner id (<see cref="Core.SimConstants.NativeOwnerId"/>).</summary>
    public int Id { get; set; }
    /// <summary>Display name (natives.json tribeNames).</summary>
    public string Name { get; set; } = "";
    public NativeTribeStatus Status { get; set; } = NativeTribeStatus.Active;
    /// <summary>Map island id of the village.</summary>
    public string IslandId { get; set; } = "";
    /// <summary>Village settlement (0 while none exists, e.g. during a relocation rebuild).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SettlementId { get; set; }
    /// <summary>Chief hut building (0 = none).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ChiefHutBuildingId { get; set; }
    /// <summary>The good the tribe offers (natives.json offers, chosen by island fertility).</summary>
    public string OfferResource { get; set; } = "";
    /// <summary>The chief hut is close enough to navigable sea for barter by ship.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Coastal { get; set; }

    /// <summary>Residents of the completed huts; staffs the village buildings with workers in ascending id.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Workforce { get; set; }
    /// <summary>Tick of the next village step (build list, ruins, repairs).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NextStepTick { get; set; }
    /// <summary>Growth towards the next hut, 0..1 (slow on food alone, fast with every luxury need met); at 1 the
    /// build list starts a hut and resets it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double GrowthProgress { get; set; }
    /// <summary>Earliest tick of the next warrior replacement.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NextWarriorTick { get; set; }

    /// <summary>Player who paid for the current relocation (0 = none).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RelocationRequestedBy { get; set; }
    /// <summary>Target island of the current relocation (same island first, else a free island).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? RelocationIslandId { get; set; }
    /// <summary>Chosen chief hut site of the relocation; valid while <see cref="RelocationIslandId"/> is set.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RelocationSiteX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RelocationSiteY { get; set; }

    /// <summary>Relations per player id (created on first contact).</summary>
    public SortedDictionary<int, NativeRelationState> Relations { get; set; } = new();

    /// <summary>The relation with <paramref name="playerId"/>, or null before first contact.</summary>
    public NativeRelationState? FindRelation(int playerId) => Relations.GetValueOrDefault(playerId);

    /// <summary>The relation with <paramref name="playerId"/>, created on demand.</summary>
    public NativeRelationState Relation(int playerId)
    {
        if (!Relations.TryGetValue(playerId, out var r)) Relations[playerId] = r = new NativeRelationState();
        return r;
    }

    public bool IsAtWarWith(int playerId) => FindRelation(playerId)?.AtWar == true;
}
