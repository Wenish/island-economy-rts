using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Selection panel for ships (design S04): health, cannons, speed and upkeep, one tile per hold, troops,
/// route card (click opens the editor), orders grid where disabled orders say why. Primary Transfer cargo when docked
/// at an own post, Trade at the Free Trader or a foreign post, Assign route at sea. Several ships show a list and
/// the orders that apply to all of them. Foreign ships show their owner and Buy when listed for sale (DD-061).</summary>
public sealed partial class ShipPanel : SelectionPanel
{
    private const int UnloadSearchRadius = 8;

    public event Action<int>? OpenCargo;
    public event Action<int>? OpenTrade;
    public event Action<int>? FoundSettlement;

    /// <summary>Opens the trade route editor (route id, 0 = the list) with the selected ships ready to assign.</summary>
    public event Action<int>? OpenRoutes;

    /// <summary>Opens the editor with an empty route that takes these ships once it is saved (DD-114).</summary>
    public event Action<IReadOnlyList<int>>? NewRouteForShips;

    /// <summary>Asks the selection tool to arm attack move (the next click picks the target).</summary>
    public event Action? AttackMoveRequested;

    private PopupHandle? _routePopup;
    private readonly Dictionary<int, Control> _routeRows = [];

    protected override void Build() => Name = "ShipPanel";

    private List<int> OwnShips()
    {
        var list = new List<int>();
        foreach (var id in Selection.Ships)
            if (Sim.State.Ships.TryGetValue(id, out var s) && s.OwnerId == Player) list.Add(id);
        return list;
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
        BeginRows();
        if (ships.Count == 1) Single(Sim.State.Ships[ships[0]], own.Count == 1);
        else Multi(ships, own);
        EndRows();
    }

    private int GroupOf()
    {
        for (var i = 1; i < 10; i++)
        {
            var g = Selection.Group(i);
            if (g.Count > 0 && g.Count == Selection.Ships.Count && Selection.UnitGroup(i).Count == Selection.Units.Count && g.All(Selection.IsShipSelected)) return i;
        }
        return 0;
    }

    // ---------------------------------------------------------------- one ship

    private void Single(ShipState s, bool own)
    {
        var def = Sim.Content.FindShip(s.DefId);
        Title = s.Name;
        Log(s.SalePrice > 0 ? $"{s.Name} (for sale)" : s.Name);
        var shipId = s.Id;
        SetRename(own ? s.Name : null, name => Actions.RenameShip(shipId, name));
        SetHeader("fleet", null, Subtitle(s, def), GroupOf());
        LocateTarget = new Vector3((float)s.X, 0, (float)s.Y);

        if (!own) OwnerNotes(s);
        if (s.IsSurrendered(Sim.State.Tick))
            Note("flag", $"White flag. Safe from pirates for {Sel.Time(SimTime.TicksToSeconds(s.SurrenderedUntilTick - Sim.State.Tick))}.", UiTokens.Text);
        if (s.SalePrice > 0) Note("sale", $"For sale at {Sel.Int(s.SalePrice)} coins.", UiTokens.Warning);
        if (own && FoundingIsland(s) is { } island) Note("founding", $"Sails to {island} and founds a settlement there. Another order cancels it.", UiTokens.Text);
        if (s.PathUnreachable) Note("unreachable", "The target cannot be reached. Pick another one.", UiTokens.DangerText);

        if (def is not null) Stats(s, def);
        if (def is not null && (own || s.HomeTraderId > 0 || s.SalePrice > 0)) Cargo(s, def);
        if (def is { UnitCapacity: > 0 } && own) Troops(s, def);
        if (own) Route(s);
        if (own && def is not null) ShipOrders(s, def);
        if (own) AutoSurrender([s.Id]);
        BuildFooter(s, own);
    }

    private string Subtitle(ShipState s, ShipDefinition? def)
    {
        var type = def?.Name ?? s.DefId;
        if (s.HomeTraderId > 0) return $"{type}, Free Trader";
        if (SimConstants.IsPirate(s.OwnerId)) return $"{type}, {PirateView.CrewName(Sim, s.OwnerId)}";
        var where = s.DockedAtId != 0 ? $"docked at {GameText.HarbourName(Sim, s.DockedAtId)}"
            : s.Orders.Count > 0 && s.Orders[0].IsDock ? $"sailing to {GameText.HarbourName(Sim, s.Orders[0].TargetId)}"
            : GameText.Activity(s).ToLowerInvariant();
        if (s.OwnerId != Player && Sim.State.Players.TryGetValue(s.OwnerId, out var owner)) return $"{type}, {owner.Name}, {where}";
        return $"{type}, {where}";
    }

