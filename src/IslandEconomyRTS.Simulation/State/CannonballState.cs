using System.Text.Json.Serialization;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-156: what fired a cannonball. Saved as text: append new values at the end.</summary>
public enum CannonSource
{
    Unit,
    Ship,
    Building,
}

/// <summary>DD-156: a cannonball in the air. Where and when it lands is fixed when it is fired; it does its damage there
/// (<see cref="Systems.CannonballSystem"/>), also when the shooter is gone by then.</summary>
public sealed class CannonballState
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public CannonSource Source { get; set; }
    public int ShooterId { get; set; }
    /// <summary>Unit type of the shooter for its damage multipliers (null: ship or building).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnitDefId { get; set; }
    /// <summary>What the shooter aimed at (display only, the ball hits whatever is there).</summary>
    public int TargetId { get; set; }
    /// <summary>Number of the ball within its broadside.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Shot { get; set; }
    /// <summary>Base damage of a full hit, before the multiplier of whatever is hit.</summary>
    public int Damage { get; set; }
    public double FromX { get; set; }
    public double FromY { get; set; }
    public double ToX { get; set; }
    public double ToY { get; set; }
    public long LaunchTick { get; set; }
    public long ImpactTick { get; set; }
}
