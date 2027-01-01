using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Simulation.Systems;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Headless smoke test (<c>-- --smoke-test</c>): drives the real build tool through a short Quick Play
/// session (found settlement, road drag, residence rectangle drag, speed 4x, demolish), then the in-game panels
/// through the UI layer's command helpers (building panel, finance + tax rate, control groups, dock + cargo
/// transfer, trade route create / assign / pause / reorder) and exits with code 0 on success, 1 on failure.
/// Locations are chosen with read-only <see cref="PlacementCheck"/> queries.</summary>
public sealed partial class SmokeTest : Node
{
    private const double StepTimeout = 8.0;
    private const double TotalTimeout = 150.0;

    private GameRoot _root = null!;
    private int _step;
    private int _eventFactReads;
    private double _stepTime, _total;
    private long _tickMark;
    private int _countMark;
    private int _target;
    private bool _done;
    private readonly PlacementPreview _check = new();
    private int _shipId, _shot;
    private NumberInputCheck? _numberCheck;
    private string _resource = "";
    private bool _transferToShip;
    private TilePos? _bridgeTile;
    /// <summary>Direction across the river at <see cref="_bridgeTile"/>.</summary>
    private TilePos _across;

    private GameSimulation Sim => _root.Driver.Sim;
    private int Player => _root.Driver.LocalPlayerId;
    private BuildTool Tool => _root.Tool;
    private Hud Hud => _root.Hud;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        GD.Print("SMOKE: started");
        try { CheckSounds(); }
        catch (Exception e) { Fail(e.ToString()); }
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        _stepTime += delta;
        _total += delta;
        if (_root.Driver.FatalError is { } err) { Fail("simulation error: " + err); return; }
        if (_total > TotalTimeout) { Fail($"total timeout in step {_step}"); return; }
        if (_stepTime > StepTimeout) { Fail($"step {_step} timed out"); return; }
        try
        {
            RunStep();
        }
        catch (Exception e)
        {
            Fail(e.ToString());
        }
    }

    private void Next(string message)
    {
        GD.Print($"SMOKE: step {_step} ok - {message}");
        _step++;
        _stepTime = 0;
    }

    /// <summary>DD-118: tests are never asked, the guide starts with the ship.</summary>
    private void CheckGuideStart()
    {
        if (PopupLayer.Modals.GetChildCount() != 0) throw new InvalidOperationException("the guide asks in an automated run");
        if (Hud.Guide.Active || Hud.Guide.Card.Visible) throw new InvalidOperationException("the guide runs without being asked for");
        if (!Hud.Guide.IsNewMatch) throw new InvalidOperationException("a new match would not offer the guide");
        // The question: the box counts, Enter starts, the match runs on.
        var offer = AppSettings.OfferGuide;
        var question = _root.GetNode<MatchControls>("UI/MatchControls").AskForGuide();
        if (_root.Driver.IsProcessing()) throw new InvalidOperationException("the match does not wait for the answer");
        question.Body.GetNode<CheckBoxRow>("NeverAgain").ButtonPressed = true;
        question._Input(new InputEventKey { Keycode = Key.Enter, Pressed = true });
        if (AppSettings.OfferGuide || !_root.Driver.IsProcessing()) throw new InvalidOperationException("the answer was not taken");
        AppSettings.OfferGuide = offer;
        if (!Hud.Guide.Card.Visible || Hud.Guide.Progress!.Current != GuideStep.Settle) throw new InvalidOperationException("the guide does not start with the settlement");
        _root.Selection.Clear();
        if (Hud.NextGuideSpot().World is null) throw new InvalidOperationException("the guide does not point to the ship");
        _root.Selection.SelectShip(Hud.Guide.Target.Entity);
        PointsTo("Found settlement");
    }

    /// <summary>The pointer marks the button with this label.</summary>
    private void PointsTo(string label)
    {
        if ((Hud.NextGuideSpot().Control as KitButton)?.FullText != label) throw new InvalidOperationException($"the guide does not point to '{label}' but to {Hud.NextGuideSpot()}");
    }

    /// <summary>DD-118: founding leads to step 2, skipping to the next step, the end and Stop close the card.</summary>
    private void CheckGuideFounded()
    {
        var guide = Hud.Guide;
        guide.Refresh();
        if (guide.Progress?.Current != GuideStep.Wood) throw new InvalidOperationException($"guide after founding: {guide.Progress?.Current}");
        PointsTo("Build");
        Hud.SetBuildMenu(true);
        Hud.ShowConstructionTab(Simulation.Content.BuildingCategory.Residence);
        if (Hud.NextGuideSpot().Control?.Name != "Tab_Production") throw new InvalidOperationException("the guide does not point to the tab of the Forester");
        Hud.SetBuildMenu(false);
        guide.Start(GuideStep.Tools);
        _root.Selection.SelectBuilding(guide.Target.Entity == 0 ? 0 : Sim.State.Settlements[guide.Target.Entity].TradingPostBuildingId);
        PointsTo("Trade menu");
        Hud.TradeMenu.OpenFor(guide.Target.Entity);
        if (Hud.NextGuideSpot() is not { Control: Dropdown, Label: "Open the list and pick Tools" }) throw new InvalidOperationException($"the guide does not point to the goods list but to {Hud.NextGuideSpot()}");
        Hud.TradeMenu.Close();
        _root.Selection.Clear();
        guide.Start(GuideStep.Wood);
        _root.Tool.SelectBuilding("forester");
        _root.Tool._Process(2);
        if (_root.Tool.SuggestedSites.Count != 1 || Hud.NextGuideSpot() is not { World: not null, Label: "Build here" })
            throw new InvalidOperationException($"the guide suggests {_root.Tool.SuggestedSites.Count} sites for a Forester and points to {Hud.NextGuideSpot()}");
        // DD-132: once it stands only its road is marked, no second one.
        var site = _root.Tool.SuggestedSites[0];
        var player = _root.Driver.LocalPlayerId;
        if (!Sim.ExecuteNow(player, new PlaceBuildingCommand(site.BuildingId, site.Origin, site.Rotation)).Success) throw new InvalidOperationException("the suggested site does not work");
        var forester = Sim.State.Buildings.Values.Last();
        Sim.Grid.UpdateConnectivityFlags();
        _root.Tool._Process(2);
        if (_root.Tool.SuggestedSites.Count != 0) throw new InvalidOperationException("the guide suggests a second Forester");
        if (!forester.IsRoadConnected && (_root.Tool.SuggestedRoad is null || Hud.NextGuideSpot().Label is not ("Now the road" or "The shore needs a quay")))
            throw new InvalidOperationException($"the guide does not go on with the road but points to {Hud.NextGuideSpot()}");
        if (!Sim.ExecuteNow(player, new DemolishBuildingCommand(forester.Id)).Success) throw new InvalidOperationException("the Forester cannot be taken away again");
        _root.Tool.Cancel();
        _root.Tool._Process(0);
        if (_root.Tool.SuggestedSites.Count != 0 || _root.Tool.SuggestedRoad is not null) throw new InvalidOperationException("the suggestion stays after the tool is put away");
        guide.Next();
        if (guide.Progress?.Current != GuideStep.Food) throw new InvalidOperationException($"guide after Skip step: {guide.Progress?.Current}");
        // Loading or rejoining goes on with the remembered step, stopping forgets it.
        var (match, step) = (AppSettings.GuideMatch, AppSettings.GuideStep);
        guide.Stop();
        if (guide.Active || guide.Card.Visible) throw new InvalidOperationException("Stop leaves the guide open");
        if (guide.IsNewMatch || guide.Resume()) throw new InvalidOperationException("a stopped guide comes back");
        (AppSettings.GuideMatch, AppSettings.GuideStep) = (match, step);
        if (!guide.Resume() || guide.Progress?.Current != GuideStep.Food) throw new InvalidOperationException($"the guide does not go on at '{step}'");
        // Continue leads to part 2 (DD-130), which ends with the first Citizens.
        guide.Start(GuideStep.Needs);
        guide.Next();
        if (guide.Progress?.Current != GuideProgress.PartTwo) throw new InvalidOperationException($"guide after Continue: {guide.Progress?.Current}");
        guide.Start(GuideStep.Citizens);
        guide.Next();
        if (guide.Active || guide.Card.Visible) throw new InvalidOperationException("Finish leaves the guide open");
    }

    /// <summary>DD-074: a click on a raised land tile near the view centre hits that tile (terrain ray-march, not the
    /// flat land plane).</summary>
    private void CheckTerrainPicking()
    {
        var rig = _root.CameraRig;
        if (rig.Heights is not { } heights) throw new InvalidOperationException("camera has no height field");
        var settlement = Sim.State.Settlements.Values.First(s => s.OwnerId == _root.Driver.LocalPlayerId);
        var tp = Sim.State.Buildings[settlement.TradingPostBuildingId];
        rig.JumpTo(new Vector3(tp.Origin.X, 0, tp.Origin.Y));
        var cam = rig.Camera;
        var view = GetViewport().GetVisibleRect();
        var fx = Mathf.FloorToInt(rig.Focus.X);
        var fz = Mathf.FloorToInt(rig.Focus.Z);
        for (var r = 0; r <= 10; r++)
        for (var y = fz - r; y <= fz + r; y++)
        for (var x = fx - r; x <= fx + r; x++)
        {
            if (!Sim.Map.InBounds(x, y) || Sim.Map.GetTerrain(x, y) != TerrainType.Grass) continue;
            var centre = heights.TileCenter(x, y);
            if (centre.Y <= TerrainHeights.LandLevel - 0.01f || cam.IsPositionBehind(centre)) continue;
            var screen = cam.UnprojectPosition(centre);
            if (!view.HasPoint(screen)) continue;
            if (rig.TerrainPoint(screen) is not { } hit || Mathf.FloorToInt(hit.X) != x || Mathf.FloorToInt(hit.Z) != y)
                throw new InvalidOperationException($"terrain picking missed tile ({x},{y}): {rig.TerrainPoint(screen)}");
            return;
        }
        GD.Print($"SMOKE: no grass tile in view, terrain picking check skipped (view {view.Size}, focus {rig.Focus})");
    }

    /// <summary>A click on any part of the Free Trader harbour selects it from every side; open sea does not. Restores view and selection.</summary>
    private void CheckTraderPicking()
    {
        var (rig, tool, ship) = (_root.CameraRig, _root.SelectTool, _root.Selection.ShipId);
        var (focus, hold) = (rig.Focus, rig.HoldEdgeScroll);
        var trader = Sim.State.Traders.Values.First();
        rig.HoldEdgeScroll = true;
        // An open route editor would take the click as a stop.
        var picker = tool.StopPicker;
        tool.StopPicker = null;
        void Click(Vector2 at)
        {
            tool.LeftButton(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at });
            tool.LeftButton(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at });
        }
        for (var turn = 0; turn < 4; turn++)
        {
            foreach (var (name, at) in tool.Traders!.Landmarks(trader.Id))
            {
                rig.JumpTo(at);
                var screen = rig.Camera.UnprojectPosition(at);
                _root.Selection.Clear();
                Click(screen);
                // A ship at the quay may lie in front of the mole and the quay head.
                if (_root.Selection.TraderId != trader.Id && (name is "roof" or "house" || _root.Selection.ShipId == 0))
                    throw new InvalidOperationException($"click on the {name} of the trader harbour selects trader {_root.Selection.TraderId}, ship {_root.Selection.ShipId}, building {_root.Selection.BuildingId}, units {_root.Selection.Units.Count} (turn {turn}, route editor {picker is not null && Hud.Routes.Visible})");
                if (tool.HarbourAt(screen) != trader.Id) throw new InvalidOperationException($"ships cannot dock by a click on the {name} (turn {turn})");
            }
            rig.Rotate90(1);
            rig._Process(10);
        }
        var sea = new Vector3(trader.Dock.X + 0.5f, TerrainHeights.WaterLevel, trader.Dock.Y + 0.5f);
        var land = tool.Traders!.HousePosition(trader.Id)!.Value;
        sea += new Vector3(sea.X - land.X, 0, sea.Z - land.Z).Normalized() * 5f;
        rig.JumpTo(sea);
        Click(rig.Camera.UnprojectPosition(sea));
        if (_root.Selection.TraderId != 0) throw new InvalidOperationException("click on the open sea selects the trader");
        rig.JumpTo(focus);
        rig.HoldEdgeScroll = hold;
        tool.StopPicker = picker;
        Hud.Trader.Close();
        _root.Selection.SelectShip(ship);
    }

    /// <summary>DD-120: every residence tier has five looks, all of them turn up about equally often, also in a street built in one go,
    /// and a building always gets the same one.</summary>
    private static void CheckResidenceLooks()
    {
        const int looks = 5, houses = 2000;
        foreach (var tier in new[] { "pioneer", "settler", "citizen", "merchant", "aristocrat" })
        {
            var visual = $"building_{tier}_residence";
            if (BuildingModels.Variants(visual) != looks) throw new InvalidOperationException($"{visual} has {BuildingModels.Variants(visual)} looks instead of {looks}");
            var count = new int[looks];
            var (last, same) = (-1, 0);
            for (var i = 0; i < houses; i++)
            {
                // Dragged streets: ids and places run on together.
                BuildingState House() => new() { Id = 40 + i, Origin = new TilePos(20 + i % 25 * 2, 30 + i / 25 * 3) };
                var look = BuildingMeshFactory.VariantOf(visual, House());
                if (look != BuildingMeshFactory.VariantOf(visual, House())) throw new InvalidOperationException($"{visual}: the same house got two looks");
                count[look]++;
                if (look == last) same++;
                last = look;
            }
            if (count.Min() < houses / looks * 0.8 || count.Max() > houses / looks * 1.2 || same > houses * 0.27)
                throw new InvalidOperationException($"{visual}: looks are not random: {string.Join(", ", count)}, {same} equal neighbours");
        }
    }

    /// <summary>DD-117: tests keep the clear afternoon, every preset can be shown, the settings switch both systems off, and Automatic follows the match.</summary>
    /// <summary>DD-126: every ship type has a design of its own with room for all it can carry, and the preview never touches the match.</summary>
    private void CheckShips()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("ships: " + what);
        }
        var sim = _root.Driver.Sim;
        var models = new Dictionary<Mesh, string>();
        foreach (var def in sim.Content.Ships)
        {
            var model = ShipModels.Get(def.VisualId);
            Check(models.TryAdd(model.Mesh, def.Id), $"{def.Id} has no model of its own");
            Check(model.Guns.Count * 2 >= def.MaxCannons, $"{def.Id} has {model.Guns.Count * 2} gun places for {def.MaxCannons} cannons");
            Check(model.Troops.Count >= def.UnitCapacity, $"{def.Id} has {model.Troops.Count} places for {def.UnitCapacity} units");
            Check(model.Cargo.Count >= 1, $"{def.Id} shows no goods");
            Check(model.Triangles is > 500 and <= ShipModels.MaxTriangles, $"{def.Id} has {model.Triangles} triangles");
            Check(model.Length is > 1.5f and < 3.5f && model.Beam < 1.2f && model.Height < 3f, $"{def.Id} is {model.Length:F2} x {model.Beam:F2} x {model.Height:F2}");
            Check(Math.Abs(model.Length - def.HullLength) < 0.05 && Math.Abs(model.Beam - def.HullBeam) < 0.05, $"{def.Id} is {model.Length:F2} x {model.Beam:F2}, but cannonballs hit {def.HullLength:F2} x {def.HullBeam:F2} (ships.json)");
            Check(ShipLoad.Shown.Of(model, 0f, 0, 0) == default && ShipLoad.Shown.Of(model, 0.01f, 0, 0).Cargo == 1, $"{def.Id} load steps");
            CheckDamage(def.Id, model);
            var (water, reach) = (model.Skirt.GetAabb(), 2f * ShipHull.SkirtReach);
            Check(Mathf.Abs(water.Size.X - model.Length - reach) < 0.05f && water.Size.Z - reach > model.Beam * 0.6f && water.Size.Z - reach <= model.Beam, $"{def.Id} has water of {water.Size.X:F2} x {water.Size.Z:F2} around it");
            GD.Print($"SMOKE: {def.Id} {model.Length:F2} x {model.Beam:F2} x {model.Height:F2}, {model.Triangles} triangles");
        }
        var (ships, tick) = (sim.State.Ships.Count, sim.CurrentTick);
        var preview = new ShipPreview { Cargo = 1f, Guns = 1f, Troops = 1f };
        _root.AddChild(preview);
        preview.Display(Vector3.Zero);
        Check(preview.Count == sim.Content.Ships.Count, "preview shows every type");
        preview._Process(0.1);
        Check(preview.Figures.All(f => f.Shown.Cargo == f.Model.Cargo.Count && f.Shown.Guns == f.Model.Guns.Count * 2 && f.Shown.Troops == f.Model.Troops.Count), "preview is loaded");
        Check(preview.WaterBands == preview.Count, "water around every ship of the preview");
        for (var i = 0; i < 40; i++) preview._Process(0.1);
        preview.Heading += 1f;
        preview._Process(0.1);
        Check(preview.WaterBands == preview.Count * 2, "rings stay in the water when a ship turns");
        for (var i = 0; i < 30; i++) preview._Process(0.1);
        Check(preview.WaterBands == preview.Count, "rings that were left behind fade");
        preview.Damage = 0.9f;
        for (var i = 0; i < 30; i++) preview._Process(0.1);
        Check(preview.Figures.All(f => f.Wounds is { Holes: ShipDamage.MaxHoles, Flames: > 0 }), "ships close to sinking have holes and burn");
        preview.Damage = 0f;
        for (var i = 0; i < 30; i++) preview._Process(0.1);
        Check(preview.Figures.All(f => f.Damage == 0f && f.Wounds == default), "repaired ships look like new");
        preview.Rigged = false;
        preview.Refresh();
        preview.Clear();
        Check(preview.Count == 0 && preview.WaterBands == 0 && sim.State.Ships.Count == ships && sim.CurrentTick == tick, "preview touched the match");
        preview.QueueFree();
        GD.Print("SMOKE: ships ok");
    }

    /// <summary>DD-157: damage grows step by step, and its holes stay on the hull.</summary>
    private static void CheckDamage(string id, ShipModels.Model model)
    {
        var last = default(ShipDamage.Shown);
        for (var step = 0; step <= 20; step++)
        {
            var shown = ShipDamage.Shown.Of(step / 20f, 1);
            if (shown.Holes < last.Holes || shown.Flames < last.Flames || step == 0 && shown != default) throw new InvalidOperationException($"ships: {id} looks better with more damage");
            last = shown;
        }
        if (last is not { Holes: ShipDamage.MaxHoles, Flames: ShipDamage.MaxFlames }) throw new InvalidOperationException($"ships: {id} never shows all damage");
        for (var pattern = 0; pattern < ShipDamage.Patterns; pattern++)
        {
            var mesh = ShipDamage.HolesOf(model, last with { Pattern = pattern })!;
            var (box, triangles) = (mesh.GetAabb(), mesh.GetFaces().Length / 3);
            if (triangles is 0 or > ShipDamage.MaxTriangles || box.Position.Y < -0.05f || box.Size.X > model.Length || box.Size.Z > model.Beam + 0.35f)
                throw new InvalidOperationException($"ships: holes of {id} have {triangles} triangles and measure {box}");
            if (ShipDamage.FlamesOf(model, last with { Pattern = pattern }) is null) throw new InvalidOperationException($"ships: {id} does not burn");
        }
    }

    /// <summary>DD-135: every sound has its files. Looks them up without loading, so it works headless.</summary>
    private void CheckSounds()
    {
        foreach (var id in Enum.GetValues<Audio.SoundId>())
            if (!Audio.SoundBank.Exists(id))
                throw new InvalidOperationException($"audio: {id} misses {string.Join(", ", Audio.SoundCatalog.Get(id).Paths.Where(p => !ResourceLoader.Exists(p)))}");
        if (Audio.AudioManager.Instance is not { Enabled: false } || _root.WorldAudio is not null || Audio.WorldAudio.Active is not null)
            throw new InvalidOperationException("audio: automated runs must stay silent");
        if (Audio.AudioDebug.Recording || Audio.AudioDebug.SoloActive)
            throw new InvalidOperationException("audio: automated runs must not open the audio debug panel");
        GD.Print("SMOKE: sounds ok");
    }

    private void CheckAtmosphere()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("atmosphere: " + what);
        }
        var air = _root.Atmosphere;
        Check(air.Weather == Weather.Clear && Mathf.IsEqualApprox(air.Hour, AtmosphereSchedule.AfternoonHour, 0.01f), "tests run on a clear afternoon");
        var reference = DayPhases.At(AtmosphereSchedule.AfternoonHour).Key;
        Check(reference.Light == ArtStyle.SunColor && reference.Energy == ArtStyle.SunEnergy && reference.Ambient == ArtStyle.AmbientColor && reference.Sky == 0f, "the afternoon keeps the reference light");
        foreach (var preset in Atmosphere.Presets)
        {
            air.Show(preset);
            air._Process(0.1);
            Check(air.Weather == preset.Weather && Mathf.IsEqualApprox(air.Hour, preset.Hour, 0.02f), preset.Name);
            Check(air.Air.Key.AmbientEnergy > 0.3f, $"{preset.Name} is too dark");
            Check(air.KeepsBoatsIn(false, false) == (preset.Hour == 23f || preset.Weather == Weather.Storm), $"{preset.Name}: fishing boats");
        }
        float LitAt(float hour, Weather kind)
        {
            air.SetTime(hour);
            air.SetWeather(kind);
            air._Process(0.1);
            return air.Air.Windows.X;
        }
        Check(LitAt(2.5f, Weather.Clear) is > 0f and < 0.2f && LitAt(2.5f, Weather.Storm) <= LitAt(2.5f, Weather.Clear) + 0.001f, "a storm wakes nobody deep in the night");
        Check(LitAt(AtmosphereSchedule.AfternoonHour, Weather.Clear) == 0f && LitAt(AtmosphereSchedule.AfternoonHour, Weather.Storm) > 0.5f, "windows are lit by day only in dark weather");
        foreach (var (text, hour, weather, strength) in new[] { ("sunset,fog", 19.4f, Weather.Fog, 1f), ("23.5,storm,0.5", 23.5f, Weather.Storm, 0.5f), ("night", 23f, Weather.Clear, 1f) })
            Check(Atmosphere.TryParse(text, out var h, out var w, out var s) && h == hour && w == weather && s == strength, text);
        var strikes = air.Effects.Strikes;
        air.Strike();
        air._Process(0.05);
        air._Process(0.05);
        Check(air.Effects.Strikes == strikes + 1 && air.Effects.Flash > 0f, "lightning on demand");
        air._Process(2);
        air._Process(0.05);
        Check(air.Effects.Flash == 0f, "a lightning ends");
        var (rig, home) = (_root.CameraRig, _root.CameraRig.Focus);
        for (var i = 0; i < 12; i++) air._Process(0.1);
        Check(air.Effects.Calm == 1f, "full rain while the camera rests");
        for (var i = 1; i <= 6; i++)
        {
            rig.JumpTo(home + Vector3.Right * rig.Zoom * 0.15f * (i % 2));
            air._Process(0.1);
        }
        Check(air.Effects.Calm < 0.3f, $"faint rain while the camera moves ({air.Effects.Calm})");
        rig.JumpTo(home);
        for (var i = 0; i < 12; i++) air._Process(0.1);
        Check(air.Effects.Calm == 1f, "the rain returns when the camera rests");
        Check(!Atmosphere.TryParse("winter", out _, out _, out _), "there is no winter");
        var settings = (AppSettings.DayNightCycle, AppSettings.WeatherEffects);
        air.Automatic();
        (AppSettings.DayNightCycle, AppSettings.WeatherEffects) = (false, false);
        air._Process(0.1);
        Check(air.Weather == Weather.Clear && Mathf.IsEqualApprox(air.Hour, AtmosphereSchedule.AfternoonHour, 0.01f), "both off means a clear afternoon");
        Check(air.KeepsBoatsIn(true, false) && air.KeepsBoatsIn(false, true) && !air.KeepsBoatsIn(false, false), "fishing boats follow the match, not the settings");
        (AppSettings.DayNightCycle, AppSettings.WeatherEffects) = (true, true);
        air._Process(0.1);
        var sim = _root.Driver.Sim;
        Check(Mathf.Abs(air.Hour - AtmosphereSchedule.HourAt(AtmosphereSchedule.MinutesAt(sim.CurrentTick))) < 0.05f, "automatic follows the match");
        (AppSettings.DayNightCycle, AppSettings.WeatherEffects) = settings;
        air.SetTime(AtmosphereSchedule.AfternoonHour);
        air.SetWeather(Weather.Clear);
        GD.Print("SMOKE: atmosphere ok");
    }

    /// <summary>DD-167: every region stays close to the default, poor soil stays apart from the meadow everywhere (DD-057), and a match without them looks like the default palette.</summary>
    private void CheckRegions()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("regions: " + what);
        }
        static float Apart(Color a, Color b) => new Vector3(a.R - b.R, a.G - b.G, a.B - b.B).Length();
        Check(RegionStyle.MaxInfluence is > 0f and <= 0.70f && RegionStyle.SeaInfluence is > 0f and <= 0.80f, "all islands stay one world");
        Check(RegionStyle.Default.Ground.Length == Enum.GetValues<RegionColour>().Length && RegionStyle.Regions.All(r => r.Ground.Length == RegionStyle.Default.Ground.Length), "every palette is complete");
        RegionWeights[] places = [new(0, 0, 0, 0), new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 1, 0), new(0, 0, 0, 1), new(0.5f, 0.5f, 0, 0), new(0, 0.5f, 0.5f, 0), new(0, 0, 0.5f, 0.5f), new(0.5f, 0, 0, 0.5f)];
        foreach (var w in places)
        {
            Color Ground(RegionColour c) => RegionStyle.Mix(p => p.Ground[(int)c], w, RegionStyle.MaxInfluence * RegionStyle.ShareOf(c));
            foreach (var meadow in new[] { RegionColour.Grass, RegionColour.GrassSun })
                Check(Apart(Ground(meadow), Ground(RegionColour.DryGrass)) > 0.16f, $"poor soil looks like meadow at {w}");
            Check(Apart(Ground(RegionColour.Grass), ArtStyle.Grass) < 0.25f, $"too far from the default at {w}");
        }
        Check(Apart(RegionStyle.Mix(p => p.WaterDeep, places[0], 1f), ArtStyle.WaterDeep) < 0.001f, "the middle of the map is the default");
        var (look, strength, version) = (RegionLook.For(_root.Driver.Sim.Map), RegionLook.Strength, RegionLook.Version);
        look.Show(0f);
        Check(RegionLook.Version == version + 1 && look.Crown(0, 0) == Colors.White && look.Stone(5, 5) == Colors.White, "off is the default palette");
        look.Show(strength);
        Check(ReferenceEquals(look, RegionLook.For(_root.Driver.Sim.Map)), "one look for each map");
        GD.Print("SMOKE: regional colours ok");
    }

    /// <summary>DD-094: safe start values, settings from before the graphics page, frame limits, and every preset in the running match.</summary>
    private void CheckGraphics()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("graphics settings: " + what);
        }
        var (options, limit, hint) = (GraphicsSettings.Options, AppSettings.MaxFps, AppSettings.LowFpsHintShown);
        Check(GraphicsSettings.Recommended(RenderingDevice.DeviceType.DiscreteGpu) == GraphicsPreset.Medium, "a graphics card starts with Medium");
        foreach (var weak in new[] { RenderingDevice.DeviceType.IntegratedGpu, RenderingDevice.DeviceType.VirtualGpu, RenderingDevice.DeviceType.Cpu, RenderingDevice.DeviceType.Other })
            Check(GraphicsSettings.Recommended(weak) == GraphicsPreset.Low, $"{weak} starts with Low");

        GraphicsSettings.Options = GraphicsOptions.Low;
        AppSettings.LoadGraphics(new ConfigFile());
        Check(AppSettings.MaxFps == 60 && GraphicsSettings.Options == GraphicsOptions.Low, "a new PC starts with 60 FPS and the safe preset");
        var old = new ConfigFile();
        old.SetValue("display", "max_fps", 0);
        AppSettings.LoadGraphics(old);
        Check(AppSettings.MaxFps == 60, "an old file without a limit starts with 60 FPS");
        old.SetValue("display", "max_fps", 144);
        AppSettings.LoadGraphics(old);
        Check(AppSettings.MaxFps == 144, "a limit the player chose stays");
        old.SetValue("display", "max_fps", 0);
        old.SetValue("graphics", "options", GraphicsOptions.Ultra.Serialize() + ",shadows=nonsense,unknown=1");
        AppSettings.LoadGraphics(old);
        Check(AppSettings.MaxFps == 0 && GraphicsSettings.Options == GraphicsOptions.Ultra, "chosen graphics and no limit stay");

        Check(FramePacer.LimitFor(0, true, false, true) == 0 && FramePacer.LimitFor(144, true, true, true) == 144, "own limit in a match");
        Check(FramePacer.LimitFor(0, false, false, true) == 30, "30 in the menu");
        Check(FramePacer.LimitFor(60, true, false, false) == 15 && FramePacer.LimitFor(60, true, true, false) == 30, "background 15, host 30");
        Check(LowFpsHint.Lower(GraphicsPreset.High) == GraphicsPreset.Medium && LowFpsHint.Lower(GraphicsPreset.Low) is null, "the hint suggests the next lower preset");
        Check(LowFpsHint.GraphicsAreSlow(35, 45) && !LowFpsHint.GraphicsAreSlow(5, 45), "the hint shows only when the graphics card is slow");

        foreach (var preset in new[] { GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.Ultra, GraphicsPreset.High })
        {
            var wanted = GraphicsOptions.Of(preset);
            Check(wanted.Preset == preset && GraphicsOptions.Low.With(wanted.Serialize()) == wanted, $"{preset} survives the settings file");
            GraphicsSettings.Options = wanted;
            GraphicsSettings.Apply(GetWindow());
        }
        (GraphicsSettings.Options, AppSettings.MaxFps, AppSettings.LowFpsHintShown) = (options, limit, hint);
        GraphicsSettings.Apply(GetWindow());
        GD.Print("SMOKE: graphics settings ok");
    }

    private static void CheckPonyCoats()
    {
        var ids = Enumerable.Range(1, 64).Append(int.MaxValue).ToArray();
        var coats = ids.ToDictionary(id => id, ArtStyle.PonyCoatFor);
        if (coats.Values.Distinct().Count() != 6)
            throw new InvalidOperationException("Missing draught horse coat variants");
        foreach (var id in ids.Reverse())
            if (coats[id] != ArtStyle.PonyCoatFor(id))
                throw new InvalidOperationException($"Cart {id} changed coat with draw order");
    }

    /// <summary>DD-124: every trade has its own motion, and the last stroke lands exactly at the end of the work.</summary>
    private static void CheckTrades()
    {
        var seen = new Dictionary<string, Trade>();
        foreach (var trade in Enum.GetValues<Trade>())
        {
            if (trade == Trade.Carrier) continue;
            const float total = 4f;
            var poses = Enumerable.Range(0, 81).Select(i => WorkMotion.Pose(new WorkTime(trade, total * i / 80f, total))).ToList();
            if (poses.Distinct().Count() < 10) throw new InvalidOperationException($"{trade} does not move at its work");
            if (!seen.TryAdd(string.Join('|', poses), trade)) throw new InvalidOperationException($"{trade} moves like another trade");
            for (var i = 1; i < poses.Count; i++)
                if (poses[i].Main.DistanceTo(poses[i - 1].Main) > 0.9f || Mathf.Abs(poses[i].Twist - poses[i - 1].Twist) > 0.9f)
                    throw new InvalidOperationException($"{trade} jumps at {total * i / 80f:0.00} s: {poses[i - 1]} to {poses[i]}");
        }
        var before = WorkMotion.SinceBlow(new WorkTime(Trade.Woodcutter, 3.99f, 4f));
        var done = WorkMotion.SinceBlow(new WorkTime(Trade.Woodcutter, 4f, 4f));
        if (before is not > 0.5f || done is not < 0.02f) throw new InvalidOperationException($"the last blow does not end the work: {before}, {done}");
        GD.Print($"SMOKE: {seen.Count} trades ok");
    }

    /// <summary>DD-152: feet stand still while they are on the ground, poses do not jump, blows land with the damage and every unit fights
    /// in its own way.</summary>
    private static void CheckUnits()
    {
        const float frame = 1f / 60f;
        var seen = new Dictionary<string, UnitKind>();
        foreach (var kind in Enum.GetValues<UnitKind>())
        {
            foreach (var speed in new[] { 0.6f, 1.1f, 1.6f, 2.6f })
            {
                var gait = new UnitGait();
                for (var i = 0; i < 60; i++) gait.Advance(kind, speed * frame, 0f, frame);
                var steps = 0;
                Foot? before = null;
                for (var i = 0; i < 240; i++)
                {
                    gait.Advance(kind, speed * frame, 0f, frame);
                    var foot = gait.Step(kind, 0f);
                    if (foot is { Down: true } && before is { Down: true } last && Mathf.Abs(foot.Ahead + speed * frame - last.Ahead) > 0.002f)
                        throw new InvalidOperationException($"{kind} slides at {speed}: {last} to {foot}");
                    if (foot.Down && foot.Lift != 0f || foot.Lift < 0f) throw new InvalidOperationException($"{kind} floats at {speed}: {foot}");
                    if (foot.Down && before is { Down: false }) steps++;
                    before = foot;
                }
                if (steps < 3) throw new InvalidOperationException($"{kind} does not walk at {speed}: {steps} steps");
            }
            var cooldown = kind switch { UnitKind.Musketeer => 2f, UnitKind.Gunner => 4.5f, UnitKind.Warrior => 1.2f, _ => 1f };
            var poses = new List<UnitPose>();
            var reach = new List<(float Tip, float Since)>();
            for (var i = 0; i <= 240; i++)
            {
                // From the middle of one pause over the blow to the middle of the next one.
                var since = cooldown * (i / 240f - 0.5f);
                var strike = new UnitStrike(since < -0.05f ? since + cooldown : since, cooldown, true, since < -0.05f ? 1 : 2);
                var pose = kind == UnitKind.Gunner ? UnitMotion.Drill(strike).Pose : UnitMotion.Fight(kind, strike);
                poses.Add(pose);
                var arm = UnitMotion.Torso(pose.Lean, pose.Twist, pose.Roll) * Basis.FromEuler(pose.Right);
                var tip = pose.Ahead + (arm * (FigureKit.Hand + Basis.FromEuler(pose.Grip) * new Vector3(0, 0, 0.35f))).Z;
                reach.Add((tip, since));
            }
            // A thrust stays out for a moment: counts from when it is as good as furthest out.
            var bestAt = reach.First(r => r.Tip > reach.Max(o => o.Tip) - 0.01f).Since;
            if (kind is UnitKind.Swordsman or UnitKind.Rider or UnitKind.Warrior && bestAt is < 0f or > 0.12f)
                throw new InvalidOperationException($"the blow of {kind} lands {bestAt:0.00} s after the damage");
            for (var i = 1; i < poses.Count; i++)
                if (poses[i].Right.DistanceTo(poses[i - 1].Right) > 0.35f || Mathf.Abs(poses[i].Twist - poses[i - 1].Twist) > 0.35f)
                    throw new InvalidOperationException($"{kind} jumps at step {i}: {poses[i - 1]} to {poses[i]}");
            if (poses.Distinct().Count() < 20 || !seen.TryAdd(string.Join('|', poses), kind)) throw new InvalidOperationException($"{kind} has no fight of its own");
        }
        GD.Print($"SMOKE: {seen.Count} land units ok");
    }

    /// <summary>DD-175: the wheel of a water mill turns only while it grinds, rides over the gap between two lots of grain, runs down softly and is
    /// dry in the end.</summary>
    private static void CheckMillWheel()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"mill wheel: {what}");
        }
        var mill = new BuildingState { Id = 7, DefId = "water_mill", Construction = ConstructionState.Completed, Status = ProductionStatus.MissingInput };
        var node = new MeshInstance3D();
        var wheel = new MillWheel(node, mill, false);
        void Run(float seconds)
        {
            for (var i = 0; i < seconds * 30f; i++) wheel.Update(mill, 1f / 30f);
        }
        var angle = wheel.Angle;
        Run(2f);
        Check(wheel.Run == 0f && wheel.Angle == angle && !wheel.Wet, "stands still and dry without grain");
        mill.Status = ProductionStatus.Producing;
        Run(0.5f);
        Check(wheel.Run is > 0f and < 0.5f && wheel.Wet, "starts softly");
        Run(2f);
        Check(wheel.Run == 1f && wheel.Angle != angle, "turns while it grinds");
        mill.Status = ProductionStatus.MissingInput;
        Run(1f);
        Check(wheel.Run == 1f, "rides over a short gap");
        Run(2f);
        Check(wheel.Run is > 0f and < 1f, "runs down softly");
        Run(4f);
        angle = wheel.Angle;
        Run(1f);
        Check(wheel.Run == 0f && wheel.Angle == angle && !wheel.Wet, "stands still and dry in the end");
        node.Free();
        GD.Print("SMOKE: mill wheel ok");
    }

    /// <summary>DD-091: herds of the lab farms over some minutes: size follows the yield, everybody stays on the pasture on a tile of
    /// their own, a paused farm calls them home and a new field drives them away.</summary>
    private static void CheckHerds()
    {
        var (sim, _) = ArtLab.Create("herds");
        var heights = new TerrainHeights(sim.Map);
        var taken = new HashSet<int>();
        var herds = new List<(BuildingState Farm, Herd Herd)>();
        foreach (var b in sim.State.Buildings.Values)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            var herd = new Herd(b, def, BuildingModels.YardOf(BuildingMeshFactory.VisualIdFor(def))!, BuildingRenderer.BuildingTransform(heights, def, b.Origin, b.Rotation), taken, sim.Map.Width);
            herd.FindPasture(sim);
            herd.Adjust(b, true);
            herds.Add((b, herd));
        }
        // DD-124: per herd the seconds since a sheep was shorn, and how many were.
        var shorn = new Dictionary<Animal, int>();
        var fleeces = herds.ToDictionary(h => h.Herd, _ => 0);
        void Run(int seconds)
        {
            for (var second = 0; second < seconds; second++)
            {
                foreach (var (farm, herd) in herds) herd.Adjust(farm, false);
                for (var i = 0; i < 10; i++)
                    foreach (var (farm, herd) in herds)
                    {
                        herd.Advance(0.1f);
                        if (herd.Shepherd == Herd.ShepherdState.Home) continue;
                        var at = herd.ShepherdAt;
                        if (!herd.OnPasture(at) && Doorstep.Presence(sim.Grid, at.X, at.Y) > 0f)
                            throw new InvalidOperationException($"shepherd of {farm.Id} left the pasture at {at}");
                    }
                foreach (var (farm, herd) in herds)
                    foreach (var a in herd.Animals)
                    {
                        if (a.Wool <= 0.02f && shorn.TryAdd(a, 0)) fleeces[herd]++;
                        if (!shorn.TryGetValue(a, out var since)) continue;
                        if (a.Wool >= 1f) shorn.Remove(a);
                        else if (since > Herd.WoolSeconds + 2f) throw new InvalidOperationException($"the wool of a sheep of {farm.Id} does not grow back: {a.Wool}");
                        else shorn[a] = since + 1;
                    }
            }
        }
        void Check(string when)
        {
            var tiles = new HashSet<int>();
            foreach (var (farm, herd) in herds)
            {
                var name = $"{farm.DefId} {farm.Id} {when}";
                var outside = herd.Animals.Where(a => !a.Yard).ToList();
                var expected = farm.Enabled ? Herd.SizeFor(herd.Species, farm.Efficiency) : 0;
                if (outside.Count != expected) throw new InvalidOperationException($"{name}: {outside.Count} animals outside instead of {expected} at yield {farm.Efficiency:0.00}");
                if (outside.Count(a => a.Young) != (expected > 1 && farm.Efficiency >= 0.8 ? 1 : 0)) throw new InvalidOperationException($"{name}: wrong number of young animals");
                if (herd.Animals.Count(a => a.Yard) == 0) throw new InvalidOperationException($"{name}: empty yard");
                foreach (var a in outside)
                {
                    if (!herd.OnPasture(a.At)) throw new InvalidOperationException($"{name}: animal at {a.At} left the pasture");
                    if (a.Tile < 0 || !tiles.Add(a.Tile)) throw new InvalidOperationException($"{name}: two animals share a tile near {a.At}");
                }
            }
            if (!tiles.SetEquals(taken)) throw new InvalidOperationException($"herds {when}: {taken.Count} tiles taken by {tiles.Count} animals");
        }
        if (Herd.SizeFor(Species.Sheep, 1) != 6 || Herd.SizeFor(Species.Cow, 1) != 4 || Herd.SizeFor(Species.Sheep, 0.5) != 3 || Herd.SizeFor(Species.Cow, 0.01) != 1 || Herd.SizeFor(Species.Cow, 0) != 0)
            throw new InvalidOperationException("wrong herd sizes");
        Check("at the start");
        CheckLooks(sim, heights, herds.ConvertAll(h => h.Farm));
        for (var i = 0; i < 6; i++) { Run(20); Check($"after {i * 20 + 20} s"); }
        Run(180);
        foreach (var (farm, herd) in herds)
            if (fleeces[herd] > 0 != (farm.DefId == "sheep_farm") || fleeces[herd] > 8)
                throw new InvalidOperationException($"{farm.DefId} {farm.Id} at yield {farm.Efficiency:0.00}: {fleeces[herd]} sheep shorn in five minutes");
        foreach (var (farm, _) in herds) farm.Enabled = false;
        Run(60);
        Check("while paused");
        if (herds.Any(h => h.Herd.Shepherd != Herd.ShepherdState.Home || h.Herd.Animals.Any(a => a.Held))) throw new InvalidOperationException("a shepherd is out while his farm is paused");
        foreach (var (farm, _) in herds) farm.Enabled = true;
        Run(60);
        Check("after the pause");
        // A field right under an animal of the first farm.
        var walker = herds[0].Herd.Animals.First(a => !a.Yard);
        var spot = new TilePos(Mathf.FloorToInt(walker.At.X), Mathf.FloorToInt(walker.At.Y));
        sim.State.Vegetation[sim.Map.Index(spot.X, spot.Y)] = new VegetationState { Tile = spot, Kind = VegetationKind.Field, Crop = "grain", ReadyTick = 0 };
        sim.Grid.Rebuild();
        foreach (var (_, herd) in herds) herd.FindPasture(sim);
        Run(20);
        Check("beside a new field");
        herds[0].Farm.IsRuin = true;
        Run(60);
        if (herds[0].Herd.Animals.Count != 0) throw new InvalidOperationException("animals in a ruin");
        GD.Print($"SMOKE: {herds.Count} herds ok, {fleeces.Values.Sum()} sheep shorn");
    }

    /// <summary>DD-162: a client that joins late sees the same animals as one that saw the farm grow and shrink at another frame rate.</summary>
    private static void CheckLooks(GameSimulation sim, TerrainHeights heights, List<BuildingState> farms)
    {
        Herd New(BuildingState b, HashSet<int> taken)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            var herd = new Herd(b, def, BuildingModels.YardOf(BuildingMeshFactory.VisualIdFor(def))!, BuildingRenderer.BuildingTransform(heights, def, b.Origin, b.Rotation), taken, sim.Map.Width);
            herd.FindPasture(sim);
            return herd;
        }
        string Looks(Herd herd) => string.Join(" ", herd.Animals.Where(a => !a.Leaving).OrderBy(a => a.Number).Select(a => $"{a.Number}:{a.Young}:{a.Coat}:{a.Tint.ToHtml()}:{a.Size}"));
        foreach (var farm in farms)
        {
            var yield = farm.Efficiency;
            var grown = New(farm, []);
            // Up and down, sometimes while others are still on the way home.
            (double Yield, int Steps, float Step)[] past = [(0.3, 90, 0.1f), (0.85, 400, 0.03f), (0.4, 5, 0.1f), (1, 7, 0.07f), (0.2, 3, 0.1f), (yield, 600, 0.1f)];
            foreach (var (now, steps, step) in past)
            {
                farm.Efficiency = now;
                for (var i = 0; i < steps; i++)
                {
                    if (i % 5 == 0) grown.Adjust(farm, false);
                    grown.Advance(step);
                }
            }
            var joined = New(farm, []);
            joined.Adjust(farm, true);
            if (Looks(grown) != Looks(joined)) throw new InvalidOperationException($"{farm.DefId} {farm.Id} looks different on two clients: {Looks(grown)} / {Looks(joined)}");
        }
        // Over many farms every coat turns up.
        var coats = new HashSet<(Species, int)>();
        foreach (var farm in new[] { farms.First(f => f.DefId == "sheep_farm"), farms.First(f => f.DefId == "cattle_farm") })
        {
            var id = farm.Id;
            for (farm.Id = 1; farm.Id <= 60; farm.Id++)
            {
                var herd = New(farm, []);
                herd.Adjust(farm, true);
                foreach (var a in herd.Animals) coats.Add((herd.Species, a.Coat));
            }
            farm.Id = id;
        }
        if (coats.Count != AnimalModels.Coats(Species.Sheep) + AnimalModels.Coats(Species.Cow)) throw new InvalidOperationException($"only {coats.Count} coats in 60 farms");
    }

    /// <summary>DD-165: residents and dogs. Every activity moves without a jump, nobody costs too many triangles, and a renderer that has
    /// watched for a long time shows the same as one that has just begun, as on another client.</summary>
    private static void CheckResidents()
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException($"residents: {what}"); }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        static int Triangles(ArrayMesh? mesh) => (mesh?.GetFaces().Length ?? 0) / 3;
        var (most, activities) = (0, new HashSet<Pastime>());
        foreach (var people in Enum.GetValues<People>())
            foreach (var scene in StreetLife.Samples(people))
            {
                var actor = scene.Actors[0];
                if (actor.Who == Who.Dog) continue;
                activities.Add(actor.Does);
                for (var look = 0; look < FigureKit.ResidentLooks; look++)
                {
                    var parts = FigureKit.Resident(people, actor.Who, look);
                    var props = new[] { ResidentMotion.Held(actor.Does, actor.Seat), ResidentMotion.HeldLeft(actor.Does), ResidentMotion.Before(actor.Does).Prop, ResidentMotion.Furniture(actor.Seat) };
                    var triangles = Triangles(parts.Upper) + 2 * Triangles(parts.Arm) + 2 * Triangles(parts.Leg) + Triangles(parts.Skirt)
                        + props.Where(p => p != StreetProp.None).Sum(p => Triangles(FigureKit.Prop(p)));
                    most = Math.Max(most, triangles);
                    Expect(triangles is > 100 and <= 700, $"{people} {actor.Who} {actor.Does} has {triangles} triangles");
                }
                ResidentPose? last = null;
                var moved = 0f;
                for (var t = 1.0; t < 41.0; t += 0.01)
                {
                    var start = StreetLife.StartOf(scene.House, scene.Slot);
                    var pose = ResidentMotion.Pose(actor, StreetLife.At(scene, 0, start + t * SimConstants.TicksPerSecond)!.Value);
                    if (last is { } was)
                    {
                        var (a, b) = (was.Body, pose.Body);
                        var step = (a.Right - b.Right).Length() + (a.Left - b.Left).Length() + Mathf.Abs(a.Lean - b.Lean) + Mathf.Abs(a.Twist - b.Twist) + Mathf.Abs(a.Roll - b.Roll)
                            + 4f * (Mathf.Abs(a.FootRight - b.FootRight) + Mathf.Abs(a.FootLeft - b.FootLeft)) + Mathf.Abs(was.Turn - pose.Turn);
                        Expect(step < 0.55f, $"{people} {actor.Does} jumps by {step} after {t} s");
                        moved += step;
                    }
                    last = pose;
                }
                Expect(moved > 0.3f, $"{people} {actor.Does} stands still");
            }
        Expect(activities.Count == Enum.GetValues<Pastime>().Length - 1, $"only {activities.Count} activities are shown");

        var (sim, _) = ArtLab.Create("residents");
        foreach (var b in sim.State.Buildings.Values)
            b.Residence = new ResidenceState { TierId = sim.Content.GetBuilding(b.DefId).ResidenceTierId!, Residents = 2 };
        ResidentRenderer New()
        {
            var renderer = new ResidentRenderer { Everywhere = true, Drawn = [] };
            renderer.Settle(() => sim, new TerrainHeights(sim.Map));
            renderer.FindHouses(sim.Grid.LayoutVersion);
            return renderer;
        }
        var (here, seen) = (New(), 0);
        for (var tick = 1000.0; tick < 60000; tick += 137.3)
        {
            here.Draw(tick);
            if (here.Drawn!.Count == 0 || ++seen % 12 != 0) continue;
            var other = New();
            other.Draw(tick);
            Expect(other.Drawn!.SequenceEqual(here.Drawn), $"two clients see different people at tick {tick}");
            other.Free();
        }
        Expect(seen > 40, $"somebody was out only {seen} times");
        here.Free();
        GD.Print($"SMOKE: residents ok ({activities.Count} activities, up to {most} triangles, {watch.ElapsedMilliseconds} ms)");
    }

    /// <summary>DD-178: a cat comes, sleeps, is woken by the farmer and goes on without a jump, and two clients see the same.</summary>
    private static void CheckCats()
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException($"cats: {what}"); }
        static int Triangles(ArrayMesh mesh) => mesh.GetFaces().Length / 3;
        var most = 0;
        for (var coat = 0; coat < AnimalModels.Coats(Species.Cat); coat++)
        {
            var awake = Triangles(AnimalModels.Body(Species.Cat, coat)) + Triangles(AnimalModels.Head(Species.Cat, coat)) + 4 * Triangles(AnimalModels.Leg(Species.Cat, coat));
            var asleep = Triangles(AnimalModels.CurledCat(coat));
            Expect(awake is > 100 and <= 500 && asleep is > 100 and <= 500, $"coat {coat} has {awake} triangles, {asleep} asleep");
            most = Math.Max(most, Math.Max(awake, asleep));
        }
        var (sim, _) = ArtLab.Create("cats:0");
        var farm = sim.State.Buildings.Values.Single();
        var (asleepAt, slot) = (sim.State.Tick, FieldCats.SlotAt(farm.Id, sim.State.Tick));
        FieldCatRenderer New()
        {
            var renderer = new FieldCatRenderer { Everywhere = true, Drawn = [] };
            renderer.Settle(() => sim, new TerrainHeights(sim.Map));
            renderer.FindFarms(sim.Grid.LayoutVersion);
            return renderer;
        }
        var (here, there) = (New(), New());
        var work = 2 * Simulation.Systems.HarvestRules.WalkTicks(farm.HarvestPath!) + 40;
        var (slept, woken, seen) = (0, long.MaxValue, 0);
        (Transform3D At, float Curl, float Sit)? last = null;
        var end = (long)FieldCats.StartOf(farm.Id, slot + 1);
        for (var tick = (long)Math.Ceiling(FieldCats.StartOf(farm.Id, slot)); tick < end; tick++)
        {
            sim.State.Tick = tick;
            farm.Status = tick >= asleepAt && tick < asleepAt + work ? ProductionStatus.Producing : ProductionStatus.MissingResource;
            farm.ProductionTicks = (int)Math.Max(0, tick - asleepAt);
            here.Draw(tick);
            // The other client looks less often.
            if (tick % 9 == 0)
            {
                there.Draw(tick);
                Expect(there.Drawn!.SequenceEqual(here.Drawn!), $"two clients see different cats at tick {tick}");
            }
            (Transform3D At, float Curl, float Sit)? now = here.Drawn!.Count > 0 ? here.Drawn[0] : null;
            if (now is { } n)
            {
                seen++;
                if (n.Curl >= 1f) slept++;
                else if (slept > 0) woken = Math.Min(woken, tick);
                if (last is { } l)
                    Expect(n.At.Origin.DistanceTo(l.At.Origin) < 0.06f && Mathf.Abs(n.Curl - l.Curl) < 0.25f && Mathf.Abs(n.Sit - l.Sit) < 0.15f, $"the cat jumps at tick {tick}");
            }
            last = now;
        }
        Expect(seen > 400 && slept > 0, $"out for {seen} ticks, asleep for {slept}");
        Expect(woken < asleepAt + work, $"the farmer does not wake it, asleep for {slept} ticks");
        Expect(last is null, "the cat does not go home");
        here.Free();
        there.Free();
        GD.Print($"SMOKE: cats ok (up to {most} triangles, out for {seen / 20} s, woken after {(woken - asleepAt) / 20.0:0.0} s)");
    }

    /// <summary>DD-171: Bigfoot and the monster in the sea are out at their time only, move without a jump and are the same for two clients.
    /// A ship drives the monster below.</summary>
    private static void CheckLegends(GameSimulation match)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException($"legends: {what}"); }
        static int Triangles(ArrayMesh mesh) => mesh.GetFaces().Length / 3;
        var bigfoot = Triangles(LegendModels.Torso) + Triangles(LegendModels.Head) + 2 * Triangles(LegendModels.Arm) + 2 * Triangles(LegendModels.Leg);
        var monster = Triangles(LegendModels.SeaNeck) + 3 * Triangles(LegendModels.SeaHump) + Triangles(LegendModels.SeaTail);
        Expect(bigfoot is > 400 and <= 2200 && monster is > 400 and <= 2200, $"{bigfoot} and {monster} triangles");
        var (sim, _) = ArtLab.Create("legends");
        LegendRenderer New(GameSimulation of)
        {
            var renderer = new LegendRenderer { Everywhere = true, Drawn = [] };
            renderer.Settle(() => of, new TerrainHeights(of.Map));
            return renderer;
        }
        var (here, there) = (New(sim), New(sim));
        foreach (var who in Enum.GetValues<Legend>())
        {
            var s = here.Sightings.Find(who, 2)!;
            var parts = who == Legend.Bigfoot ? 6 : 5;
            here.Draw(s.From - 2, 0);
            Expect(here.Drawn!.Count == 0, $"{who} is there before its time");
            Transform3D[] last = [];
            for (var ticks = s.From + 1; ticks < s.To; ticks += 0.5)
            {
                here.Draw(ticks, 0);
                var now = here.Drawn.ToArray();
                if (last.Length == now.Length)
                    for (var i = 0; i < now.Length; i++) Expect(now[i].Origin.DistanceTo(last[i].Origin) < 0.09f, $"{who} part {i} jumps by {now[i].Origin.DistanceTo(last[i].Origin)}");
                last = now;
                if ((int)((ticks - s.From) * 2) % 60 != 0) continue;
                there.Draw(ticks, 0);
                Expect(there.Drawn!.SequenceEqual(now), $"two clients see another {who}");
            }
            here.Draw((s.From + s.To) / 2, 0);
            Expect(here.Drawn.Count == parts, $"{here.Drawn.Count} parts of {who}");
            if (who == Legend.SeaMonster)
            {
                var at = LegendSightings.At(s, (s.From + s.To) / 2)!.Value;
                var ship = sim.State.Ships.Values.First();
                var berth = (ship.X, ship.Y);
                (ship.X, ship.Y) = (at.X, at.Y);
                here.Draw((s.From + s.To) / 2, 0);
                Expect(here.Drawn.Count == 0, "the monster stays up beside a ship");
                (ship.X, ship.Y) = berth;
            }
            here.Draw(s.To + 1, 0);
            Expect(here.Drawn.Count == 0, $"{who} does not leave");
        }
        here.Free();
        there.Free();
        var real = New(match);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (found, slowest) = (0, 0L);
        for (var slot = 0; slot < 20; slot++)
            foreach (var who in Enum.GetValues<Legend>())
            {
                var before = watch.ElapsedMilliseconds;
                if (real.Sightings.Find(who, slot) is not null) found++;
                slowest = Math.Max(slowest, watch.ElapsedMilliseconds - before);
            }
        real.Free();
        Expect(found == 40, $"only {found} of 40 sightings on the real map");
        GD.Print($"SMOKE: legends ok ({bigfoot} and {monster} triangles, slowest search {slowest} ms)");
    }

    /// <summary>DD-163: how many groups a map has, where they go, that they flee and come back, and what hunters do to them.</summary>
    private static void CheckWildlife(GameSimulation match)
    {
        void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException($"wildlife: {what}"); }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var species in new[] { Species.Deer, Species.Boar })
            for (var coat = 0; coat < AnimalModels.Coats(species); coat++)
            {
                var triangles = (AnimalModels.Body(species, coat).GetFaces().Length + AnimalModels.Head(species, coat).GetFaces().Length + 4 * AnimalModels.Leg(species, coat).GetFaces().Length) / 3;
                Expect(triangles is > 100 and <= 620, $"{species} {coat} has {triangles} triangles");
            }
        var (real, forest) = (match.Map, 0);
        for (var i = 0; i < real.TileCount; i++) if (real.GetTerrain(i) == TerrainType.Forest) forest++;
        var (sim, player) = ArtLab.Create("wildlife");
        var counted = new WildlifeRenderer();
        counted.Settle(() => match, new TerrainHeights(real));
        var groups = counted.Groups.Count;
        Expect(groups * 100 <= forest && groups * 260 >= forest, $"{groups} groups in {forest} forest tiles");
        counted.Free();

        var wild = new WildlifeRenderer { Everywhere = true };
        wild.Settle(() => sim, new TerrainHeights(sim.Map));
        void Run(float seconds, Action? each = null)
        {
            for (var t = 0f; t < seconds; t += 0.1f)
            {
                wild.Advance(0.1f, sim.Grid.LayoutVersion);
                each?.Invoke();
                foreach (var g in wild.Groups)
                {
                    Expect(g.Animals.Count + g.Missing <= g.Size, $"{g.Animals.Count} animals in a group of {g.Size}");
                    foreach (var a in g.Animals)
                    {
                        Expect(wild.Ground.Open(a.At), $"{g.Species} at {a.At} on closed ground, {g.State}");
                        if (g.State == WildGroup.Mood.Here && a.Pose != Pose.Walk) Expect(wild.Ground.ToTrunk(a.At) > 0.08f, $"{g.Species} stands in a trunk at {a.At}");
                    }
                    if (g.Quarry is { } q) Expect(wild.Ground.Open(q.At) && !g.Animals.Contains(q), $"the {g.Species} a hunter is after is at {q.At}");
                    if (g.State == WildGroup.Mood.Here) Expect(wild.Ground.Noise(g.Home) is null, $"{g.Species} at home beside a building at {g.Home}");
                }
            }
        }
        Run(1f);
        var here = wild.Groups.Where(g => g.State == WildGroup.Mood.Here).ToList();
        Expect(here.Count >= 3 && here.Any(g => g.Species == Species.Deer) && here.Any(g => g.Species == Species.Boar), $"only {here.Count} of {wild.Groups.Count} groups came");
        string Looks(WildGroup g) => string.Join(" ", g.Animals.OrderBy(a => a.Number).Select(a => $"{a.Number}:{a.Coat}:{a.Size}:{a.Tint.ToHtml()}"));
        Expect(here.All(g => g.Animals.Count == g.Size), "a group is not complete at the start");
        var looks = here.ToDictionary(g => g, Looks);
        Run(60f);
        Expect(here.All(g => g.State == WildGroup.Mood.Here), "a group left without a reason");

        // A soldier walks up to a group: all run, nobody is left, later the same animals come back.
        var shy = here[0];
        var soldier = new UnitState { Id = sim.State.AllocateEntityId(), DefId = sim.Content.Units.First().Id, OwnerId = player, X = shy.Animals[0].At.X + 3, Y = shy.Animals[0].At.Y };
        sim.State.Units.Add(soldier.Id, soldier);
        Run(0.2f);
        Expect(shy.State == WildGroup.Mood.Alarmed, $"{shy.State} with a soldier close by");
        Run(1.5f);
        Expect(shy.State == WildGroup.Mood.Fleeing, $"{shy.State} after the alarm");
        Run(13f);
        Expect(shy.State == WildGroup.Mood.Away && shy.Animals.Count == 0, "the group is still there after the flight");
        sim.State.Units.Remove(soldier.Id);
        var gone = 0f;
        while (shy.State == WildGroup.Mood.Away && gone < 300f) { Run(1f); gone += 1f; }
        Expect(gone is > 25f and < 300f, $"back after {gone} s");
        Run(20f);
        Expect(Looks(shy) == looks[shy], $"other animals came back: {Looks(shy)} instead of {looks[shy]}");

        // The others flee while a hunter waits for one of them. He gives up: it goes after them, and all come back.
        var torn = wild.Groups.First(g => g.CanHunt && g.Animals.Count == g.Size);
        wild.Stalk(98, torn.Home);
        Expect(torn.Quarry is not null && torn.Animals.Count == torn.Size - 1, "nobody comes to a hunter right beside the group");
        torn.Alarm(torn.Home + Vector2.One);
        Run(15f);
        Expect(torn.State == WildGroup.Mood.Away && torn.Quarry is not null, "the quarry left with the others");
        wild.Forget(98);
        for (var t = 0; t < 300 && torn.State != WildGroup.Mood.Here; t++) Run(1f);
        Run(1f);
        Expect(torn.State == WildGroup.Mood.Here && torn.Quarry is null && torn.Animals.Count == torn.Size, $"{torn.Animals.Count} of {torn.Size} are back");

        // Hunters: every group with somebody to spare gives one animal, then has its rest, and gets a new one.
        var (shots, lured) = (0, 0);
        foreach (var g in wild.Groups.Where(g => g.CanHunt).ToList())
        {
            if (!g.CanHunt || g.Animals.Count < g.Size) continue;
            var (adults, young, all) = (g.Adults, g.Animals.Count(a => a.Young), Looks(g));
            var stand = wild.Ground.Edge(g.Home, 7f, new Random(5)) ?? g.Home;
            wild.Stalk(99, stand);
            if (g.Quarry is null) { wild.Forget(99); continue; }
            lured++;
            Run(11f);
            var aim = wild.Aim(99, stand);
            wild.Shoot(99, stand);
            Run(0.5f);
            if (aim is null) { wild.Forget(99); continue; }
            shots++;
            Expect(g.Carcass is { Young: false } && g.State != WildGroup.Mood.Here, "no adult fell, or the others stayed");
            Run(2f);
            Expect(g.Carcass!.Fallen >= 1f && wild.Take(99) == g.Species && g.Carcass is null, "the hunter does not get what he shot");
            wild.Forget(99);
            Expect(!g.CanHunt && g.Missing == 1, "no rest after a shot");
            var waited = 0;
            while ((g.Missing > 0 || g.State != WildGroup.Mood.Here || g.Animals.Exists(a => a.Grown < 1f)) && waited++ < 600)
            {
                Run(1f);
                if (g.State == WildGroup.Mood.Here && g.Missing > 0) Expect(g.Adults == adults - 1 && g.Adults >= WildGroup.KeptAdults && g.Animals.Count(a => a.Young) == young, "wrong animals after the shot");
            }
            Expect(waited is > 60 and < 600 && Looks(g) == all, $"no replacement after {waited} s");
            if (shots == 2) break;
        }
        Expect(shots > 0, $"no animal shot, {lured} came");

        // A house beside a group: it moves away for good.
        var pushed = wild.Groups.First(g => g.State == WildGroup.Mood.Here);
        var house = new BuildingState { Id = sim.State.AllocateEntityId(), DefId = "hunting_lodge", OwnerId = player, Origin = new TilePos(Mathf.FloorToInt(pushed.Home.X), Mathf.FloorToInt(pushed.Home.Y)) };
        foreach (var a in pushed.Animals) Expect(a.At.DistanceTo(pushed.Home) < 9f, $"an animal strayed to {a.At} from {pushed.Home}");
        sim.State.Buildings.Add(house.Id, house);
        sim.Grid.Rebuild();
        var before = pushed.Home;
        // Whoever stands on the site runs out of it.
        for (var t = 0f; t < 200f; t += 0.1f) wild.Advance(0.1f, sim.Grid.LayoutVersion);
        Expect(pushed.State != WildGroup.Mood.Here || pushed.Home.DistanceTo(before) >= WildGround.QuietDistance, "a group stays beside a new house");
        wild.Free();
        GD.Print($"SMOKE: wildlife ok, {here.Count} of {wild.Groups.Count} groups, {shots} shot, {lured} lured, {groups} groups in {forest} forest tiles, {watch.ElapsedMilliseconds} ms");
    }

    private void RunStep()
    {
        switch (_step)
        {
            case 0: // found a settlement with the starting ship
                if (_stepTime < 0.3) return;
                CheckMiningRig();
                CheckTrades();
            CheckUnits();
                CheckMountainShapes(Sim.Map);
                // Generated maps have other outlines, reefs and springs.
                foreach (var id in new[] { "proc_isles_g7_rand_ns_2_5_a_tl", "proc_isles_g7_rand_ns_4_77_20_th" }) CheckMountainShapes(TileMap.FromDefinition(ProceduralMaps.TryCreate(id)!));
                CheckMountainNiches();
                CheckGroundDetails();
                CheckNativeVillage();
                CheckMillWheel();
                CheckHerds();
                CheckWildlife(Sim);
                CheckResidents();
                CheckLegends(Sim);
                CheckCats();
                CheckPonyCoats();
                CheckGraphics();
            CheckAtmosphere();
            CheckRegions();
            CheckShips();
                CheckResidenceLooks();
                foreach (var def in Sim.Content.Buildings)
                {
                    var fp = def.Footprint;
                    for (var look = 0; look < BuildingModels.Variants(BuildingMeshFactory.VisualIdFor(def)); look++)
                    {
                        var bounds = BuildingMeshFactory.Get(BuildingMeshFactory.VisualIdFor(def), fp.Width, fp.Height, look).GetAabb();
                        if (bounds.Size.Y <= 0 || bounds.Position.X < -fp.Width / 2f || bounds.End.X > fp.Width / 2f ||
                            bounds.Position.Z < -fp.Height / 2f || bounds.End.Z > ShoreDocks.FrontLimit(def))
                            throw new InvalidOperationException($"Mesh outside {fp.Width}×{fp.Height} footprint of {def.Id}, look {look}: {bounds}");
                    }
                    if (def.Gate)
                    {
                        // DD-071: every gate shows when it is closed.
                        var shut = (BuildingModels.ClosedGate(BuildingMeshFactory.VisualIdFor(def)) ?? throw new InvalidOperationException($"{def.Id} cannot show that it is closed")).GetAabb();
                        if (shut.Position.X < -fp.Width / 2f || shut.End.X > fp.Width / 2f || shut.Position.Z < -fp.Height / 2f || shut.End.Z > fp.Height / 2f)
                            throw new InvalidOperationException($"Closed gate outside the footprint of {def.Id}: {shut}");
                    }
                    // DD-049: the ruin replacing a burned-down building must fit the same footprint.
                    var ruin = BuildingMeshFactory.Get(BuildingMeshFactory.RuinIdFor(def), fp.Width, fp.Height).GetAabb();
                    if (ruin.Position.X < -fp.Width / 2f || ruin.End.X > fp.Width / 2f || ruin.Position.Z < -fp.Height / 2f || ruin.End.Z > fp.Height / 2f)
                        throw new InvalidOperationException($"Ruin mesh outside {fp.Width}×{fp.Height} footprint: {ruin}");
                }
                var ship = Sim.State.Ships.Values.First(s => s.OwnerId == Player);
                if (!_voyageSent) CheckGuideStart();
                if (!CheckFoundingVoyage(ship)) return;
                var origin = FindFoundOrigin(ship.Id) ?? throw new InvalidOperationException("no valid Trading Post spot near the ship");
                Tool.SelectFoundSettlement(ship.Id);
                var footprint = Sim.Content.Buildings.Single(b => b.IsSettlementCore).Footprint;
                var cursor = origin.Offset((footprint.Width - 1) / 2, (footprint.Height - 1) / 2);
                Click(cursor, cursor);
                _step = 1;
                _stepTime = 0;
                break;
            case 1:
                if (!Sim.State.Settlements.Values.Any(s => s.OwnerId == Player)) return;
                if (Tool.Mode != ToolMode.None) throw new InvalidOperationException("found tool should close after founding");
                CheckGuideFounded();
                Next("settlement founded");
                break;
            case 2: // road drag
            {
                var (start, end) = FindRoad() ?? throw new InvalidOperationException("no road path found");
                _countMark = Sim.State.Roads.Count;
                Tool.SelectRoad();
                Click(start, end);
                // DD-093: a road drawn from bank to bank inside the new territory builds a bridge, if the start island offers one.
                _bridgeTile = FindBridge();
                if (_bridgeTile is { } bridge)
                {
                    Click(bridge.Offset(-_across.X, -_across.Y), bridge.Offset(_across.X, _across.Y));
                }
                else GD.Print("SMOKE: no river tile in own territory, bridge check skipped");
                _step = 3;
                _stepTime = 0;
                break;
            }
            case 3:
                if (Sim.State.Roads.Count <= _countMark) return;
                if (_bridgeTile is { } bt)
                {
                    var placed = Sim.State.Roads.Values.FirstOrDefault(r => r.Tile == bt);
                    if (placed is null) return;
                    if (placed.Kind != RoadKind.Bridge) throw new InvalidOperationException($"road at {bt} is {placed.Kind}, expected Bridge");
                    if (BridgeGap(bt) is { } gap)
                    {
                        if (_stepTime < 1.0) return; // the terrain follows the new layout a frame later
                        throw new InvalidOperationException(gap);
                    }
                }
                CheckGateTurns();
                Next($"{Sim.State.Roads.Count} road tiles" + (_bridgeTile is { } b2 ? $", bridge at {b2}" : ""));
                break;
            case 4: // residence rectangle drag
            {
                var (start, end) = FindResidences() ?? throw new InvalidOperationException("no residence area found");
                _countMark = CountResidences();
                Tool.SelectBuilding("pioneer_residence");
                var ground = _root.GetNode<TerrainRenderer>("Terrain");
                if (!ground.GridWanted) throw new InvalidOperationException("tile grid is hidden while building");
                Click(start, end);
                Tool.Cancel();
                if (ground.GridWanted != (AppSettings.AlwaysShowGrid || LaunchOptions.Grid)) throw new InvalidOperationException("tile grid ignores the setting after building");
                _step = 5;
                _stepTime = 0;
                break;
            }
            case 5:
                if (CountResidences() < _countMark + 2) return;
                CheckReachMarks();
                Next($"{CountResidences()} residences placed");
                break;
            case 6: // speed up and let it run
                _root.Selection.SelectBuilding(Sim.State.Buildings.Values.First(b => b.OwnerId == Player && b.DefId == "pioneer_residence").Id);
                _root.Driver.SetSpeed(4);
                _tickMark = Sim.CurrentTick;
                _step = 7;
                _stepTime = 0;
                break;
            case 7:
                if (_stepTime < 2.0) return;
                if (Sim.State.Speed != 4) throw new InvalidOperationException("speed command not applied");
                if (Sim.CurrentTick - _tickMark < 40) throw new InvalidOperationException($"only {Sim.CurrentTick - _tickMark} ticks in 2 s at 4x");
                if (Sim.State.Buildings[_root.Selection.BuildingId].Construction != ConstructionState.Completed) return;
                if (Hud.BuildingPanel.FindButton("Upgrade") is not { } upgrade) return;
                CheckUpgradeTooltip(upgrade);
                _root.Selection.Clear();
                Next($"advanced {Sim.CurrentTick - _tickMark} ticks at 4x");
                break;
            case 8: // demolish one residence
            {
                CheckFireEvents();
                var b = Sim.State.Buildings.Values.First(x => x.OwnerId == Player && x.DefId == "pioneer_residence");
                _target = b.Id;
                Tool.SelectDemolish();
                Click(b.Origin, b.Origin);
                Tool.Cancel();
                _step = 9;
                _stepTime = 0;
                break;
            }
            case 9:
                if (Sim.State.Buildings.ContainsKey(_target)) return;
                Next("residence demolished");
                break;
            case 10: // building panel + finance window + tax slider command
            {
                var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId];
                _root.Selection.SelectBuilding(tp.Id);
                // The headless window has only 64 x 64 px, the windows need the canvas of a real screen.
                if (DisplayServer.GetName() == "headless") GetTree().Root.Size = new Vector2I(1920, 1080);
                Hud.Finance.Open();
                Hud.Cities.Open();
                Hud.ShipList.Open();
                Hud.Statistics.Open();
                Hud.Events.Open();
                // Replace a detail panel, then let Godot free its scroll region before the next refresh.
                foreach (var title in new[] { "First smoke event", "Second smoke event" })
                {
                    Hud.EventLog.Add(new EventLog.Entry
                    {
                        GameSeconds = 0, Text = title, Color = UiTokens.Text3,
                        Facts = () => [new EventFact("Refresh", (++_eventFactReads).ToString())]
                    });
                    Hud.Events.Select(title);
                }
                var tier = Sim.Content.Tiers[0].Id;
                var tax = Sim.Content.Balance.TaxRate;
                _target = Math.Min(tax.MaxPercent, tax.DefaultPercent + Math.Max(1, tax.StepPercent));
                if (!_root.Actions.SetTaxRate(tier, _target)) throw new InvalidOperationException("tax command rejected: " + _root.Actions.LastResult.Reason);
                _step = 11;
                _stepTime = 0;
                break;
            }
            case 11:
            {
                var tier = Sim.Content.Tiers[0].Id;
                if (!Sim.State.Players[Player].TaxRates.TryGetValue(tier, out var rate) || rate != _target) return;
                if (_stepTime < 0.4) return; // let the panels refresh
                if (!Hud.BuildingPanel.Visible) throw new InvalidOperationException("building panel not shown for the selected Trading Post");
                if (!Hud.Finance.Visible) throw new InvalidOperationException("finance window not open");
                if (!Hud.Cities.Visible || !Hud.ShipList.Visible || !Hud.Statistics.Visible || !Hud.Events.Visible)
                    throw new InvalidOperationException("economy overview windows not open");
                if (Hud.History.Samples.Count == 0) throw new InvalidOperationException("no statistics sample taken");
                var reads = _eventFactReads;
                Hud.Events.Refresh();
                Hud.Events.Select("First smoke event");
                if (_eventFactReads < reads + 2) throw new InvalidOperationException("event facts stopped refreshing after a selection change");
                CheckWindowDrag();
                Hud.Finance.Close();
                Hud.Cities.Close();
                Hud.ShipList.Close();
                Hud.Statistics.Close();
                Hud.Events.Close();
                Next($"building panel '{Hud.BuildingPanel.Title}', tax {tier} = {rate}%, {Hud.EventLog.Entries.Count} logged events");
                break;
            }
            case 12: // control groups + dock the ship at the own Trading Post through the cargo window
            {
                var sh = Sim.State.Ships.Values.First(x => x.OwnerId == Player);
                _shipId = sh.Id;
                _root.Selection.SelectShip(sh.Id);
                _root.SelectTool.AssignGroup(1);
                _root.Selection.Clear();
                _root.SelectTool.RecallGroup(1, add: false);
                if (_root.Selection.ShipId != sh.Id) throw new InvalidOperationException("control group recall failed");
                Hud.ShipPanel.Refresh();
                var cargo = Hud.ShipPanel.FindChild("CargoButton", owned: false) as Button;
                if (cargo is null || !cargo.Visible || cargo.Disabled) throw new InvalidOperationException("cargo unavailable before docking");
                cargo.EmitSignal(Button.SignalName.Pressed);
                var dock = Hud.Cargo.FindChild("DockButton", owned: false) as Button;
                if (!Hud.Cargo.Visible || Hud.Cargo.ShipId != sh.Id || dock is null || !dock.Visible || dock.Disabled)
                    throw new InvalidOperationException("cargo window missing dock action");
                if (Hud.Cargo.FindChildren("load_*", "Button", owned: false).Cast<Button>().Any(b => !b.Disabled))
                    throw new InvalidOperationException("loading allowed before docking");
                dock.EmitSignal(Button.SignalName.Pressed);
                _step = 13;
                _stepTime = 0;
                break;
            }
            case 13:
                if (Sim.State.Ships[_shipId].DockedAtId != Settlement.Id) return;
                if (!Hud.ShipPanel.Visible) throw new InvalidOperationException("ship panel not shown");
                Next("control group recalled, ship docked at the Trading Post");
                break;
            case 14: // cargo window transfer (sh -> island if it carries goods, else island -> sh)
            {
                var sh = Sim.State.Ships[_shipId];
                if (!Hud.Cargo.Visible) throw new InvalidOperationException("cargo window closed while docking");
                var carried = sh.Cargo.FirstOrDefault(c => c.Resource is not null && c.Amount > 0)?.Resource;
                _transferToShip = carried is null;
                _resource = carried ?? Sim.Content.Goods.First(g => Settlement.GetAmount(g.Id) > 0).Id;
                _countMark = sh.CargoAmount(_resource);
                var direction = _transferToShip ? "load" : "unload";
                var transfer = Hud.Cargo.FindChild($"{direction}_{_resource}_1", owned: false) as Button
                    ?? throw new InvalidOperationException("cargo transfer button missing");
                if (transfer.Disabled) return; // wait for the open window's periodic refresh
                transfer.EmitSignal(Button.SignalName.Pressed);
                if (!_root.Actions.LastResult.Success)
                    throw new InvalidOperationException("cargo transfer rejected: " + _root.Actions.LastResult.Reason);
                _step = 15;
                _stepTime = 0;
                break;
            }
            case 15:
                if (Sim.State.Ships[_shipId].CargoAmount(_resource) != _countMark + (_transferToShip ? 1 : -1)) return;
                Next($"cargo transfer {(_transferToShip ? "island -> ship" : "ship -> island")} of {_resource}");
                break;
            case 16: // Assign route without any route opens the editor on a new one (DD-114): TP -> trader, instructions, save
            {
                Hud.Cargo.Close();
                var trader = Sim.State.Traders.Values.First();
                var editor = Hud.Routes;
                _root.Selection.SelectShip(_shipId);
                Hud.ShipPanel.Refresh();
                if (Hud.ShipPanel.FindChild("RouteButton", owned: false) is not Button { Disabled: false } assign)
                    throw new InvalidOperationException("Assign route missing on the ship panel");
                assign.EmitSignal(Button.SignalName.Pressed);
                if (!editor.Visible || editor.Draft is not { RouteId: 0, Stops.Count: 0 })
                    throw new InvalidOperationException("Assign route did not open the editor with a new route");
                editor.AddStop(RouteStopKind.Settlement, Settlement.Id);
                editor.AddStop(RouteStopKind.Trader, trader.Id);
                editor.AddInstruction(0, "wood", CargoAction.Load, 5);
                editor.AddInstruction(1, "wood", CargoAction.Unload);
                _countMark = Sim.State.TradeRoutes.Count;
                if (!editor.Save()) throw new InvalidOperationException("route create rejected: " + _root.Actions.LastResult.Reason);
                _step = 17;
                _stepTime = 0;
                break;
            }
            case 17:
                if (Hud.Routes.Draft is not { RouteId: > 0 } draft || Sim.State.TradeRoutes.Count <= _countMark) return;
                _target = draft.RouteId;
                if (Sim.State.Ships[_shipId].TradeRouteId != _target) return; // joins on save, without Assign
                if (!_root.Actions.UnassignShip(_shipId)) throw new InvalidOperationException("unassign rejected: " + _root.Actions.LastResult.Reason);
                Next($"route {_target} created with {Sim.State.TradeRoutes[_target].Stops.Count} stops, the ship joined it");
                break;
            case 18: // assign the selected ship, pause, reorder + save
            {
                if (Sim.State.Ships[_shipId].TradeRouteId != 0) return;
                _root.Selection.SelectShip(_shipId);
                if (Hud.Routes.AssignSelectedShips() != 1) throw new InvalidOperationException("assign rejected: " + _root.Actions.LastResult.Reason);
                Hud.Routes.TogglePause();
                Hud.Routes.MoveStop(1, -1);
                if (!Hud.Routes.Save()) throw new InvalidOperationException("route update rejected: " + _root.Actions.LastResult.Reason);
                _step = 19;
                _stepTime = 0;
                break;
            }
            case 19:
            {
                var route = Sim.State.TradeRoutes[_target];
                if (Sim.State.Ships[_shipId].TradeRouteId != _target || !route.Paused || route.Stops[0].Kind != RouteStopKind.Trader) return;
                Hud.Routes.TogglePause();
                _step = 20;
                _stepTime = 0;
                break;
            }
            case 20:
            {
                if (Sim.State.TradeRoutes[_target].Paused) return;
                // Trader selection opens the trader window; box selection over the whole view picks own ships.
                var trader = Sim.State.Traders.Values.First();
                _root.Selection.SelectTrader(trader.Id);
                Hud.Trader.Refresh();
                if (!Hud.Trader.Visible) throw new InvalidOperationException("trader window did not open");
                Hud.Trader.Close();
                _root.SelectTool.BoxSelect(GetViewport().GetVisibleRect(), add: false);
                _root.Selection.SelectShip(_shipId);
                CheckTerrainPicking();
                CheckTraderPicking();
                Next($"ship assigned, paused/resumed, stops reordered, trader window, box select; sounds played {SoundFx.PlayCount}, carts visible {_root.Carts.DrivingCarts}, minimap bakes {Hud.Minimap.BakeCount}");
                break;
            }
            case 21:
            {
                var savePath = SaveManager.Save(Sim, "Smoke", $"smoke_{Guid.NewGuid():N}");
                try
                {
                    var restored = SaveManager.Load(savePath, Sim.Content);
                    if (restored.CurrentTick != Sim.CurrentTick ||
                        restored.State.Ships[_shipId].TradeRouteId != Sim.State.Ships[_shipId].TradeRouteId ||
                        !restored.State.Ships[_shipId].Cargo.Select(c => (c.Resource, c.Amount))
                            .SequenceEqual(Sim.State.Ships[_shipId].Cargo.Select(c => (c.Resource, c.Amount))))
                        throw new InvalidOperationException("Save roundtrip changed tick, route or cargo");
                }
                finally
                {
                    if (!SaveManager.Delete(savePath)) GD.PushWarning("Temporary smoke save could not be removed");
                }
                var controls = _root.GetNode<MatchControls>("UI/MatchControls");
                controls._UnhandledInput(new InputEventKey { Keycode = Key.F8, Pressed = true });
                controls._UnhandledInput(new InputEventKey { Keycode = Key.F7, Pressed = true });
                if (!Hud.Performance.Visible || !Hud.Performance.IsProcessing())
                    throw new InvalidOperationException("F7 did not start the performance overlay");
                Next("save/load and debug toggle");
                break;
            }
            case 22:
                _root.GetNode<MatchControls>("UI/MatchControls")._UnhandledInput(new InputEventKey { Keycode = Key.F8, Pressed = true });
                _root.GetNode<MatchControls>("UI/MatchControls")._UnhandledInput(new InputEventKey { Keycode = Key.F7, Pressed = true });
                if (Hud.Performance.Visible || Hud.Performance.IsProcessing())
                    throw new InvalidOperationException("Hidden performance overlay still active");
                AddChild(_numberCheck = new NumberInputCheck());
                Next("debug closed");
                break;
            case 23: // number fields: typing and mouse wheel (DD-113)
                if (_stepTime < 0.3) return; // layout first
                CheckIslandInfo();
                _numberCheck!.Run();
                _numberCheck.QueueFree();
                Hud.ToggleStockDropdown();
                Next("number fields take typing, wheel, Enter and Esc");
                break;
            case 24: // stock dropdown: the wheel scrolls and never closes it
                if (_stepTime < 0.3) return; // layout first
                CheckStockDropdownWheel();
                Next("stock dropdown stays open at both ends of the list, a click outside closes it");
                break;
            case 25: // F10 hides the UI (DD-131)
                CheckHiddenUi();
                break;
            case 26: // F6 opens the photo mode (DD-170)
                CheckPhotoMode();
                break;
            case 27: // optional screenshots, then exit
                if (LaunchOptions.ScreenshotPath is { } path && DisplayServer.GetName() != "headless")
                {
                    if (_shot == 0)
                    {
                        // 1: trade route editor + cargo window over the harbour.
                        _shot = 1;
                        _stepTime = 0;
                        _root.Selection.SelectShip(_shipId);
                        Hud.Cargo.OpenFor(_shipId); // step 16 closed it; reopen for the panels shot
                        Hud.Routes.Open();
                        var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId];
                        _root.CameraRig.JumpTo(new Vector3(tp.Origin.X + 1.5f, 0, tp.Origin.Y + 1.5f), 22f);
                        return;
                    }
                    if (_shot == 1)
                    {
                        if (_stepTime < 1.2) return;
                        Save(path.Replace(".png", "_panels.png"));
                        Hud.Cargo.Close();
                        Hud.Routes.Close();
                        // 2: build preview + building panel + finance.
                        var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId];
                        _root.Selection.SelectBuilding(tp.Id);
                        Hud.Finance.Open();
                        _root.CameraRig.JumpTo(new Vector3(tp.Origin.X + 1.5f, 0, tp.Origin.Y + 1.5f), 18f);
                        Tool.SelectBuilding("forester");
                        Tool.ForcedHover = tp.Origin.Offset(-3, 4);
                        _shot = 2;
                        _stepTime = 0;
                        return;
                    }
                    if (_shot == 2)
                    {
                        if (_stepTime < 1.5) return;
                        Save(path);
                        if ((_bridgeTile ?? NearestRiver()) is not { } bridge) { _shot = 4; return; }
                        // 3: the smoke bridge, or the river closest to the Trading Post (DD-016 rendering).
                        Tool.ForcedHover = null;
                        Tool.Cancel();
                        _root.Selection.Clear();
                        Hud.Finance.Close();
                        Hud.Routes.Close();
                        Hud.Cargo.Close();
                        _root.CameraRig.JumpTo(new Vector3(bridge.X + 0.5f, 0, bridge.Y + 0.5f), 10f);
                        // DD-093: the preview of the next road across the river, with its bridge and cost.
                        if (FindBridge() is { } next)
                        {
                            Tool.SelectRoad();
                            Tool.ForcedHover = next.Offset(-_across.X, -_across.Y);
                            Tool.Press();
                            Tool.ForcedHover = next.Offset(_across.X, _across.Y);
                        }
                        _shot = 3;
                        _stepTime = 0;
                        return;
                    }
                    if (_shot == 3)
                    {
                        if (_stepTime < 1.5) return;
                        Save(path.Replace(".png", "_bridge.png"));
                        _shot = 4;
                    }
                }
                _done = true;
                GD.Print($"SMOKE TEST PASSED (tick {Sim.CurrentTick}, {Sim.State.Buildings.Count} buildings, {Sim.State.Roads.Count} roads, {Sim.State.TradeRoutes.Count} routes)");
                var tree = GetTree();
                MatchLauncher.ReturnToMenu(tree);
                tree.CreateTimer(0.4).Timeout += () => tree.Quit();
                break;
        }
    }

    private int _hidePhase, _photoPhase;
    private (Vector3 Focus, float Zoom, Atmosphere.Choice Air, float Sun) _before;

    private static void CheckUpgradeTooltip(KitButton button)
    {
        if (button is not { DisabledReason: { } reason, Tip: { Body: { } body, Footer: { } cost } })
            throw new InvalidOperationException("expected a blocked upgrade with a description and cost");

        var tooltip = (Control)button._MakeCustomTooltip(button.TooltipText)!;
        var lines = tooltip.GetChildren().OfType<Label>().Select(label => label.Text).ToArray();
        tooltip.Free();
        foreach (var line in new[] { body, cost, reason })
            if (!lines.Contains(line) || !button.TooltipText.Contains(line, StringComparison.Ordinal))
                throw new InvalidOperationException($"blocked upgrade tooltip missing '{line}'");
    }

    private void CheckHiddenUi()
    {
        var hidden = _root.HiddenUi ?? throw new InvalidOperationException("no node hides the UI");
        var ui = _root.GetNode<CanvasLayer>("UI");
        var ground = _root.GetNode<TerrainRenderer>("Terrain");
        var middle = GetViewport().GetVisibleRect().GetCenter();
        void Press(Key key) => GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        void Expect(bool ok, string problem)
        {
            if (!ok) throw new InvalidOperationException("hidden UI: " + problem);
        }
        bool Shown(string name) => _root.GetNode<Node3D>(name).IsVisibleInTree();
        switch (_hidePhase)
        {
            case 0:
                _root.Selection.SelectShip(_shipId);
                Press(Key.F10);
                Expect(hidden.Active && !ui.Visible && !Hud.IsVisibleInTree(), "F10 does not hide the HUD");
                Expect(!Shown("Territory") && !Shown("PirateZones") && !Shown("SelectionMarkers") && !Shown("BuildTool"), "markings stay in the world");
                Expect(hidden.HintVisible, "no hint with the key");
                Press(Key.G);
                Expect(!Hud.Economy.Visible, "G opened a window");
                foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
                    foreach (var pressed in new[] { true, false })
                        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = middle, GlobalPosition = middle });
                Expect(_root.Selection.ShipId == _shipId, "a click changed the selection");
                Press(Sim.State.Speed == 2 ? Key.F1 : Key.F2);
                _target = Sim.State.Speed == 2 ? 1 : 2;
                _hidePhase = 1;
                break;
            case 1:
                if (Sim.State.Speed != _target || hidden.HintVisible) return; // both within the step timeout
                GetViewport().PushInput(new InputEventMouseMotion { Position = middle, GlobalPosition = middle, Relative = new Vector2(3, 0) });
                Expect(hidden.HintVisible, "no hint when the mouse moves");
                Press(Key.Escape);
                var controls = _root.GetNode<MatchControls>("UI/MatchControls");
                Expect(!hidden.Active && ui.Visible && !hidden.HintVisible && !controls.MenuOpen, "Esc does not just show the UI");
                Expect(Shown("Territory") && Shown("SelectionMarkers") && _root.Selection.ShipId == _shipId, "selection or markings are lost");
                Tool.SelectBuilding("forester");
                Press(Key.F10);
                Expect(hidden.Active && !ground.GridWanted, "the grid stays");
                Press(Key.F10);
                Expect(!hidden.Active && Tool.Mode == ToolMode.Building && ground.GridWanted && Shown("BuildTool"), "the tool is lost");
                Tool.Cancel();
                controls.PreviewMenu();
                Press(Key.F10);
                Expect(!hidden.Active, "F10 hides the match menu");
                controls.PreviewClear();
                Next("F10 hides the UI, only camera and speed work, F10 and Esc bring it back");
                break;
        }
    }

    private void CheckPhotoMode()
    {
        var photo = _root.PhotoMode ?? throw new InvalidOperationException("no photo mode");
        var rig = _root.CameraRig;
        var air = _root.Atmosphere;
        void Press(Key key) => GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        void Expect(bool ok, string problem)
        {
            if (!ok) throw new InvalidOperationException("photo mode: " + problem);
        }
        switch (_photoPhase)
        {
            case 0:
                _before = (rig.Focus, rig.Zoom, air.Chosen, air.SunTurn);
                Press(Key.F6);
                Expect(photo.Active && photo.Camera!.Current && !Hud.IsVisibleInTree(), "F6 does not open it");
                air.SetTime(19.4f);
                air.SetWeather(Weather.Storm, 1f);
                air.SunTurn = 40f;
                Press(Key.G);
                Expect(!Hud.Economy.Visible, "G opened a window");
                photo.ClearPath();
                photo.Path.Stops.Add(photo.StopHere(1f));
                photo.Camera.Show(photo.Camera.Pose with { Yaw = photo.Camera.Pose.Yaw + 30f, Y = photo.Camera.Pose.Y + 4f });
                photo.Path.Stops.Add(photo.StopHere(0.5f));
                photo.Start();
                _photoPhase = 1;
                break;
            case 1:
                if (photo.Playing) return; // within the step timeout
                Expect(Mathf.Abs(photo.Camera!.Pose.Y - photo.Path.Stops[1].Pose.Y) < 0.1f, "the path does not end at its last stop");
                photo.ClearPath();
                Press(Key.F6);
                Expect(!photo.Active && Hud.IsVisibleInTree() && rig.Photo is null, "F6 does not close it");
                Expect(rig.Focus.IsEqualApprox(_before.Focus) && Mathf.IsEqualApprox(rig.Zoom, _before.Zoom), "the camera of the match moved");
                Expect(air.Chosen == _before.Air && air.SunTurn == _before.Sun, "time, weather or sun stay changed");
                Next("F6 opens the photo mode, a camera path plays to its end, and everything is back afterwards");
                break;
        }
    }

    // DD-083: the village window opens for a tribe of the Quick Play map and closes again without changing the match.
    private void CheckNativeVillage()
    {
        if (Sim.State.NativeTribes.FirstOrDefault(t => t.Status == NativeTribeStatus.Active) is not { } tribe)
        {
            GD.Print("SMOKE: no native tribe on this map, village window check skipped");
            return;
        }
        Hud.NativeVillage.OpenFor(tribe.Id);
        if (!Hud.NativeVillage.Visible || Hud.NativeVillage.Title != tribe.Name)
            throw new InvalidOperationException("native village window not shown");
        Hud.NativeVillage.Close();
    }

    /// <summary>DD-099: a service building marks the houses in its reach, a building without a service marks none.</summary>
    private void CheckReachMarks()
    {
        var house = Sim.State.Buildings.Values.First(b => b.OwnerId == Player && b.DefId == "pioneer_residence");
        var marks = new ReachMarks();
        AddChild(marks);
        marks.Initialize(new TerrainHeights(Sim.Map));
        BuildingState Planned(string id) => new() { DefId = id, Origin = house.Origin.Offset(4, 0), OwnerId = Player, SettlementId = house.SettlementId };
        marks.Show(Sim, Planned("marketplace"), works: false);
        var inReach = marks.NoRoadCount;
        if (marks.ServedCount != 0 || inReach < 2) throw new InvalidOperationException($"Marketplace without road marks {marks.ServedCount} served and {inReach} unserved houses");
        marks.Show(Sim, Planned("marketplace"), works: true);
        if (marks.ServedCount + marks.NoRoadCount != inReach) throw new InvalidOperationException("Reach marks depend on the road");
        marks.Show(Sim, Planned("weaver"), works: true);
        if (marks.ServedCount + marks.NoRoadCount != 0) throw new InvalidOperationException("Weaver marks houses");
        marks.QueueFree();
        Tool.SelectBuilding("marketplace");
        Tool.ForcedHover = house.Origin;
        Tool._Process(0);
        if (Tool.PreviewReach.Served + Tool.PreviewReach.NoRoad < 2 || !Tool.TooltipText.Contains("Houses served", StringComparison.Ordinal))
            throw new InvalidOperationException("Marketplace preview does not mark the houses in reach");
        CheckMarketOverBorder(house.Origin);
        Tool.ForcedHover = null;
        Tool.Cancel();
    }

    /// <summary>DD-106: a Marketplace whose origin lies on unclaimed land still previews green and marks its houses.</summary>
    private void CheckMarketOverBorder(TilePos house)
    {
        var def = Sim.Content.GetBuilding("marketplace");
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, Tool.BuildRotation);
        const int reach = 11;
        for (var dy = -reach; dy <= reach; dy++)
        for (var dx = -reach; dx <= reach; dx++)
        {
            var origin = house.Offset(dx, dy);
            if (dx * dx + dy * dy > reach * reach || !Sim.Map.InBounds(origin) || Sim.Grid.TerritoryAt(origin) != 0) continue;
            PlacementCheck.CheckBuilding(Sim, Player, def.Id, origin, Tool.BuildRotation, _check);
            if (!_check.Tiles.All(t => t.IsValid)) continue;
            Tool.ForcedHover = origin.Offset((w - 1) / 2, (h - 1) / 2);
            Tool._Process(0);
            if (Tool.PreviewReach.Served + Tool.PreviewReach.NoRoad == 0)
                throw new InvalidOperationException("Marketplace over the border marks no houses");
            GD.Print($"SMOKE: Marketplace over the border at {origin}");
            return;
        }
        GD.Print("SMOKE: no Marketplace site over the border near the houses");
    }

    /// <summary>DD-115: the click card shows everything uncut and is replaced by the next one, the large map finds the
    /// island under the pointer, an uncharted island gives nothing away.</summary>
    private void CheckIslandInfo()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Island info: {what}");
        }
        static Vector3 At(IslandDefinition i) => new(i.Anchor.X + 0.5f, 0, i.Anchor.Y + 0.5f);
        var home = Sim.Map.GetIsland(Settlement.IslandId)!;
        var crop = Sim.Content.FindFertility(home.Fertilities[0])!.Name;

        var before = Hud.Notifications.Count;
        Hud.ShowIslandInfo(home, null);
        Hud.ShowIslandInfo(home, null);
        Check(Hud.Notifications.Count <= before + 1, "a second click added a second card");
        Check(Hud.ToastTexts.Contains($"{home.Name}, Surveyed"), "title is not the island: " + string.Join(" | ", Hud.ToastTexts));
        var card = Hud.Notifications.GetChildren().OfType<NoticeCard>().Last(c => !c.IsQueuedForDeletion() && Texts(c).Contains($"{home.Name}, Surveyed"));
        Check(Texts(card).Contains(crop) && Texts(card).Contains("Iron deposits") && !Texts(card).Contains("(2x)"), "card text: " + Texts(card));

        var town = $"{Settlement.Name} ({Sim.State.Players[Settlement.OwnerId].Name})";
        Check(Texts(card).Contains($"Towns: {town}"), "click card without the town (DD-123): " + Texts(card));

        Check(card.MeasureHeight() < 140, $"card measures {card.MeasureHeight()} px before its first layout");

        _root.CameraRig.JumpTo(At(home));
        var soundsBeforeMap = SoundFx.PlayCount;
        Hud.LargeMap.Toggle();
        Check(SoundFx.PlayCount == soundsBeforeMap + 1, "opening the large map must request one sound");
        Check(Hud.LargeMap.IslandAt(Hud.LargeMap.PointOf(At(home))) == home, "large map does not find the home island");
        // Nothing on top may swallow the pointer (headless runs know no pointer position, only the hovered control).
        void Point(Control map, Vector2 at)
        {
            at = map.GetGlobalTransformWithCanvas() * at;
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            Check(GetViewport().GuiGetHoveredControl() == map, $"{map.Name} is covered by {GetViewport().GuiGetHoveredControl()?.GetPath()}");
        }
        Point(Hud.LargeMap, Hud.LargeMap.PointOf(At(home)));
        // Open sea: a water tile with no island near it.
        var sea = Enumerable.Range(0, Sim.Map.TileCount).Select(Sim.Map.PosOf).First(p => p.X % 10 == 5 && p.Y % 10 == 5
            && Enumerable.Range(-13, 27).All(dy => Enumerable.Range(-13, 27).All(dx => Sim.Map.GetIslandIndex(p.Offset(dx, dy)) < 0)));
        Check(Hud.LargeMap.IslandAt(Hud.LargeMap.PointOf(new Vector3(sea.X + 0.5f, 0, sea.Y + 0.5f))) is null, $"island at open sea {sea}");
        var soundsBeforeClose = SoundFx.PlayCount;
        Hud.LargeMap.Toggle();
        Check(SoundFx.PlayCount == soundsBeforeClose, "closing the large map must not repeat the opening cue");
        Point(Hud.Minimap, Hud.Minimap.Size / 2);
        Hud.IslandCard._Process(0);
        Check(!Hud.IslandCard.Visible, "card on the small minimap (DD-116)");

        string Card(IslandDefinition island)
        {
            Hud.IslandCard.Forced = (island, new Vector2(100, 100));
            Hud.IslandCard._Process(0);
            var text = Hud.IslandCard.PlainText;
            Hud.IslandCard.Forced = null;
            Hud.IslandCard._Process(0);
            return text;
        }
        Check(Card(home).Contains(home.Name) && Card(home).Contains(crop), "home card: " + Card(home));
        // DD-123: the open card follows a new town name. Set directly, a rename command would need a tick.
        Hud.IslandCard.Forced = (home, new Vector2(100, 100));
        Hud.IslandCard._Process(0);
        Check(Hud.IslandCard.PlainText.Contains(town), "home card without the town: " + Hud.IslandCard.PlainText);
        var oldName = Settlement.Name;
        Settlement.Name = "Port Royal";
        Hud.IslandCard._Process(0);
        var renamed = Hud.IslandCard.PlainText;
        Settlement.Name = oldName;
        Hud.IslandCard.Forced = null;
        Hud.IslandCard._Process(0);
        Check(renamed.Contains("Port Royal (") && renamed.Contains(home.Name) && !renamed.Contains(town), "card keeps the old town name: " + renamed);
        var unknown = Sim.Map.Islands.First(i => i.Fertilities.Count > 0 && !_root.Driver.IsExplored(i.Id));
        var closed = Card(unknown);
        Check(closed.Contains("Uncharted") && !unknown.Fertilities.Any(f => closed.Contains(Sim.Content.FindFertility(f)!.Name)) && !closed.Contains("mountain"),
            "uncharted card gives away: " + closed);
        GD.Print("SMOKE: island info ok");

        static string Texts(Node node) => string.Join("\n", node.FindChildren("*", "Label", true, false).Cast<Label>().Select(l => l.Text));
    }

    // Probe an isolated presentation instance without changing the match or its inventory.
    private void CheckMiningRig()
    {
        var island = Sim.Map.Islands.First(i => i.IronDeposits.Count > 0);
        var marker = island.IronDeposits[0];
        var top = new Vector3(marker.X + .5f, 12f, marker.Y + .5f);
        var picked = new TerrainHeights(Sim.Map).PickMountain(top, top - Vector3.Up * 12f);
        if (picked != marker || GameText.Survey(Sim, -1, island, picked).Contains("iron", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Mountain picking or survey visibility failed");
        var heights = new TerrainHeights(Sim.Map);
        var mine = Sim.Content.GetBuilding("iron_mine");
        Tool.SelectBuilding(mine.Id);
        Tool.ForcedHover = marker;
        Tool._Process(0);
        if (!Tool.TooltipText.Contains("surveyed mountain edge", StringComparison.Ordinal))
            throw new InvalidOperationException("Iron placement preview missing");
        Tool.SelectBuilding("quarry");
        Tool._Process(0);
        if (!Tool.TooltipText.Contains("Workplaces: 2", StringComparison.Ordinal))
            throw new InvalidOperationException("Quarry entrance preview missing its two workplaces");
        var workshop = Sim.Content.GetBuilding("stonemason");
        Tool.SelectBuilding(workshop.Id);
        Tool._Process(0);
        if (!Tool.TooltipText.Contains($"Walking range: {workshop.QuarryRange} tiles", StringComparison.Ordinal))
            throw new InvalidOperationException("Stonemason preview missing its walking range");
        var weaver = Sim.Content.GetBuilding("weaver");
        Tool.SelectBuilding(weaver.Id);
        Tool._Process(0);
        if (!Tool.TooltipText.Contains($"within {weaver.FetchRadius} tiles", StringComparison.Ordinal) ||
            !Tool.TooltipText.Contains("Fetches", StringComparison.Ordinal))
            throw new InvalidOperationException("Weaver preview missing its carrier catchment");
        Tool.SelectBuilding("sheep_farm");
        Tool._Process(0);
        if (!Tool.TooltipText.Contains("No road needed", StringComparison.Ordinal))
            throw new InvalidOperationException("Sheep farm preview should say no road is needed");
        Tool.ForcedHover = null;
        Tool.Cancel();
        var site = new MeshInstance3D { Mesh = BuildingMeshFactory.Get(mine.VisualId, mine.Footprint.Width, mine.Footprint.Height) };
        AddChild(site);
        var now = FrameTime.AtOnce;
        var miner = new WorkerFigure(site, Trade.Miner);
        for (var rotation = 0; rotation < 4; rotation++)
        {
            site.Transform = BuildingRenderer.FootprintTransform(heights, marker, mine.Footprint.Width, mine.Footprint.Height, rotation);
            var mouths = MiningRules.Entrances(marker, mine, rotation);
            var front = site.Transform * Vector3.Back;
            var mx = (mouths[0].X + mouths[^1].X) * .5f + .5f;
            var mz = (mouths[0].Y + mouths[^1].Y) * .5f + .5f;
            if (!Mathf.IsEqualApprox(front.X, mx) || !Mathf.IsEqualApprox(front.Z, mz))
                throw new InvalidOperationException("Portal faces away from pickup tile");
            var center = site.Position;
            var start = center.Lerp(front, .12f);
            var direction = new Vector2(-site.Basis.Z.X, -site.Basis.Z.Z);
            miner.Pose(new MiningWorker(start.X, start.Z, marker, true, false), new WorkTime(Trade.Miner, 0.4f, 54f), direction, start.Y, -1, now);
            if (miner.HasLoad || !Mathf.IsEqualApprox(miner.Position.X, start.X))
                throw new InvalidOperationException("Mining scene failed at the rock face");
            var end = center.Lerp(front, .48f);
            miner.Pose(new MiningWorker(end.X, end.Z, marker, false, true), default, direction, end.Y, -1, now);
            if (!miner.HasLoad || !Mathf.IsEqualApprox(miner.Position.Z, end.Z))
                throw new InvalidOperationException("Miner did not carry the return load");
        }
        // Workers of every player show regardless of exploration (DD-013); a building without a trip shows none.
        miner.Update(Sim, new BuildingState { Origin = marker }, site, heights, -1, now);
        if (site.GetNode<Node3D>("Worker").Visible)
            throw new InvalidOperationException("Idle worker visible");
        var second = new WorkerFigure(site, Trade.Miner);
        var mason = new MiningWorker(marker.X + 1.5, marker.Y + .5, marker, true, false);
        miner.Pose(mason, new WorkTime(Trade.Mason, 1f, 10f), Vector2.Left, site.Position.Y, 0, now);
        second.Pose(mason, new WorkTime(Trade.Mason, 1f, 10f), Vector2.Left, site.Position.Y, 1, now);
        if (second.Position.DistanceTo(miner.Position) < .3f)
            throw new InvalidOperationException("Quarry workers overlap");
        var carrier = new WorkerFigure(site, Trade.Miner);
        carrier.PoseCarrier(new CarrierWalker(marker.X + .5, marker.Y + .5, false, "wool", 1), false, Vector2.Down, site.Position.Y, now);
        if (carrier.HasLoad) throw new InvalidOperationException("Outbound carrier shows a load");
        carrier.PoseCarrier(new CarrierWalker(marker.X + .5, marker.Y + .5, true, "wool", 1), true, Vector2.Up, site.Position.Y, now);
        if (!carrier.HasLoad || !Mathf.IsEqualApprox(carrier.Position.X, marker.X + .5f))
            throw new InvalidOperationException("Returning carrier did not carry its load");
        site.QueueFree();
    }

    /// <summary>DD-097: a mountain covers exactly its rock tiles. Its rock starts at the outline and never reaches over it, every tile inside
    /// is clearly higher than the building land, and a click on the summit finds the mountain.</summary>
    private static void CheckMountainShapes(TileMap map)
    {
        var heights = new TerrainHeights(map);
        bool Rock(float x, float z) => map.GetTerrain(Mathf.FloorToInt(x), Mathf.FloorToInt(z)) == TerrainType.Rock;
        foreach (var model in heights.Mountains.Models)
        {
            var summit = Vector3.Zero;
            foreach (var v in model.Build().Vertices)
            {
                if (v.Y > summit.Y) summit = v;
                // Corners that lie on the border of a tile belong to both sides.
                if (v.Y > TerrainHeights.LandLevel + 0.02f && !Rock(v.X, v.Z) && !Rock(v.X - 0.01f, v.Z - 0.01f) && !Rock(v.X + 0.01f, v.Z + 0.01f))
                    throw new InvalidOperationException($"{model.Kind} mountain reaches over its tiles at {v}");
            }
            if (model.InSea) CheckReef(model, Rock);
            if (model.Kind == MountainKind.Reef) continue;
            if (summit.Y < TerrainHeights.LandLevel + 1.5f) throw new InvalidOperationException($"{model.Kind} mountain without a summit: {summit}");
            // Just below the tip, along a steep look from above.
            summit.Y -= 0.2f;
            if (heights.PickMountain(summit + new Vector3(8f, 12f, 8f), summit - new Vector3(8f, 12f, 8f)) is not { } hit || !Rock(hit.X, hit.Y))
                throw new InvalidOperationException($"{model.Kind} summit at {summit} cannot be picked");
        }
        for (var i = 0; i < map.TileCount; i++)
        {
            if (map.GetTerrain(i) != TerrainType.Rock || heights.Mountains.Models[heights.Mountains.ModelAt(i)].Kind == MountainKind.Reef) continue;
            var (x, y) = (i % map.Width, i / map.Width);
            if (heights.Mountains.Rise(x + 0.5f, y + 0.5f) < 0.25f) throw new InvalidOperationException($"hole in the mountain at {x},{y}");
        }
        // Every client builds the same reefs, and neighbours on the map do not look alike (DD-174).
        var (reefs, again) = (heights.Mountains.Models.Where(m => m.InSea).ToList(), new TerrainHeights(map).Mountains.Models.Where(m => m.InSea).ToList());
        for (var i = 0; i < reefs.Count; i++)
        {
            if (!reefs[i].Build().Vertices.AsSpan().SequenceEqual(again[i].Build().Vertices)) throw new InvalidOperationException($"reef {i} looks different when built again");
            if (i > 0 && reefs[i].Look == reefs[i - 1].Look) throw new InvalidOperationException($"reefs {i - 1} and {i} look alike: {reefs[i].Look}");
        }
        GD.Print($"SMOKE: reefs {string.Join(", ", reefs.Select(r => r.Look))}, {(reefs.Count == 0 ? 0 : reefs.Max(r => r.Bodies.Sum(b => b.Faces.Length)))} faces at most");
        GD.Print("SMOKE: mountains " + string.Join(", ", heights.Mountains.Models.GroupBy(m => m.Kind).OrderBy(g => g.Key).Select(g =>
        {
            var highest = g.MaxBy(m => m.Rise)!.Build().Vertices.MaxBy(v => v.Y);
            return $"{g.Key} {g.Count()} (highest {(int)highest.X},{(int)highest.Z})";
        })));
    }

    /// <summary>DD-174: every rock of a reef stands with its foot deep in the water, comes up through the surface and leaves the water around its tiles free.</summary>
    private static void CheckReef(MountainModel model, Func<float, float, bool> rock)
    {
        const float sea = TerrainHeights.WaterLevel - TerrainHeights.LandLevel;
        if (model.Bodies.Count < 2) throw new InvalidOperationException($"reef {model.Look} has only {model.Bodies.Count} rocks");
        foreach (var body in model.Bodies)
        {
            var edges = new Dictionary<(Vector3, Vector3), int>();
            var (low, high) = (float.MaxValue, float.MinValue);
            foreach (var f in body.Faces)
            {
                foreach (var (a, b) in new[] { (f.A.At, f.B.At), (f.B.At, f.C.At), (f.C.At, f.A.At) })
                {
                    (low, high) = (Mathf.Min(low, a.Y), Mathf.Max(high, a.Y));
                    if (a.Y > sea && !rock(a.X, a.Z) && !rock(a.X - 0.01f, a.Z - 0.01f) && !rock(a.X + 0.01f, a.Z + 0.01f)) throw new InvalidOperationException($"reef {model.Look} reaches over its tiles at {a}");
                    if (!edges.Remove((b, a))) edges[(a, b)] = 1;
                }
            }
            if (low > sea - 0.5f || high < sea + 0.05f) throw new InvalidOperationException($"reef {model.Look}: a rock from {low - sea:0.00} to {high - sea:0.00} above the water");
            // Open only at the foot, and where the bow of an arch runs into its rock.
            if (model.Look != MountainModel.Reef.Arch && edges.Keys.Any(e => e.Item1.Y > sea - 0.3f)) throw new InvalidOperationException($"reef {model.Look}: a rock has a hole above its foot");
        }
    }

    /// <summary>DD-177: <see cref="TerrainBuilder.GroundAt"/> is the ground that is drawn, and no stone, flower or reed stands above it.</summary>
    private void CheckGroundDetails()
    {
        var heights = new TerrainHeights(Sim.Map);
        var tested = 0;
        foreach (var shape in new TerrainBuilder(heights).All())
            for (var i = 0; i < shape.Indices.Length; i += 3)
            {
                var (a, b, c) = (shape.Vertices[shape.Indices[i]], shape.Vertices[shape.Indices[i + 1]], shape.Vertices[shape.Indices[i + 2]]);
                // Mountains have a ground of their own. Every seventh triangle is enough.
                var p = a * 0.5f + b * 0.3f + c * 0.2f;
                if (i % 7 != 0 || heights.SolidRock(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z))) continue;
                tested++;
                var ground = TerrainBuilder.GroundAt(heights, p.X, p.Z);
                if (Mathf.Abs(ground - p.Y) > 0.002f) throw new InvalidOperationException($"ground at ({p.X:0.00}, {p.Z:0.00}) drawn at {p.Y:0.000}, expected at {ground:0.000}");
            }
        using var scatter = new ScatterRenderer();
        scatter.Initialize(_root.Driver, heights);
        var (all, floating) = scatter.Grounded();
        if (tested == 0 || all == 0) throw new InvalidOperationException($"{tested} triangles and {all} details to check");
        if (floating > 0) throw new InvalidOperationException($"{floating} of {all} small details float above the ground");
        GD.Print($"SMOKE: {all} small details on the ground, {tested} triangles of the ground checked");
    }

    /// <summary>DD-090: mines and quarries stand level with the road in a niche of the rock, on every side of a mountain, and the
    /// rock closes again without them.</summary>
    private void CheckMountainNiches()
    {
        var map = Sim.Map;
        var heights = new TerrainHeights(map);
        var rock = Enumerable.Range(0, map.TileCount).Where(i => map.GetTerrain(i) == TerrainType.Rock && map.GetIsland(new TilePos(i % map.Width, i / map.Width)) is not null)
            .Select(i => new TilePos(i % map.Width, i / map.Width)).ToList();
        using var scatter = new ScatterRenderer();
        scatter.Initialize(_root.Driver, heights);
        var moved = 0;
        foreach (var id in new[] { "iron_mine", "gold_mine", "quarry" })
        {
            var def = Sim.Content.GetBuilding(id);
            var (w, h) = (def.Footprint.Width, def.Footprint.Height);
            for (var rotation = 0; rotation < 4; rotation++)
            {
                var found = MountainSites.Facing(rock, rotation, t => heights.SolidRock(t.X, t.Y), map.IsBuildable);
                if (found.Count == 0) throw new InvalidOperationException($"no mountain site faces rotation {rotation}");
                var origin = found[0].Origin;
                var (cx, cy) = Footprint.Center(origin, w, h, rotation);
                var tiles = Footprint.Tiles(origin, w, h, rotation);
                var place = BuildingRenderer.FootprintTransform(heights, origin, w, h, rotation);
                // Local z +0.5 is the front edge of the footprint, -0.5 the edge towards the mountain.
                float Surface(float x, float z) { var p = place * new Vector3(x, 0f, z); return heights.SurfaceAt(p.X, p.Z); }
                var closed = Surface(0f, -0.2f);
                heights.SetMountainSites(tiles.ToDictionary(map.Index, _ => new MountainField.Site(new Vector2((float)cx, (float)cy), rotation, def.QuarrySlots > 0)));
                if (!Mathf.IsEqualApprox(place.Origin.Y, TerrainHeights.LandLevel))
                    throw new InvalidOperationException($"{id} rotation {rotation} floats at {place.Origin.Y}");
                var columns = new[] { -0.6f, 0f, 0.6f };
                foreach (var x in columns)
                    if (Mathf.Abs(Surface(x, 0.3f) - TerrainHeights.LandLevel) > 0.08f)
                        throw new InvalidOperationException($"{id} rotation {rotation}: floor not level at {x}: {Surface(x, 0.3f)}");
                // A mine has a sheer face in its footprint. The quarry fills the footprint with cut blocks, its mountain starts at the
                // back edge and may fall off towards a corner.
                var low = def.QuarrySlots > 0 ? columns.Max(x => Surface(x, -0.52f)) - 0.6f : columns.Min(x => Surface(x, -0.2f)) - 0.9f;
                if (low < TerrainHeights.LandLevel)
                    throw new InvalidOperationException($"{id} rotation {rotation}: no rock behind the site ({low - TerrainHeights.LandLevel})");
                moved += scatter.Loose();
                scatter.Settle();
                if (scatter.Loose() is var loose and > 0) throw new InvalidOperationException($"{id} rotation {rotation}: {loose} bushes or ore stones do not stand on the rock");
                heights.SetMountainSites([]);
                scatter.Settle();
                if (!Mathf.IsEqualApprox(Surface(0f, -0.2f), closed) || Surface(0f, 0.2f) < TerrainHeights.LandLevel + 0.1f)
                    throw new InvalidOperationException($"{id} rotation {rotation}: the mountain did not close again");
            }
        }
        if (moved == 0) throw new InvalidOperationException("no bush or ore stone stood near a mountain site, the check says nothing");
        GD.Print($"SMOKE: {moved} details on mountains moved onto the rock around new sites");
    }

    private void Save(string path)
    {
        using var image = GetViewport().GetTexture().GetImage();
        var err = image.SavePng(path);
        GD.Print($"SMOKE: screenshot {path} ({err})");
    }

    /// <summary>DD-103: running fires are urgent in the Events log, a merged report stays open until the last building is
    /// safe, "burned down" until the ruin is gone. No tick runs in between and the state is put back.</summary>
    private void CheckFireEvents()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("fire events: " + what);
        }

        var houses = Sim.State.Buildings.Values.Where(b => b.OwnerId == Player && b.Residence is not null && !b.IsRuin && b.FireTicks == 0).Take(2).ToList();
        Check(houses.Count == 2, "needs two houses");
        Check(houses[0].DefId == houses[1].DefId, "needs two houses of one kind");
        var (first, second) = (houses[0], houses[1]);
        var before = Hud.EventLog.Unread;

        first.FireTicks = 2;
        second.FireTicks = 1; // the younger fire, reported last
        Hud.ReportRunningDisasters();
        var fire = Hud.EventLog.Entries[0];
        Check(fire.Priority == UI.Kit.NotificationPriority.Urgent && fire.NeedsAttention && fire.Count == 2, "two burning houses are not one urgent entry");
        Check(Hud.EventLog.Unread == before + 1, "not counted on the Events button");
        Check(Hud.ToastTexts.Contains(fire.Text), "no card");
        var atSecond = fire.Location;
        second.FireTicks = 0;
        Hud.EventLog.Update();
        Hud.Notifications.Update(0);
        Check(fire.NeedsAttention && Hud.ToastTexts.Contains(fire.Text), "solved while a house still burns");
        Check(fire.Location is not null && fire.Location != atSecond, "does not jump to the house that still burns");
        first.FireTicks = 0;
        Hud.EventLog.Update();
        Hud.Notifications.Update(0);
        Check(fire.Resolved && !Hud.ToastTexts.Contains(fire.Text), "still open after the fires");

        first.IsRuin = true;
        Hud.OnSimEvent(new SimEvent(Sim.CurrentTick, SimEventType.BuildingBurnedDown, Player) { EntityId = first.Id, Message = first.DefId });
        var ruin = Hud.EventLog.Entries[0];
        Hud.EventLog.Update();
        Check(ruin.Priority == UI.Kit.NotificationPriority.Urgent && ruin.NeedsAttention, "burned down is not urgent");
        first.IsRuin = false;
        Hud.EventLog.Update();
        Hud.Notifications.Update(0);
        Check(ruin.Resolved && Hud.EventLog.Unread == before, "still open without a ruin");
        GD.Print("SMOKE: fires are urgent in the Events log until they are out and the ruin is gone");
    }

    /// <summary>DD-102: drags the Events window by its header with real mouse events, then checks the limits, the reset
    /// and that a click on a window behind brings it to the front, also for Esc.</summary>
    private void CheckWindowDrag()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("window drag: " + what);
        }

        var viewport = GetViewport();
        void Move(Vector2 at, bool held) => viewport.PushInput(new InputEventMouseMotion
        {
            Position = at, GlobalPosition = at, ButtonMask = held ? MouseButtonMask.Left : 0,
        }, true);
        void Button(Vector2 at, bool pressed, bool twice = false) => viewport.PushInput(new InputEventMouseButton
        {
            Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = pressed, DoubleClick = twice,
            ButtonMask = pressed ? MouseButtonMask.Left : 0,
        }, true);
        void Drag(Vector2 from, Vector2 to)
        {
            Move(from, false);
            Button(from, true);
            Move(from.Lerp(to, 0.5f), true);
            Move(to, true);
            Button(to, false);
        }

        var window = Hud.Events;
        var grip = new Vector2(60, 24); // on the title
        var home = window.Position;
        Check(viewport.GetVisibleRect().Size.X >= 1600, $"canvas too small for the check, {viewport.GetVisibleRect().Size}");
        Drag(home + grip, home + grip + new Vector2(-90, 40));
        Check(window.Position == home + new Vector2(-90, 40), $"moved from {home} to {window.Position}");
        Check(!window.Dragging, "still dragging after the release");
        window.Close();
        window.Open();
        Check(window.Position == home + new Vector2(-90, 40), $"place forgotten after closing, {window.Position} {window.Size} instead of {home + new Vector2(-90, 40)}");
        var canvas = viewport.GetVisibleRect().Size;
        Drag(window.Position + grip, new Vector2(canvas.X - 1, canvas.Y - 1));
        Check(window.Position.X <= canvas.X - 200 && window.Position.Y <= canvas.Y - 60, $"header lost at the lower right, {window.Position}");
        Drag(window.Position + grip, new Vector2(window.Position.X, 0));
        Check(window.Position.Y >= 48, $"header behind the top bar, {window.Position}");
        Button(window.Position + grip, true, twice: true);
        Button(window.Position + grip, false);
        Check(window.Position == home, "double click did not reset the place");

        // Move the front window down: the title of the Economy window behind it is free and a click raises it.
        var behind = Hud.Economy;
        Drag(home + grip, home + grip + new Vector2(0, 200));
        var title = behind.Position + grip;
        Move(title, false);
        Button(title, true);
        Button(title, false);
        Check(behind.GetIndex() > window.GetIndex(), "a click did not bring the window to the front");
        Check(Hud.Escape.CloseTop() && !behind.Visible && window.Visible, "Esc did not close the front window");
        Move(window.Position + grip, false);
        Button(window.Position + grip, true, twice: true);
        Button(window.Position + grip, false);
        GD.Print("SMOKE: windows can be dragged by the header");
    }

    /// <summary>Scrolls the open stock dropdown past both ends with real wheel events. Godot sends the wheel as a mouse
    /// button and a list at its end passes it on, so the popup behind must not take it for a click outside.</summary>
    private void CheckStockDropdownWheel()
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("stock dropdown: " + what);
        }

        void Button(Vector2 at, MouseButton button)
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            foreach (var pressed in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed, Factor = 1 }, true);
        }

        Check(Hud.StockDropdownOpen && Hud.StockList is not null, "did not open");
        var list = Hud.StockList!;
        var over = list.GetGlobalRect().GetCenter();
        for (var i = 0; i < 100 && Hud.StockDropdownOpen; i++) Button(over, MouseButton.WheelDown);
        Check(Hud.StockDropdownOpen, "closed by the wheel at the end of the list");
        Check(list.ScrollVertical > 0 && list.IsAtBottom, $"wheel did not scroll to the end, at {list.ScrollVertical}");
        for (var i = 0; i < 100 && Hud.StockDropdownOpen; i++) Button(over, MouseButton.WheelUp);
        Check(Hud.StockDropdownOpen && list.ScrollVertical == 0, "closed by the wheel at the start of the list");

        var outside = new Vector2(4, GetViewport().GetVisibleRect().Size.Y - 4);
        Button(outside, MouseButton.WheelDown);
        Check(Hud.StockDropdownOpen, "closed by the wheel outside");
        Button(outside, MouseButton.Left);
        Check(!Hud.StockDropdownOpen, "a click outside did not close it");
    }

    /// <summary>Press at <paramref name="from"/>, drag to <paramref name="to"/>, release (same path as the mouse).</summary>
    private void Click(TilePos from, TilePos to)
    {
        Tool.ForcedHover = from;
        Tool.Press();
        Tool.ForcedHover = to;
        Tool.Release();
        Tool.ForcedHover = null;
    }

    /// <summary>DD-161: held over a straight road, the city gate turns by itself so that the road runs through its middle.</summary>
    private void CheckGateTurns()
    {
        bool Road(TilePos t, int dx, int dy) => Sim.Grid.HasRoad(t.Offset(dx, dy));
        var roads = Sim.State.Roads.Values.Where(r => r.OwnerId == Player && RoadTypes.IsLand(r.Kind)).Select(r => r.Tile).ToList();
        var alongX = roads.Where(t => Road(t, 1, 0) && Road(t, -1, 0) && !Road(t, 0, 1) && !Road(t, 0, -1)).Take(1);
        var alongY = roads.Where(t => Road(t, 0, 1) && Road(t, 0, -1) && !Road(t, 1, 0) && !Road(t, -1, 0) && !Road(t, 1, 1) && !Road(t, -1, 1)).Take(1);
        var held = 0;
        foreach (var (tile, odd) in alongX.Select(t => (t, 1)).Concat(alongY.Select(t => (t, 0))))
            for (var turn = 0; turn < 2; turn++)
            {
                Tool.SelectBuilding("city_gate");
                Tool.ForcedHover = tile.Offset(9, 9);
                Tool._Process(0);
                while (Tool.BuildRotation % 2 != turn) Tool.RotateBy(1);
                Tool.ForcedHover = tile;
                Tool._Process(0);
                if (Tool.BuildRotation % 2 != odd) throw new InvalidOperationException($"city gate stands across the road at {tile} (rotation {Tool.BuildRotation}, before {turn})");
                Tool.RotateBy(1);
                Tool._Process(0);
                if (Tool.BuildRotation % 2 == odd) throw new InvalidOperationException("R does not turn the city gate over a road");
                held++;
            }
        Tool.Cancel();
        Tool.ForcedHover = null;
        if (held == 0) throw new InvalidOperationException("no straight road for the city gate");
    }

    private int CountResidences() => Sim.State.Buildings.Values.Count(b => b.OwnerId == Player && b.DefId == "pioneer_residence");

    private bool _voyageSent;

    /// <summary>DD-109: a founding site out of range reports missing cargo at once and otherwise sends the ship there.
    /// True once the ship is on its way (the founding near the ship then replaces the voyage).</summary>
    private bool CheckFoundingVoyage(ShipState ship)
    {
        if (_voyageSent) return ship.Orders.Count > 0 && ship.Orders[0].Kind == ShipOrderKind.FoundSettlement;
        var far = FindFarSite(ship) ?? throw new InvalidOperationException("no founding site out of range");
        string? message = null;
        void Hear(string text) => message = text;
        Tool.Feedback += Hear;
        try
        {
            var amounts = ship.Cargo.Select(c => c.Amount).ToList();
            foreach (var slot in ship.Cargo) slot.Amount = 0;
            Tool.SelectFoundSettlement(ship.Id);
            if (message is null || !message.StartsWith("The ship is missing", StringComparison.Ordinal)) throw new InvalidOperationException($"missing cargo not reported: {message}");
            message = null;
            Click(far, far);
            if (message is null || Tool.Mode != ToolMode.FoundSettlement) throw new InvalidOperationException("click without cargo should be refused and keep the tool");
            GD.Print($"SMOKE: founding without cargo says '{message}'");
            for (var i = 0; i < amounts.Count; i++) ship.Cargo[i].Amount = amounts[i];
            message = null;
            Click(far, far);
            if (message is not null || Tool.Mode != ToolMode.None) throw new InvalidOperationException($"founding voyage not started: {message}");
        }
        finally { Tool.Feedback -= Hear; }
        _voyageSent = true;
        return false;
    }

    /// <summary>Centre of the nearest Trading Post site that only lacks range and that the ship can sail to.</summary>
    private TilePos? FindFarSite(ShipState ship)
    {
        TilePos? best = null;
        var bestD = int.MaxValue;
        var at = new TilePos((int)ship.X, (int)ship.Y);
        for (var y = 0; y < Sim.Map.Height; y++)
        for (var x = 0; x < Sim.Map.Width; x++)
        {
            var o = new TilePos(x, y);
            var d = o.DistanceSquared(at);
            if (d >= bestD || d < 400) continue;
            for (var r = 0; r < 4; r++)
            {
                if (!PlacementCheck.FacesWater(Sim, o, r) || PlacementCheck.CheckFoundSettlement(Sim, Player, ship.Id, o, r, _check)
                    || _check.PrimaryReason != CommandRejectReason.OutOfRange || PlacementCheck.FoundingApproach(Sim, ship, o, r) is null) continue;
                bestD = d;
                best = o.Offset(1, 1);
                break;
            }
        }
        return best;
    }

    private TilePos? FindFoundOrigin(int shipId)
    {
        var ship = Sim.State.Ships[shipId];
        var r = (int)Sim.Content.Balance.FoundSettlementMaxShipDistance;
        TilePos? best = null;
        var bestD = int.MaxValue;
        for (var y = (int)ship.Y - r; y <= (int)ship.Y + r; y++)
        for (var x = (int)ship.X - r; x <= (int)ship.X + r; x++)
        {
            var o = new TilePos(x, y);
            if (PlacementCheck.FoundingRotation(Sim, Player, shipId, o, _check) < 0) continue;
            var d = o.DistanceSquared(new TilePos((int)ship.X, (int)ship.Y));
            if (d < bestD) { bestD = d; best = o; }
        }
        return best;
    }

    private SettlementState Settlement => Sim.State.Settlements.Values.First(s => s.OwnerId == Player);

    private (TilePos, TilePos)? FindRoad()
    {
        var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId];
        var path = new List<TilePos>();
        var fp = Sim.Content.FindBuilding(tp.DefId)!.Footprint;
        foreach (var start in Footprint.AdjacentTiles(tp.Origin, fp.Width, fp.Height, tp.Rotation))
        {
            foreach (var d in TilePos.Orthogonal)
            {
                var end = new TilePos(start.X + d.X * 6, start.Y + d.Y * 6);
                GridShapes.LPath(start, end, path);
                PlacementCheck.CheckRoads(Sim, Player, path, _check);
                if (_check.AllValid && _check.NewTileCount == path.Count) return (start, end);
            }
        }
        return null;
    }

    /// <summary>DD-096: the deck lies at island level, and the land at both ends stays there up to the bridge. Null if so,
    /// otherwise what is wrong.</summary>
    private string? BridgeGap(TilePos bridge)
    {
        if (_root.CameraRig.Heights is not { } heights) return "camera has no height field";
        var land = TerrainHeights.LandLevel;
        if (!Mathf.IsEqualApprox(heights.TileTop(bridge.X, bridge.Y), land)) return $"bridge {bridge} deck at {heights.TileTop(bridge.X, bridge.Y):0.000}, island at {land:0.000}";
        foreach (var side in new[] { -1, 1 })
        {
            var end = bridge.Offset(_across.X * side, _across.Y * side);
            if (Sim.Map.GetTerrain(end.X, end.Y) is TerrainType.Beach or TerrainType.River or TerrainType.Lake) continue;
            foreach (var t in new[] { 0.5f, 1f })
            {
                var (x, z) = (bridge.X + 0.5f + _across.X * side * t, bridge.Y + 0.5f + _across.Y * side * t);
                var ground = heights.Field.Height(x, z);
                if (Mathf.Abs(ground - land) > 0.01f) return $"ground at ({x:0.0}, {z:0.0}) beside bridge {bridge} at {ground:0.000}, island at {land:0.000}";
            }
        }
        return null;
    }

    /// <summary>First river tile (row-major) in the player's territory where a road from bank to bank is valid and
    /// needs exactly one bridge.</summary>
    private TilePos? FindBridge()
    {
        var map = Sim.Map;
        var territory = Sim.State.TerritorySettlement;
        var id = Settlement.Id;
        var path = new List<TilePos>(3);
        for (var i = 0; i < map.TileCount && i < territory.Length; i++)
        {
            if (territory[i] != id || map.GetTerrain(i) != TerrainType.River) continue;
            var river = new TilePos(i % map.Width, i / map.Width);
            foreach (var across in new[] { new TilePos(1, 0), new TilePos(0, 1) })
            {
                path.Clear();
                for (var step = -1; step <= 1; step++) path.Add(river.Offset(across.X * step, across.Y * step));
                PlacementCheck.CheckRoads(Sim, Player, path, _check);
                if (!_check.AllValid || _check.NewTileCount != 3 || _check.NewBridgeCount != 1) continue;
                _across = across;
                return river;
            }
        }
        return null;
    }

    private TilePos? NearestRiver()
    {
        var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId].Origin;
        TilePos? best = null;
        var bestD = int.MaxValue;
        for (var i = 0; i < Sim.Map.TileCount; i++)
        {
            if (Sim.Map.GetTerrain(i) != TerrainType.River) continue;
            var p = new TilePos(i % Sim.Map.Width, i / Sim.Map.Width);
            var d = p.DistanceSquared(tp);
            if (d < bestD) { bestD = d; best = p; }
        }
        return best;
    }

    private (TilePos, TilePos)? FindResidences()
    {
        var tp = Sim.State.Buildings[Settlement.TradingPostBuildingId];
        var origins = new List<TilePos>();
        for (var r = 2; r < 12; r++)
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var o = new TilePos(tp.Origin.X + dx, tp.Origin.Y + dy);
            GridShapes.RectangleFill(o, o.Offset(2, 0), 2, 2, 0, origins);
            if (!PlacementCheck.CheckBuildings(Sim, Player, "pioneer_residence", origins, 0, _check) || !_check.AllValid) continue;
            // Build tool centres the footprint on the cursor: for 2x2 the cursor tile is the origin.
            return (o, o.Offset(2, 0));
        }
        return null;
    }

    private void Fail(string message)
    {
        _done = true;
        GD.PushError($"SMOKE TEST FAILED: {message}");
        GD.Print($"SMOKE TEST FAILED: {message}");
        GetTree().Quit(1);
    }
}