    /// <summary>DD-109: island the ship is sailing to in order to found a settlement, or null.</summary>
    private string? FoundingIsland(ShipState s) =>
        s.Orders.Count > 0 && s.Orders[0].Site is { } site && PlacementCheck.FoundingIslandIndex(Sim, site, s.Orders[0].SiteRotation) is >= 0 and var index
            ? Sim.Map.Islands[index].Name : null;

    private void OwnerNotes(ShipState s)
    {
        if (s.HomeTraderId > 0) Note("owner", "Free Trader, neutral. Dock your ship at his post to trade.", UiTokens.Brass);
        else if (SimConstants.IsPirate(s.OwnerId))
            Note("owner", $"Pirates: {PirateView.CrewName(Sim, s.OwnerId)}. {PirateView.ShipStatus(Sim, s)}", PirateView.CrewColor(Sim, s.OwnerId).Lightened(0.3f));
        else if (Sim.State.Players.TryGetValue(s.OwnerId, out var owner)) Note("owner", "Owned by " + owner.Name, UiTokens.Text2);
    }

    private void Stats(ShipState s, ShipDefinition def)
    {
        var grid = Rows.Take("stats", () => new StatGrid());
        var load = FleetRules.LoadFraction(s, def);
        var speed = 1 - Sim.Content.Balance.ShipFullLoadSlowdown * load;
        var repair = FleetRules.RepairQueued(Sim, s.Id) ? ", repair queued" : "";
        grid.Set(0, "Health", $"{s.Health} / {def.MaxHealth}", s.Health < def.MaxHealth ? Sel.ShareColor(s.Health / (double)def.MaxHealth) : UiTokens.Text,
            new TooltipSpec("Health", $"Hull points{repair}. At 0 the ship sinks. Shipyards repair it."));
        grid.Set(1, "Cannons", def.MaxCannons > 0 ? $"{s.MountedCannons} / {def.MaxCannons}" : "None", UiTokens.Text,
            new TooltipSpec("Cannons", def.MaxCannons > 0 ? $"Each cannon deals {def.DamagePerCannon} damage every {Fmt(def.AttackCooldownSeconds)} s." : "This ship carries no cannons."));
        grid.Set(2, "Speed", $"{speed * 100:0} %", speed < 0.99 ? UiTokens.Warning : UiTokens.Text,
            new TooltipSpec("Speed", "Top speed. Full holds slow the ship down.", $"Load {load * 100:0} %"));
        grid.Set(3, "Upkeep", $"{Fmt(def.UpkeepPerMinute)} / min", UiTokens.Text, new TooltipSpec("Upkeep", $"{Fmt(def.UpkeepPerMinute)} coins per minute."));
        Log($"Health {s.Health}/{def.MaxHealth}");
        Log($"Upkeep {Fmt(def.UpkeepPerMinute)} coins/min");
        Line("stats-line");
    }

    private void Cargo(ShipState s, ShipDefinition def)
    {
        var used = s.Cargo.Count(c => c.Resource is not null && c.Amount > 0);
        Head("cargo-head", "Cargo", $"{used} of {s.Cargo.Count} holds, {def.SlotCapacity} t each");
        var grid = Rows.Take("holds", () => new HoldGrid());
        grid.List.Begin();
        for (var i = 0; i < s.Cargo.Count; i++)
        {
            var slot = s.Cargo[i];
            var res = slot.Resource is not null && slot.Amount > 0 ? slot.Resource : null;
            var tile = grid.List.Take($"{i}:{res}", () => new HoldTile(res));
            tile.Set(slot.Amount, def.SlotCapacity, res is null ? null : GameText.ResourceName(Sim, res));
            Log(res is null ? "(empty)" : $"{GameText.ResourceName(Sim, res)} {slot.Amount}/{def.SlotCapacity}");
        }
        grid.List.End();
    }

