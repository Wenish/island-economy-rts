using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI;

/// <summary>The UI layer's command helpers: every panel button (and the smoke test) goes through here. Each helper
/// builds an <see cref="IGameCommand"/>, dry-runs it for immediate feedback (toast + reject sound on failure) and
/// submits it. Amount helpers only read sim state. Nothing here mutates the simulation.</summary>
public sealed class UiActions
{
    /// <summary>Transfer amount meaning "as much as possible".</summary>
    public const int All = -1;

    private readonly SimDriver _driver;

    public UiActions(SimDriver driver) => _driver = driver;

    /// <summary>Rejection text for immediate feedback (Hud shows a toast).</summary>
    public event Action<string>? Rejected;

    public CommandResult LastResult { get; private set; } = CommandResult.Ok;

    private GameSimulation Sim => _driver.Sim;
    private int Player => _driver.LocalPlayerId;

    /// <summary>Validates and submits; plays <paramref name="sfx"/> on success, the reject sound otherwise.</summary>
    public bool Try(IGameCommand command, Sfx sfx = Sfx.Click)
    {
        var result = _driver.Validate(command);
        LastResult = result;
        if (!result.Success)
        {
            Rejected?.Invoke(GameText.Rejection(result.Reason, result.Detail));
            SoundFx.Play(Sfx.Reject);
            return false;
        }
        _driver.Submit(command);
        SoundFx.Play(sfx);
        return true;
    }

    // ---------------------------------------------------------------- ships

    public bool MoveShips(IReadOnlyList<int> shipIds, Vector3 target, bool queue)
    {
        if (shipIds.Count == 0) return false;
        var ids = shipIds.ToArray();
        IGameCommand cmd = queue ? new QueueShipCommand(ids, target.X, target.Z) : new MoveShipCommand(ids, target.X, target.Z);
        return Try(cmd, Sfx.Order);
    }

    /// <summary>Sail to and dock at a harbour (own settlement id or trader id).</summary>
    public bool DockShips(IReadOnlyList<int> shipIds, int harbourId, bool queue)
    {
        if (shipIds.Count == 0 || !MaritimeRules.TryGetHarbour(Sim, harbourId, out var h)) return false;
        var ids = shipIds.ToArray();
        IGameCommand cmd = queue
            ? new QueueShipCommand(ids, h.DockX, h.DockY, harbourId)
            : new MoveShipCommand(ids, h.DockX, h.DockY, harbourId);
        return Try(cmd, Sfx.Order);
    }

    public bool StopShips(IReadOnlyList<int> shipIds) => shipIds.Count > 0 && Try(new StopShipCommand(shipIds.ToArray()), Sfx.Order);

    public bool MountCannons(int shipId, int delta) => Try(new MountCannonsCommand(shipId, delta), Sfx.Order);

    public bool AttackShip(IReadOnlyList<int> shipIds, int targetShipId) =>
        shipIds.Count > 0 && Try(new AttackShipCommand(shipIds.ToArray(), targetShipId), Sfx.Order);

    /// <summary>DD-155: sail there, warships fight hostile ships on the way.</summary>
    public bool AttackMoveShips(IReadOnlyList<int> shipIds, Vector3 target, bool queue) =>
        shipIds.Count > 0 && Try(new AttackMoveShipsCommand(shipIds.ToArray(), target.X, target.Z, queue), Sfx.Order);

    /// <summary>DD-155: what the ships do about enemies on their own.</summary>
    public bool SetShipStance(IReadOnlyList<int> shipIds, UnitStance stance) =>
        shipIds.Count > 0 && Try(new SetShipStanceCommand(shipIds.ToArray(), stance), Sfx.Order);

    public bool PatrolShips(IReadOnlyList<int> shipIds, Vector3 target) =>
        shipIds.Count > 0 && Try(new PatrolShipCommand(shipIds.ToArray(), target.X, target.Z), Sfx.Order);

