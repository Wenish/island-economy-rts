using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Root of the match scene: wires the local sim driver, world renderers, camera, build tool and HUD.</summary>
public sealed partial class GameRoot : Node3D
{
    public SimDriver Driver { get; private set; } = null!;
    public BuildTool Tool { get; private set; } = null!;
    public CameraRig CameraRig { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;
    public Selection Selection { get; } = new();
    public ShipRenderer Ships { get; private set; } = null!;
    internal ImpactRenderer Impacts { get; private set; } = null!;
    internal ProjectileRenderer Projectiles { get; private set; } = null!;
    public CartRenderer Carts { get; private set; } = null!;
    public MarketCartRenderer MarketCarts { get; private set; } = null!;
    public HerdRenderer Herds { get; private set; } = null!;
    public ResidentRenderer Residents { get; private set; } = null!;
    public FieldCatRenderer Cats { get; private set; } = null!;
    public LegendRenderer Legends { get; private set; } = null!;
    public FellingRenderer Felling { get; private set; } = null!;
    public UnitRenderer Units { get; private set; } = null!;
    public SelectionTool SelectTool { get; private set; } = null!;
    public UiActions Actions { get; private set; } = null!;
    public Atmosphere Atmosphere { get; private set; } = null!;
    /// <summary>DD-135; null in headless and automated runs.</summary>
    public WorldAudio? WorldAudio { get; private set; }
    /// <summary>F10 (DD-131); null in runs without UI.</summary>
    public HiddenUi? HiddenUi { get; private set; }
    /// <summary>F6 (DD-170); null in runs without UI.</summary>
    public PhotoMode? PhotoMode { get; private set; }

    private int _cycleIndex = -1;

    public override void _Ready()
    {
        ClientProfile.Begin();
        var session = MatchLauncher.Take();
        Driver = new SimDriver { Name = "SimDriver" };
        if (session?.Client is { } client) Driver.InitializeClient(client, MatchLauncher.Content);
        else if (session?.Host is { } host) Driver.InitializeHost(host);
        else
        {
            var game = session?.Sim ?? GameSimulation.CreateNew(ContentLoader.Default, MatchConfigs.QuickPlay());
            Driver.Initialize(game, session?.LocalPlayerId ?? MatchLauncher.FirstHuman(game));
        }
        var sim = Driver.Sim;
        var local = Driver.LocalPlayerId;
        AddChild(Driver);
        if (LaunchOptions.Freeze) Driver.ProcessMode = ProcessModeEnum.Disabled;
        ClientProfile.Mark($"driver ({sim.Map.Width}x{sim.Map.Height})");
        LoadingScreen.Step(0.25f, "Shaping the coast");

        SetupEnvironment();
        var heights = new TerrainHeights(sim.Map);
        ClientProfile.Mark("heights");
        var terrain = new TerrainRenderer { Name = "Terrain" };
        AddChild(terrain);
        terrain.Initialize(Driver, heights);
        ClientProfile.Mark("terrain + water");
        LoadingScreen.Step(0.45f, "Planting the forests");

        var nature = new NatureRenderer { Name = "Nature" };
        AddChild(nature);
        nature.Initialize(Driver, heights);
        ClientProfile.Mark("nature");
        LoadingScreen.Step(0.65f, "Raising the towns");
        var roads = new RoadRenderer { Name = "Roads" };
        AddChild(roads);
        roads.Initialize(Driver, heights);
        var puffs = new PuffRenderer { Name = "Puffs" };
        AddChild(puffs);
        puffs.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab == "doorstep") ArtLab.ShowPuffs(sim, puffs, heights);
        var wildlife = new WildlifeRenderer { Name = "Wildlife", Puffs = puffs };
        AddChild(wildlife);
        wildlife.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab?.StartsWith("wildlife", StringComparison.Ordinal) == true) ArtLab.ShowWildlife(sim, wildlife);
        Felling = new FellingRenderer { Name = "Felling", Puffs = puffs };
        Impacts = new ImpactRenderer { Name = "Impacts" };
        AddChild(Impacts);
        Impacts.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab == "impacts") ArtLab.ShowImpacts(Impacts, heights);
        var buildings = new BuildingRenderer { Name = "Buildings", Puffs = puffs, Wild = wildlife, Felling = Felling, Spray = new SprayRenderer { Name = "Spray" }, Boats = new FishingBoats() };
        AddChild(buildings);
        buildings.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab?.StartsWith("fishing:", StringComparison.Ordinal) == true) ArtLab.ShowGiveWay(sim, buildings.Boats);
        AddChild(buildings.Spray); // after the buildings, whose fire carts report to it
        buildings.Spray.Initialize(heights);
        AddChild(Felling); // after the buildings, whose woodcutters report to it
        Felling.Initialize(Driver, heights, nature);
        if (LaunchOptions.ArtLab == "workers") ArtLab.ShowFalls(sim, Felling);
        var smoke = new SmokeRenderer { Name = "Smoke" };
        AddChild(smoke);
        smoke.Initialize(Driver, heights);
        var ambient = new AmbientRenderer { Name = "Ambient" };
        AddChild(ambient);
        ambient.Initialize(Driver);
        Herds = new HerdRenderer { Name = "Herds", Puffs = puffs };
        AddChild(Herds);
        Herds.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab == "herds") ArtLab.ShowShearing(Herds);
        Residents = new ResidentRenderer { Name = "Residents", Puffs = puffs };
        AddChild(Residents);
        Residents.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab?.StartsWith("residents", StringComparison.Ordinal) == true) ArtLab.ShowResidents(sim, Residents);
        Cats = new FieldCatRenderer { Name = "Cats", Puffs = puffs };
        AddChild(Cats);
        Cats.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab?.StartsWith("cats", StringComparison.Ordinal) == true) ArtLab.ShowCats(Cats);
        Legends = new LegendRenderer { Name = "Legends", Puffs = puffs, Water = buildings.Boats }; // before the ships, which draw the foam
        AddChild(Legends);
        Legends.Initialize(Driver, heights);
        if (LaunchOptions.ArtLab?.StartsWith("legends", StringComparison.Ordinal) == true) ArtLab.ShowLegends(Legends);
        var territory = new TerritoryRenderer { Name = "Territory" };
        AddChild(territory);
        territory.Initialize(Driver, heights, local);
        var pirateZones = new PirateZoneRenderer { Name = "PirateZones" };
        AddChild(pirateZones);
        pirateZones.Initialize(Driver);
        ClientProfile.Mark("roads, buildings, territory");
        LoadingScreen.Step(0.85f, "Setting sail");
        Ships = new ShipRenderer { Name = "Ships", Impacts = Impacts, Boats = buildings.Boats }; // after the buildings, whose fishers report their boats
        AddChild(Ships);
        Ships.Initialize(Driver, Selection);
        Carts = new CartRenderer { Name = "Carts", Puffs = puffs };
        AddChild(Carts);
        Carts.Initialize(Driver, heights);
        MarketCarts = new MarketCartRenderer { Name = "MarketCarts", Puffs = puffs };
        AddChild(MarketCarts);
        MarketCarts.Initialize(Driver, heights);
        Units = new UnitRenderer { Name = "Units", Puffs = puffs };
        AddChild(Units);
        Units.Initialize(Driver, heights);
        Projectiles = new ProjectileRenderer { Name = "Projectiles", Puffs = puffs, Effects = Impacts };
        AddChild(Projectiles);
        Projectiles.Initialize(Driver, heights, Units, Ships);
        var traders = new TraderRenderer { Name = "Traders" };
        AddChild(traders);
        traders.Initialize(sim, heights);
        var markers = new SelectionRenderer { Name = "SelectionMarkers" };
        AddChild(markers);
        markers.Initialize(Driver, Selection, Ships, heights);
        markers.Units = Units;
        markers.MarketCarts = MarketCarts;
        markers.Traders = traders;
        AddChild(new SoundFx { Name = "SoundFx" });
        Actions = new UiActions(Driver);

        CameraRig = new CameraRig { Name = "CameraRig" };
        AddChild(CameraRig);
        CameraRig.Heights = heights;
        CameraRig.SetBounds(Vector2.Zero, new Vector2(sim.Map.Width, sim.Map.Height));
        if (ScenarioCatalog.OpeningView(sim) is { } view) CameraRig.JumpTo(new Vector3((float)view.X, 0, (float)view.Y), (float)view.Zoom);
        else CameraRig.JumpTo(HomePosition(), 26f);
        Atmosphere = new Atmosphere { Name = "Atmosphere" };
        AddChild(Atmosphere);
        Atmosphere.Initialize(Driver, CameraRig);
        Ships.Air = Atmosphere;
        buildings.Boats.Air = Atmosphere;
        Residents.Air = Atmosphere;
        Cats.Air = Atmosphere;

        // Added after the camera so it receives unhandled input first (rotation modifier + wheel).
        Tool = new BuildTool { Name = "BuildTool" };
        AddChild(Tool);
        Tool.Initialize(Driver, CameraRig, heights, territory, Ships, Selection);
        terrain.Building = () => Tool.Mode != ToolMode.None;
        markers.Placing = () => Tool.Mode is ToolMode.Building or ToolMode.FoundSettlement;

        var layer = new CanvasLayer { Name = "UI" };
        AddChild(layer);
        layer.Visible = !LaunchOptions.NoGui;
        // Below the HUD in draw order, so panels and menus cover the bars.
        var bars = new HealthBars { Name = "HealthBars" };
        layer.AddChild(bars);
        bars.Initialize(Driver, CameraRig, Units, Ships, heights, Selection);
        SelectTool = new SelectionTool { Name = "SelectionTool" };
        AddChild(SelectTool);
        SelectTool.Initialize(Driver, CameraRig, heights, Ships, markers, Selection, Actions, layer);
        SelectTool.MarketCarts = MarketCarts;
        SelectTool.Units = Units;
        SelectTool.Traders = traders;
        SelectTool.Build = Tool;
        Tool.ClickHandler = SelectTool;
        Hud = new Hud { Name = "Hud" };
        layer.AddChild(Hud);
        Hud.Initialize(Driver, Tool, CameraRig, Selection, Actions, Ships);
        layer.AddChild(new UI.Guide.GuidePointer(CameraRig, Hud.NextGuideSpot, Hud.UnderWindow));
        var overLists = new CanvasLayer { Name = "GuideOverLists", Layer = UI.Kit.PopupLayer.Popups.Layer + 1, Visible = layer.Visible };
        AddChild(overLists);
        overLists.AddChild(new UI.Guide.GuidePointer(CameraRig, Hud.NextGuideSpot, Hud.UnderWindow, popups: true));
        ClientProfile.Mark("tools + hud (minimap)");
        if (AudioManager.Instance is { Enabled: true } audio)
        {
            WorldAudio = new WorldAudio { Name = "WorldAudio" };
            AddChild(WorldAudio);
            WorldAudio.Initialize(audio, Driver, CameraRig, Atmosphere, heights, Herds, Ships, Hud.EventLog);
        }
        SelectTool.Info += t => Hud.Toast(t, Palette.UiText);
        SelectTool.IslandInfo += Hud.ShowIslandInfo;
        Tool.FoundingVoyage += (_, water) =>
        {
            markers.ShowMoveMarker(new Vector3(water.X + 0.5f, 0, water.Y + 0.5f), dock: true);
            Hud.Toast("Sailing to the founding site", Palette.UiText);
        };
        SelectTool.StopPicker = Hud.Routes.PickStop;
        if (UI.Panels.FleetWindowShots.Dir is not null) AddChild(new UI.Panels.FleetWindowShots());
        Hud.Minimap.OrderAtWorld += (world, shift, alt) => SelectTool.OrderAtWorld(world, shift, alt);
        Hud.UnitPanel.AttackMoveRequested += SelectTool.BeginAttackMove;
        Hud.ShipPanel.AttackMoveRequested += SelectTool.BeginAttackMove;

        var controls = new MatchControls { Name = "MatchControls" };
        layer.AddChild(controls);
        controls.Initialize(this, session);
        if (!LaunchOptions.NoGui || LaunchOptions.PhotoShots is not null || LaunchOptions.PhotoPath is not null)
        {
            AddChild(HiddenUi = new HiddenUi(this, controls, terrain, [layer, overLists], [territory, pirateZones, markers, Tool]) { Name = "HiddenUi" });
            AddChild(PhotoMode = new PhotoMode(this, HiddenUi, controls, terrain) { Name = "PhotoMode" }); // after HiddenUi, so it sees input first
        }
        if (!LaunchOptions.Automated && !AppSettings.LowFpsHintShown)
            AddChild(new LowFpsHint(Hud, controls.OpenGraphicsSettings) { Name = "LowFpsHint" });
        if (OS.GetCmdlineUserArgs().Contains("--network-smoke")) AddChild(new NetworkSmoke());
        if (LaunchOptions.Scenario != null && OS.GetCmdlineUserArgs().Contains("--profile-client"))
            GetTree().CreateTimer(5).Timeout += ReportPerformance;
        if (ClientProfile.Enabled)
            GetTree().CreateTimer(LaunchOptions.ProfileLoadSeconds, ignoreTimeScale: true).Timeout += () =>
            {
                ClientProfile.Report();
                GD.Print($"PROFILE fps={Engine.GetFramesPerSecond()} tick={Driver.Sim.CurrentTick} buildings={Driver.Sim.State.Buildings.Count} " +
                    $"static MiB={OS.GetStaticMemoryUsage() / 1048576.0:F0} managed MiB={GC.GetTotalMemory(false) / 1048576.0:F0}");
                GetTree().Quit(0);
            };
        FramePacer.SetMatch(true, Driver.Mode == DriverMode.Host);
        if (LaunchOptions.Bench) AddChild(new Benchmark { Name = "Benchmark" });
        else if (LaunchOptions.SmokeTest) AddChild(new SmokeTest { Name = "SmokeTest" });
        else if (LaunchOptions.ScenarioTest && LaunchOptions.Scenario is "pirates" or "12") AddChild(new PirateScenarioTest { Name = "PirateScenarioTest" });
        else if (LaunchOptions.ScenarioTest && LaunchOptions.Scenario is "military" or "13") AddChild(new MilitaryScenarioTest { Name = "MilitaryScenarioTest" });
        else if (LaunchOptions.ScenarioTest && LaunchOptions.Scenario != null) AddChild(new ScenarioTest { Name = "ScenarioTest" });
        else if (OS.GetCmdlineUserArgs().Contains("--selection-shots")) AddChild(new SelectionShots { Name = "SelectionShots" });
        else if (LaunchOptions.ShipShots != null && (LaunchOptions.ArtLab != null || LaunchOptions.Scenario == ScenarioCatalog.SeaBattleId)) AddChild(new BattleShots { Name = "BattleShots" });
        else if (LaunchOptions.UnitShots != null && LaunchOptions.Scenario == Simulation.Scenarios.ScenarioCatalog.BattleId) AddChild(new LandBattleShots { Name = "UnitShots" });
        else if (LaunchOptions.UnitShots != null) AddChild(new UnitShots { Name = "UnitShots" });
        else if (LaunchOptions.ShipShots != null) AddChild(new ShipShots { Name = "ShipShots" });
        else if (LaunchOptions.CameraShots != null) AddChild(new CameraShots { Name = "CameraShots" });
        else if (LaunchOptions.PhotoShots != null || LaunchOptions.PhotoPath != null) AddChild(new PhotoShots { Name = "PhotoShots" });
        else if (LaunchOptions.GuideShots != null && LaunchOptions.GuidePartTwo) AddChild(new GuidePartTwoShots { Name = "GuideShots" });
        else if (LaunchOptions.GuideShots != null) AddChild(new GuideShots { Name = "GuideShots" });
        else if (LaunchOptions.OverlayShots != null) AddChild(new OverlayShots { Name = "OverlayShots" });
        LoadingScreen.Finish();
    }

    public override void _ExitTree()
    {
        FramePacer.SetMatch(false, false);
        if (ClientProfile.Enabled) ClientProfile.Report();
    }

    private void ReportPerformance()
    {
        if (!IsInsideTree()) return;
        var calls = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        GD.Print($"CLIENT PROFILE buildings={Driver.Sim.State.Buildings.Count} nodes={GetTree().GetNodeCount()} " +
            $"draws={calls} fps={Engine.GetFramesPerSecond()} viewport={GetViewport().GetVisibleRect().Size} carts={Carts.DrivingCarts}");
        GetTree().Quit(Driver.FatalError == null ? 0 : 1);
    }

    private void SetupEnvironment()
    {
        var (environment, sun) = WorldLight.Create();
        AddChild(environment);
        AddChild(sun);
    }

    private Vector3 HomePosition()
    {
        var sim = Driver.Sim;
        if (!sim.State.Players.TryGetValue(Driver.LocalPlayerId, out var player)) return new Vector3(sim.Map.Width / 2f, 0, sim.Map.Height / 2f);
        var start = sim.Map.Definition.StartPositions.FirstOrDefault(p => p.Index == player.StartPositionIndex);
        if (start is null) return new Vector3(sim.Map.Width / 2f, 0, sim.Map.Height / 2f);
        var ship = new Vector3(start.ShipSpawn.X + 0.5f, 0, start.ShipSpawn.Y + 0.5f);
        var island = sim.Map.GetIsland(start.HomeIslandId);
        if (island is null) return ship;
        return ship.Lerp(new Vector3(island.Anchor.X, 0, island.Anchor.Y), 0.35f);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false }) return;
        if (e.IsActionPressed("cam_home")) CameraRig.FocusOn(HomePosition());
        else if (e.IsActionPressed("cam_cycle_islands")) CycleOwned();
        else if (e.IsActionPressed("cam_focus"))
        {
            if (Selection.ShipId != 0 && Ships.GetShipPosition(Selection.ShipId) is { } p) CameraRig.FocusOn(p);
            else if (Selection.Units.Count > 0 && Units.GetPosition(Selection.Units[0]) is { } u) CameraRig.FocusOn(u);
            else if (Selection.BuildingId != 0 && Driver.Sim.State.Buildings.TryGetValue(Selection.BuildingId, out var b))
            {
                var def = Driver.Sim.Content.GetBuilding(b.DefId);
                var (cx, cy) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
                CameraRig.FocusOn(new Vector3((float)cx, 0, (float)cy));
            }
            else if (SelectTool.Traders?.HousePosition(Selection.TraderId) is { } harbour) CameraRig.FocusOn(harbour);
        }
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Tab: jump between own settlements (Trading Posts); before founding, between own ships.</summary>
    private void CycleOwned()
    {
        var sim = Driver.Sim;
        var targets = new List<Vector3>();
        foreach (var s in sim.State.Settlements.Values)
        {
            if (s.OwnerId != Driver.LocalPlayerId || !sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var tp)) continue;
            var def = sim.Content.GetBuilding(tp.DefId);
            var (cx, cy) = Footprint.Center(tp.Origin, def.Footprint.Width, def.Footprint.Height, tp.Rotation);
            targets.Add(new Vector3((float)cx, 0, (float)cy));
        }
        if (targets.Count == 0)
        {
            foreach (var ship in sim.State.Ships.Values)
                if (ship.OwnerId == Driver.LocalPlayerId) targets.Add(new Vector3((float)ship.X, 0, (float)ship.Y));
        }
        if (targets.Count == 0) return;
        _cycleIndex = (_cycleIndex + 1) % targets.Count;
        CameraRig.FocusOn(targets[_cycleIndex]);
    }
}