    // DD-072: troop slots and the units aboard per type.
    private void Troops(ShipState s, ShipDefinition def)
    {
        var used = EmbarkRules.UsedSlots(Sim, s);
        Head("troops-head", "Troops", $"{used} of {def.UnitCapacity} slots", used >= def.UnitCapacity ? UiTokens.Warning : null);
        if (s.EmbarkedUnitIds is not { Count: > 0 } ids)
        {
            Note("troops-none", "No units aboard. Right click the ship with units selected to embark.", caption: true);
            return;
        }
        var counts = new SortedDictionary<string, (int Count, int Health, int Max)>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!Sim.State.Units.TryGetValue(id, out var u) || Sim.Content.FindUnit(u.DefId) is not { } ud) continue;
            var c = counts.GetValueOrDefault(ud.Name);
            counts[ud.Name] = (c.Count + 1, c.Health + u.Health, c.Max + ud.MaxHealth);
        }
        foreach (var (name, c) in counts)
            Fact("troop:" + name, $"{c.Count}x {name}", $"Health {c.Health} / {c.Max}");
    }

    private void Route(ShipState s)
    {
        Line("route-line");
        Head("route-head", "Trade route");
        if (s.TradeRouteId == 0 || !Sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var route))
        {
            Note("route-none", "No trade route. Give the ship one and it trades on its own.", caption: true);
            return;
        }
        var (pill, tone) = route.Paused ? ("Paused", Tone.Warning)
            : s.RouteSuspendedByManualOrder ? ("Your order", Tone.Warning)
            : route.Warnings.Count > 0 || route.Stops.Any(x => x.Warnings.Count > 0) ? ("Problem", Tone.Danger)
            : ("On route", Tone.Success);
        var line = "";
        if (route.Stops.Count > 0)
        {
            var index = Math.Min(s.RouteStopIndex, route.Stops.Count - 1);
            var stop = route.Stops[index];
            var steps = stop.Instructions.Select(i => $"{(i.Action == CargoAction.Load ? "load" : "unload")} {GameText.ResourceName(Sim, i.Resource)}").ToList();
            if (steps.Count > 2) steps = [steps[0], steps[1], $"{steps.Count - 2} more"];
            line = $"Stop {index + 1} of {route.Stops.Count}: {GameText.HarbourName(Sim, stop.TargetId)}" + (steps.Count > 0 ? ", " + Sel.And(steps) : "");
        }
        var warning = route.Warnings.Concat(route.Stops.SelectMany(x => x.Warnings)).Select(GameText.Warning).FirstOrDefault();
        var card = Rows.Take("route-card", () => new RouteCard());
        var routeId = route.Id;
        card.Set(route.Name, line, pill, tone, warning);
        card.Clicked = _ => OpenRoutes?.Invoke(routeId);
        card.Tip = new TooltipSpec(route.Name, "Click to open the trade route editor.", $"{route.ShipIds.Count} ships on this route.");
        Log($"Route: {route.Name}, {line}");
        if (s.RouteSuspendedByManualOrder) Note("route-suspended", "Your own order paused the route for this ship. Resume continues it.", UiTokens.Warning, caption: true);
    }

    /// <summary>DD-155: stance of the own armed ships. With warships among them the row shows theirs; merchants never chase and
    /// only take the stances they know.</summary>
    private void Stance(List<int> own)
    {
        var armed = ArmedShips(own);
        if (armed.Count == 0) return;
        var chases = armed.Any(id => DefOf(id).Sight > 0);
        var stances = armed.Where(id => !chases || DefOf(id).Sight > 0)
            .Select(id => ShipPursuitRules.StanceOf(Sim.State.Ships[id], DefOf(id))).Distinct().ToList();
        UnitStance? stance = stances.Count == 1 ? stances[0] : null;
        Rows.Take(chases ? "stance" : "stance-merchant", () => new StanceRow("ships", SetStance, chases)).Set(stance, Sel.KeyOf("unit_hold", "H"));
        Log("Stance: " + StanceRow.NameOf(stance));
    }

    private void SetStance(UnitStance stance) =>
        Actions.SetShipStance(ArmedShips(OwnShips()).Where(id => ShipPursuitRules.AllowsStance(DefOf(id), stance)).ToList(), stance);

    private ShipDefinition DefOf(int shipId) => Sim.Content.GetShip(Sim.State.Ships[shipId].DefId);

    /// <summary>Warships, and merchants with cannons aboard.</summary>
    private List<int> ArmedShips(List<int> own) => own.Where(id => DefOf(id).Sight > 0 || Sim.State.Ships[id].MountedCannons > 0).ToList();

    private OrderSpec AttackMoveOrder() => new("attack-move", "Attack move", "attack", () => AttackMoveRequested?.Invoke(), null,
        new TooltipSpec("Attack move", "Warships sail to the target and fight every enemy ship on the way. A plain right click only sails.",
            "Shift queues, Alt+right click patrols.", Sel.KeyOf("unit_attack_move", "V")), Hotkey: Sel.KeyOf("unit_attack_move", "V"));

    private void ShipOrders(ShipState s, ShipDefinition def)
    {
        Stance([s.Id]);
        Head("orders-head", "Orders");
        var orders = new List<OrderSpec>();
        var id = s.Id;
        orders.Add(new OrderSpec("stop", "Stop", "stop", () => Actions.StopShips([id]), null,
            new TooltipSpec("Stop", "Cancels the orders. A route ship pauses its route.", null, Sel.KeyOf("unit_stop", "U")), Hotkey: Sel.KeyOf("unit_stop", "U")));
        if (def.Sight > 0) orders.Add(AttackMoveOrder());

        var dockedOwn = Actions.DockedSettlement(id);
        var hasCargo = s.Cargo.Any(c => c.Resource is not null && c.Amount > 0);
        orders.Add(new OrderSpec("unload", "Unload all", "cargo", () => UnloadGoods(id),
            dockedOwn is null ? "Dock at one of your Trading Posts first." : !hasCargo ? "The holds are empty." : null,
            new TooltipSpec("Unload all", "Moves every good from the holds into the island store.")));

        orders.Add(RepairOrder(s, def));
        orders.Add(new OrderSpec("found", "Found settlement", "anchor", () => FoundSettlement?.Invoke(id), null,
            new TooltipSpec("Found settlement", "Pick a free coast for a new Trading Post. The ship sails there on its own and brings the material. Another order cancels it.")));
        orders.Add(SaleOrder(s));
        if (def.MaxCannons > 0)
        {
            var mount = new MountCannonsCommand(id, 1).Validate(Sim, Player);
            orders.Add(new OrderSpec("mount", "Mount cannon", "attack", () => Actions.MountCannons(id, 1),
                mount.Success ? null : CannonReason(s, def, mount, true),
                new TooltipSpec("Mount cannon", "Takes one cannon from the holds, or from the island store when docked, and mounts it.", $"{s.MountedCannons} of {def.MaxCannons} mounted.")));
            if (s.MountedCannons > 0)
            {
                var unmount = new MountCannonsCommand(id, -1).Validate(Sim, Player);
                orders.Add(new OrderSpec("unmount", "Unmount cannon", "minus", () => Actions.MountCannons(id, -1),
                    unmount.Success ? null : GameText.Rejection(unmount.Reason, unmount.Detail),
                    new TooltipSpec("Unmount cannon", "Puts one cannon back into the holds.")));
            }
        }
        if (s.EmbarkedUnitIds is { Count: > 0 })
        {
            var land = NearestLand(s);
            orders.Add(new OrderSpec("land", "Land troops", "attack", () => LandTroops(id),
                land is null ? "No land near the ship. Right click a shore with the ship selected." : null,
                new TooltipSpec("Land troops", "Puts all units ashore on the nearest coast.", "Or right click a land target with the ship selected.")));
        }
        if (s.TradeRouteId != 0 && (s.RouteSuspendedByManualOrder || (Sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var r) && r.Paused)))
        {
            var routeId = s.TradeRouteId;
            orders.Add(new OrderSpec("resume", "Resume route", "play", () => Actions.PauseRoute(routeId, false), null,
                new TooltipSpec("Resume route", "The ship continues with its next stop.")));
        }
        if (s.TradeRouteId != 0)
            orders.Add(new OrderSpec("unassign", "Leave route", "close", () => Actions.UnassignShip(id), null,
                new TooltipSpec("Leave route", "Takes the ship off its trade route.")));
        var flag = new SurrenderShipCommand(id).Validate(Sim, Player);
        if (flag.Success)
            orders.Add(new OrderSpec("flag", "White flag", "pirates", () => Actions.SurrenderShip(id), null,
                new TooltipSpec("White flag", "Strike your colours: the ship stops, the pirates take its cargo and leave it alone for a while.")));
        Orders("orders", orders);
    }

    private string CannonReason(ShipState s, ShipDefinition def, Simulation.Commands.CommandResult check, bool mount)
    {
        if (mount && s.MountedCannons >= def.MaxCannons) return $"All {def.MaxCannons} cannon places are taken.";
        var cannon = Simulation.Systems.Maritime.NavalCombatSystem.CannonResourceId;
        if (mount && s.Cargo.All(c => c.Resource != cannon || c.Amount <= 0))
            return Actions.DockedSettlement(s.Id) is null
                ? "Load cannons into the holds or dock at one of your islands that has some."
                : "No cannons in the holds or in the island store.";
        return GameText.Rejection(check.Reason, check.Detail);
    }

    // DD-060: repair at an own completed shipyard in range.
    private OrderSpec RepairOrder(ShipState s, ShipDefinition def)
    {
        var tip = new TooltipSpec("Repair", "Repairs the hull while the ship is near one of your shipyards.");
        if (s.Health >= def.MaxHealth) return new OrderSpec("repair", "Repair", "repair", () => { }, $"Not needed now: {s.Name} is at full health.", tip);
        if (FleetRules.RepairQueued(Sim, s.Id)) return new OrderSpec("repair", "Repair", "repair", () => { }, "The repair is already queued at a shipyard.", tip);
        var yardId = 0;
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.OwnerId != Player || b.Shipyard is null || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
            if (Sim.Content.FindBuilding(b.DefId) is { } yardDef && FleetRules.InRepairRange(s, def, b, yardDef)) { yardId = b.Id; break; }
        }
        if (yardId == 0) return new OrderSpec("repair", "Repair", "repair", () => { }, "Sail close to one of your shipyards first.", tip);
        var (coins, goods) = FleetRules.RepairCost(s, def);
        var cost = GameText.Cost(Sim, new CostDefinition { Coins = coins, Goods = goods });
        var check = new RepairShipCommand(s.Id, yardId).Validate(Sim, Player);
        var id = s.Id;
        return new OrderSpec("repair", "Repair", "repair", () => Actions.RepairShip(id, yardId),
            check.Success ? null : GameText.Rejection(check.Reason, check.Detail), tip with { Footer = "Cost " + cost });
    }

    // DD-061 and decision 5: only a market listing for other human players exists.
    private OrderSpec SaleOrder(ShipState s)
    {
        var id = s.Id;
        if (s.SalePrice > 0)
            return new OrderSpec("sale", "Withdraw sale", "coin", () => Actions.SetShipForSale(id, null), null,
                new TooltipSpec("Withdraw sale", "Takes the ship off the market."));
        var tip = new TooltipSpec("Sell ship", "Lists the ship for other players to buy. It must be idle: no route, orders or repair.");
        var humans = Sim.State.Players.Values.Any(p => p.Id != Player && !p.IsAi && !p.IsDefeated);
        if (!humans) return new OrderSpec("sale", "Sell ship", "coin", () => { }, "No other human player could buy it in this match.", tip);
        if (!FleetRules.IsIdleForSale(Sim, s)) return new OrderSpec("sale", "Sell ship", "coin", () => { }, "Stop the ship and take it off its route first.", tip);
        return new OrderSpec("sale", "Sell ship", "coin", () => AskPrice(id), null, tip);
    }

    private void AskPrice(int shipId)
    {
        var dialog = new ModalDialog("Sell ship", 480);
        dialog.Body.AddChild(Ui.Paragraph("Other players see the ship with this price and can buy it with its cargo.", TextStyle.Body, UiTokens.Text2));
        var stepper = new Stepper(100, SetShipForSaleCommand.MaxPrice, 1000, 100, 200) { Format = v => Sel.Int(v) + " coins" };
        dialog.Body.AddChild(stepper);
        dialog.SetCancel("Keep");
        dialog.SetPrimary("List for sale", () => { dialog.Close(); Actions.SetShipForSale(shipId, stepper.Value); });
        dialog.Open();
    }

    private void AutoSurrender(List<int> own)
    {
        var auto = own.All(id => Sim.State.Ships[id].AutoSurrenders);
        var box = Rows.Take("auto-surrender", () => new CheckBoxRow("Surrender to pirates")
        {
            Tip = new TooltipSpec("Surrender to pirates", "Strikes the colours when a pirate opens fire. You lose the cargo, not the ship.", "Default: on for unarmed ships."),
        });
        box.SetChecked(auto);
        box.Changed = on => Actions.SetAutoSurrender(OwnShips(), on);
    }

    private void BuildFooter(ShipState s, bool own)
    {
        var id = s.Id;
        if (!own)
        {
            if (s.SalePrice > 0)
            {
                var check = new BuyShipCommand(id).Validate(Sim, Player);
                FooterButton("buy", ButtonKind.Primary, $"Buy for {Sel.Int(s.SalePrice)}", () => Actions.BuyShip(id), "coin",
                    check.Success ? null : GameText.Rejection(check.Reason, check.Detail), new TooltipSpec("Buy ship", "You get the ship with its cargo."), expand: true);
            }
            return;
        }
        var trader = Actions.DockedTrader(id) is not null;
        var foreign = Actions.DockedForeignSettlement(id);
        var dockedOwn = Actions.DockedSettlement(id) is not null;
        var routeText = s.TradeRouteId != 0 ? "Change route" : "Assign route";
        var routeTip = new TooltipSpec(routeText, s.TradeRouteId != 0 ? "Opens the route in the editor."
            : HasShipRoutes ? "Pick a route for this ship or make a new one." : "Opens the editor with a new route for this ship.");
        if (dockedOwn)
        {
            CargoButton(id, ButtonKind.Primary, "Transfer cargo");
            RouteButton(routeText, ButtonKind.Secondary, routeTip);
        }
        else if (trader || foreign is not null)
        {
            var tradeTip = trader ? new TooltipSpec("Trade", "Buy and sell goods at the Free Trader.")
                : new TooltipSpec("Trade", DiplomacyRules.CanTrade(Sim, Player, foreign!.OwnerId)
                    ? $"Trade with {foreign.Name} by its offers."
                    : $"Docked at {foreign.Name}. You need a trade agreement first, propose one in Diplomacy.");
            FooterButton("trade", ButtonKind.Primary, "Trade", () => OpenTrade?.Invoke(id), "trade", null, tradeTip, expand: true);
            CargoButton(id, ButtonKind.Secondary, "Cargo");
        }
        else
        {
            RouteButton(routeText, ButtonKind.Primary, routeTip);
            CargoButton(id, ButtonKind.Secondary, "Cargo");
        }
    }

    private void CargoButton(int shipId, ButtonKind kind, string text)
    {
        var b = Buttons.Take("cargo", () =>
        {
            var btn = new ActionButton(text, kind, ButtonSize.Regular, "cargo") { Name = "CargoButton" };
            btn.CustomMinimumSize = new Vector2(0, 44);
            return btn;
        });
        if (b.Kind != kind) b.Kind = kind;
        b.SizeFlagsHorizontal = kind == ButtonKind.Primary ? SizeFlags.ExpandFill : SizeFlags.Fill;
        b.CustomMinimumSize = new Vector2(kind == ButtonKind.Primary ? 0 : 140, 44);
        b.Set(text, () => OpenCargo?.Invoke(shipId), null, new TooltipSpec(text, "Load and unload goods. Away from a post the window offers to dock at the nearest one."));
        Log((kind == ButtonKind.Primary ? "Primary: " : "") + text);
    }

    private void RouteButton(string text, ButtonKind kind, TooltipSpec tip)
    {
        var b = Buttons.Take("route", () =>
        {
            var btn = new ActionButton(text, kind, ButtonSize.Regular, "routes") { Name = "RouteButton" };
            btn.CustomMinimumSize = new Vector2(0, 44);
            return btn;
        });
        if (b.Kind != kind) b.Kind = kind;
        b.SizeFlagsHorizontal = kind == ButtonKind.Primary ? SizeFlags.ExpandFill : SizeFlags.Fill;
        b.CustomMinimumSize = new Vector2(kind == ButtonKind.Primary ? 0 : 158, 44);
        var single = Selection.Ships.Count == 1 && Sim.State.Ships.TryGetValue(Selection.ShipId, out var s) ? s : null;
        b.Set(text, () =>
        {
            if (single is { TradeRouteId: not 0 }) OpenRoutes?.Invoke(single.TradeRouteId);
            else PickRoute(b);
        }, null, tip);
        Log((kind == ButtonKind.Primary ? "Primary: " : "") + text);
    }

    /// <summary>Beginner guide (DD-130): the row of route <paramref name="routeId"/> (0 for New route) while the list of routes is open.</summary>
    internal Control? RouteRow(int routeId) => _routePopup?.IsOpen == true && _routeRows.GetValueOrDefault(routeId) is { } row && IsInstanceValid(row) ? row : null;

    private bool HasShipRoutes => Sim.State.TradeRoutes.Values.Any(r => r.OwnerId == Player && r.Vehicle == TradeVehicle.Ship);

    /// <summary>List of the own ship routes: picking one assigns the selected ships, New route opens the editor for
    /// them. Without any route the editor opens right away (DD-114).</summary>
    private void PickRoute(Control anchor)
    {
        _routePopup?.Close();
        if (!HasShipRoutes)
        {
            NewRouteForShips?.Invoke(OwnShips());
            return;
        }
        _routeRows.Clear();
        const int rowHeight = UiTokens.DropdownItemHeight, gap = 2;
        var list = Ui.VBox(gap);
        list.CustomMinimumSize = new Vector2(260, 0);
        var routes = Sim.State.TradeRoutes.Values.Where(r => r.OwnerId == Player && r.Vehicle == TradeVehicle.Ship).OrderBy(r => r.Id).ToList();
        var scroll = new ScrollRegion(gap);
        scroll.CustomMinimumSize = new Vector2(0, Math.Min(routes.Count, UiTokens.DropdownMaxItems) * (rowHeight + gap) - gap);
        list.AddChild(scroll);
        foreach (var route in routes)
        {
            var routeId = route.Id;
            var row = Ui.Row($"{route.Name}   {route.ShipIds.Count} {(route.ShipIds.Count == 1 ? "ship" : "ships")}", rowHeight);
            row.Pressed += () => { _routePopup?.Close(); Actions.AssignShips(routeId, OwnShips()); };
            scroll.Content.AddChild(row);
            _routeRows[routeId] = row;
        }
        list.AddChild(Ui.Divider());
        var make = Ui.Row("New route", rowHeight);
        make.Pressed += () => { _routePopup?.Close(); NewRouteForShips?.Invoke(OwnShips()); };
        list.AddChild(make);
        _routeRows[0] = make;
        var panel = new PanelContainer { Name = "RoutePicker", ThemeTypeVariation = UiTheme.PopupPanelKind };
        panel.AddChild(list);
        _routePopup = PopupLayer.Open(anchor, panel, matchWidth: false);
    }

    private void UnloadGoods(int shipId)
    {
        if (!Sim.State.Ships.TryGetValue(shipId, out var ship)) return;
        foreach (var res in ship.Cargo.Where(c => c.Resource is not null && c.Amount > 0).Select(c => c.Resource!).Distinct().ToList())
            Actions.Transfer(shipId, res, toShip: false, UiActions.All);
    }

    private void LandTroops(int shipId)
    {
        if (!Sim.State.Ships.TryGetValue(shipId, out var ship) || NearestLand(ship) is not { } land) return;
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

    // ---------------------------------------------------------------- several ships

    private void Multi(List<int> ships, List<int> own)
    {
        Title = $"{ships.Count} ships";
        Log($"{ships.Count} ships selected");
        SetRename(null, null);
        var types = ships.Select(id => Sim.Content.FindShip(Sim.State.Ships[id].DefId)?.Name ?? "Ship").GroupBy(n => n).Select(g => $"{g.Count()} {g.Key}").ToList();
        SetHeader("fleet", null, string.Join(", ", types), GroupOf());
        var cx = ships.Average(id => Sim.State.Ships[id].X);
        var cy = ships.Average(id => Sim.State.Ships[id].Y);
        LocateTarget = new Vector3((float)cx, 0, (float)cy);
        Head("multi-head", "Selection", own.Count < ships.Count ? $"{own.Count} of them yours" : "");
        foreach (var id in ships.Take(8))
        {
            var s = Sim.State.Ships[id];
            var load = s.Cargo.Sum(c => c.Amount);
            var route = s.TradeRouteId != 0 && Sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var r) ? r.Name : "No route";
            var row = Rows.Take("ship:" + id, () => new OfferRow(null));
            row.Set(s.Name, $"{GameText.Activity(s)}, {load} t aboard, {route}", s.SalePrice > 0 ? Tone.Warning : Tone.Neutral,
                $"{s.Health} hp");
            var shipId = id;
            row.Clicked = e =>
            {
                if (e.ShiftPressed) Selection.ToggleShip(shipId);
                else Selection.SelectShip(shipId);
            };
            row.Tip = new TooltipSpec(s.Name, "Click keeps only this ship, Shift+click removes it.");
            Log($"{s.Name} {GameText.Activity(s)}");
        }
        if (ships.Count > 8) Note("multi-more", $"{ships.Count - 8} more ships", caption: true);
        if (own.Count == 0) return;
        Stance(own);
        Head("orders-head", "Orders");
        var orders = new List<OrderSpec>
        {
            new("stop", "Stop all", "stop", () => Actions.StopShips(own), null, new TooltipSpec("Stop", "Cancels the orders of every selected ship.", null, Sel.KeyOf("unit_stop", "U")), Hotkey: Sel.KeyOf("unit_stop", "U")),
        };
        if (own.Any(id => DefOf(id).Sight > 0)) orders.Add(AttackMoveOrder());
        if (own.Any(id => Sim.State.Ships[id].TradeRouteId != 0))
            orders.Add(new OrderSpec("unassign", "Leave routes", "close", () => { foreach (var id in own) Actions.UnassignShip(id); }, null,
                new TooltipSpec("Leave routes", "Takes every selected ship off its trade route.")));
        Orders("orders", orders);
        AutoSurrender(own);
        RouteButton("Assign route", ButtonKind.Primary, new TooltipSpec("Assign route", "Puts every selected ship on one trade route."));
    }
}