    // ---------------------------------------------------------------- DD-071 land units

    /// <summary>Move (or with <paramref name="queue"/> append a move). A non-zero <paramref name="facing"/> and
    /// <paramref name="width"/> come from a right-drag: formation front direction and slots per row.</summary>
    public bool MoveUnits(IReadOnlyList<int> unitIds, Vector3 target, bool queue, Vector2 facing = default, int width = 0, bool formation = true)
    {
        if (unitIds.Count == 0) return false;
        var ids = unitIds.ToArray();
        IGameCommand cmd = queue
            ? new QueueUnitsCommand(ids, target.X, target.Z, formation, facing.X, facing.Y, width)
            : new MoveUnitsCommand(ids, target.X, target.Z, formation, facing.X, facing.Y, width);
        return Try(cmd, Sfx.Order);
    }

    public bool AttackMoveUnits(IReadOnlyList<int> unitIds, Vector3 target, bool queue, Vector2 facing = default, int width = 0) =>
        unitIds.Count > 0 && Try(new AttackMoveUnitsCommand(unitIds.ToArray(), target.X, target.Z, queue, true, facing.X, facing.Y, width), Sfx.Order);

    public bool PatrolUnits(IReadOnlyList<int> unitIds, Vector3 target) =>
        unitIds.Count > 0 && Try(new PatrolUnitsCommand(unitIds.ToArray(), target.X, target.Z), Sfx.Order);

    public bool StopUnits(IReadOnlyList<int> unitIds) => unitIds.Count > 0 && Try(new StopUnitsCommand(unitIds.ToArray()), Sfx.Order);
    public bool HoldUnits(IReadOnlyList<int> unitIds) => unitIds.Count > 0 && Try(new HoldUnitsCommand(unitIds.ToArray()), Sfx.Order);

    /// <summary>DD-154: what the units do about enemies on their own.</summary>
    public bool SetStance(IReadOnlyList<int> unitIds, UnitStance stance) =>
        unitIds.Count > 0 && Try(new SetUnitStanceCommand(unitIds.ToArray(), stance), Sfx.Order);

    public bool SetFormation(IReadOnlyList<int> unitIds, UnitFormation formation) =>
        unitIds.Count > 0 && Try(new SetFormationCommand(unitIds.ToArray(), formation));

    /// <summary><paramref name="confirmed"/>: DD-083, required for every attack on natives.</summary>
    public bool AttackUnit(IReadOnlyList<int> unitIds, int targetUnitId, bool confirmed = false) =>
        unitIds.Count > 0 && Try(new AttackUnitCommand(unitIds.ToArray(), targetUnitId, confirmed), Sfx.Order);

    public bool AttackBuildingWithUnits(IReadOnlyList<int> unitIds, int buildingId, bool confirmed = false) =>
        unitIds.Count > 0 && Try(new AttackBuildingUnitsCommand(unitIds.ToArray(), buildingId, confirmed), Sfx.Order);

    public bool AttackShipWithUnits(IReadOnlyList<int> unitIds, int shipId) =>
        unitIds.Count > 0 && Try(new AttackShipUnitsCommand(unitIds.ToArray(), shipId), Sfx.Order);

    /// <summary>DD-072: units walk to the ship's embark point; the ship sails there by itself.</summary>
    public bool EmbarkUnits(IReadOnlyList<int> unitIds, int shipId) =>
        unitIds.Count > 0 && Try(new EmbarkUnitsCommand(unitIds.ToArray(), shipId), Sfx.Order);

    /// <summary>DD-072: the ship sails to the landing point nearest the target and unloads (all units when null).</summary>
    public bool DisembarkUnits(int shipId, Vector3 target, IReadOnlyList<int>? unitIds = null) =>
        Try(new DisembarkUnitsCommand(shipId, target.X, target.Z, unitIds?.ToArray()), Sfx.Order);

