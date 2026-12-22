using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Panel for the selected ship(s): cargo, activity, docking, route; Stop, Cargo (includes docking), Trade (docked at the trader), Found Settlement, assign/unassign/resume route. Trade also opens at a foreign Trading Post (DD-061). Multi-selection shows a
/// summary and applies Stop / route assignment to all selected own ships.</summary>
public sealed partial class ShipPanel : UiWindow
{
    private RichTextLabel _info = null!;
    private Button _stop = null!, _cargo = null!, _trade = null!, _found = null!, _repair = null!, _assign = null!, _unassign = null!, _resume = null!, _unload = null!;
    private HBoxContainer _cannonRow = null!;
    private Button _mountCannon = null!, _unmountCannon = null!;
    private int _repairYardId;
    private HBoxContainer _saleRow = null!;
    private SpinBox _salePrice = null!;
    private Button _sell = null!, _withdraw = null!, _buy = null!;
    private OptionButton _routes = null!;
    private string _routesKey = "";
    private readonly StringBuilder _sb = new(512);

    public event Action<int>? OpenCargo;
    public event Action<int>? OpenTrade;
    public event Action<int>? FoundSettlement;

    protected override void Build()
    {
        _info = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(300, 0), MouseFilter = MouseFilterEnum.Pass };
        _info.AddThemeFontSizeOverride("normal_font_size", 13);
        _info.AddThemeFontSizeOverride("bold_font_size", 13);
        _info.AddThemeColorOverride("default_color", Palette.UiText);
        Body.AddChild(_info);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        _stop = SmallButton("Stop", () => Actions.StopShips(OwnShips()), "Stop (cancels queued orders; a route ship is suspended)");
        _cargo = SmallButton("Cargo", () => OpenCargo?.Invoke(Selection.ShipId), "Inspect cargo or dock at your Trading Post to transfer goods");
        _cargo.Name = "CargoButton";
        _trade = SmallButton("Trade", () => OpenTrade?.Invoke(Selection.ShipId), "Buy/sell at the trader or a foreign Trading Post (ship must be docked there)");
        _found = SmallButton("Found Settlement", () => FoundSettlement?.Invoke(Selection.ShipId), "Place a Trading Post on a nearby coast");
        row.AddChild(_stop);
        row.AddChild(_cargo);
        row.AddChild(_trade);
        row.AddChild(_found);
        _repair = SmallButton("Repair", () => Actions.RepairShip(Selection.ShipId, _repairYardId), "Repair at the nearby shipyard");
        row.AddChild(_repair);
        _unload = SmallButton("Unload all", UnloadAll, "Unload all units on the nearest shore");
        row.AddChild(_unload);
        Body.AddChild(row);

