using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>DD-071/DD-073 world-anchored bars drawn as a screen overlay below the HUD (panels cover them): health of
/// land units (above the head, at terrain height), ships and damaged attackable buildings, shown when selected,
/// damaged, hovered or while Alt is held; fill green → yellow → red inside a frame in the owner colour. Trading Posts
/// being captured get a capture bar in the capturer's colour; selected or hovered, it names the block reason. Reads
/// sim state only; no per-frame allocations (building and capture lists refresh a few times per second).</summary>
public sealed partial class HealthBars : Control
{
    private static readonly Vector2 UnitBar = new(26, 4);
    private static readonly Vector2 ShipBar = new(44, 5);
    private static readonly Vector2 BuildingBar = new(50, 5);
    private static readonly Vector2 CaptureBar = new(84, 8);
    private static readonly Color Back = new(0.05f, 0.04f, 0.03f, 0.8f);

    private struct DefenseEntry
    {
        public int Id;
        public Vector3 Top;
        public int Max;
    }

    private struct CaptureEntry
    {
        public int KontorId;
        public Vector3 Top;
        public CaptureStatus Status;
    }

    private SimDriver _driver = null!;
    private CameraRig _camera = null!;
    private UnitRenderer _units = null!;
    private ShipRenderer _ships = null!;
    private TerrainHeights _heights = null!;
    private Selection _selection = null!;
    private readonly List<DefenseEntry> _defense = new(64);
    private readonly List<CaptureEntry> _captures = new(8);
    private double _defenseRefresh, _captureRefresh;
    private int _hoverUnit;
    private bool _alt;
    private Font _font = null!;

    private GameSimulation Sim => _driver.Sim;

    /// <summary>Buildings with a health bar candidate (towers, castles, walls) and Kontore with a capture bar.</summary>
    public int DefenseBuildings => _defense.Count;
    public int CaptureBars => _captures.Count;

    public void Initialize(SimDriver driver, CameraRig camera, UnitRenderer units, ShipRenderer ships, TerrainHeights heights, Selection selection)
    {
        _driver = driver;
        _camera = camera;
        _units = units;
        _ships = ships;
        _heights = heights;
        _selection = selection;
        _font = ThemeDB.FallbackFont;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Bar fill for a health fraction: green at full, yellow at half, red when nearly dead.</summary>
    public static Color FillColor(float fraction)
    {
        fraction = Mathf.Clamp(fraction, 0f, 1f);
        var green = new Color(0.3f, 0.85f, 0.3f);
        var yellow = new Color(0.95f, 0.85f, 0.25f);
        var red = new Color(0.9f, 0.22f, 0.15f);
        return fraction >= 0.5f ? yellow.Lerp(green, (fraction - 0.5f) * 2f) : red.Lerp(yellow, fraction * 2f);
    }

    /// <summary>Player-facing reason why a capture bar does not fill.</summary>
    public static string CaptureBlockText(CaptureBlock block) => block switch
    {
        CaptureBlock.NotAtWar => "Not at war with the owner: no capture",
        CaptureBlock.PeacefulMode => "Peaceful mode: no capture",
        CaptureBlock.DefendersNearby => "Blocked: defenders in range",
        CaptureBlock.DefenseBuildingNearby => "Blocked: tower or castle active nearby",
        CaptureBlock.NoAttackers => "No attackers in range: falling back",
        CaptureBlock.NotCapturable => "Cannot be captured",
        _ => "",
    };

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        _defenseRefresh -= delta;
        if (_defenseRefresh <= 0)
        {
            _defenseRefresh = 0.5;
            RefreshDefense();
        }
        _captureRefresh -= delta;
        if (_captureRefresh <= 0)
        {
            _captureRefresh = 0.25;
            RefreshCaptures();
        }
        _alt = Godot.Input.IsKeyPressed(Key.Alt);
        var mouse = GetViewport().GetMousePosition();
        _hoverUnit = GetViewport().GuiGetHoveredControl() is null ? _units.PickScreen(_camera.Camera, mouse, null, 18f) : 0;
        QueueRedraw();
    }

