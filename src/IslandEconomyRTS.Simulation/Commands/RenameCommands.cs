using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-064: player-given names for settlements, ships and market carts. A name is trimmed and must have
/// 1..<see cref="MaxLength"/> characters without control characters.</summary>
public static class NameRules
{
    public const int MaxLength = 32;

    /// <summary>Validates <paramref name="name"/>; <paramref name="trimmed"/> is the name to store.</summary>
    public static CommandResult Check(string? name, out string trimmed)
    {
        trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "name is empty");
        if (trimmed.Length > MaxLength) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"name is longer than {MaxLength} characters");
        foreach (var c in trimmed)
            if (char.IsControl(c)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "name contains control characters");
        return CommandResult.Ok;
    }

    /// <summary>Default name of a settlement: its island's name, else "Settlement N".</summary>
    public static string DefaultSettlementName(GameSimulation sim, SettlementState s) =>
        sim.Map.GetIsland(s.IslandId) is { Name.Length: > 0 } island ? island.Name : $"Settlement {s.Id}";

    public static string DefaultShipName(GameSimulation sim, ShipState ship) =>
        $"{sim.Content.FindShip(ship.DefId)?.Name ?? "Ship"} {ship.Id}";

    public static string DefaultMarketCartName(MarketCartState cart) => $"Market Cart {cart.Id}";

    /// <summary>Gives unnamed entities of older saves their default name (deterministic, on load).</summary>
    public static void FillDefaults(GameSimulation sim)
    {
        foreach (var s in sim.State.Settlements.Values)
            if (string.IsNullOrWhiteSpace(s.Name)) s.Name = DefaultSettlementName(sim, s);
        foreach (var ship in sim.State.Ships.Values)
            if (string.IsNullOrWhiteSpace(ship.Name)) ship.Name = DefaultShipName(sim, ship);
        foreach (var cart in sim.State.MarketCarts.Values)
            if (string.IsNullOrWhiteSpace(cart.Name)) cart.Name = DefaultMarketCartName(cart);
    }
}

/// <summary>DD-064: renames an own settlement.</summary>
[GameCommand("renameSettlement")]
public sealed record RenameSettlementCommand(int SettlementId, string Name) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Settlements.TryGetValue(SettlementId, out var s)) return CommandResult.Fail(CommandRejectReason.NotFound, $"settlement {SettlementId}");
        if (s.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        return NameRules.Check(Name, out _);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        NameRules.Check(Name, out var name);
        sim.State.Settlements[SettlementId].Name = name;
    }
}

/// <summary>DD-064: renames an own ship.</summary>
[GameCommand("renameShip")]
public sealed record RenameShipCommand(int ShipId, string Name) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Ships.TryGetValue(ShipId, out var ship)) return CommandResult.Fail(CommandRejectReason.NotFound, $"ship {ShipId}");
        if (ship.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        return NameRules.Check(Name, out _);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        NameRules.Check(Name, out var name);
        sim.State.Ships[ShipId].Name = name;
    }
}

/// <summary>DD-064: renames an own market cart.</summary>
[GameCommand("renameMarketCart")]
public sealed record RenameMarketCartCommand(int CartId, string Name) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.MarketCarts.TryGetValue(CartId, out var cart)) return CommandResult.Fail(CommandRejectReason.NotFound, $"market cart {CartId}");
        if (cart.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        return NameRules.Check(Name, out _);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        NameRules.Check(Name, out var name);
        sim.State.MarketCarts[CartId].Name = name;
    }
}
