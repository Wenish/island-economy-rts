using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Game;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>F8. Display-only overlays are projected with the live camera, without altering paths or visibility.</summary>
public sealed partial class DebugPanel : Control
{
    private GameRoot _game = null!;
    private Label _stats = null!;
    private readonly OptionButton _overlay = new();
    private OptionButton? _target;
    private double _next;
    private readonly Label[] _legends = new Label[Enum.GetValues<Legend>().Length];
    private readonly LegendSighting?[] _sightings = new LegendSighting?[Enum.GetValues<Legend>().Length];
    private int _sightingLayout = int.MinValue;

    internal ShipArtPanel Ships { get; private set; } = null!;
    internal AudioDebugPanel? Audio { get; set; }

    public void Initialize(GameRoot game, MatchSession? session)
    {
        _game = game;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var frame = new PanelContainer();
        AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        frame.OffsetTop = 60;
        frame.OffsetBottom = -70;
        frame.OffsetRight = 366;
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        frame.AddChild(scroll);
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(body);
        void Button(string text, Action run)
        {
            var b = new Button { Text = text };
            b.Pressed += run;
            body.AddChild(b);
        }
        Button("Development, close with F8", Hide);
        Button("Audio debug", () => Audio?.Open());
        var atmosphere = new AtmospherePanel();
        body.AddChild(atmosphere);
        atmosphere.Initialize(game.Atmosphere, game.Driver.Sim.Map);
        body.AddChild(new HSeparator());
        Ships = new ShipArtPanel();
        body.AddChild(Ships);
        Ships.Initialize(game);
        body.AddChild(new HSeparator());
        body.AddChild(UiTheme.Label("Rare sightings (DD-171)", 15));
        foreach (var who in Enum.GetValues<Legend>())
        {
            body.AddChild(_legends[(int)who] = UiTheme.Label("", 13));
            Button(who == Legend.Bigfoot ? "Go to Bigfoot" : "Go to the sea monster", () =>
            {
                // The middle of its way.
                if (_sightings[(int)who] is not { } s || LegendSightings.At(s, (s.From + s.To) / 2) is not { } at) return;
                game.CameraRig.JumpTo(new Vector3((float)at.X, 0, (float)at.Y), 14f);
            });
        }
        body.AddChild(new HSeparator());
        foreach (var title in new[] { "No overlay", "Grid", "Territory", "Road access (green / red)", "Ship navigation", "Cart paths", "Trade links" })
            _overlay.AddItem(title);
        _overlay.ItemSelected += _ => QueueRedraw();
        body.AddChild(_overlay);
        body.AddChild(UiTheme.Label("Full map revealed. Save with F5 (host).", 13));
        var driver = game.Driver;
        if (driver.IsAuthoritative && driver.Sim.State.Match.DevMode)
        {
            var target = _target = new OptionButton();
            target.AddItem("Choose inventory", 0);
            body.AddChild(target);
            var goods = new OptionButton();
            foreach (var good in driver.Content.Goods) goods.AddItem(good.Name);
            body.AddChild(goods);
            Button("Add 20 goods", () => game.Actions.Try(new DevAddGoodsCommand(target.GetSelectedId(), driver.Content.Goods[goods.Selected].Id, 20)));
            Button("Add 1,000 coins", () => game.Actions.Try(new DevAddCoinsCommand(1000)));
            var ships = new OptionButton();
            foreach (var ship in driver.Content.Ships) ships.AddItem(ship.Name);
            body.AddChild(ships);
            Button("Spawn ship at view centre", () =>
            {
                var p = game.CameraRig.Focus;
                game.Actions.Try(new DevSpawnShipCommand(driver.Content.Ships[ships.Selected].Id, p.X, p.Z));
            });
            if (driver.Content.Units.Count > 0)
            {
                var units = new OptionButton();
                foreach (var unit in driver.Content.Units) units.AddItem(unit.Name);
                body.AddChild(units);
                var unitOwner = new OptionButton();
                foreach (var player in driver.Sim.State.Players.Values)
                    unitOwner.AddItem($"{player.Name} (#{player.Id})", player.Id);
                unitOwner.Select(Math.Max(0, unitOwner.GetItemIndex(driver.LocalPlayerId)));
                body.AddChild(unitOwner);
                void SpawnUnits(int count)
                {
                    var p = game.CameraRig.Focus;
                    game.Actions.Try(new DevSpawnUnitsCommand(
                        unitOwner.GetSelectedId(), driver.Content.Units[units.Selected].Id, count, p.X, p.Z));
                }
                var unitRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                var spawnOne = new Button { Text = "Spawn 1 unit", SizeFlagsHorizontal = SizeFlags.ExpandFill };
                spawnOne.Pressed += () => SpawnUnits(1);
                unitRow.AddChild(spawnOne);
                var spawnFive = new Button { Text = "Spawn 5 units", SizeFlagsHorizontal = SizeFlags.ExpandFill };
                spawnFive.Pressed += () => SpawnUnits(5);
                unitRow.AddChild(spawnFive);
                body.AddChild(unitRow);
            }
            Button("Spawn pirate crew", () => game.Actions.Try(new DevSpawnPirateCrewCommand()));
            if (session?.ScenarioId is { } id)
                Button("Restart scenario", () =>
                {
                    var error = MatchLauncher.StartScenario(GetTree(), id, session.ScenarioOptions);
                    if (error != null) game.Hud.Toast(error, Palette.UiText);
                });
        }
        _stats = UiTheme.Label("", 13);
        _stats.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_stats);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (_overlay.Selected != 0) QueueRedraw();
        if ((_next -= delta) > 0) return;
        _next = 0.5;
        QueueRedraw();
        var d = _game.Driver;
        var sim = d.Sim;
        var s = sim.State;
        if (_target != null && !_target.GetPopup().Visible)
        {
            var selected = _target.GetSelectedId();
            _target.Clear();
            _target.AddItem("Choose inventory", 0);
            foreach (var town in s.Settlements.Values.Where(t => t.OwnerId == d.LocalPlayerId))
                _target.AddItem(town.Name, town.Id);
            foreach (var ship in s.Ships.Values.Where(t => t.OwnerId == d.LocalPlayerId))
                _target.AddItem($"Ship #{ship.Id}", ship.Id);
            _target.Select(Math.Max(0, _target.GetItemIndex(selected)));
        }
        ShowSightings(sim);
        var nav = WaterNavigation.For(sim).Stats;
        var net = d.Client?.Stats ?? d.Host?.Stats;
        var entities = s.Buildings.Count + s.Ships.Count + s.Carts.Count + s.Traders.Count + s.TradeRoutes.Count +
            s.TransportJobs.Count + s.Settlements.Count + s.Roads.Count + s.Players.Count;
        var lines = new List<string>
        {
            $"{Engine.GetFramesPerSecond():0} FPS    {d.TicksPerSecondMeasured:0.0} {(d.Client is { Replica: null } ? "snapshots" : "ticks")}/s    #{s.Tick}",
            $"Mean {d.TickMsAvg:F2} ms    max {d.TickMsMax:F2} ms",
            $"{entities} entities    {s.Buildings.Count} buildings",
            $"{s.Buildings.Values.Count(b => b.Residence != null)} homes    {s.Buildings.Values.Sum(b => b.Residence?.Residents ?? 0)} residents",
            $"{s.Ships.Count} ships    {s.TransportJobs.Count} jobs    {s.TradeRoutes.Values.Count(r => !r.Paused && r.ShipIds.Count > 0)} active routes",
            $"Navigation requests {nav.RequestsTotal}    waiting {nav.PendingRequests}",
            $"Local net {FinanceRules.GetRates(sim, d.LocalPlayerId).Net:F1} coins/min"
        };
        if (net != null)
        {
            var rtt = d.Host?.Peers.Select(p => p.RttMs).DefaultIfEmpty(-1).Max() ?? net.RttMs;
            lines.Add($"RTT {rtt:F0} ms    snapshot {net.LastSnapshotBytes} B");
            if (d.Client is { } guest)
                lines.Add($"Replay {guest.ReplaySteps} steps    resyncs {guest.ResyncRequests}    snapshots {net.SnapshotsReceived}");
            if (d.Host is { } host)
                lines.Add($"Snapshot fallback: {host.Peers.Count(p => p.SnapshotOnly)} peers");
            lines.Add($"Sent {net.BytesSent} B    received {net.BytesReceived} B");
        }
        foreach (var settlement in s.Settlements.Values)
            lines.Add($"{settlement.Name}: " + string.Join(", ", settlement.Inventory.Select(k => $"{k.Key} {k.Value}")));
        var production = new Dictionary<string, double>();
        var consumption = new Dictionary<string, double>();
        foreach (var b in s.Buildings.Values)
        {
            if (b.Residence is { } home)
                foreach (var n in sim.Content.GetTier(home.TierId).Needs.Where(n => n.Kind == NeedKind.Good))
                    consumption[n.Target] = consumption.GetValueOrDefault(n.Target) + home.Residents * n.ConsumptionPerResidentPerMinute * home.NeedSatisfaction.GetValueOrDefault(n.Target);
            if (b.Status != ProductionStatus.Producing || sim.Content.GetBuilding(b.DefId).Recipe is not { } recipe) continue;
            var cycles = 60 * b.Efficiency / recipe.CycleSeconds;
            foreach (var g in recipe.Outputs) production[g.Resource] = production.GetValueOrDefault(g.Resource) + cycles * g.Amount;
            foreach (var g in recipe.Inputs) consumption[g.Resource] = consumption.GetValueOrDefault(g.Resource) + cycles * g.Amount;
        }
        lines.Add("Estimated production / use per minute");
        foreach (var g in sim.Content.Goods)
            lines.Add($"{g.Name}   {production.GetValueOrDefault(g.Id):F1} / {consumption.GetValueOrDefault(g.Id):F1}");
        foreach (var crew in s.PirateCrews)
        {
            var nest = crew.NestBuildingId != 0 ? PirateView.StageName(sim, crew) : "no nest";
            lines.Add($"{PirateView.CrewName(sim, crew.Id)}, {crew.Status}, {nest}, {crew.Treasury} coins, " +
                $"{s.Ships.Values.Count(x => x.OwnerId == crew.Id)} ships, {crew.DefeatCount} defeats, " +
                $"revier {crew.RevierIslands?.Count ?? 0} islands" +
                (crew.NoSiteReason != PirateNoSiteReason.None ? $", no site: {crew.NoSiteReason}" : ""));
        }
        foreach (var ai in s.AiStates.Values)
            lines.Add($"AI, {ai.Phase}\n" + string.Join("\n", ai.Log.TakeLast(5).Select(l => l.Text)));
        _stats.Text = string.Join("\n", lines);
    }

    /// <summary>When and where the next sighting of each is. Looked for again when one is over or the land has changed.</summary>
    private void ShowSightings(Simulation.GameSimulation sim)
    {
        var changed = _sightingLayout != _game.Driver.LayoutVersion;
        _sightingLayout = _game.Driver.LayoutVersion;
        foreach (var who in Enum.GetValues<Legend>())
        {
            ref var s = ref _sightings[(int)who];
            if (changed || s is null || s.To <= sim.CurrentTick) s = _game.Legends.Sightings.Next(sim, who, sim.CurrentTick);
            var wait = s is null ? 0 : (int)((s.From - sim.CurrentTick) / SimConstants.TicksPerSecond);
            _legends[(int)who].Text = $"{(who == Legend.Bigfoot ? "Bigfoot" : "Sea monster")}: " +
                (s is null || LegendSightings.At(s, (s.From + s.To) / 2) is not { } at ? "no place" : $"{(wait <= 0 ? "now" : $"in {wait / 60}:{wait % 60:00}")} at {at.X:0}, {at.Y:0}");
        }
    }

    public override void _Draw()
    {
        if (_overlay.Selected <= 0) return;
        var sim = _game.Driver.Sim;
        var s = sim.State;
        var camera = _game.CameraRig.Camera;
        Vector2 At(float x, float y) => camera.UnprojectPosition(new Vector3(x, TerrainHeights.LandLevel, y));
        Vector2 Centre(TilePos p) => At(p.X + .5f, p.Y + .5f);
        void Path(IEnumerable<TilePos> path, Color colour)
        {
            var points = path.Select(Centre).ToArray();
            if (points.Length > 1) DrawPolyline(points, colour, 2);
        }
        switch (_overlay.Selected)
        {
            case 1:
                for (int x = 0; x <= sim.Map.Width; x++) DrawLine(At(x, 0), At(x, sim.Map.Height), new Color(1,1,1,.23f));
                for (int y = 0; y <= sim.Map.Height; y++) DrawLine(At(0, y), At(sim.Map.Width, y), new Color(1,1,1,.23f));
                break;
            case 2:
                for (int i = 0; i < s.TerritorySettlement.Length; i++)
                    if (s.Settlements.TryGetValue(s.TerritorySettlement[i], out var owner))
                        DrawCircle(At(i % sim.Map.Width + .5f, i / sim.Map.Width + .5f), 3, Color.FromHsv(owner.OwnerId * .38f % 1, .85f, 1));
                break;
            case 3:
                foreach (var b in s.Buildings.Values) DrawCircle(Centre(b.Origin), 5, b.IsRoadConnected ? Colors.Lime : Colors.Red);
                break;
            case 4:
                foreach (var ship in s.Ships.Values) Path(ship.Path, Colors.Cyan);
                break;
            case 5:
                foreach (var cart in s.Carts.Values) Path(cart.Path, Colors.Yellow);
                break;
            case 6:
                foreach (var route in s.TradeRoutes.Values)
                {
                    var path = new List<TilePos>();
                    foreach (var stop in route.Stops)
                        if (MaritimeRules.TryGetHarbour(sim, stop.TargetId, out var port)) path.Add(port.DockTile);
                    if (path.Count > 1) path.Add(path[0]);
                    Path(path, Colors.Orange);
                }
                break;
        }
    }
}