        var routeRow = new HBoxContainer();
        routeRow.AddThemeConstantOverride("separation", 4);
        _routes = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(120, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _routes.AddThemeFontSizeOverride("font_size", 13);
        _assign = SmallButton("Assign", AssignSelected, "Put the selected ship(s) on this trade route");
        _unassign = SmallButton("Unassign", () => { foreach (var id in OwnShips()) Actions.UnassignShip(id); }, "Remove from the trade route");
        _resume = SmallButton("Resume", Resume, "Continue the route after a manual order");
        routeRow.AddChild(_routes);
        routeRow.AddChild(_assign);
        routeRow.AddChild(_unassign);
        routeRow.AddChild(_resume);
        Body.AddChild(routeRow);

        _saleRow = new HBoxContainer();
        _saleRow.AddThemeConstantOverride("separation", 4);
        _salePrice = new SpinBox { MinValue = 1, MaxValue = SetShipForSaleCommand.MaxPrice, Step = 50, Value = 1000,
            CustomMinimumSize = new Vector2(100, 0), SelectAllOnFocus = true, UpdateOnTextChanged = true, TooltipText = "Asking price in coins" };
        _salePrice.GetLineEdit().AddThemeFontSizeOverride("font_size", 13);
        _sell = SmallButton("Sell ship", () => Actions.SetShipForSale(Selection.ShipId, (int)_salePrice.Value),
            "Offer this ship to the other players (it must be idle: no route or orders)");
        _withdraw = SmallButton("Withdraw", () => Actions.SetShipForSale(Selection.ShipId, null), "Take the ship off the market");
        _buy = SmallButton("Buy", () => Actions.BuyShip(Selection.ShipId), "Buy this ship (cargo included)");
        _saleRow.AddChild(_salePrice);
        _saleRow.AddChild(_sell);
        _saleRow.AddChild(_withdraw);
        _saleRow.AddChild(_buy);
        Body.AddChild(_saleRow);

        _cannonRow = new HBoxContainer();
        _cannonRow.AddThemeConstantOverride("separation", 4);
        _mountCannon = SmallButton("Mount +1 Cannon", () => Actions.MountCannons(Selection.ShipId, 1), "Mount a cannon from ship cargo");
        _unmountCannon = SmallButton("Unmount -1 Cannon", () => Actions.MountCannons(Selection.ShipId, -1), "Unmount a cannon back into ship cargo");
        _cannonRow.AddChild(_mountCannon);
        _cannonRow.AddChild(_unmountCannon);
        Body.AddChild(_cannonRow);

        // DD-069: white flag and "surrender to pirates".
        _pirateRow = new HBoxContainer();
        _pirateRow.AddThemeConstantOverride("separation", 8);
        _surrender = SmallButton("White flag", () => Actions.SurrenderShip(Selection.ShipId),
            "Strike your colours: the ship stops, the pirates take its cargo and leave it alone for a while");
        _surrender.Name = "SurrenderButton";
        _autoSurrender = new CheckBox { Text = "Surrender to pirates", FocusMode = FocusModeEnum.None,
            TooltipText = "Strike the colours automatically when a pirate opens fire (on by default for unarmed ships): you lose the cargo, not the ship" };
        _autoSurrender.AddThemeFontSizeOverride("font_size", 13);
        _autoSurrender.Toggled += on => Actions.SetAutoSurrender(OwnShips(), on);
        _pirateRow.AddChild(_surrender);
        _pirateRow.AddChild(_autoSurrender);
        Body.AddChild(_pirateRow);
    }

    private HBoxContainer _pirateRow = null!;
    private Button _surrender = null!;
    private CheckBox _autoSurrender = null!;

    private void RefreshPirates(ShipState? single, List<int> own)
    {
        _pirateRow.Visible = own.Count > 0;
        if (own.Count == 0) return;
        var auto = own.All(id => Sim.State.Ships[id].AutoSurrenders);
        if (_autoSurrender.ButtonPressed != auto) _autoSurrender.SetPressedNoSignal(auto);
        _surrender.Visible = single is not null;
        if (single is null) return;
        var check = new SurrenderShipCommand(single.Id).Validate(Sim, Player);
        _surrender.Disabled = !check.Success;
        _surrender.TooltipText = check.Success
            ? "Strike your colours: the ship stops, the pirates take its cargo and leave it alone for a while"
            : $"White flag: {GameText.Rejection(check.Reason, check.Detail)} (only with a hostile pirate ship in firing range)";
    }

    // DD-061: own single ship: price + Sell / Withdraw; foreign ship for sale: Buy for X.
    private void RefreshSale(ShipState? ship)
    {
        if (ship is null)
        {
            _saleRow.Visible = false;
            return;
        }
        var own = ship.OwnerId == Player;
        _saleRow.Visible = own || ship.SalePrice > 0;
        _salePrice.Visible = _sell.Visible = own && ship.SalePrice == 0;
        _withdraw.Visible = own && ship.SalePrice > 0;
        _buy.Visible = !own && ship.SalePrice > 0;
        if (_sell.Visible)
        {
            var check = new SetShipForSaleCommand(ship.Id, (int)_salePrice.Value).Validate(Sim, Player);
            _sell.Disabled = !check.Success;
            _sell.TooltipText = check.Success ? "Offer this ship to the other players" : $"Sell ship: {check}";
        }
        if (_buy.Visible)
        {
            _buy.Text = $"Buy for {ship.SalePrice:N0}";
            var check = new BuyShipCommand(ship.Id).Validate(Sim, Player);
            _buy.Disabled = !check.Success;
            _buy.TooltipText = check.Success ? "Buy this ship (cargo included)" : $"Buy: {check}";
        }
    }

    private List<int> OwnShips()
    {
        var list = new List<int>();
        foreach (var id in Selection.Ships)
            if (Sim.State.Ships.TryGetValue(id, out var s) && s.OwnerId == Player) list.Add(id);
        return list;
    }

    private void AssignSelected()
    {
        if (_routes.Selected < 0) return;
        var routeId = (int)_routes.GetItemId(_routes.Selected);
        if (routeId > 0) Actions.AssignShips(routeId, OwnShips());
    }