    private void RefreshDefense()
    {
        _defense.Clear();
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.IsRuin || b.Construction != ConstructionState.Completed || Sim.Content.FindBuilding(b.DefId) is not { Defense: { } defense } def) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var (cx, cy) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var top = _heights.FootprintBase(b.Origin.X, b.Origin.Y, w, h) + Math.Max(0.7f + 0.4f * Math.Max(w, h), BuildingModels.WallTop + 0.45f) + (defense.Range > 0 ? 1.3f : 0f);
            _defense.Add(new DefenseEntry { Id = b.Id, Top = new Vector3((float)cx, top, (float)cy), Max = BuildingCombatRules.MaxHealth(def) });
        }
    }

    private void RefreshCaptures()
    {
        _captures.Clear();
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (ConquestRules.Status(Sim, s.TradingPostBuildingId) is not { } status || (status.Progress <= 0 && status.Capturer == 0)) continue;
            var b = Sim.State.Buildings[s.TradingPostBuildingId];
            var def = Sim.Content.GetBuilding(b.DefId);
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var (cx, cy) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var top = _heights.FootprintBase(b.Origin.X, b.Origin.Y, w, h) + 2.4f;
            _captures.Add(new CaptureEntry { KontorId = b.Id, Top = new Vector3((float)cx, top, (float)cy), Status = status });
        }
    }

    public override void _Draw()
    {
        if (_driver?.Sim is null) return;
        var cam = _camera.Camera;
        var view = GetViewportRect().Grow(40);
        foreach (var e in _defense)
        {
            if (!Sim.State.Buildings.TryGetValue(e.Id, out var b) || b.IsRuin) continue;
            var health = Math.Max(0, e.Max - b.Damage);
            if (health >= e.Max && !_alt && _selection.BuildingId != b.Id) continue;
            DrawBar(cam, view, e.Top, BuildingBar, health, e.Max, OwnerColor(b.OwnerId));
        }
        foreach (var s in Sim.State.Ships.Values)
        {
            if (Sim.Content.FindShip(s.DefId) is not { } def || _ships.GetShipPose(s.Id) is not { } pose) continue;
            if (s.Health >= def.MaxHealth && !_alt && !_selection.IsShipSelected(s.Id)) continue;
            DrawBar(cam, view, pose.Position + new Vector3(0, pose.Model.Height + 0.30f, 0), ShipBar, s.Health, def.MaxHealth, OwnerColor(s.OwnerId));
        }
        foreach (var u in Sim.State.Units.Values)
        {
            if (Sim.Content.FindUnit(u.DefId) is not { } def) continue;
            if (u.Health >= def.MaxHealth && !_alt && u.Id != _hoverUnit && !_selection.IsUnitSelected(u.Id)) continue;
            if (!_units.TryGetHead(u.Id, out var head)) continue;
            DrawBar(cam, view, head + new Vector3(0, 0.12f, 0), UnitBar, u.Health, def.MaxHealth, OwnerColor(u.OwnerId));
        }
        var mouse = GetViewport().GetMousePosition();
        foreach (var c in _captures) DrawCapture(cam, view, c, mouse);
    }

    private void DrawBar(Camera3D cam, Rect2 view, Vector3 world, Vector2 size, int health, int max, Color frame)
    {
        if (max <= 0 || cam.IsPositionBehind(world)) return;
        var p = cam.UnprojectPosition(world);
        if (!view.HasPoint(p)) return;
        var rect = new Rect2(p - new Vector2(size.X * 0.5f, size.Y), size);
        DrawRect(rect.Grow(2), Back);
        DrawRect(rect.Grow(1), frame);
        DrawRect(rect, Back);
        var f = Mathf.Clamp((float)health / max, 0f, 1f);
        if (f > 0) DrawRect(new Rect2(rect.Position, new Vector2(Mathf.Max(1f, rect.Size.X * f), rect.Size.Y)), FillColor(f));
    }

    private void DrawCapture(Camera3D cam, Rect2 view, CaptureEntry c, Vector2 mouse)
    {
        if (cam.IsPositionBehind(c.Top)) return;
        var p = cam.UnprojectPosition(c.Top);
        if (!view.HasPoint(p)) return;
        var st = c.Status;
        var rect = new Rect2(p - new Vector2(CaptureBar.X * 0.5f, CaptureBar.Y), CaptureBar);
        var capturer = st.ProgressOwnerId != 0 ? st.ProgressOwnerId : st.Capturer;
        var color = OwnerColor(capturer);
        DrawRect(rect.Grow(2), Back);
        DrawRect(rect.Grow(1), st.Block == CaptureBlock.None ? Colors.White : new Color(0.6f, 0.6f, 0.6f));
        DrawRect(rect, Back);
        var f = Mathf.Clamp((float)(st.Progress / 100.0), 0f, 1f);
        if (f > 0) DrawRect(new Rect2(rect.Position, new Vector2(rect.Size.X * f, rect.Size.Y)), color);
        // Flag icon in the capturer colour left of the bar.
        var pole = rect.Position + new Vector2(-9, rect.Size.Y + 2);
        DrawRect(new Rect2(pole + new Vector2(0, -16), new Vector2(2, 16)), Palette.TimberDark);
        DrawRect(new Rect2(pole + new Vector2(2, -16), new Vector2(7, 5)), color);
        var detail = _selection.BuildingId == c.KontorId || rect.Grow(24).HasPoint(mouse);
        if (!detail) return;
        var text = st.Block == CaptureBlock.None ? "Capturing" : CaptureBlockText(st.Block);
        var at = new Vector2(rect.Position.X - 60, rect.End.Y + 14);
        DrawString(_font, at + Vector2.One, text, HorizontalAlignment.Center, rect.Size.X + 120, 12, Colors.Black);
        DrawString(_font, at, text, HorizontalAlignment.Center, rect.Size.X + 120, 12, st.Block == CaptureBlock.None ? Colors.White : new Color(1f, 0.8f, 0.45f));
    }

    private readonly Dictionary<int, Color> _ownerColors = new();

    private Color OwnerColor(int ownerId)
    {
        if (_ownerColors.TryGetValue(ownerId, out var color)) return color;
        color = Sim.State.Players.TryGetValue(ownerId, out var p) ? Palette.FromHex(p.Color)
            : SimConstants.IsPirate(ownerId) ? PirateView.CrewColor(Sim, ownerId)
            : SimConstants.IsNative(ownerId) ? NativeView.TribeColor(Sim) : new Color(0.85f, 0.85f, 0.85f);
        _ownerColors[ownerId] = color;
        return color;
    }
}