    public bool HealUnits(IReadOnlyList<int> unitIds, int buildingId) =>
        unitIds.Count > 0 && Try(new HealUnitsCommand(unitIds.ToArray(), buildingId), Sfx.Order);

    public bool DismissUnits(IReadOnlyList<int> unitIds) => unitIds.Count > 0 && Try(new DismissUnitsCommand(unitIds.ToArray()));
    public bool TrainUnits(int buildingId, string unitDefId, int count) => Try(new TrainUnitsCommand(buildingId, unitDefId, count), Sfx.Coin);
    public bool CancelTraining(int buildingId, int queueIndex) => Try(new CancelTrainingCommand(buildingId, queueIndex));
    public bool SetGateOpen(int buildingId, bool open) => Try(new SetGateOpenCommand(buildingId, open));

    // ---------------------------------------------------------------- DD-069 building combat and pirates

    public bool AttackBuilding(IReadOnlyList<int> shipIds, int buildingId, bool confirmed = false) =>
        shipIds.Count > 0 && Try(new AttackBuildingCommand(shipIds.ToArray(), buildingId, confirmed), Sfx.Order);
    public bool RepairBuilding(int buildingId) => Try(new RepairBuildingCommand(buildingId), Sfx.Coin);
    public bool SurrenderShip(int shipId) => Try(new SurrenderShipCommand(shipId), Sfx.Order);
    public bool SetAutoSurrender(IReadOnlyList<int> shipIds, bool enabled) =>
        shipIds.Count > 0 && Try(new SetShipAutoSurrenderCommand(shipIds.ToArray(), enabled));
    public bool PayPirateTribute(int shipId, int crewId) => Try(new PayPirateTributeCommand(shipId, crewId), Sfx.Coin);
    public bool HirePirates(int shipId, int crewId, int targetPlayerId) => Try(new HirePiratesCommand(shipId, crewId, targetPlayerId), Sfx.Coin);
    public bool BuyPirateGoods(int shipId, int crewId, string resource, int amount) =>
        Try(new BuyPirateGoodsCommand(shipId, crewId, resource, amount), Sfx.Coin);

    // ---------------------------------------------------------------- DD-083 natives

    public bool DeliverToNatives(TradeVehicle vehicle, int vehicleId, int tribeId, string resource, int amount) =>
        Try(new DeliverToNativesCommand(vehicle, vehicleId, tribeId, resource, amount), Sfx.Coin);
    public bool PickUpFromNatives(TradeVehicle vehicle, int vehicleId, int tribeId, int amount) =>
        Try(new PickUpFromNativesCommand(vehicle, vehicleId, tribeId, amount), Sfx.Coin);
    public bool RequestNativeRelocation(TradeVehicle vehicle, int vehicleId, int tribeId) =>
        Try(new RequestNativeRelocationCommand(vehicle, vehicleId, tribeId), Sfx.Coin);

    // ---------------------------------------------------------------- cargo (own Trading Post)

    /// <summary>Settlement the ship is docked at if it is the local player's (cargo transfer allowed).</summary>
    public SettlementState? DockedSettlement(int shipId) =>
        Sim.State.Ships.TryGetValue(shipId, out var ship) ? MaritimeRules.DockedOwnSettlement(Sim, ship, Player) : null;

    /// <summary>Clamped transfer amount (0 = nothing possible). <paramref name="requested"/> = <see cref="All"/> for max.</summary>
    public int TransferAmount(int shipId, string resource, bool toShip, int requested)
    {
        if (!Sim.State.Ships.TryGetValue(shipId, out var ship) || Sim.Content.FindShip(ship.DefId) is not { } def) return 0;
        var settlement = MaritimeRules.DockedOwnSettlement(Sim, ship, Player);
        if (settlement is null) return 0;
        var max = toShip
            ? Math.Min(ConstructionRules.Available(settlement, resource), MaritimeRules.FreeCargoSpace(ship, def, resource))
            : Math.Min(ship.CargoAmount(resource), ConstructionRules.FreeCapacity(settlement, resource));
        max = Math.Max(0, max);
        return requested == All ? max : Math.Min(max, requested);
    }

