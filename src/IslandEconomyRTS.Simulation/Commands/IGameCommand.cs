namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>A gameplay action (GDD §28.5). Commands carry no player id: the issuing player comes from the
/// session and is passed in by <see cref="CommandProcessor"/>. <see cref="Validate"/> must not mutate state;
/// <see cref="Execute"/> is only called after a successful <see cref="Validate"/> in the same tick.
/// Mark each concrete command with <see cref="GameCommandAttribute"/> so it serializes polymorphically.</summary>
public interface IGameCommand
{
    CommandResult Validate(GameSimulation sim, int playerId);

    void Execute(GameSimulation sim, int playerId);
}

/// <summary>Commands that stay allowed after the match has ended (e.g. speed changes).</summary>
public interface IMetaCommand : IGameCommand
{
}

/// <summary>Debug/cheat commands (add goods, coins, spawn ship). Only accepted when
/// <see cref="State.MatchConfig.DevMode"/> is set (see <see cref="CommandProcessor.Validate"/>) and never
/// accepted from remote clients (the networking host rejects them before they reach the simulation).</summary>
public interface IDevCommand : IGameCommand
{
}

/// <summary>Registers a command type with its stable JSON discriminator (used by network and tests).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GameCommandAttribute(string typeId) : Attribute
{
    public string Id { get; } = typeId;
}