    private void Resume()
    {
        foreach (var routeId in OwnShips().Select(id => Sim.State.Ships[id].TradeRouteId).Where(r => r != 0).Distinct())
            Actions.PauseRoute(routeId, pause: false);
    }

    public override void Refresh()
    {
        var ships = Selection.Ships.Where(id => Sim.State.Ships.ContainsKey(id)).ToList();
        if (ships.Count == 0)
        {
            Visible = false;
            return;
        }
        var own = OwnShips();
        _sb.Clear();
        var renameId = ships.Count == 1 && own.Count == 1 ? own[0] : 0;
        SetRename(renameId != 0 ? Sim.State.Ships[renameId].Name : null, name => Actions.RenameShip(renameId, name));
        if (ships.Count == 1) DescribeShip(Sim.State.Ships[ships[0]]);
        else
        {
            Title = $"{ships.Count} ships selected";
            foreach (var id in ships)
            {
                var s = Sim.State.Ships[id];
                _sb.Append("[b]").Append(s.Name).Append("[/b]  ").Append(GameText.Activity(s.Activity));
                var load = s.Cargo.Sum(c => c.Amount);
                _sb.Append("  cargo ").Append(load);
                if (s.SalePrice > 0) _sb.Append("  [color=#f0c070]for sale[/color]");
                if (s.TradeRouteId != 0 && Sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var r)) _sb.Append("  [color=#9fd0ff]").Append(r.Name).Append("[/color]");
                _sb.Append('\n');
            }
        }
        _info.Text = _sb.ToString().TrimEnd('\n');

        var single = ships.Count == 1 && own.Count == 1 ? Sim.State.Ships[own[0]] : null;
        _stop.Visible = own.Count > 0;
        _cargo.Visible = _trade.Visible = _found.Visible = single is not null;
        if (single is not null)
        {
            var trader = Actions.DockedTrader(single.Id) is not null;
            var foreign = Actions.DockedForeignSettlement(single.Id);
            _trade.Disabled = !trader && foreign is null;
            _trade.TooltipText = trader ? "Buy and sell goods"
                : foreign is not null
                    ? (DiplomacyRules.CanTrade(Sim, Player, foreign.OwnerId)
                        ? $"Trade with {foreign.Name} ({foreign.TradeOffers.Count} offer(s))"
                        : $"Docked at {foreign.Name} — no trade agreement yet (open Trade or Diplomacy)")
                    : "Dock at the trader or a foreign Trading Post first (right-click its pier)";
        }
        RefreshRepair(single);
        RefreshTroops(single);
        RefreshCannons(single);
        RefreshPirates(single, own);
        RefreshSale(ships.Count == 1 ? Sim.State.Ships[ships[0]] : null);