    /// <summary>Island → ship (<paramref name="toShip"/>) or ship → island; clamps to what fits.</summary>
    public bool Transfer(int shipId, string resource, bool toShip, int requested)
    {
        var amount = TransferAmount(shipId, resource, toShip, requested);
        if (amount <= 0)
        {
            // Let the sim explain why (not docked, empty, full).
            var probe = Math.Max(1, requested);
            return Try(toShip ? new LoadCargoCommand(shipId, resource, probe) : new UnloadCargoCommand(shipId, resource, probe));
        }
        return Try(toShip ? new LoadCargoCommand(shipId, resource, amount) : new UnloadCargoCommand(shipId, resource, amount));
    }

    // ---------------------------------------------------------------- trader

    public TraderState? DockedTrader(int shipId) =>
        Sim.State.Ships.TryGetValue(shipId, out var ship) && ship.OwnerId == Player && ship.DockedAtId != 0
            && Sim.State.Traders.TryGetValue(ship.DockedAtId, out var t) ? t : null;

    public int TradeAmount(int shipId, string resource, bool buy, int requested)
    {
        if (!Sim.State.Ships.TryGetValue(shipId, out var ship) || Sim.Content.FindShip(ship.DefId) is not { } def) return 0;
        var trader = DockedTrader(shipId);
        if (trader is null || MaritimeRules.TraderGood(Sim, trader, resource) is not { } good) return 0;
        int max;
        if (buy)
        {
            var treasury = Sim.State.Players.TryGetValue(Player, out var p) ? p.Treasury : 0;
            var affordable = good.BuyPrice <= 0 ? int.MaxValue : Math.Max(0, treasury) / good.BuyPrice;
            max = Math.Min(Math.Min(trader.Stock.GetOrDefault(resource), MaritimeRules.FreeCargoSpace(ship, def, resource)), affordable);
        }
        else
        {
            if (!good.PlayerCanSell) return 0;
            max = Math.Min(ship.CargoAmount(resource), good.MaxStock - trader.Stock.GetOrDefault(resource));
        }
        max = Math.Max(0, max);
        return requested == All ? max : Math.Min(max, requested);
    }

    public bool Trade(int shipId, string resource, bool buy, int requested)
    {
        var amount = Math.Max(1, TradeAmount(shipId, resource, buy, requested));
        IGameCommand cmd = buy ? new BuyGoodsCommand(shipId, resource, amount) : new SellGoodsCommand(shipId, resource, amount);
        return Try(cmd, Sfx.Coin);
    }

    // ---------------------------------------------------------------- settlement trade menus (DD-061)

    /// <summary>Foreign settlement the local player's ship is docked at (trading by its offers allowed).</summary>
    public SettlementState? DockedForeignSettlement(int shipId) =>
        Sim.State.Ships.TryGetValue(shipId, out var ship) && ship.OwnerId == Player ? TradeOfferRules.DockedForeignSettlement(Sim, ship) : null;

    /// <summary>Clamped amount for trading with the docked foreign settlement's offer (0 = nothing possible).</summary>
    public int OfferTradeAmount(int shipId, string resource, int requested)
    {
        if (!Sim.State.Ships.TryGetValue(shipId, out var ship) || Sim.Content.FindShip(ship.DefId) is not { } def) return 0;
        if (DockedForeignSettlement(shipId) is not { } s || TradeOfferRules.Find(s, resource) is not { } offer) return 0;
        var max = TradeOfferRules.MaxAmount(Sim, ship, def, s, offer);
        return requested == All ? max : Math.Min(max, requested);
    }