/// <summary>Four stats side by side (Health, Cannons, Speed, Upkeep): caption above, value below.</summary>
public sealed partial class StatGrid : HBoxContainer
{
    private readonly KitLabel[] _labels = new KitLabel[4], _values = new KitLabel[4];

    public StatGrid()
    {
        AddThemeConstantOverride("separation", 0);
        MouseFilter = MouseFilterEnum.Pass;
        for (var i = 0; i < 4; i++)
        {
            var col = Ui.VBox(2);
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.MouseFilter = MouseFilterEnum.Pass;
            _labels[i] = Sel.Label("", UiFonts.Regular, 12, UiTokens.Text3);
            _values[i] = Sel.Label("", UiFonts.SemiBoldTabular, 14, UiTokens.Text);
            col.AddChild(_labels[i]);
            col.AddChild(_values[i]);
            AddChild(col);
        }
    }

    public void Set(int index, string label, string value, Color color, TooltipSpec? tip)
    {
        Sel.SetText(_labels[index], label);
        Sel.SetText(_values[index], value);
        Sel.SetColor(_values[index], color);
        if (_values[index].Tip != tip) { _values[index].Tip = tip; _labels[index].Tip = tip; }
    }
}

/// <summary>Holds in rows of four tiles (90 x 70).</summary>
public sealed partial class HoldGrid : GridContainer
{
    public NodeList List { get; }

