using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-062: requests the market cart of an own completed Marketplace or Trading Post (one per building) for
/// balance.marketCart.cost. The cart appears on the first passable tile next to the building, road tiles first.</summary>
[GameCommand("requestMarketCart")]
public sealed record RequestMarketCartCommand(int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (sim.Content.FindBuilding(b.DefId) is not { IsWarehouse: true } def)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "only a Marketplace or Trading Post has a market cart");
        if (!MarketCartRules.IsActiveWarehouse(sim, b, out _)) return CommandResult.Fail(CommandRejectReason.InvalidState, "building is not completed");
        if (!sim.State.Settlements.TryGetValue(b.SettlementId, out var s)) return CommandResult.Fail(CommandRejectReason.InvalidState, "no settlement");
        if (MarketCartRules.CartOf(sim, BuildingId) is not null) return CommandResult.Fail(CommandRejectReason.LimitReached, "this building already has a market cart");
        if (MarketCartRules.SpawnTile(sim, b, def) is null) return CommandResult.Fail(CommandRejectReason.InvalidPlacement, "no free tile next to the building");
        var cost = MarketCartRules.Def(sim).Cost;
        if (cost.Coins > sim.State.Players[playerId].Treasury) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        foreach (var g in cost.Goods)
            if (ConstructionRules.Available(s, g.Resource) < g.Amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var b = sim.State.Buildings[BuildingId];
        var def = sim.Content.GetBuilding(b.DefId);
        ConstructionRules.PayCost(sim, playerId, sim.State.Settlements[b.SettlementId], MarketCartRules.Def(sim).Cost);
        MarketCartRules.Create(sim, b, MarketCartRules.SpawnTile(sim, b, def)!.Value);
    }
}

/// <summary>DD-062/DD-074: drives an own market cart to the centre of a tile of its island. A blocked target (a
/// building) snaps to the nearest reachable tile within <see cref="MarketCartRules.MoveTargetSnapRadius"/>. Rejected
/// for water, other islands and unreachable targets. DD-083: suspends the cart's route until it is resumed.</summary>
[GameCommand("moveMarketCart")]
public sealed record MoveMarketCartCommand(int CartId, int X, int Y) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Plan(sim, playerId, out _, out _);

    private CommandResult Plan(GameSimulation sim, int playerId, out MarketCartState cart, out List<LandPoint> path)
    {
        path = null!;
        var r = MarketCartRules.ValidateOwnCart(sim, playerId, CartId, out cart);
        if (!r.Success) return r;
        var p = new TilePos(X, Y);
        if (!sim.Map.InBounds(p) || sim.Map.GetIslandIndex(p) != MarketCartRules.IslandIndex(sim, cart))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "market carts stay on the land of their island");
        if (MarketCartRules.PlanMove(sim, cart, p) is not { } planned) return CommandResult.Fail(CommandRejectReason.Unreachable, $"no way to {p}");
        path = planned;
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Plan(sim, playerId, out var cart, out var path);
        MarketCartRouteRules.SuspendByManualOrder(cart);
        MarketCartRules.StartMove(sim, cart, path);
    }
}

/// <summary>DD-062: stops an own market cart (it brakes over a short distance). DD-083: like a manual move, this
/// suspends its route until the route is resumed.</summary>
[GameCommand("stopMarketCart")]
public sealed record StopMarketCartCommand(int CartId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => MarketCartRules.ValidateOwnCart(sim, playerId, CartId, out _);

    public void Execute(GameSimulation sim, int playerId)
    {
        var cart = sim.State.MarketCarts[CartId];
        MarketCartRouteRules.SuspendByManualOrder(cart);
        MarketCartRules.Stop(cart);
    }
}

/// <summary>DD-062: sends an own market cart home. It must be within trade range of its home building; its cargo goes
/// into the home settlement's inventory as far as the storage allows, the rest is lost. Nothing is refunded.</summary>
[GameCommand("dismissMarketCart")]
public sealed record DismissMarketCartCommand(int CartId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = MarketCartRules.ValidateOwnCart(sim, playerId, CartId, out var cart);
        if (!r.Success) return r;
        if (!sim.State.Buildings.TryGetValue(cart.HomeBuildingId, out var home) || sim.Content.FindBuilding(home.DefId) is not { } def)
            return CommandResult.Fail(CommandRejectReason.InvalidState, "home building is gone");
        if (!MarketCartRules.InRange(sim, cart, home, def)) return CommandResult.Fail(CommandRejectReason.OutOfRange, "drive the cart back to its building first");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var cart = sim.State.MarketCarts[CartId];
        if (sim.State.Settlements.TryGetValue(sim.State.Buildings[cart.HomeBuildingId].SettlementId, out var s))
            foreach (var slot in cart.Cargo)
                if (slot.Resource is not null && slot.Amount > 0) ConstructionRules.AddToInventory(s, slot.Resource, slot.Amount);
        MarketCartRouteRules.Unassign(sim, cart);
        sim.State.MarketCarts.Remove(CartId);
    }
}