    /// <summary>Buys from (settlement Sell offer) or sells to (Buy offer) the docked foreign settlement.</summary>
    public bool OfferTrade(int shipId, string resource, int requested)
    {
        var s = DockedForeignSettlement(shipId);
        var offer = s is null ? null : TradeOfferRules.Find(s, resource);
        var amount = Math.Max(1, OfferTradeAmount(shipId, resource, requested));
        IGameCommand cmd = offer?.Mode == TradeOfferMode.Buy
            ? new SellToSettlementCommand(shipId, resource, amount)
            : new BuyFromSettlementCommand(shipId, resource, amount);
        return Try(cmd, Sfx.Coin);
    }

    public bool SetTradeOffer(int settlementId, string resource, TradeOfferMode mode, int limitStock, int price) =>
        Try(new SetTradeOfferCommand(settlementId, resource, mode, limitStock, price));
    public bool ClearTradeOffer(int settlementId, string resource) => Try(new ClearTradeOfferCommand(settlementId, resource));

    // ---------------------------------------------------------------- market carts (DD-062)

    public bool RequestMarketCart(int buildingId) => Try(new RequestMarketCartCommand(buildingId), Sfx.Coin);
    public bool MoveMarketCart(int cartId, TilePos tile) => Try(new MoveMarketCartCommand(cartId, tile.X, tile.Y), Sfx.Order);
    public bool StopMarketCart(int cartId) => Try(new StopMarketCartCommand(cartId), Sfx.Order);
    public bool DismissMarketCart(int cartId) => Try(new DismissMarketCartCommand(cartId));

    /// <summary>Clamped amount for loading (<paramref name="toCart"/>) or unloading at the own settlement next to the
    /// cart (0 = nothing possible).</summary>
    public int MarketCartTransferAmount(int cartId, string resource, bool toCart, int requested)
    {
        if (!Sim.State.MarketCarts.TryGetValue(cartId, out var cart) || MarketCartRules.NearbySettlement(Sim, cart, own: true) is not { } s) return 0;
        var max = toCart
            ? Math.Min(ConstructionRules.Available(s, resource), MarketCartRules.FreeCargoSpace(Sim, cart, resource))
            : Math.Min(cart.CargoAmount(resource), ConstructionRules.FreeCapacity(s, resource));
        max = Math.Max(0, max);
        return requested == All ? max : Math.Min(max, requested);
    }

    public bool MarketCartTransfer(int cartId, string resource, bool toCart, int requested)
    {
        var amount = Math.Max(1, MarketCartTransferAmount(cartId, resource, toCart, requested));
        return Try(toCart ? new MarketCartLoadCommand(cartId, resource, amount) : new MarketCartUnloadCommand(cartId, resource, amount));
    }

    /// <summary>Clamped amount for trading with the offer of the foreign settlement next to the cart.</summary>
    public int MarketCartTradeAmount(int cartId, string resource, int requested)
    {
        if (!Sim.State.MarketCarts.TryGetValue(cartId, out var cart) || MarketCartRules.NearbySettlement(Sim, cart, own: false) is not { } s
            || TradeOfferRules.Find(s, resource) is not { } offer) return 0;
        var max = TradeOfferRules.MaxAmount(Sim, cart.OwnerId, MarketCartRules.FreeCargoSpace(Sim, cart, resource), cart.CargoAmount(resource), s, offer);
        return requested == All ? max : Math.Min(max, requested);
    }

    /// <summary>Buys from (Sell offer) or sells to (Buy offer) the foreign settlement next to the cart.</summary>
    public bool MarketCartTrade(int cartId, string resource, TradeOfferMode mode, int requested)
    {
        var amount = Math.Max(1, MarketCartTradeAmount(cartId, resource, requested));
        IGameCommand cmd = mode == TradeOfferMode.Buy
            ? new MarketCartSellCommand(cartId, resource, amount)
            : new MarketCartBuyCommand(cartId, resource, amount);
        return Try(cmd, Sfx.Coin);
    }

    // ---------------------------------------------------------------- buildings / economy