    public HoldGrid()
    {
        Columns = 4;
        AddThemeConstantOverride("h_separation", 8);
        AddThemeConstantOverride("v_separation", 8);
        List = new NodeList(this);
    }
}

/// <summary>One cargo hold (S04): goods icon and amount, or an outlined "Empty" tile.</summary>
public sealed partial class HoldTile : PanelContainer
{
    private readonly KitLabel _amount;
    private TooltipSpec? _tip;

    public HoldTile() : this(null) { }

    public HoldTile(string? resource)
    {
        CustomMinimumSize = new Vector2(91, 70);
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", resource is null
            ? UiStyles.Outline(UiTokens.Line, 1, UiTokens.RadiusCard, 6, 6)
            : UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 6, 6));
        var col = Ui.VBox(2);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.Alignment = BoxContainer.AlignmentMode.Center;
        AddChild(col);
        if (resource is not null)
        {
            var icon = Ui.Goods(resource, 32);
            icon.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            col.AddChild(icon);
        }
        _amount = resource is null ? Ui.Text("Empty", TextStyle.Caption, UiTokens.Text3) : Sel.Label("", UiFonts.SemiBoldTabular, 13, UiTokens.Text);
        _amount.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(_amount);
    }

    public void Set(int amount, int capacity, string? name)
    {
        if (name is not null)
        {
            Sel.SetText(_amount, $"{amount} t");
            Sel.SetColor(_amount, amount >= capacity ? UiTokens.Focus : UiTokens.Text);
        }
        var tip = name is null ? TooltipSpec.Label("Empty hold") : new TooltipSpec(name, $"{amount} of {capacity} t in this hold.");
        if (_tip == tip) return;
        _tip = tip;
        TooltipText = tip.PlainText;
    }

    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);
}

