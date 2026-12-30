using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>End-to-end client test for the production chains scenario
/// (<c>-- --scenario chains --scenario-test [--screenshot=&lt;dir or png prefix&gt;]</c>). Runs the real match scene
/// at 4x for <see cref="GameSeconds"/> game seconds and checks: every end good produced for the human and the AI,
/// (tobacco products, spices and the DD-044 chains: hunting, wine, cotton, cocoa, clothes, weapons, gold and jewelry
/// included), tavern, school, citizen residences and every DD-044 producer per player,
/// carrier, stonemason and forester/farmer (DD-011) figures shown by the <see cref="BuildingRenderer"/>, a diagonal walker step (soft),
/// the weaver and stonemason building panels, no rejected AI commands and no simulation errors.
/// Windowed runs with <c>--screenshot</c> then save five PNGs with walkers outside and six of the build panel. Exit 0 on pass, 1 on failure.
/// Only the game speed is changed (through the normal command); everything else is read-only.</summary>
public sealed partial class ScenarioTest : Node
{
    private const double GameSeconds = 240;
    private const double TotalTimeout = 240;
    private const double ShotTimeout = 30; // real seconds at 4x, i.e. two weaver cycles

    /// <summary>End-of-chain processors and the good each must have produced (as ChainsScenarioTests).</summary>
    private static readonly (string Building, string Output)[] EndGoods =
    [
        ("weaver", "cloth"), ("stonemason", "bricks"), ("windmill", "flour"), ("bakery", "food"), ("butcher", "food"),
        ("iron_smelter", "iron"), ("tool_smith", "tools"), ("distillery", "alcohol"),
        ("tobacco_workshop", "tobacco_products"), ("spice_plantation", "spices"), ("hunting_lodge", "food"),
        ("vineyard", "alcohol"), ("cotton_plantation", "wool"), ("cocoa_plantation", "cocoa"), ("tailor", "clothes"),
        ("swordsmith", "swords"), ("gunsmith", "muskets"), ("cannon_foundry", "cannons"), ("gold_mine", "gold"),
        ("goldsmith", "jewelry"),
    ];

    /// <summary>Buildings each player must own at the start (DD-040 citizens package, DD-044 chains, DD-046 merchants
    /// and aristocrats with their public buildings).</summary>
    private static readonly string[] RequiredBuildings =
    [
        "tavern", "school", "citizen_residence", "tobacco_plantation", "hunting_lodge", "vineyard", "cotton_plantation",
        "cocoa_plantation", "tailor", "swordsmith", "gunsmith", "cannon_foundry", "gold_mine", "goldsmith",
        "church", "public_bath", "college", "theatre", "merchant_residence", "aristocrat_residence",
    ];

    private static readonly int[] Players = [1, 2];

    private GameRoot _root = null!;
    private BuildingRenderer _renderer = null!;
    private int _step;
    private double _stepTime, _total;
    private long _startTick;
    private bool _done;
    private readonly HashSet<(int Player, string Building)> _produced = new();
    private readonly Dictionary<(int Player, string Good), int> _startStock = new();
    private readonly Dictionary<(int Player, string Good), int> _maxStock = new();
    private readonly Dictionary<int, (double X, double Y)> _lastWalker = new();
    private readonly List<string> _rejected = new();
    /// <summary>DD-122: walkers shown in the last sample, and how often one came out of its building or went in.</summary>
    private readonly HashSet<int> _outside = new();
    private int _cameOut, _wentIn, _cartsDrawn;
    private readonly SortedSet<Trade> _trades = [];
    private bool _carrierSeen, _masonSeen, _harvesterSeen, _panelsChecked, _masonPanelOk;
    private double _nextPanelCheck;
    private string? _weaverCarrierLine;
    private int _sampleDiagonals, _pathDiagonals;
    private string _diagonalExample = "";
    private string? _shotBase;
    private int _shot;
    private readonly List<string> _shots = new();

