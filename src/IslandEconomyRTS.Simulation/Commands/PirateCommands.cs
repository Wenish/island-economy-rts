using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-069: the ship strikes its colours to the nearest hostile pirate ship within its attack range + margin
/// (see <see cref="PirateSurrenderRules"/>): it stops, loses its cargo to that pirate and is immune to pirates for a
/// while.</summary>
[GameCommand("surrenderShip")]
public sealed record SurrenderShipCommand(int ShipId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => PirateSurrenderRules.CheckSurrender(sim, playerId, ShipId, out _, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        PirateSurrenderRules.CheckSurrender(sim, playerId, ShipId, out var ship, out var captor);
        PirateSurrenderRules.Surrender(sim, ship, captor, manual: true);
    }
}

/// <summary>DD-069: sets "Bei Piraten ergeben" of own ships (the default is on for ships without mounted cannons).</summary>
[GameCommand("setShipAutoSurrender")]
public sealed record SetShipAutoSurrenderCommand(IReadOnlyList<int> ShipIds, bool Enabled) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => ShipOrderPlanner.CheckShips(sim, playerId, ShipIds);

    public void Execute(GameSimulation sim, int playerId)
    {
        foreach (var id in ShipIds.OrderBy(i => i)) sim.State.Ships[id].AutoSurrender = Enabled;
    }
}

/// <summary>DD-069: pays the crew tribute at its nest with an unarmed own ship in range (see
/// <see cref="PirateVisitRules"/>): the crew leaves the payer alone for a while.</summary>
[GameCommand("payPirateTribute")]
public sealed record PayPirateTributeCommand(int ShipId, int CrewId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = PirateVisitRules.CheckVisit(sim, playerId, ShipId, CrewId, out _, out _, out _, out _, out _);
        return r.Success ? PirateVisitRules.CheckFunds(sim, playerId, PirateVisitRules.TributePrice(sim, playerId)) : r;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        PirateVisitRules.CheckVisit(sim, playerId, ShipId, CrewId, out var ship, out _, out var crew, out _, out _);
        PirateVisitRules.PayTribute(sim, playerId, ship, crew);
    }
}

/// <summary>DD-069: hires the crew at its nest against another player (see <see cref="PirateVisitRules"/>); the
/// target learns that it was hired against, not by whom.</summary>
[GameCommand("hirePirates")]
public sealed record HirePiratesCommand(int ShipId, int CrewId, int TargetPlayerId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = PirateVisitRules.CheckVisit(sim, playerId, ShipId, CrewId, out _, out _, out _, out _, out _);
        if (!r.Success) return r;
        r = PirateVisitRules.CheckContractTarget(sim, playerId, TargetPlayerId);
        return r.Success ? PirateVisitRules.CheckFunds(sim, playerId, sim.Content.Pirates.Contract.Coins) : r;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        PirateVisitRules.CheckVisit(sim, playerId, ShipId, CrewId, out var ship, out _, out var crew, out _, out _);
        PirateVisitRules.Hire(sim, playerId, ship, crew, TargetPlayerId);
    }
}

/// <summary>DD-069: buys fence goods from the crew's nest stock with an unarmed own ship in range (see
/// <see cref="PirateVisitRules"/>). All or nothing: the stock above the crew's reserve, the cargo space and the
/// treasury (no debt) must cover the full amount.</summary>
[GameCommand("buyPirateGoods")]
public sealed record BuyPirateGoodsCommand(int ShipId, int CrewId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = PirateVisitRules.CheckVisit(sim, playerId, ShipId, CrewId, out var ship, out var def, out var crew, out var nest, out var kontor);
        return r.Success ? PirateVisitRules.CheckBuy(sim, playerId, ship, def, crew, nest, kontor, Resource, Amount) : r;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        PirateVisitRules.CheckVisit(sim, playerId, ShipId, CrewId, out var ship, out var def, out var crew, out var nest, out _);
        PirateVisitRules.Buy(sim, playerId, ship, def, crew, nest, Resource, Amount);
    }
}
