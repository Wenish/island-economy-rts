using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Limits for dev commands (keep cheats bounded so state never overflows).</summary>
public static class DevCommandLimits
{
    public const int MaxGoods = 100_000;
    public const int MaxCoins = 10_000_000;
}

/// <summary>Dev: adds goods to an own settlement inventory (capped by its free capacity) or an own ship's cargo
/// (capped by free cargo space). <see cref="TargetId"/> is a settlement id or a ship id.</summary>
[GameCommand("dev.addGoods")]
public sealed record DevAddGoodsCommand(int TargetId, string Resource, int Amount) : IDevCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!MaritimeRules.IsGood(sim, Resource)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"resource {Resource}");
        if (Amount <= 0 || Amount > DevCommandLimits.MaxGoods) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount");
        if (sim.State.Settlements.TryGetValue(TargetId, out var s))
            return s.OwnerId == playerId ? CommandResult.Ok : CommandResult.Fail(CommandRejectReason.NotOwner);
        if (sim.State.Ships.TryGetValue(TargetId, out var ship))
            return ship.OwnerId == playerId ? CommandResult.Ok : CommandResult.Fail(CommandRejectReason.NotOwner);
        return CommandResult.Fail(CommandRejectReason.NotFound, $"target {TargetId}");
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        if (sim.State.Settlements.TryGetValue(TargetId, out var s))
        {
            ConstructionRules.AddToInventory(s, Resource, Amount);
            return;
        }
        var ship = sim.State.Ships[TargetId];
        MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), Resource, Amount);
    }
}

/// <summary>Dev: adds coins to the issuing player's treasury (not booked in the finance ledger).</summary>
[GameCommand("dev.addCoins")]
public sealed record DevAddCoinsCommand(int Amount) : IDevCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (Amount <= 0 || Amount > DevCommandLimits.MaxCoins) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount");
        if ((long)sim.State.Players[playerId].Treasury + Amount > int.MaxValue / 2) return CommandResult.Fail(CommandRejectReason.LimitReached, "treasury");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => sim.State.Players[playerId].Treasury += Amount;
}

/// <summary>Dev: spawns an own ship on the nearest free water tile around (X, Y) (search radius
/// <see cref="ShipyardSystem.SpawnSearchRadius"/>).</summary>
[GameCommand("dev.spawnShip")]
public sealed record DevSpawnShipCommand(string ShipDefId, double X, double Y) : IDevCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (sim.Content.FindShip(ShipDefId) is not { FactionOnly: null }) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"ship {ShipDefId}");
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !sim.Map.InBounds(WaterNavigation.TileAt(X, Y)))
            return CommandResult.Fail(CommandRejectReason.OutOfRange);
        if (ShipyardSystem.FindSpawnTile(sim, X, Y) is null) return CommandResult.Fail(CommandRejectReason.InvalidPlacement, "no free water nearby");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var tile = ShipyardSystem.FindSpawnTile(sim, X, Y)!.Value;
        var ship = GameSimulation.CreateShip(sim.State, sim.Content.GetShip(ShipDefId), playerId, tile.X + 0.5, tile.Y + 0.5, 0);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipBuilt, playerId) { EntityId = ship.Id, Message = ship.DefId });
    }
}

/// <summary>DD-069 dev (debug panel F8): the next waiting or returning pirate crew arrives now, ignoring the residents,
/// time and stagger thresholds (the wave system consumes <see cref="PirateCrewState.ArrivalRequested"/>). DD-070: with
/// no such crew, the next unused crew definition joins beyond the map's crew count (up to all definitions).</summary>
[GameCommand("dev.spawnPirateCrew")]
public sealed record DevSpawnPirateCrewCommand : IDevCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Match.PiratesEnabled) return CommandResult.Fail(CommandRejectReason.InvalidState, "pirates are off");
        return PirateRules.NextSpawnableCrew(sim.State) is null && PirateRules.NextUnusedCrewDefinition(sim.State, sim.Content) is null
            ? CommandResult.Fail(CommandRejectReason.LimitReached, "no crew waiting")
            : CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) =>
        (PirateRules.NextSpawnableCrew(sim.State) ?? PirateRules.AddCrew(sim.State, sim.Content)).ArrivalRequested = true;
}

/// <summary>Dev: pauses or resumes an AI player's decisions (debug panel).</summary>
[GameCommand("dev.setAiPaused")]
public sealed record DevSetAiPausedCommand(int AiPlayerId, bool Paused) : IDevCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) =>
        sim.State.AiStates.ContainsKey(AiPlayerId) ? CommandResult.Ok : CommandResult.Fail(CommandRejectReason.NotFound, $"AI player {AiPlayerId}");

    public void Execute(GameSimulation sim, int playerId) => sim.State.AiStates[AiPlayerId].Paused = Paused;
}