internal static class MarketCartValidation
{
    /// <summary>Own cart, a good, amount &gt; 0 and a warehouse within trade range (own or foreign).</summary>
    public static CommandResult AtSettlement(GameSimulation sim, int playerId, int cartId, string resource, int amount, bool own,
        out MarketCartState cart, out SettlementState settlement)
    {
        settlement = null!;
        var r = MarketCartRules.ValidateOwnCart(sim, playerId, cartId, out cart);
        if (!r.Success) return r;
        if (!MaritimeRules.IsGood(sim, resource)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"resource {resource}");
        if (amount <= 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount must be > 0");
        if (MarketCartRules.NearbySettlement(sim, cart, own) is not { } s)
            return CommandResult.Fail(CommandRejectReason.NotDocked, own
                ? "market cart is not next to your Marketplace or Trading Post"
                : "market cart is not next to another player's Marketplace or Trading Post");
        settlement = s;
        return CommandResult.Ok;
    }
}

/// <summary>DD-062: loads goods from the inventory of the own settlement the cart stands next to. All or nothing.</summary>
[GameCommand("marketCartLoad")]
public sealed record MarketCartLoadCommand(int CartId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = MarketCartValidation.AtSettlement(sim, playerId, CartId, Resource, Amount, own: true, out var cart, out var s);
        if (!r.Success) return r;
        if (ConstructionRules.Available(s, Resource) < Amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, Resource);
        if (MarketCartRules.FreeCargoSpace(sim, cart, Resource) < Amount) return CommandResult.Fail(CommandRejectReason.CargoFull);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        MarketCartValidation.AtSettlement(sim, playerId, CartId, Resource, Amount, own: true, out var cart, out var s);
        ConstructionRules.RemoveFromInventory(s, Resource, Amount);
        MarketCartRules.AddCargo(sim, cart, Resource, Amount);
    }
}

/// <summary>DD-062: unloads goods into the inventory of the own settlement the cart stands next to. All or nothing.</summary>
[GameCommand("marketCartUnload")]
public sealed record MarketCartUnloadCommand(int CartId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = MarketCartValidation.AtSettlement(sim, playerId, CartId, Resource, Amount, own: true, out var cart, out var s);
        if (!r.Success) return r;
        if (cart.CargoAmount(Resource) < Amount) return CommandResult.Fail(CommandRejectReason.CargoEmpty, Resource);
        if (ConstructionRules.FreeCapacity(s, Resource) < Amount) return CommandResult.Fail(CommandRejectReason.StorageFull, Resource);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        MarketCartValidation.AtSettlement(sim, playerId, CartId, Resource, Amount, own: true, out var cart, out var s);
        MarketCartRules.RemoveCargo(cart, Resource, Amount);
        ConstructionRules.AddToInventory(s, Resource, Amount);
    }
}

/// <summary>DD-062: buys from the Sell offer of the foreign settlement the cart stands next to (DD-061 rules, all or
/// nothing).</summary>
[GameCommand("marketCartBuy")]
public sealed record MarketCartBuyCommand(int CartId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out MarketCartState cart, out SettlementState s, out TradeOfferState offer)
    {
        offer = null!;
        var r = MarketCartValidation.AtSettlement(sim, playerId, CartId, Resource, Amount, own: false, out cart, out s);
        if (!r.Success) return r;
        return TradeOfferRules.CheckOffer(sim, playerId, s, Resource, Amount, TradeOfferMode.Sell,
            MarketCartRules.FreeCargoSpace(sim, cart, Resource), cart.CargoAmount(Resource), out offer);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var cart, out var s, out var offer);
        MarketCartRules.AddCargo(sim, cart, Resource, Amount);
        TradeOfferRules.Settle(sim, playerId, cart.Id, s, offer, Amount);
    }
}

/// <summary>DD-062: sells to the Buy offer of the foreign settlement the cart stands next to (DD-061 rules, all or
/// nothing).</summary>
[GameCommand("marketCartSell")]
public sealed record MarketCartSellCommand(int CartId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out MarketCartState cart, out SettlementState s, out TradeOfferState offer)
    {
        offer = null!;
        var r = MarketCartValidation.AtSettlement(sim, playerId, CartId, Resource, Amount, own: false, out cart, out s);
        if (!r.Success) return r;
        return TradeOfferRules.CheckOffer(sim, playerId, s, Resource, Amount, TradeOfferMode.Buy,
            MarketCartRules.FreeCargoSpace(sim, cart, Resource), cart.CargoAmount(Resource), out offer);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var cart, out var s, out var offer);
        MarketCartRules.RemoveCargo(cart, Resource, Amount);
        TradeOfferRules.Settle(sim, playerId, cart.Id, s, offer, Amount);
    }
}
