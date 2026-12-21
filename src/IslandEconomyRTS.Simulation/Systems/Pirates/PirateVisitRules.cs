using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 player visits at a nest (docs/design/PirateSystem.md, "Am Nest").
/// <list type="bullet">
/// <item>Visit: an own ship without mounted cannons within its docking range + <see cref="MaritimeRules.DockArrivalRadius"/>
/// of the nest Kontor footprint of an active crew. Players never dock at a nest (no unloading, no trade offers).</item>
/// <item>Parley: the crew does not fire at an unarmed player ship within visit.parleyRadius of its nest Kontor or
/// sailing to a point that close (<see cref="IsParleying"/>), so visitors can reach the nest.</item>
/// <item>Tribute: tribute.baseCoins + coinsPerResident × the payer's residents; the crew leaves the payer's ships and
/// islands alone for tribute.durationSeconds (paying again extends from the current expiry). Attacking the crew
/// voids it (<see cref="VoidTribute"/>).</item>
/// <item>Contract: contract.coins; for contract.durationSeconds the crew prefers the target player's ships and Kontore
/// (home island included). Not against oneself, a fixed team mate or an ally; a new contract of the same hirer with
/// the crew replaces the old one. The target is told anonymously. A tribute of the target still protects it.</item>
/// <item>Fence goods: the nest stock above the crew's reserve (<see cref="PirateFenceRules.Reserve"/>), goods with a
/// trader reference price only, at fence.nestSalePriceFactor × what players pay the trader
/// (<see cref="TradeOfferRules.ReferenceGood"/>), rounded, at least 1.</item>
/// </list>
/// Coins only move between the player treasury (TradeExpense) and the crew treasury.</summary>
public static class PirateVisitRules
{
    /// <summary>Checks the ship visit: own ship, no mounted cannons, in range of the nest Kontor of the active crew.</summary>
    public static CommandResult CheckVisit(GameSimulation sim, int playerId, int shipId, int crewId,
        out ShipState ship, out ShipDefinition def, out PirateCrewState crew, out SettlementState nest, out BuildingState kontor)
    {
        crew = null!;
        nest = null!;
        kontor = null!;
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, shipId, out ship, out def);
        if (!r.Success) return r;
        if (!sim.State.Players.ContainsKey(playerId)) return CommandResult.Fail(CommandRejectReason.UnknownPlayer);
        if (sim.State.FindPirateCrew(crewId) is not { Status: PirateCrewStatus.Active } c || !sim.State.Match.PiratesEnabled)
            return CommandResult.Fail(CommandRejectReason.NotFound, $"crew {crewId}");
        if (PirateNestRules.NestSettlement(sim.State, c) is not { } n || !sim.State.Buildings.TryGetValue(c.NestBuildingId, out var k)
            || sim.Content.FindBuilding(k.DefId) is not { } kDef)
            return CommandResult.Fail(CommandRejectReason.NotFound, "crew has no nest");
        if (ship.Health <= 0) return CommandResult.Fail(CommandRejectReason.InvalidState, "ship is sunk");
        if (ship.MountedCannons > 0) return CommandResult.Fail(CommandRejectReason.InvalidState, "unmount the cannons first");
        if (FleetRules.DistanceToFootprint(ship, k, kDef) > def.DockingRange + MaritimeRules.DockArrivalRadius)
            return CommandResult.Fail(CommandRejectReason.OutOfRange, "sail to the nest first");
        crew = c;
        nest = n;
        kontor = k;
        return CommandResult.Ok;
    }

    /// <summary>True if the crew holds its fire at the ship (see the class summary).</summary>
    public static bool IsParleying(GameSimulation sim, int crewId, ShipState ship)
    {
        if (ship.MountedCannons > 0 || !sim.State.Players.ContainsKey(ship.OwnerId)) return false;
        if (sim.State.FindPirateCrew(crewId) is not { NestBuildingId: > 0 } crew || !sim.State.Buildings.TryGetValue(crew.NestBuildingId, out var kontor)
            || sim.Content.FindBuilding(kontor.DefId) is not { } def)
            return false;
        var radius = sim.Content.Pirates.Visit.ParleyRadius;
        if (FleetRules.DistanceToFootprint(ship, kontor, def) <= radius) return true;
        return ship.Orders.Count > 0 && ship.Orders[0].Kind == ShipOrderKind.Move
            && DistanceToFootprint(ship.Orders[0].TargetX, ship.Orders[0].TargetY, kontor, def) <= radius;
    }

    private static double DistanceToFootprint(double x, double y, BuildingState b, BuildingDefinition def)
    {
        var (w, h) = World.Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var dx = Math.Max(Math.Max(b.Origin.X - x, 0), x - (b.Origin.X + w));
        var dy = Math.Max(Math.Max(b.Origin.Y - y, 0), y - (b.Origin.Y + h));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    // ---------------------------------------------------------------- tribute

    public static int TributePrice(GameSimulation sim, int playerId)
    {
        var t = sim.Content.Pirates.Tribute;
        return t.BaseCoins + t.CoinsPerResident * PopulationRules.PlayerResidents(sim, playerId);
    }

    public static void PayTribute(GameSimulation sim, int playerId, ShipState ship, PirateCrewState crew)
    {
        var state = sim.State;
        var price = TributePrice(sim, playerId);
        Pay(sim, playerId, crew, price);
        var duration = SimTime.SecondsToTicks(sim.Content.Pirates.Tribute.DurationSeconds);
        var existing = crew.Tributes.Find(t => t.PlayerId == playerId);
        if (existing is null) crew.Tributes.Add(existing = new PirateContractState { PlayerId = playerId });
        existing.ExpiresTick = Math.Max(existing.ExpiresTick, state.Tick) + duration;
        DiplomacyRules.ClearCombatTargets(sim, playerId, crew.Id);
        sim.Emit(new SimEvent(state.Tick, SimEventType.PirateTributePaid, playerId) { EntityId = ship.Id, Value = crew.Id, Message = "tribute" });
    }

    /// <summary>The player attacked the crew: its tribute (if any) ends at once.</summary>
    public static void VoidTribute(GameSimulation sim, int playerId, int crewId)
    {
        if (!sim.State.Players.ContainsKey(playerId) || sim.State.FindPirateCrew(crewId) is not { } crew) return;
        if (crew.Tributes.RemoveAll(t => t.PlayerId == playerId) == 0) return;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateTributeVoided, playerId) { Value = crewId });
    }

    /// <summary>True if the player may target the crew's ship or building although it is protected by the player's own
    /// tribute (the attack voids the tribute).</summary>
    public static bool IsTributeTarget(GameSimulation sim, int playerId, int ownerId) =>
        SimConstants.IsPirate(ownerId) && sim.State.FindPirateCrew(ownerId) is { } crew && crew.HasTributeFrom(playerId, sim.State.Tick);

    // ---------------------------------------------------------------- contract

    public static CommandResult CheckContractTarget(GameSimulation sim, int playerId, int targetPlayerId)
    {
        if (sim.State.Match.PeacefulMode) return CommandResult.Fail(CommandRejectReason.NotAuthorized, "peaceful mode");
        if (targetPlayerId == playerId) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not against yourself");
        if (!sim.State.Players.TryGetValue(targetPlayerId, out var target) || target.IsDefeated)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, $"player {targetPlayerId}");
        if (DiplomacyRules.GetStatus(sim, playerId, targetPlayerId) == DiplomaticStatus.Alliance)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not against your team or allies");
        return CommandResult.Ok;
    }

    public static void Hire(GameSimulation sim, int playerId, ShipState ship, PirateCrewState crew, int targetPlayerId)
    {
        var state = sim.State;
        var contract = sim.Content.Pirates.Contract;
        Pay(sim, playerId, crew, contract.Coins);
        crew.Contracts.RemoveAll(c => c.PlayerId == playerId);
        crew.Contracts.Add(new PirateContractState
        {
            PlayerId = playerId,
            TargetPlayerId = targetPlayerId,
            ExpiresTick = state.Tick + SimTime.SecondsToTicks(contract.DurationSeconds),
        });
        sim.Emit(new SimEvent(state.Tick, SimEventType.PirateTributePaid, playerId) { EntityId = ship.Id, Value = crew.Id, Message = "contract" });
        sim.Emit(new SimEvent(state.Tick, SimEventType.PiratesHiredAgainstYou, targetPlayerId) { Value = crew.Id });
    }

    // ---------------------------------------------------------------- fence goods

    /// <summary>Price per unit of a fence good, or 0 if the nest does not sell it.</summary>
    public static int FencePrice(ContentDatabase content, string resource) =>
        TradeOfferRules.ReferenceGood(content, resource) is { BuyPrice: > 0 } g
            ? Math.Max(1, (int)Math.Round(g.BuyPrice * content.Pirates.Fence.NestSalePriceFactor, MidpointRounding.AwayFromZero))
            : 0;

    /// <summary>Units of the good the nest sells now: its stock above the crew's reserve.</summary>
    public static int FenceSupply(GameSimulation sim, PirateCrewState crew, SettlementState nest, BuildingState kontor, string resource)
    {
        if (FencePrice(sim.Content, resource) <= 0) return 0;
        var reserve = PirateFenceRules.Reserve(sim, crew, nest, kontor);
        return Math.Max(0, ConstructionRules.Available(nest, resource) - reserve.GetValueOrDefault(resource));
    }

    public static CommandResult CheckBuy(GameSimulation sim, int playerId, ShipState ship, ShipDefinition def, PirateCrewState crew,
        SettlementState nest, BuildingState kontor, string resource, int amount)
    {
        if (!MaritimeRules.IsGood(sim, resource)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"resource {resource}");
        if (amount <= 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount must be > 0");
        var price = FencePrice(sim.Content, resource);
        if (price <= 0) return CommandResult.Fail(CommandRejectReason.NotAuthorized, $"the nest does not sell {resource}");
        if (FenceSupply(sim, crew, nest, kontor, resource) < amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, resource);
        if (MaritimeRules.FreeCargoSpace(ship, def, resource) < amount) return CommandResult.Fail(CommandRejectReason.CargoFull);
        if ((long)amount * price > sim.State.Players[playerId].Treasury) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        return CommandResult.Ok;
    }

    public static void Buy(GameSimulation sim, int playerId, ShipState ship, ShipDefinition def, PirateCrewState crew, SettlementState nest, string resource, int amount)
    {
        var cost = amount * FencePrice(sim.Content, resource);
        ConstructionRules.RemoveFromInventory(nest, resource, amount);
        MaritimeRules.AddCargo(ship, def, resource, amount);
        Pay(sim, playerId, crew, cost);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.TradeExecuted, playerId) { EntityId = ship.Id, Message = resource, Value = -amount });
    }

    /// <summary>Coins from the player (TradeExpense, validated: no debt) into the crew treasury.</summary>
    private static void Pay(GameSimulation sim, int playerId, PirateCrewState crew, int coins)
    {
        if (coins <= 0) return;
        FinanceRules.Book(sim, playerId, FinanceCategory.TradeExpense, coins);
        crew.Treasury += coins;
    }

    public static CommandResult CheckFunds(GameSimulation sim, int playerId, int coins) =>
        coins > sim.State.Players[playerId].Treasury ? CommandResult.Fail(CommandRejectReason.InsufficientFunds) : CommandResult.Ok;
}