    private GameSimulation Sim => _root.Driver.Sim;
    private int Local => _root.Driver.LocalPlayerId;
    private double Elapsed => (Sim.CurrentTick - _startTick) / (double)SimConstants.TicksPerSecond;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        _renderer = _root.GetNode<BuildingRenderer>("Buildings");
        _renderer.CullOffscreen = false;
        _root.Carts.Drawn = new();
        _root.Driver.EventRaised += OnEvent;
        GD.Print($"SCENARIO TEST: started ({LaunchOptions.Scenario})");
        if (LaunchOptions.ShotSize is { } size && DisplayServer.GetName() != "headless")
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(size);
            GetTree().Root.Size = size;
            AppSettings.ApplyUiScale(GetTree().Root);
        }
    }

    public override void _ExitTree()
    {
        if (_root?.Driver is { } d) d.EventRaised -= OnEvent;
    }

    private void OnEvent(SimEvent e)
    {
        if (e.Type == SimEventType.CommandRejected)
            _rejected.Add($"p{e.PlayerId} {e.CommandType}: {e.Reason} {e.Message}");
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        _stepTime += delta;
        _total += delta;
        if (_root.Driver.FatalError is { } err) { Fail("simulation error: " + err); return; }
        if (_total > TotalTimeout) { Fail($"total timeout in step {_step} after {Elapsed:0} game s"); return; }
        try
        {
            RunStep();
        }
        catch (Exception e)
        {
            Fail(e.ToString());
        }
    }

    private void RunStep()
    {
        switch (_step)
        {
            case 0: // let the scene settle, snapshot the start, speed up
                if (_stepTime < 0.5) return;
                if (LaunchOptions.Scenario != "chains" && LaunchOptions.Scenario != "9")
                    throw new InvalidOperationException($"--scenario-test supports only the chains scenario, got '{LaunchOptions.Scenario}'");
                if (Local != 1 || !Sim.State.AiStates.ContainsKey(2)) throw new InvalidOperationException("expected human player 1 and AI player 2");
                foreach (var pid in Players)
                foreach (var id in RequiredBuildings)
                    if (Find(pid, id) is null) throw new InvalidOperationException($"p{pid} has no {id}");
                foreach (var pid in Players)
                foreach (var (_, good) in EndGoods)
                    _startStock[(pid, good)] = _maxStock[(pid, good)] = Stock(pid, good);
                _startTick = Sim.CurrentTick;
                _root.Driver.SetSpeed(4);
                Next("scenario loaded, speed 4x");
                break;
            case 1: // run and sample
                Sample();
                if (!_panelsChecked && Elapsed >= 10) CheckPanels();
                if (Elapsed >= 20) CheckClearedGround();
                if (Elapsed < GameSeconds) return;
                Evaluate();
                Next($"ran {Elapsed:0} game s");
                break;
            case 2: // optional screenshots (windowed only)
                if (LaunchOptions.ScreenshotPath is not { } path || DisplayServer.GetName() == "headless")
                {
                    Finish();
                    return;
                }
                _shotBase ??= ShotBase(path);
                Sample();
                if (RunShots()) Finish();
                break;
        }
    }

    private void Next(string message)
    {
        GD.Print($"SCENARIO TEST: step {_step} ok - {message}");
        _step++;
        _stepTime = 0;
    }

    private int Stock(int pid, string good) =>
        Sim.State.Settlements.Values.Where(s => s.OwnerId == pid).Sum(s => s.GetAmount(good));

    private void Sample()
    {
        foreach (var key in _maxStock.Keys.ToList())
            _maxStock[key] = Math.Max(_maxStock[key], Stock(key.Player, key.Good));
        foreach (var at in _root.Carts.Drawn!)
        {
            _cartsDrawn++;
            CheckOutdoors(at, "cart");
        }
        foreach (var b in Sim.State.Buildings.Values)
        {
            foreach (var (building, good) in EndGoods)
                if (b.DefId == building && b.OutputStorage.TryGetValue(good, out var n) && n > 0) _produced.Add((b.OwnerId, building));

            CheckIndoors(b);
            (double X, double Y)? walker = null;
            if (b.CarrierPath is { } cp && CarrierRules.GetCarrier(Sim, b) is { } carrier)
            {
                walker = (carrier.X, carrier.Y);
                CountPathDiagonals(cp, b);
            }
            else if (b.QuarryId != 0 && b.QuarryPath is { Count: > 0 } qp && QuarryRules.GetWorker(Sim, b) is { Extracting: false } mason)
            {
                walker = (mason.X, mason.Y);
                CountPathDiagonals(qp, b);
            }
            else if (b.HarvestPath is { Count: > 0 } hp && HarvestRules.GetWorker(Sim, b) is { Extracting: false } harvester)
            {
                walker = (harvester.X, harvester.Y);
                CountPathDiagonals(hp, b);
            }
            if (walker is not { } w)
            {
                _lastWalker.Remove(b.Id);
                continue;
            }
            if (b.OwnerId == Local && _renderer.IsWorkerVisible(b.Id))
            {
                if (b.DefId == "stonemason") _masonSeen = true;
                else if (b.HarvestPath is { Count: > 0 }) _harvesterSeen = true;
                else _carrierSeen = true;
            }
            if (_lastWalker.TryGetValue(b.Id, out var last))
            {
                double dx = Math.Abs(w.X - last.X), dy = Math.Abs(w.Y - last.Y);
                if (dx > 0.02 && dy > 0.02 && dx < 2 * dy && dy < 2 * dx)
                {
                    if (_sampleDiagonals++ == 0) _diagonalExample = $"{b.DefId} {b.Id} p{b.OwnerId} ({last.X:0.00},{last.Y:0.00})->({w.X:0.00},{w.Y:0.00})";
                }
            }
            _lastWalker[b.Id] = w;
        }
    }

    // DD-122: no figure is drawn inside a building. Miners walk into the open tunnel of their own mine, fishers stand on their landing.
    private void CheckIndoors(BuildingState b)
    {
        if (_renderer.WorkerPosition(b.Id) is not { } at)
        {
            if (_outside.Remove(b.Id)) _wentIn++;
            return;
        }
        if (_outside.Add(b.Id)) _cameOut++;
        var def = Sim.Content.GetBuilding(b.DefId);
        var trade = WorkMotion.TradeOf(def);
        _trades.Add(trade);
        if (def.Mining is null && trade != Trade.Angler) CheckOutdoors(at, $"walker of {b.DefId} {b.Id}");
    }

    private void CheckOutdoors(Vector3 at, string who)
    {
        var tile = new TilePos(Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Z));
        if (Sim.Grid.BuildingAt(tile) != 0) throw new InvalidOperationException($"{who} is drawn inside a building at {at}");
    }

    private void CountPathDiagonals(List<TilePos> path, BuildingState b)
    {
        if (_pathDiagonals > 0) return;
        for (var i = 1; i < path.Count; i++)
            if (path[i].X != path[i - 1].X && path[i].Y != path[i - 1].Y)
            {
                _pathDiagonals++;
                return;
            }
    }

    // Weaver panel: sampled every few game seconds until it shows a carrier status line; stonemason panel once.
    private void CheckPanels()
    {
        if (Elapsed < _nextPanelCheck) return;
        _nextPanelCheck = Elapsed + 2;
        var weaver = Find(Local, "weaver") ?? throw new InvalidOperationException("no weaver for the local player");
        var panel = _root.Hud.BuildingPanel;
        _root.Selection.SelectBuilding(weaver.Id);
        panel.Visible = true;
        panel.Refresh();
        var text = panel.InfoText;
        var lines = text.Split('\n');
        if (!text.Contains("Catchment:", StringComparison.Ordinal))
            throw new InvalidOperationException("weaver panel shows no carrier catchment:\n" + text);
        // The hint must not claim "no source in reach" while a producer is inside the catchment (it may only
        // lack stock yet); the panel then says the carrier is waiting.
        if (lines.FirstOrDefault(l => l.Contains(" source in reach", StringComparison.Ordinal)) is { } hint
            && ProducerInReach(weaver, "wool"))
            throw new InvalidOperationException($"at {Elapsed:0} game s the weaver panel says '{StripBb(hint)}' although a wool producer is inside the catchment");
        if (_weaverCarrierLine is null && lines.FirstOrDefault(l => l.StartsWith("Carrier:", StringComparison.Ordinal)) is { } line)
            _weaverCarrierLine = line.Trim();
        if (!_masonPanelOk)
        {
            var mason = Find(Local, "stonemason") ?? throw new InvalidOperationException("no stonemason for the local player");
            _root.Selection.SelectBuilding(mason.Id);
            panel.Refresh();
            text = panel.InfoText;
            if (!text.Contains("Walking range:", StringComparison.Ordinal))
                throw new InvalidOperationException("stonemason panel shows no walking range:\n" + text);
            _masonPanelOk = true;
        }
        _root.Selection.Clear();
        CheckConstructionMenu();
        if (_weaverCarrierLine is not null && !_panelsChecked)
        {
            _panelsChecked = true;
            GD.Print($"SCENARIO TEST: panels ok at {Elapsed:0} game s - weaver '{_weaverCarrierLine}', stonemason walking range shown");
        }
    }

    private bool _menuChecked;

    /// <summary>H02 build panel (DD-086): on every tab the tab row and buttons fit the panel at the narrowest canvas
    /// (1280 x 720 = 1600 x 900 UI px, panel between selection panel and map cluster), the cards fit the 212 px
    /// height, every card has the design size, and each planting tool sits directly after the building that harvests
    /// it (DD-011). Windowed runs also check that the open panel stays inside the screen and off both side zones.</summary>
    private void CheckConstructionMenu()
    {
        if (_menuChecked) return;
        _menuChecked = true;
        var hud = _root.Hud;
        var narrow = BuildPanel.WidthFor(1600);
        foreach (var tab in hud.ConstructionTabs)
        {
            var (min, items) = hud.InspectConstructionTab(tab);
            if (min > narrow)
                throw new InvalidOperationException($"build panel tab row needs {min:0} px on {tab} but the panel is {narrow:0} px wide at 1600 x 900");
            if (items.Count == 0) throw new InvalidOperationException($"build panel tab {tab} has no cards");
            foreach (var card in hud.Construction.Cards)
                if (card.CustomMinimumSize != new Vector2(BuildPanelCard.CardWidth, BuildPanelCard.CardHeight))
                    throw new InvalidOperationException($"build card {card.Entry.Name} is {card.CustomMinimumSize}, expected 88 x 128");
            if (hud.Construction.ContentHeight > BuildPanel.PanelHeight)
                throw new InvalidOperationException($"build panel content needs {hud.Construction.ContentHeight:0} px on {tab}, the panel is {BuildPanel.PanelHeight} px high");
            if (tab != BuildingCategory.Production) continue;
            foreach (var def in Sim.Content.Buildings.Where(d => d.Category == tab && d.Harvest is not null && d.Placeable))
            {
                var at = items.ToList().IndexOf(def.Name);
                var expected = def.Harvest!.Target == HarvestTarget.Tree
                    ? "Tree"
                    : GameText.ResourceName(Sim, Sim.Content.FindCrop(def.Harvest.Crop!)!.Resource) + " Field";
                if (at < 0 || at + 1 >= items.Count || items[at + 1] != expected)
                    throw new InvalidOperationException($"'{expected}' is not next to {def.Name}: {string.Join(", ", items)}");
            }
        }
        hud.ShowConstructionTab(BuildingCategory.Production);
        var canvas = GetViewport().GetVisibleRect().Size;
        if (DisplayServer.GetName() != "headless" && canvas.X >= 1280)
        {
            hud.Construction.LayOut(canvas);
            var rect = new Rect2(hud.Construction.Position, hud.Construction.Size);
            if (rect.Position.X < BuildPanel.SelectionZone - 1 || rect.End.X > canvas.X - BuildPanel.MapZone + 1 || rect.Position.Y < 0)
                throw new InvalidOperationException($"build panel {rect} overlaps the selection panel or map cluster on a {canvas} canvas");
        }
        GD.Print($"SCENARIO TEST: build panel fits {narrow:0} px on {hud.ConstructionTabs.Count} tabs, planting tools next to their buildings");
    }

    private bool ProducerInReach(BuildingState processor, string resource)
    {
        var def = Sim.Content.GetBuilding(processor.DefId);
        foreach (var p in Sim.State.Buildings.Values)
        {
            if (p.SettlementId != processor.SettlementId || p.Id == processor.Id) continue;
            var pdef = Sim.Content.GetBuilding(p.DefId);
            if (pdef.Recipe is not { } r || !r.Outputs.Any(o => o.Resource == resource)) continue;
            var (w, h) = Footprint.RotatedSize(pdef.Footprint.Width, pdef.Footprint.Height, p.Rotation);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (CarrierRules.InReach(def, processor.Origin, processor.Rotation, p.Origin.Offset(x, y))) return true;
        }
        return false;
    }

    private static string StripBb(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\[/?color[^\]]*\]", "");

    // DD-014: clearing a natural tree turns its ground into grass (terrain chunk + minimap), replanting restores forest.
    private int _groundStage, _groundTile = -1, _groundRebuilds;
    private double _groundWait;

    private void CheckClearedGround()
    {
        if (_groundStage >= 3) return;
        var terrain = _root.GetNode<TerrainRenderer>("Terrain");
        var minimap = _root.Hud.Minimap;
        var driver = _root.Driver;
        switch (_groundStage)
        {
            case 0:
                for (var i = 0; i < Sim.Map.TileCount && _groundTile < 0; i++)
                {
                    var p = Sim.Map.PosOf(i);
                    if (Sim.Grid.IsStandingForest(i) && Sim.Grid.VegetationAt(i) is null && Sim.Grid.TerritoryOwnerAt(p) == Local
                        && Sim.Grid.IsFree(i)) _groundTile = i;
                }
                if (_groundTile < 0) throw new InvalidOperationException("no natural tree in own territory to clear");
                _groundRebuilds = terrain.RebuildCount;
                driver.Submit(new ClearVegetationCommand([Sim.Map.PosOf(_groundTile)]));
                _groundStage = 1;
                _groundWait = 0;
                return;
            case 1:
            case 2:
                _groundWait += GetProcessDeltaTime();
                if (_groundWait > 5) throw new InvalidOperationException($"ground of tile {Sim.Map.PosOf(_groundTile)} did not update (stage {_groundStage})");
                var cleared = _groundStage == 1;
                if (Sim.State.ClearedForestTiles.Contains(_groundTile) != cleared) return;
                if (terrain.RebuildCount == _groundRebuilds || minimap.ShowsClearedForest(_groundTile) != cleared) return;
                if (Sim.Grid.TerrainAt(_groundTile) != (cleared ? TerrainType.Grass : TerrainType.Forest))
                    throw new InvalidOperationException("effective terrain does not follow the cleared state");
                _groundRebuilds = terrain.RebuildCount;
                _groundWait = 0;
                if (cleared) driver.Submit(new PlantCommand([Sim.Map.PosOf(_groundTile)], null));
                else GD.Print($"SCENARIO TEST: cleared forest at {Sim.Map.PosOf(_groundTile)} turned to grass and back to forest after replanting");
                _groundStage++;
                return;
        }
    }

    private void Evaluate()
    {
        if (_groundStage < 3) throw new InvalidOperationException($"cleared ground check unfinished (stage {_groundStage})");
        var missing = new List<string>();
        foreach (var pid in Players)
        foreach (var (building, good) in EndGoods)
        {
            if (_produced.Contains((pid, building))) continue;
            if (_maxStock[(pid, good)] > _startStock[(pid, good)]) continue; // collected before a sample saw it
            missing.Add($"p{pid} {building}->{good}");
        }
        if (missing.Count > 0) throw new InvalidOperationException("no production in " + GameSeconds + " game s: " + string.Join(", ", missing));
        var puffs = _root.GetNode<PuffRenderer>("Puffs").Count;
        if (_cameOut == 0 || _wentIn == 0 || _cartsDrawn == 0 || puffs == 0)
            throw new InvalidOperationException($"figures at the doorstep: {_cameOut} came out, {_wentIn} went in, {_cartsDrawn} carts drawn, {puffs} puffs");
        GD.Print($"SCENARIO TEST: doorstep - {_cameOut} walkers came out, {_wentIn} went in, {puffs} puffs, none inside a building, {_root.Felling.Toppled} trees toppled, out were {string.Join(", ", _trades)}");
        if (!_carrierSeen) throw new InvalidOperationException("no processor carrier figure was ever visible in BuildingRenderer");
        if (!_masonSeen) throw new InvalidOperationException("no stonemason figure was ever visible in BuildingRenderer");
        foreach (var trade in new[] { Trade.Angler, Trade.Hunter, Trade.Woodcutter, Trade.Mason, Trade.Miner })
            if (!_trades.Contains(trade)) throw new InvalidOperationException($"no {trade} was ever visible (DD-124), only {string.Join(", ", _trades)}");
        var withBoat = Sim.State.Buildings.Values.Count(b => WorkMotion.TradeOf(Sim.Content.GetBuilding(b.DefId)) == Trade.Angler && Simulation.Systems.FishingTrips.HasBoat(b));
        var boatsOut = _root.GetNode<FishingBoats>("FishingBoats").Out.Count;
        if (withBoat > 0 && boatsOut == 0) throw new InvalidOperationException($"none of {withBoat} fishing boats ever left the landing (DD-151)");
        GD.Print($"SCENARIO TEST: {boatsOut} of {withBoat} fishing boats went out");
        if (_root.Felling.Toppled == 0) throw new InvalidOperationException("no tree toppled under the axe of a woodcutter in view (DD-124)");
        if (!_harvesterSeen) throw new InvalidOperationException("no forester/farmer figure (DD-011) was ever visible in BuildingRenderer");
        if (!_panelsChecked)
            throw new InvalidOperationException(_masonPanelOk ? "weaver panel never showed a carrier status line" : "building panels not checked");
        var ai = Sim.State.AiStates[2];
        if (ai.CommandsRejected != 0 || _rejected.Count > 0)
            throw new InvalidOperationException($"rejected commands (AI counter {ai.CommandsRejected}): " + string.Join("; ", _rejected.Take(5)));
        if (ai.Decisions == 0) throw new InvalidOperationException("AI made no decisions");
        foreach (var pid in Players)
            if (!Sim.State.Buildings.Values.Any(b => b.OwnerId == pid && b.Residence is { TierId: "citizens" }))
                throw new InvalidOperationException($"p{pid} has no citizen residence any more");
        if (_sampleDiagonals == 0)
            GD.Print($"SCENARIO TEST: warning - no diagonal walker step seen in samples (paths with diagonal steps: {_pathDiagonals})");
        else GD.Print($"SCENARIO TEST: diagonal steps sampled {_sampleDiagonals}, e.g. {_diagonalExample}");
        foreach (var pid in Players)
            GD.Print($"SCENARIO TEST: p{pid} stock " + string.Join(" ", EndGoods.Select(g => g.Output).Distinct()
                .Select(g => $"{g} {_startStock[(pid, g)]}->{Stock(pid, g)}")));
    }

    private BuildingState? Find(int pid, string defId) =>
        Sim.State.Buildings.Values.Where(b => b.OwnerId == pid && b.DefId == defId).OrderBy(b => b.Id).FirstOrDefault();

    private Vector3 Centre(BuildingState b)
    {
        var def = Sim.Content.GetBuilding(b.DefId);
        var (cx, cy) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3((float)cx, 0, (float)cy);
    }

    private static string ShotBase(string path)
    {
        if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return path[..^4] + "_";
        System.IO.Directory.CreateDirectory(path);
        return System.IO.Path.Combine(path, "chains_");
    }

    // Shot plan: name, buildings whose walker must be outside, camera focus buildings, zoom.
    private (string Name, string[] Walkers, string[] Focus, int Player, float Zoom) ShotPlan(int i) => i switch
    {
        0 => ("weaver", ["weaver"], ["weaver", "sheep_farm"], 1, 16f),
        1 => ("quarry", ["stonemason"], ["quarry", "stonemason"], 1, 16f),
        2 => ("food", ["grain_farm", "windmill", "bakery"], ["grain_farm", "windmill", "bakery"], 1, 20f),
        3 => ("forester", ["forester"], ["forester"], 1, 12f),
        4 => ("ai_island", ["weaver", "stonemason", "windmill", "bakery", "butcher"], ["marketplace", "weaver", "quarry"], 2, 30f),
        // H02, H02b, H03: build panel with a building tooltip, pinned panel while placing, info card and badges.
        5 => ("build_panel", [], ["weaver", "sheep_farm"], 1, 16f),
        6 => ("build_placing", [], ["weaver", "sheep_farm"], 1, 16f),
        7 => ("build_cursor", [], ["weaver", "sheep_farm"], 1, 16f),
        // DD-127: locked cards with the unlock progress, full and compact tooltip, and the Monument.
        8 => ("build_locked", [], ["weaver", "sheep_farm"], 1, 16f),
        9 => ("build_locked_placing", [], ["weaver", "sheep_farm"], 1, 16f),
        _ => ("build_locked_monument", [], ["weaver", "sheep_farm"], 1, 16f),
    };

    private double _shotWait;
    private bool _framed;

    private const int ShotCount = 11;
    private const int FirstUiShot = 5;
    private bool _uiPrepared;
    private bool _pinnedBefore;

    /// <summary>Takes the screenshots in turn; returns true when all are done.</summary>
    private bool RunShots()
    {
        if (_shot >= ShotCount) return true;
        var plan = ShotPlan(_shot);
        if (!_framed)
        {
            var focus = plan.Focus.Select(id => Find(plan.Player, id)).OfType<BuildingState>().Select(Centre).ToList();
            if (focus.Count == 0) throw new InvalidOperationException($"nothing to frame for shot {plan.Name}");
            var c = focus.Aggregate(Vector3.Zero, (a, v) => a + v) / focus.Count;
            _root.CameraRig.JumpTo(c, plan.Zoom);
            _framed = true;
            _shotWait = 0;
            _stepTime = 0;
            return false;
        }
        _shotWait += GetProcessDeltaTime();
        if (_stepTime < 1.0) return false; // camera settles
        if (_shot >= FirstUiShot && !_uiPrepared)
        {
            PrepareUiShot(_shot);
            _uiPrepared = true;
            _stepTime = 0.2; // layout and tooltips settle
            return false;
        }
        var outside = plan.Walkers.Length == 0 ||
            Sim.State.Buildings.Values.Any(b => b.OwnerId == plan.Player && plan.Walkers.Contains(b.DefId) && WalkerOutside(b));
        if (!outside && _shotWait < ShotTimeout) return false;
        var file = _shotBase + $"{_shot + 1}_{plan.Name}.png";
        using (var image = GetViewport().GetTexture().GetImage())
        {
            var err = image.SavePng(file);
            if (err != Error.Ok) throw new System.IO.IOException($"could not save screenshot {file}: {err}");
        }
        _shots.Add(file);
        GD.Print($"SCENARIO TEST: screenshot {file}{(outside ? "" : " (no walker outside within timeout)")}");
        _shot++;
        _framed = false;
        _uiPrepared = false;
        if (_shot >= ShotCount) CleanupUiShots();
        return _shot >= ShotCount;
    }

    /// <summary>Sets up the build panel screenshots (only UI state and the tool preview, no commands).</summary>
    private void PrepareUiShot(int shot)
    {
        var hud = _root.Hud;
        var tool = _root.Tool;
        if (shot == FirstUiShot) _pinnedBefore = hud.Construction.Pinned;
        tool.ForcedHover = null;
        tool.Cancel();
        hud.ShowConstructionTab(BuildingCategory.Production);
        switch (shot - FirstUiShot)
        {
            case 0: // H02: panel open, building tooltip of the Weaver
                hud.Construction.Pinned = false;
                if (!hud.BuildMenuOpen) hud.ToggleBuildMenu();
                hud.Construction.PreviewTooltip("weaver");
                break;
            case 1: // H02b: pinned panel while placing, compact tooltip of the Sheep Farm
            case 2: // H03: placing with the info card and producer badges
            {
                var spot = WeaverSpot() ?? throw new InvalidOperationException("no free weaver spot near a sheep farm for the screenshot");
                // H03 zooms out so the dashed carrier reach outline is in view, not only its inside.
                _root.CameraRig.JumpTo(new Vector3(spot.X + 1, 0, spot.Y + 1), shot - FirstUiShot == 2 ? 34f : 16f);
                hud.Construction.Pinned = shot - FirstUiShot == 1;
                if (shot - FirstUiShot == 1 && !hud.BuildMenuOpen) hud.ToggleBuildMenu();
                if (shot - FirstUiShot == 2 && hud.BuildMenuOpen) hud.ToggleBuildMenu();
                tool.SelectBuilding("weaver");
                tool.ForcedHover = spot;
                if (shot - FirstUiShot == 1) hud.Construction.PreviewTooltip("sheep_farm");
                break;
            }
            case 3 or 4 or 5: // DD-127: a locked building, also while placing another one
            {
                var id = shot - FirstUiShot == 5 ? "monument" : "cathedral";
                hud.Construction.Pinned = true;
                if (!hud.BuildMenuOpen) hud.ToggleBuildMenu();
                if (shot - FirstUiShot == 4) tool.SelectBuilding("weaver");
                hud.ShowConstructionTab(Sim.Content.GetBuilding(id).Category);
                hud.Construction.PreviewTooltip(id);
                break;
            }
        }
    }

    private void CleanupUiShots()
    {
        var hud = _root.Hud;
        _root.Tool.ForcedHover = null;
        _root.Tool.Cancel();
        hud.Construction.CloseTooltip();
        if (hud.BuildMenuOpen) hud.ToggleBuildMenu();
        hud.Construction.Pinned = _pinnedBefore;
    }

    /// <summary>A free 2 x 2 weaver site of the local player next to a sheep farm (preview only).</summary>
    private TilePos? WeaverSpot()
    {
        var farm = Find(Local, "sheep_farm");
        if (farm is null) return null;
        var preview = new PlacementPreview();
        var origins = new List<TilePos>(1);
        for (var r = 3; r <= 8; r++)
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
            origins.Clear();
            origins.Add(farm.Origin.Offset(dx, dy));
            PlacementCheck.CheckBuildings(Sim, Local, "weaver", origins, 0, preview);
            if (preview.AllValid && preview.WouldBeConnected) return origins[0];
        }
        for (var r = 3; r <= 8; r++)
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            origins.Clear();
            origins.Add(farm.Origin.Offset(dx, dy));
            PlacementCheck.CheckBuildings(Sim, Local, "weaver", origins, 0, preview);
            if (preview.AllValid) return origins[0];
        }
        return null;
    }

    private bool WalkerOutside(BuildingState b) =>
        (b.CarrierPath is not null && CarrierRules.GetCarrier(Sim, b) is not null) ||
        (b.QuarryId != 0 && b.QuarryPath is { Count: > 0 } && QuarryRules.GetWorker(Sim, b) is not null) ||
        (b.HarvestPath is { Count: > 0 } && HarvestRules.GetWorker(Sim, b) is not null);

    private void Finish()
    {
        _done = true;
        var ai = Sim.State.AiStates[2];
        GD.Print($"SCENARIO TEST PASSED (chains, {Elapsed:0} game s, tick {Sim.CurrentTick}, {_produced.Count} producer kinds, " +
            $"carrier+mason+harvester visible, diagonal samples {_sampleDiagonals}, AI decisions {ai.Decisions} commands {ai.CommandsIssued}, screenshots {_shots.Count}, " +
            $"cleared forest {Sim.State.ClearedForestTiles.Count} terrain chunk rebuilds {_root.GetNode<IslandEconomyRTS.Client.World.TerrainRenderer>("Terrain").RebuildCount})");
        var tree = GetTree();
        MatchLauncher.ReturnToMenu(tree);
        tree.CreateTimer(0.4).Timeout += () => tree.Quit();
    }

    private void Fail(string message)
    {
        _done = true;
        GD.PushError($"SCENARIO TEST FAILED: {message}");
        GD.Print($"SCENARIO TEST FAILED: {message}");
        GetTree().Quit(1);
    }
}