    public bool SetEnabled(int buildingId, bool enabled) => Try(new SetBuildingEnabledCommand(buildingId, enabled));
    public bool SetPickupBlocked(int buildingId, bool blocked) => Try(new SetPickupBlockedCommand(buildingId, blocked));
    public bool SetAutoPlant(int buildingId, bool enabled) => Try(new SetAutoPlantCommand(buildingId, enabled));
    public bool SetBuildingMaterialLock(int settlementId, bool locked) => Try(new SetBuildingMaterialLockCommand(settlementId, locked));
    public bool Demolish(int buildingId) => Try(new DemolishBuildingCommand(buildingId));
    public bool Upgrade(int buildingId) => Try(new UpgradeResidenceCommand(buildingId), Sfx.Place);
    public bool UpgradeTradingPost(int buildingId) => Try(new UpgradeTradingPostCommand(buildingId), Sfx.Place);
    public bool UpgradeMine(int buildingId) => Try(new UpgradeMineCommand(buildingId), Sfx.Place);
    public bool SetAutoUpgrade(int buildingId, bool enabled) => Try(new SetAutoUpgradeCommand(buildingId, enabled));
    public bool SetTaxRate(string tierId, int percent) => Try(new SetTaxRateCommand(tierId, percent));
    public bool BuildShip(int shipyardId, string shipDefId) => Try(new BuildShipCommand(shipyardId, shipDefId), Sfx.Coin);
    public bool CancelShipBuild(int shipyardId, int orderId) => Try(new CancelShipBuildCommand(shipyardId, orderId));
    public bool RepairShip(int shipId, int shipyardId) => Try(new RepairShipCommand(shipId, shipyardId), Sfx.Coin);

    /// <summary>DD-061: offer an own idle ship for sale (price null = withdraw).</summary>
    public bool SetShipForSale(int shipId, int? price) => Try(new SetShipForSaleCommand(shipId, price));
    public bool BuyShip(int shipId) => Try(new BuyShipCommand(shipId), Sfx.Coin);

    // ---------------------------------------------------------------- names (DD-064)

    public bool RenameSettlement(int settlementId, string name) => Try(new RenameSettlementCommand(settlementId, name));
    public bool RenameShip(int shipId, string name) => Try(new RenameShipCommand(shipId, name));
    public bool RenameMarketCart(int cartId, string name) => Try(new RenameMarketCartCommand(cartId, name));

    // ---------------------------------------------------------------- trade routes

    /// <summary>Creates (draft.RouteId == 0) or updates the route described by the draft.</summary>
    public bool SaveRoute(RouteDraft draft)
    {
        var stops = draft.ToSpecs();
        var name = string.IsNullOrWhiteSpace(draft.Name) ? null : draft.Name.Trim();
        return draft.RouteId == 0
            ? Try(new CreateTradeRouteCommand(name, stops, draft.Vehicle))
            : Try(new UpdateTradeRouteCommand(draft.RouteId, name, stops));
    }

    /// <summary>DD-083: puts a market cart on a market cart route.</summary>
    public bool AssignMarketCart(int routeId, int cartId) => Try(new AssignMarketCartToRouteCommand(routeId, cartId), Sfx.Order);
    public bool UnassignMarketCart(int cartId) => Try(new UnassignMarketCartFromRouteCommand(cartId));

    public bool DeleteRoute(int routeId) => Try(new DeleteTradeRouteCommand(routeId));
    public bool PauseRoute(int routeId, bool pause) => pause ? Try(new PauseTradeRouteCommand(routeId)) : Try(new ResumeTradeRouteCommand(routeId));

    /// <summary>Assigns every given ship; returns the number accepted.</summary>
    public int AssignShips(int routeId, IReadOnlyList<int> shipIds)
    {
        var n = 0;
        foreach (var id in shipIds)
            if (Try(new AssignShipToRouteCommand(routeId, id), Sfx.Order)) n++;
        return n;
    }

    public bool UnassignShip(int shipId) => Try(new UnassignShipFromRouteCommand(shipId));
}
