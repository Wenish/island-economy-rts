using System.Text.Json.Serialization;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-056: ore left in one mountain, shared by every finite mine on it.</summary>
public sealed class MineReserveState
{
    /// <summary>Tons of ore left.</summary>
    public int Remaining { get; set; }
    /// <summary>True once a large mine added its one-time bonus to this mountain.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Expanded { get; set; }
}
