using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Minimap: one pixel per tile. The terrain image is built once; territory, roads and buildings are
/// baked into the texture only when the grid version changes (throttled). Ships, the trader and the camera view
/// are drawn per frame on top. LMB click/drag moves the camera; RMB orders the selected ships there. Pixels are written
/// into RGBA8 byte buffers and uploaded once per bake (DD-019 WP-4: per-pixel engine calls cost ~230 ms at start and
/// ~25 ms per bake on 1000×1000 maps). The map turns with the camera so that the view direction always points up
/// (DD-023); at the default 45° yaw it shows as a diamond.</summary>
public sealed partial class Minimap : Control
{
    private const float MapSize = 210f;

    private SimDriver _driver = null!;
    private CameraRig _camera = null!;
    private Selection _selection = null!;
    private ShipRenderer _ships = null!;
    private Image _image = null!;
    private byte[] _terrain = [], _pixels = [];
    private ImageTexture _texture = null!;
    private int _bakedVersion = -1;
    private readonly HashSet<int> _clearedBaked = [];
    private double _bakeCooldown;
    private bool _dragging;

    /// <summary>Right-click on the minimap with ships selected (world position on the water plane).</summary>
    public event Action<Vector3>? OrderShips;

    /// <summary>Number of times the overlay texture was rebuilt (diagnostics / smoke test).</summary>
    public int BakeCount { get; private set; }

