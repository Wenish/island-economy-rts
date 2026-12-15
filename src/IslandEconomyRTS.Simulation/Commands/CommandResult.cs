namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Why a command was rejected. Append new values at the end (values appear in events and logs).</summary>
public enum CommandRejectReason
{
    None = 0,
    UnknownPlayer,
    PlayerDefeated,
    NotAuthorized,
    MatchEnded,
    InvalidArgument,
    NotFound,
    NotOwner,
    InsufficientResources,
    InsufficientFunds,
    InvalidPlacement,
    NotInTerritory,
    NoRoadConnection,
    NotUnlocked,
    CargoFull,
    CargoEmpty,
    StorageFull,
    NotDocked,
    OutOfRange,
    Unreachable,
    InvalidTarget,
    InvalidState,
    LimitReached,
    MissingFertility,
    MissingNaturalResource,
    NotCoastal,
    DevOnly,
}

/// <summary>Outcome of validating/executing a command. Invalid commands never change state.</summary>
public readonly record struct CommandResult(bool Success, CommandRejectReason Reason, string? Detail)
{
    public static readonly CommandResult Ok = new(true, CommandRejectReason.None, null);

    public static CommandResult Fail(CommandRejectReason reason, string? detail = null) => new(false, reason, detail);

    public override string ToString() => Success ? "Ok" : $"{Reason}{(Detail is null ? "" : ": " + Detail)}";
}
