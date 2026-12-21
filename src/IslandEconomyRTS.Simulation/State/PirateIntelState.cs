using System.Text.Json.Serialization;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-069: how much a player knows about one crew (docs/design/PirateSystem.md, "Sichtbarkeit für Spieler").</summary>
public enum PirateIntelLevel
{
    None,
    /// <summary>A large, inexact circle (intel.rumorRadiusFactor × revier radius) that contains the revier.</summary>
    Rumor,
    /// <summary>The exact revier circle and the nest.</summary>
    Known,
}

/// <summary>DD-069: one player's intel about one crew (<see cref="PlayerState.PirateIntel"/>, keyed by crew id).</summary>
public sealed class PirateIntelState
{
    public PirateIntelLevel Level { get; set; }
    /// <summary>Rumor circle centre relative to the revier centre (tiles); the circle always contains the revier, see
    /// <see cref="Systems.Pirates.PirateIntelRules.RumorCircle"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RumorOffsetX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RumorOffsetY { get; set; }
    /// <summary>Tick of the first rumor.</summary>
    public long DiscoveredTick { get; set; }
    /// <summary>Tick the revier became known (0 = not yet).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long KnownTick { get; set; }
}