    /// <summary>True if the minimap currently draws this forest tile as cleared grass (DD-014; tests).</summary>
    public bool ShowsClearedForest(int index) => _clearedBaked.Contains(index);

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, CameraRig camera, Selection selection, ShipRenderer ships)
    {
        _driver = driver;
        _camera = camera;
        _selection = selection;
        _ships = ships;
        CustomMinimumSize = new Vector2(MapSize, MapSize);
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = "Minimap: click to move the view, right-click to send the selected ships";
        var map = Sim.Map;
        _terrain = new byte[map.TileCount * 4];
        _pixels = new byte[map.TileCount * 4];
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
            Put(_terrain, map.Index(x, y), TerrainColor(map.GetTerrain(x, y), x, y));
        SyncClearedForest();
        _image = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgba8, _terrain);
        _texture = ImageTexture.CreateFromImage(_image);
        Bake();
    }

    /// <summary>Writes a colour as RGBA8 (rounded and clamped like Image.SetPixel).</summary>
    private static void Put(byte[] buffer, int index, Color c)
    {
        var o = index * 4;
        buffer[o] = Byte(c.R);
        buffer[o + 1] = Byte(c.G);
        buffer[o + 2] = Byte(c.B);
        buffer[o + 3] = Byte(c.A);
    }

    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255f), 0f, 255f);

    private static Color Get(byte[] buffer, int index)
    {
        var o = index * 4;
        return Color.Color8(buffer[o], buffer[o + 1], buffer[o + 2], buffer[o + 3]);
    }

    internal static Color TerrainColor(TerrainType t, int x, int y)
    {
        var n = (TerrainHeights.Hash01(x, y, 7) - 0.5f) * 0.04f;
        var c = t switch
        {
            TerrainType.Ocean => new Color(0.14f, 0.32f, 0.45f),
            TerrainType.ShallowWater => new Color(0.25f, 0.50f, 0.58f),
            TerrainType.Beach => Palette.Beach,
            TerrainType.Grass => Palette.Grass,
            TerrainType.Forest => Palette.ForestFloor.Darkened(0.15f),
            TerrainType.Rock => Palette.Rock,
            TerrainType.River => Palette.RiverMinimap,
            TerrainType.Lake => Palette.LakeMinimap,
            _ => Colors.Black,
        };
        return new Color(c.R + n, c.G + n, c.B + n);
    }

    /// <summary>Recolours terrain pixels whose cleared-forest state changed since the last bake (DD-014: cleared
    /// forest shows as grass; a replanted tree restores the forest floor).</summary>
    private void SyncClearedForest()
    {
        var map = Sim.Map;
        var cleared = Sim.State.ClearedForestTiles;
        List<int>? restored = null;
        foreach (var idx in _clearedBaked)
            if (!cleared.Contains(idx)) (restored ??= []).Add(idx);
        if (restored != null)
            foreach (var idx in restored)
            {
                _clearedBaked.Remove(idx);
                var (x, y) = (idx % map.Width, idx / map.Width);
                Put(_terrain, idx, TerrainColor(map.GetTerrain(x, y), x, y));
            }
        foreach (var idx in cleared)
        {
            if (idx < 0 || idx >= map.TileCount || !_clearedBaked.Add(idx)) continue;
            var (x, y) = (idx % map.Width, idx / map.Width);
            var t = map.GetTerrain(x, y);
            Put(_terrain, idx, TerrainColor(t == TerrainType.Forest ? TerrainType.Grass : t, x, y));
        }
    }

    private void Bake()
    {
        var started = ClientProfile.Now();
        _bakedVersion = _driver.GridVersion;
        BakeCount++;
        var map = Sim.Map;
        SyncClearedForest();
        Buffer.BlockCopy(_terrain, 0, _pixels, 0, _terrain.Length);
        var territory = Sim.State.TerritorySettlement;
        var colors = new Dictionary<int, Color>();
        Color? OwnerColor(int settlementId)
        {
            if (settlementId == 0) return null;
            if (colors.TryGetValue(settlementId, out var c)) return c;
            if (!Sim.State.Settlements.TryGetValue(settlementId, out var s) || !Sim.State.Players.TryGetValue(s.OwnerId, out var p)) return null;
            c = Palette.FromHex(p.Color);
            colors[settlementId] = c;
            return c;
        }
        var count = Math.Min(territory.Length, map.TileCount);
        for (var i = 0; i < count; i++)
        {
            var sid = territory[i];
            if (sid == 0) continue; // tight skip: most of a large map is unclaimed (debug builds are slow per iteration)
            if (OwnerColor(sid) is not { } pc) continue;
            var (x, y) = (i % map.Width, i / map.Width);
            var edge = IsEdge(territory, map, x, y);
            Put(_pixels, i, edge ? Colors.Black.Lerp(pc, 0.15f) : Get(_terrain, i).Lerp(pc, 0.85f));
        }
        foreach (var road in Sim.State.Roads.Values)
            if (map.InBounds(road.Tile)) Put(_pixels, map.Index(road.Tile),
                (road.Kind switch { RoadKind.Quay => Palette.Quay, RoadKind.Bridge => Palette.Bridge, _ => Palette.Road }).Darkened(0.1f));
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (Sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var pc = Sim.State.Players.TryGetValue(b.OwnerId, out var p) ? Palette.FromHex(p.Color) : Colors.White;
            var color = pc.Darkened(0.35f);
            foreach (var t in Footprint.Tiles(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation))
                if (map.InBounds(t)) Put(_pixels, map.Index(t), color);
        }
        _image.SetData(map.Width, map.Height, false, Image.Format.Rgba8, _pixels);
        _texture.Update(_image);
        ClientProfile.Add("minimap bake", started);
    }

    private static bool IsEdge(int[] territory, TileMap map, int x, int y)
    {
        var id = territory[map.Index(x, y)];
        return (x > 0 && territory[map.Index(x - 1, y)] != id) || (x < map.Width - 1 && territory[map.Index(x + 1, y)] != id)
            || (y > 0 && territory[map.Index(x, y - 1)] != id) || (y < map.Height - 1 && territory[map.Index(x, y + 1)] != id);
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        _bakeCooldown -= delta;
        if (_bakedVersion != _driver.GridVersion && _bakeCooldown <= 0)
        {
            _bakeCooldown = 0.5;
            Bake();
        }
        QueueRedraw();
    }

    /// <summary>Pixels per tile: the map diagonal fits the control, so the map fits at every rotation.</summary>
    private float Px => (MapSize - 8f) / Mathf.Sqrt((float)Sim.Map.Width * Sim.Map.Width + (float)Sim.Map.Height * Sim.Map.Height);
    private Vector2 ToMini(float wx, float wz) => new(wx * Px, wz * Px);

    /// <summary>Map pixels → control pixels: rotate about the map centre by the camera yaw so that the camera's
    /// ground-forward direction points up and its right points right (DD-023).</summary>
    private Transform2D MapTransform()
    {
        var half = new Vector2(Sim.Map.Width, Sim.Map.Height) * Px * 0.5f;
        return new Transform2D(_camera.YawRadians, new Vector2(MapSize, MapSize) * 0.5f) * new Transform2D(0f, -half);
    }

    /// <summary>Control position → map pixels (inverse of <see cref="MapTransform"/>).</summary>
    private Vector2 ToMapPixels(Vector2 p) => MapTransform().AffineInverse() * p;

    private Vector3 ToWorld(Vector2 p)
    {
        var m = ToMapPixels(p);
        return new Vector3(m.X / Px, 0, m.Y / Px);
    }

    private bool IsOnMap(Vector2 p)
    {
        var m = ToMapPixels(p);
        return m.X >= 0 && m.Y >= 0 && m.X <= Sim.Map.Width * Px && m.Y <= Sim.Map.Height * Px;
    }

    public override void _Draw()
    {
        if (_driver?.Sim is null) return;
        var rect = new Rect2(Vector2.Zero, new Vector2(Sim.Map.Width, Sim.Map.Height) * Px);
        DrawSetTransformMatrix(MapTransform());
        DrawRect(rect.Grow(3), Palette.UiPanel);
        DrawTextureRect(_texture, rect, false);
        DrawRect(rect.Grow(1), Palette.UiBorder, false, 1.5f);

        foreach (var island in Sim.Map.Islands)
        {
            if (!ExplorationRules.IsExplored(Sim, _driver.LocalPlayerId, island.Id)) continue;
            foreach (var ore in Sim.Map.IronDeposits(island.Id))
            {
                var point = ToMini(ore.X + .5f, ore.Y + .5f);
                DrawCircle(point, 3.2f, Palette.StoneDark);
                DrawCircle(point, 2.1f, Colors.Orange);
            }
            foreach (var gold in Sim.Map.GoldDeposits(island.Id))
            {
                var point = ToMini(gold.X + .5f, gold.Y + .5f);
                DrawCircle(point, 3.4f, Palette.TimberDark);
                DrawCircle(point, 2.3f, BuildingMeshFactory.Gold);
            }
        }

        foreach (var t in Sim.State.Traders.Values)
        {
            var p = ToMini(t.Dock.X + 0.5f, t.Dock.Y + 0.5f);
            DrawRect(new Rect2(p - new Vector2(3, 3), new Vector2(6, 6)), new Color(0.95f, 0.95f, 1f));
            DrawRect(new Rect2(p - new Vector2(3, 3), new Vector2(6, 6)), new Color(0.25f, 0.42f, 0.65f), false, 1.5f);
        }
        foreach (var s in Sim.State.Ships.Values)
        {
            var pos = _ships.GetShipPosition(s.Id) ?? new Vector3((float)s.X, 0, (float)s.Y);
            var p = ToMini(pos.X, pos.Z);
            var color = Sim.State.Players.TryGetValue(s.OwnerId, out var owner) ? Palette.FromHex(owner.Color) : Colors.White;
            var selected = _selection.IsShipSelected(s.Id);
            DrawCircle(p, selected ? 3.6f : 2.8f, selected ? Colors.White : Colors.Black);
            DrawCircle(p, selected ? 2.4f : 2f, color);
        }

        // Camera view: viewport corners projected onto the ground.
        var vp = GetViewport().GetVisibleRect().Size;
        var corners = new[] { Vector2.Zero, new Vector2(vp.X, 0), vp, new Vector2(0, vp.Y) };
        var poly = new Vector2[5];
        for (var i = 0; i < 4; i++)
        {
            if (_camera.GroundPoint(corners[i]) is not { } g) return;
            poly[i] = ToMini(g.X, g.Z).Clamp(Vector2.Zero, rect.Size);
        }
        poly[4] = poly[0];
        DrawPolyline(poly, new Color(1f, 0.95f, 0.75f, 0.95f), 1.5f);
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                _dragging = mb.Pressed;
                if (mb.Pressed) _camera.JumpTo(ToWorld(mb.Position));
                AcceptEvent();
                break;
            case InputEventMouseMotion mm when _dragging:
                _camera.JumpTo(ToWorld(mm.Position));
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } rb:
                if (_selection.Ships.Count > 0 && IsOnMap(rb.Position)) OrderShips?.Invoke(ToWorld(rb.Position));
                AcceptEvent();
                break;
        }
    }
}