        RefreshRoutes(own.Count > 0);
        var anyRoute = own.Any(id => Sim.State.Ships[id].TradeRouteId != 0);
        _unassign.Visible = anyRoute;
        _resume.Visible = own.Any(id => Sim.State.Ships[id] is { TradeRouteId: not 0 } s
            && (s.RouteSuspendedByManualOrder || (Sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var r) && r.Paused)));
    }

    private void DescribeShip(ShipState s)
    {
        var def = Sim.Content.FindShip(s.DefId);
        Title = s.SalePrice > 0 ? $"{s.Name} (for sale)" : s.Name;
        if (s.HomeTraderId > 0)
            _sb.Append("[color=#e6c36a]Free Trader (neutral)[/color]\n");
        else if (s.OwnerId != Player && Sim.State.Players.TryGetValue(s.OwnerId, out var owner))
            _sb.Append("[color=#e9b8a8]Owned by ").Append(owner.Name).Append("[/color]\n");
        else if (SimConstants.IsPirate(s.OwnerId))
            _sb.Append("[color=").Append(PirateView.CrewColor(Sim, s.OwnerId).Lightened(0.3f).ToHtml(false)).Append("]Pirates: ")
                .Append(PirateView.CrewName(Sim, s.OwnerId)).Append("[/color]  ").Append(PirateView.ShipStatus(Sim, s)).Append('\n');
        if (s.IsSurrendered(Sim.State.Tick))
            _sb.Append("[color=#f0f0e8]White flag: safe from pirates for ")
                .Append(Fmt(SimTime.TicksToSeconds(s.SurrenderedUntilTick - Sim.State.Tick))).Append(" s[/color]\n");
        if (s.SalePrice > 0) _sb.Append("[color=#f0c070]For sale: ").Append(s.SalePrice.ToString("N0")).Append(" coins[/color]\n");
        _sb.Append(def?.Name ?? s.DefId).Append("   ").Append(GameText.Activity(s.Activity));
        if (s.DockedAtId != 0) _sb.Append(" at ").Append(GameText.HarbourName(Sim, s.DockedAtId));
        else if (s.Orders.Count > 0 && s.Orders[0].IsDock) _sb.Append(" to ").Append(GameText.HarbourName(Sim, s.Orders[0].TargetId));
        _sb.Append('\n');
        if (s.PathUnreachable) _sb.Append("[color=#f0907a]Target cannot be reached[/color]\n");
        if (s.Orders.Count > 1) _sb.Append("Queued orders: ").Append(s.Orders.Count - 1).Append('\n');
        _sb.Append("Cargo:\n");
        foreach (var slot in s.Cargo)
        {
            _sb.Append("  ");
            if (slot.Resource is null) _sb.Append("[color=#9a8f7a](empty)[/color]");
            else _sb.Append(GameText.ResourceName(Sim, slot.Resource)).Append(' ').Append(slot.Amount).Append('/').Append(def?.SlotCapacity ?? 0);
            _sb.Append('\n');
        }
        if (s.TradeRouteId != 0 && Sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var route))
        {
            _sb.Append("Route: [color=#9fd0ff]").Append(route.Name).Append("[/color]");
            if (route.Stops.Count > 0)
                _sb.Append(", stop ").Append(s.RouteStopIndex + 1).Append('/').Append(route.Stops.Count)
                    .Append(" (").Append(GameText.HarbourName(Sim, route.Stops[Math.Min(s.RouteStopIndex, route.Stops.Count - 1)].TargetId)).Append(')');
            if (route.Paused) _sb.Append("  [color=#f0c070]paused[/color]");
            if (s.RouteSuspendedByManualOrder) _sb.Append("  [color=#f0c070]suspended by manual order[/color]");
            _sb.Append('\n');
        }
        if (def is not null)
        {
            var hp = s.Health < def.MaxHealth ? "[color=#f0c070]" : "[color=#bfae8f]";
            _sb.Append(hp).Append("Health ").Append(s.Health).Append('/').Append(def.MaxHealth);
            if (FleetRules.RepairQueued(Sim, s.Id)) _sb.Append("  (repair queued)");
            _sb.Append("[/color]\n");
            if (def.MaxCannons > 0)
                _sb.Append("[color=#bfae8f]Cannons ").Append(s.MountedCannons).Append('/').Append(def.MaxCannons).Append("[/color]\n");
            var load = FleetRules.LoadFraction(s, def);
            if (load > 0) _sb.Append("[color=#bfae8f]Load ").Append(load.ToString("P0")).Append(", top speed ")
                .Append((1 - Sim.Content.Balance.ShipFullLoadSlowdown * load).ToString("P0")).Append("[/color]\n");
            _sb.Append("[color=#bfae8f]Upkeep ").Append(Fmt(def.UpkeepPerMinute)).Append(" coins/min[/color]\n");
            if (def.UnitCapacity > 0) AppendTroops(s, def);
        }
    }

    // DD-072: troop slots and the units aboard per type.
    private void AppendTroops(ShipState s, ShipDefinition def)
    {
        var used = EmbarkRules.UsedSlots(Sim, s);
        _sb.Append(used >= def.UnitCapacity ? "[color=#f0c070]" : "[color=#9fd0ff]").Append("Troops ").Append(used).Append('/').Append(def.UnitCapacity)
            .Append(" slots[/color]\n");
        if (s.EmbarkedUnitIds is not { Count: > 0 } ids) return;
        var counts = new SortedDictionary<string, (int Count, int Health, int Max)>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!Sim.State.Units.TryGetValue(id, out var u) || Sim.Content.FindUnit(u.DefId) is not { } ud) continue;
            var c = counts.GetValueOrDefault(ud.Name);
            counts[ud.Name] = (c.Count + 1, c.Health + u.Health, c.Max + ud.MaxHealth);
        }
        foreach (var (name, c) in counts)
            _sb.Append("  ").Append(c.Count).Append("x ").Append(name).Append("  [color=#bfae8f]health ").Append(c.Health).Append('/').Append(c.Max).Append("[/color]\n");
    }

    private void RefreshTroops(ShipState? ship)
    {
        _unload.Visible = ship is not null && ship.EmbarkedUnitIds is { Count: > 0 };
        if (!_unload.Visible) return;
        var land = NearestLand(ship!);
        _unload.Disabled = land is null;
        _unload.TooltipText = land is null
            ? "No land near the ship: right-click a land target with the ship selected to unload there"
            : "Unload all units on the nearest shore (or right-click a land target with the ship selected)";
    }

    private void UnloadAll()
    {
        if (!Sim.State.Ships.TryGetValue(Selection.ShipId, out var ship) || NearestLand(ship) is not { } land) return;
        Actions.DisembarkUnits(ship.Id, new Vector3(land.X + 0.5f, 0, land.Y + 0.5f));
    }

    /// <summary>Nearest walkable land tile within <see cref="UnloadSearchRadius"/> tiles of the ship (ring by ring).</summary>
    private TilePos? NearestLand(ShipState ship)
    {
        var cx = (int)Math.Floor(ship.X);
        var cy = (int)Math.Floor(ship.Y);
        TilePos? best = null;
        var bestD = double.MaxValue;
        for (var r = 1; r <= UnloadSearchRadius && best is null; r++)
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
            var p = new TilePos(cx + dx, cy + dy);
            if (!Sim.Grid.IsWalkableGround(p) || Sim.Grid.BuildingAt(p) != 0) continue;
            var d = (p.X + 0.5 - ship.X) * (p.X + 0.5 - ship.X) + (p.Y + 0.5 - ship.Y) * (p.Y + 0.5 - ship.Y);
            if (d >= bestD) continue;
            bestD = d;
            best = p;
        }
        return best;
    }

    private const int UnloadSearchRadius = 8;

    // DD-060: shown for a damaged own ship within docking range of an own completed shipyard.
    private void RefreshRepair(ShipState? ship)
    {
        _repairYardId = 0;
        if (ship is not null && Sim.Content.FindShip(ship.DefId) is { } def && ship.Health < def.MaxHealth
            && !FleetRules.RepairQueued(Sim, ship.Id))
        {
            foreach (var b in Sim.State.Buildings.Values)
            {
                if (b.OwnerId != Player || b.Shipyard is null || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
                if (Sim.Content.FindBuilding(b.DefId) is { } yardDef && FleetRules.InRepairRange(ship, def, b, yardDef)) { _repairYardId = b.Id; break; }
            }
        }
        _repair.Visible = _repairYardId != 0;
        if (_repairYardId == 0) return;
        var (coins, goods) = FleetRules.RepairCost(ship!, Sim.Content.GetShip(ship!.DefId));
        var check = new RepairShipCommand(ship.Id, _repairYardId).Validate(Sim, Player);
        _repair.Disabled = !check.Success;
        var cost = GameText.Cost(Sim, new CostDefinition { Coins = coins, Goods = goods });
        _repair.TooltipText = check.Success ? $"Repair to full health ({cost})" : $"Repair ({cost}): {check}";
    }

    private void RefreshCannons(ShipState? ship)
    {
        if (ship is null || Sim.Content.FindShip(ship.DefId) is not { MaxCannons: > 0 })
        {
            _cannonRow.Visible = false;
            return;
        }
        _cannonRow.Visible = true;
        _mountCannon.Disabled = !new MountCannonsCommand(ship.Id, 1).Validate(Sim, Player).Success;
        _unmountCannon.Disabled = !new MountCannonsCommand(ship.Id, -1).Validate(Sim, Player).Success;
    }

    private void RefreshRoutes(bool enabled)
    {
        var key = string.Join(",", Sim.State.TradeRoutes.Values.Where(r => r.OwnerId == Player).Select(r => $"{r.Id}:{r.Name}"));
        if (key != _routesKey)
        {
            _routesKey = key;
            var prev = _routes.Selected >= 0 ? _routes.GetItemId(_routes.Selected) : -1;
            _routes.Clear();
            foreach (var r in Sim.State.TradeRoutes.Values)
                if (r.OwnerId == Player) _routes.AddItem(r.Name, r.Id);
            if (_routes.ItemCount == 0) _routes.AddItem("(no trade routes)", 0);
            var idx = _routes.GetItemIndex((int)prev);
            _routes.Select(idx >= 0 ? idx : 0);
        }
        _routes.Visible = _assign.Visible = enabled;
        _assign.Disabled = _routes.ItemCount == 0 || _routes.GetItemId(Math.Max(0, _routes.Selected)) == 0;
    }
}