/// <summary>Route card (S04): routes icon, name, state pill, current stop line. Click opens the editor.</summary>
public sealed partial class RouteCard : ClickCard
{
    private readonly KitLabel _name, _line, _warning;
    private readonly Pill _pill;

    public RouteCard() : base(12, 10)
    {
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        var icon = Ui.Icon("routes", 20, UiTokens.Text2);
        icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(icon);
        var col = Ui.VBox(4);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var head = Ui.HBox(8);
        head.MouseFilter = MouseFilterEnum.Ignore;
        _name = Sel.Label("", UiFonts.Bold, 15, UiTokens.Text, ellipsis: true);
        _name.MouseFilter = MouseFilterEnum.Ignore;
        _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_name);
        _pill = new Pill("", Tone.Success) { MouseFilter = MouseFilterEnum.Ignore };
        head.AddChild(_pill);
        col.AddChild(head);
        _line = Sel.Label("", UiFonts.Regular, 12, UiTokens.Text2);
        _line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _line.MouseFilter = MouseFilterEnum.Ignore;
        _line.CustomMinimumSize = new Vector2(40, 0);
        col.AddChild(_line);
        _warning = Sel.Label("", UiFonts.Regular, 12, UiTokens.DangerText);
        _warning.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _warning.MouseFilter = MouseFilterEnum.Ignore;
        _warning.CustomMinimumSize = new Vector2(40, 0);
        col.AddChild(_warning);
        row.AddChild(col);
    }

    public void Set(string name, string line, string pill, Tone tone, string? warning)
    {
        Sel.SetText(_name, name);
        Sel.SetText(_line, line);
        _line.Visible = line.Length > 0;
        if (_pill.Text != pill) _pill.Text = pill;
        if (_pill.Tone != tone) _pill.Tone = tone;
        _warning.Visible = warning is not null;
        if (warning is not null) Sel.SetText(_warning, warning);
    }
}
