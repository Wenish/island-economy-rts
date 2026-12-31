using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev screenshots of the selection panels (<c>--scenario chains --selection-shots --screenshot=&lt;dir&gt;</c>,
/// windowed): lets the match run a few seconds at 4x, then selects a weaver, a house, all houses of that tier, the
/// Trading Post (also while placing a building), the Free Trader harbour from two sides, a ship, own units and a market cart where they exist, saves <c>sel_&lt;name&gt;.png</c> for each and
/// quits. Presentation only; the only command is one market cart request when the player has none.</summary>
public sealed partial class SelectionShots : Node
{
    private readonly List<(string Name, Func<bool> Select)> _shots = [];
    private GameRoot _root = null!;
    private int _index = -1;
    private double _wait;
    private bool _cartRequested;

    private Simulation.GameSimulation Sim => _root.Driver.Sim;
    private int Local => _root.Driver.LocalPlayerId;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        _root.Driver.SetSpeed(4);
        _shots.Add(("production", () => Building(b => b.DefId == "weaver") || Building(b => Sim.Content.GetBuilding(b.DefId).Recipe is { Inputs.Count: > 0 })));
        _shots.Add(("residence", () => Building(b => Sim.Content.GetBuilding(b.DefId).IsResidence)));
        _shots.Add(("residences", Houses));
        _shots.Add(("tradingpost", () => Building(b => Sim.Content.GetBuilding(b.DefId).IsSettlementCore)));
        _shots.Add(("tradingpost_placing", PlacingAtTradingPost));
        foreach (var id in new[] { "chapel", "marketplace", "fire_station" })
        {
            _shots.Add((id, () => Building(b => b.DefId == id)));
            _shots.Add((id + "_placing", () => PlacingBesideRoad(id)));
        }
        foreach (var id in new[] { "wall", "palisade", "watchtower" }) _shots.Add((id + "_shore", () => PlacingOnShore(id)));
        _shots.Add(("trader", () => Trader(0)));
        _shots.Add(("_turn", () => Trader(2)));
        _shots.Add(("trader_behind", () => Trader(0)));
        _shots.Add(("_turn_back", () => Trader(2)));
        _shots.Add(("ship", Ship));
        _shots.Add(("units", Units));
        _shots.Add(("cart", Cart));
        _wait = 12.0;
    }

    private bool Building(Func<Simulation.State.BuildingState, bool> match)
    {
        var b = Sim.State.Buildings.Values.Where(x => x.OwnerId == Local && !x.IsRuin && match(x)).OrderBy(x => x.Id).FirstOrDefault();
        if (b is null) return false;
        _root.Selection.SelectBuilding(b.Id);
        _root.CameraRig.JumpTo(new Vector3(b.Origin.X + 0.5f, 0, b.Origin.Y + 0.5f), null);
        return true;
    }

    /// <summary>Tallest panel together with the placement info card: both must stay readable (preview only).</summary>
    private bool PlacingAtTradingPost()
    {
        var core = Sim.State.Buildings.Values.Where(x => x.OwnerId == Local && Sim.Content.GetBuilding(x.DefId).IsSettlementCore).OrderBy(x => x.Id).FirstOrDefault();
        if (core is null) return false;
        _root.Selection.SelectBuilding(core.Id);
        _root.Tool.SelectBuilding("weaver");
        _root.Tool.ForcedHover = core.Origin;
        return true;
    }

    /// <summary>DD-099: a service building over a free site by the road near the houses, with the houses it would serve.</summary>
    private bool PlacingBesideRoad(string id)
    {
        var houses = Sim.State.Buildings.Values.Where(x => x.OwnerId == Local && Sim.Content.GetBuilding(x.DefId).IsResidence).ToList();
        if (houses.Count == 0) return false;
        var middle = houses.OrderBy(x => x.Id).First().Origin;
        _root.Tool.SelectBuilding(id);
        if (_root.Tool.BuildingId != id) return false;
        for (var r = 0; r < 24; r++)
        for (var y = -r; y <= r; y++)
        for (var x = -r; x <= r; x++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(y)) != r) continue;
            var at = middle.Offset(x, y);
            if (!Sim.Map.InBounds(at)) continue;
            _root.Tool.ForcedHover = at;
            _root.Tool._Process(0);
            if (!_root.Tool.TooltipOk || _root.Tool.PreviewReach.Served == 0) continue;
            _root.CameraRig.JumpTo(new Vector3(at.X + 0.5f, 0, at.Y + 0.5f), null);
            GD.Print($"SELECTION SHOTS: {id} at {at} serves {_root.Tool.PreviewReach}");
            return true;
        }
        return false;
    }

    /// <summary>DD-158: a wall or tower over free shore, with the masonry it will stand on.</summary>
    private bool PlacingOnShore(string id)
    {
        _root.Tool.SelectBuilding(id);
        if (_root.Tool.BuildingId != id) return false;
        for (var i = 0; i < Sim.Map.TileCount; i++)
        {
            var at = Sim.Map.PosOf(i);
            if (Sim.Map.GetTerrain(at) != Simulation.World.TerrainType.Beach || !Sim.Map.IsCoastal(at) || Sim.Grid.TerritoryOwnerAt(at) != Local) continue;
            _root.Tool.ForcedHover = at;
            _root.Tool._Process(0);
            if (!_root.Tool.TooltipOk) continue;
            _root.CameraRig.JumpTo(new Vector3(at.X + 0.5f, 0, at.Y + 0.5f), 10f);
            GD.Print($"SELECTION SHOTS: {id} on the shore at {at}");
            return true;
        }
        return false;
    }

    private bool Houses()
    {
        var houses = Sim.State.Buildings.Values.Where(x => x.OwnerId == Local && Sim.Content.GetBuilding(x.DefId).IsResidence)
            .GroupBy(x => x.DefId).OrderByDescending(g => g.Count()).FirstOrDefault();
        if (houses is null || houses.Count() < 2) return false;
        _root.Selection.SelectBuildings(houses.OrderBy(x => x.Id).Select(x => x.Id).ToList());
        return true;
    }

    private bool Trader(int turns)
    {
        if (Sim.State.Traders.Values.FirstOrDefault() is not { } trader || _root.SelectTool.Traders?.HousePosition(trader.Id) is not { } at) return false;
        _root.Selection.SelectTrader(trader.Id);
        for (var i = 0; i < turns; i++) _root.CameraRig.Rotate90(1);
        // The trader window would cover the harbour.
        _root.Hud.Visible = false;
        _root.CameraRig.JumpTo(at, 14f);
        return true;
    }

    private bool Ship()
    {
        var ship = Sim.State.Ships.Values.Where(x => x.OwnerId == Local).OrderBy(x => x.DockedAtId == 0).ThenBy(x => x.Id).FirstOrDefault();
        if (ship is null) return false;
        _root.Selection.SelectShip(ship.Id);
        _root.CameraRig.JumpTo(new Vector3((float)ship.X, 0, (float)ship.Y), null);
        return true;
    }

    private bool Units()
    {
        var units = Sim.State.Units.Values.Where(x => x.OwnerId == Local && x.EmbarkedShipId == 0).OrderBy(x => x.Id).Take(12).ToList();
        if (units.Count == 0) return false;
        _root.Selection.SelectUnits(units.Select(x => x.Id), add: false);
        _root.CameraRig.JumpTo(new Vector3((float)units[0].X, 0, (float)units[0].Y), null);
        return true;
    }

    private bool Cart()
    {
        var cart = Sim.State.MarketCarts.Values.Where(x => x.OwnerId == Local).OrderBy(x => x.Id).FirstOrDefault();
        if (cart is null)
        {
            // Asks the Trading Post for a cart once (a normal player command), the next pass shows it.
            if (_cartRequested) return false;
            _cartRequested = true;
            var core = Sim.State.Buildings.Values.Where(x => x.OwnerId == Local && Sim.Content.GetBuilding(x.DefId).IsSettlementCore).OrderBy(x => x.Id).FirstOrDefault();
            if (core is null || !_root.Actions.RequestMarketCart(core.Id)) return false;
            _shots.Add(("_wait", () => true));
            _shots.Add(("cart", Cart));
            return false;
        }
        _root.Selection.SelectMarketCart(cart.Id);
        return true;
    }

    public override void _Process(double delta)
    {
        _wait -= delta;
        if (_wait > 0) return;
        if (_index >= 0 && !_shots[_index].Name.StartsWith('_') && LaunchOptions.ScreenshotPath is { } dir && DisplayServer.GetName() != "headless")
        {
            var path = System.IO.Path.Combine(dir, $"sel_{_shots[_index].Name}.png");
            System.IO.Directory.CreateDirectory(dir);
            using var image = GetViewport().GetTexture().GetImage();
            GD.Print($"SELECTION SHOTS: {path} ({image.SavePng(path)})");
            if (OS.GetCmdlineUserArgs().Contains("--verbose-shots"))
                GD.Print(_shots[_index].Name switch
                {
                    "ship" => _root.Hud.ShipPanel.InfoText,
                    "units" => _root.Hud.UnitPanel.InfoText,
                    "cart" => _root.Hud.MarketCartPanel.InfoText,
                    _ => _root.Hud.BuildingPanel.InfoText,
                });
        }
        if (_index == -1) _root.Driver.SetSpeed(1);
        while (++_index < _shots.Count)
        {
            _root.Tool.ForcedHover = null;
            _root.Tool.Cancel();
            _root.Selection.Clear();
            _root.Hud.Visible = true;
            if (_shots[_index].Select()) break;
            GD.Print($"SELECTION SHOTS: no {_shots[_index].Name}, skipped");
        }
        if (_index >= _shots.Count)
        {
            GetTree().Quit();
            return;
        }
        _wait = 1.5;
    }
}
