using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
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
/// (DD-023); at the default 45° yaw it shows as a diamond. The HUD minimap shows a section around the camera
/// (frames H01 to S05, about 160 tiles across, wheel zoom up to the whole map); the large map always shows the whole map.</summary>
public sealed partial class Minimap : Control
{
    /// <summary>Side of the square the rotated map fits into (the smaller side of the control).</summary>
    private float MapSize => Math.Max(16f, Math.Min(Size.X, Size.Y));

    /// <summary>Open sea colour of the minimap (frame ground around the map).</summary>
    public static readonly Color OceanColor = new(0.14f, 0.32f, 0.45f);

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
    private MinimapLayer _markers = null!, _units = null!;
    private int _markersKey, _viewKey;
    private double _unitsRefresh;
    /// <summary>Ships and units move at most a few map pixels per second: redrawing them this often looks the same.</summary>
    private const double UnitsInterval = 1.0 / 20;

    /// <summary>Right-click on the minimap or large map with units or ships selected: world position (Y = 0), Shift,
    /// Alt. Handled like a ground right-click in the world (<see cref="Game.SelectionTool.OrderAtWorld"/>).</summary>
    public event Action<Vector3, bool, bool>? OrderAtWorld;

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
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        TooltipText = "Minimap\nClick or drag to move the view. Mouse wheel zooms in and out up to the whole map. Right click sends the selected ships and units there. M opens the large map.";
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
        // Children draw after the minimap itself: base (here), then markers, then units, as in DrawMap.
        _markers = new MinimapLayer { Name = "Markers", Drawer = c => DrawMarkers(c, SmallView()), FollowsMap = true };
        _units = new MinimapLayer { Name = "Units", Drawer = c => DrawUnits(c, SmallView()), FollowsMap = true };
        AddChild(_markers);
        AddChild(_units);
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
        _bakedVersion = _driver.LayoutVersion;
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
        var count = AppSettings.ShowTerritory ? Math.Min(territory.Length, map.TileCount) : 0;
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
                (road.Kind switch
                {
                    RoadKind.Quay => Palette.Quay,
                    RoadKind.Bridge => Palette.Bridge,
                    RoadKind.PavedBridge or RoadKind.PlazaBridge => Palette.StoneBridge,
                    RoadKind.Paved => Palette.Paved,
                    RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3 => Palette.Plaza,
                    _ => Palette.Road,
                }).Darkened(0.1f));
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (Sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var pc = Sim.State.Players.TryGetValue(b.OwnerId, out var p) ? Palette.FromHex(p.Color)
                : SimConstants.IsPirate(b.OwnerId) ? PirateView.CrewColor(Sim, b.OwnerId)
                : SimConstants.IsNative(b.OwnerId) ? NativeView.TribeColor(Sim) : Colors.White;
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

    public override void _Process(double delta) { var t = FrameProfile.Now(); ProcessTimed(delta); FrameProfile.Add("Minimap", t); }

    public override void _Draw()
    {
        if (_driver?.Sim is not null && Size.X >= 16) DrawBase(this, SmallView());
    }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        _bakeCooldown -= delta;
        if (_bakedVersion != _driver.LayoutVersion && _bakeCooldown <= 0)
        {
            _bakeCooldown = 0.5;
            Bake();
            QueueRedraw();
        }
        var key = MarkersKey();
        if (key != _markersKey)
        {
            _markersKey = key;
            var pirateKey = PirateView.Signature(Sim, _driver.LocalPlayerId);
            if (pirateKey != _pirateKey)
            {
                _pirateKey = pirateKey;
                BakePirateOverlay();
            }
            _markers.QueueRedraw();
        }
        // The camera only moves the finished layers; they are drawn again when their content changes.
        var view = SmallView();
        var viewKey = HashCode.Combine(view.Transform, view.Px, Size);
        if (viewKey != _viewKey)
        {
            _viewKey = viewKey;
            QueueRedraw();
            foreach (var layer in new[] { _markers, _units })
            {
                layer.Rotation = view.Transform.Rotation;
                layer.Position = view.Transform.Origin;
            }
        }
        _unitsRefresh -= delta;
        if (_unitsRefresh <= 0 || viewKey != _unitsKey)
        {
            _unitsRefresh = UnitsInterval;
            _unitsKey = viewKey;
            _units.QueueRedraw();
        }
    }

    private int _unitsKey;

    private Vector2 Center => Size * 0.5f;

    /// <summary>Re-bakes and redraws after a layer toggle (territory, routes, pirates).</summary>
    public void LayersChanged()
    {
        _bakedVersion = -1;
        _bakeCooldown = 0;
        _pirateKey = int.MinValue;
        _markersKey = 0;
    }

    /// <summary>Everything the marker layer shows. Where the map sits (camera focus and yaw) only moves the layer.</summary>
    private int MarkersKey()
    {
        var h = new HashCode();
        h.Add(_driver.LocalPlayerId);
        h.Add(Sim.State.Players.TryGetValue(_driver.LocalPlayerId, out var player) ? player.ExploredIslands.Count : -1);
        foreach (var t in Sim.State.Traders.Values) h.Add(t.Dock);
        h.Add(PirateView.Signature(Sim, _driver.LocalPlayerId));
        h.Add(AppSettings.ShowRoutes);
        h.Add(Size);
        h.Add(SmallSpan);
        if (AppSettings.ShowRoutes)
            foreach (var r in Sim.State.TradeRoutes.Values)
            {
                if (r.OwnerId != _driver.LocalPlayerId) continue;
                h.Add(r.Id);
                h.Add(r.Paused);
                foreach (var stop in r.Stops) h.Add(((int)stop.Kind << 24) ^ stop.TargetId);
            }
        return h.ToHashCode();
    }

    /// <summary>DD-069: the local player's pirate zones (cached per markers key).</summary>
    internal List<PirateZone> PirateZones() => PirateView.Zones(Sim, _driver.LocalPlayerId);

    internal string StageName(PirateCrewState crew) => PirateView.StageName(Sim, crew);

    /// <summary>DD-069/DD-070: rumors as soft dashed circles; known reviere as the baked tile overlay (crew-coloured
    /// revier water, contested tiles striped in both colours) plus a crew-coloured border line where the mask changes and
    /// a skull at the nest. Hidden by the "Pirate waters" switch.</summary>
    private void DrawPirateZones(CanvasItem target, float px, float iconScale)
    {
        if (!AppSettings.ShowPirateZones) return;
        if (_pirateTexture is not null && _pirateVisible)
            target.DrawTextureRect(_pirateTexture, new Rect2(Vector2.Zero, new Vector2(Sim.Map.Width, Sim.Map.Height) * px), false);
        var zones = PirateZones();
        foreach (var z in zones)
        {
            if (z.Level == PirateIntelLevel.Rumor)
            {
                var c = z.Center * px;
                var r = z.Radius * px;
                Dot(target, c, r, z.Color with { A = 0.05f });
                DashedCircle(target, c, r, z.Color with { A = 0.42f }, 1.2f * iconScale);
                continue;
            }
            if (z.Mask is not { Border.Length: >= 2 } mask) continue;
            target.DrawMultiline(BorderPoints(mask, px), z.Color with { A = 0.65f }, 1.0f * iconScale);
        }
        foreach (var z in zones)
            if (z.Nest is { } nest) DrawSkull(target, nest * px, 4.2f * iconScale, z.Color);
    }

    /// <summary>Border segments scaled to map pixels, cached per mask and scale (minimap and large map differ).</summary>
    private Vector2[] BorderPoints(PirateRevierMask mask, float px)
    {
        if (_borderPoints.TryGetValue((mask, px), out var points)) return points;
        if (_borderPoints.Count > 16) _borderPoints.Clear();
        points = new Vector2[mask.Border.Length];
        for (var i = 0; i < points.Length; i++) points[i] = mask.Border[i] * px;
        _borderPoints[(mask, px)] = points;
        return points;
    }

    private readonly Dictionary<(PirateRevierMask, float), Vector2[]> _borderPoints = [];
    private Image? _pirateImage;
    private ImageTexture? _pirateTexture;
    private byte[] _piratePixels = [], _firstZone = [], _secondZone = [];
    private bool _pirateVisible;
    private int _pirateKey = int.MinValue;
    private readonly List<Vector2> _contested = [];

    /// <summary>Number of pirate overlay bakes (diagnostics: only when the local player's pirate view changes).</summary>
    public int PirateBakeCount { get; private set; }

    /// <summary>DD-070: bakes the known reviere into the pirate overlay texture (one pixel per tile): revier water in the
    /// crew colour, tiles in two known reviere as diagonal stripes of both colours. Also collects one "Contested waters"
    /// label position per overlapping pair (centroid of the shared tiles).</summary>
    private void BakePirateOverlay()
    {
        var started = ClientProfile.Now();
        PirateBakeCount++;
        _contested.Clear();
        _pirateVisible = false;
        var known = new List<PirateZone>();
        if (AppSettings.ShowPirateZones)
            foreach (var z in PirateZones())
                if (z.Mask is { Water.Length: > 0 }) known.Add(z);
        if (known.Count == 0) return;
        var map = Sim.Map;
        if (_piratePixels.Length != map.TileCount * 4)
        {
            _piratePixels = new byte[map.TileCount * 4];
            _firstZone = new byte[map.TileCount];
            _secondZone = new byte[map.TileCount];
        }
        else
        {
            Array.Clear(_piratePixels);
            Array.Clear(_firstZone);
            Array.Clear(_secondZone);
        }
        var count = Math.Min(known.Count, 254);
        for (var k = 0; k < count; k++)
            foreach (var t in known[k].Mask!.Water)
            {
                if (_firstZone[t] == 0) _firstZone[t] = (byte)(k + 1);
                else if (_secondZone[t] == 0) _secondZone[t] = (byte)(k + 1);
            }
        var period = Math.Max(3, Math.Max(map.Width, map.Height) / 140);
        var sums = new Dictionary<(int, int), (double X, double Y, int N)>();
        for (var k = 0; k < count; k++)
        {
            var fill = known[k].Color with { A = 0.18f };
            foreach (var t in known[k].Mask!.Water)
            {
                if (_secondZone[t] == 0)
                {
                    Put(_piratePixels, t, fill);
                    continue;
                }
                if (_firstZone[t] != k + 1) continue;
                int a = _firstZone[t] - 1, b = _secondZone[t] - 1;
                int y = t / map.Width, x = t - y * map.Width;
                var stripe = ((x + y) / period & 1) == 0 ? known[a].Color : known[b].Color;
                Put(_piratePixels, t, stripe with { A = 0.38f });
                var s = sums.GetValueOrDefault((a, b));
                sums[(a, b)] = (s.X + x + 0.5, s.Y + y + 0.5, s.N + 1);
            }
        }
        foreach (var s in sums.Values)
            _contested.Add(new Vector2((float)(s.X / s.N), (float)(s.Y / s.N)));
        if (_pirateImage is null)
        {
            _pirateImage = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgba8, _piratePixels);
            _pirateTexture = ImageTexture.CreateFromImage(_pirateImage);
        }
        else
        {
            _pirateImage.SetData(map.Width, map.Height, false, Image.Format.Rgba8, _piratePixels);
            _pirateTexture!.Update(_pirateImage);
        }
        _pirateVisible = true;
        ClientProfile.Add("minimap pirate bake", started);
    }

    private static void DashedCircle(CanvasItem target, Vector2 c, float r, Color color, float width)
    {
        const int dashes = 36;
        for (var i = 0; i < dashes; i++)
        {
            var a0 = Mathf.Tau * i / dashes;
            target.DrawArc(c, r, a0, a0 + Mathf.Tau / dashes * 0.55f, 4, color, width);
        }
    }

    /// <summary>Small pale skull on a crew-coloured disc (nest marker).</summary>
    internal static void DrawSkull(CanvasItem target, Vector2 p, float s, Color crew)
    {
        var bone = new Color(0.95f, 0.93f, 0.85f);
        var dark = new Color(0.08f, 0.07f, 0.07f);
        Dot(target, p, s * 1.45f, dark);
        Dot(target, p, s * 1.2f, crew);
        Dot(target, p + new Vector2(0, -s * 0.15f), s * 0.75f, bone);
        target.DrawRect(new Rect2(p + new Vector2(-s * 0.42f, s * 0.25f), new Vector2(s * 0.84f, s * 0.45f)), bone);
        Dot(target, p + new Vector2(-s * 0.3f, -s * 0.2f), s * 0.2f, dark);
        Dot(target, p + new Vector2(s * 0.3f, -s * 0.2f), s * 0.2f, dark);
    }

    /// <summary>Large map: crew names on their zones and "Contested waters" where two known reviere overlap, drawn
    /// upright (the map itself turns with the camera).</summary>
    internal void DrawPirateLabels(CanvasItem target, Vector2 center, float size)
    {
        if (_driver?.Sim is null || !AppSettings.ShowPirateZones) return;
        var (transform, px, _, _) = WholeView(center, size);
        var font = ThemeDB.FallbackFont;
        target.DrawSetTransformMatrix(Transform2D.Identity);
        var zones = PirateZones();
        void Text(Vector2 at, string text, Color color)
        {
            var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, 13).X;
            target.DrawStringOutline(font, at - new Vector2(width / 2, 0), text, HorizontalAlignment.Left, -1, 13, 4, new Color(0, 0, 0, 0.85f));
            target.DrawString(font, at - new Vector2(width / 2, 0), text, HorizontalAlignment.Left, -1, 13, color);
        }
        foreach (var z in zones)
        {
            var anchor = transform * ((z.Nest ?? z.Center) * px) + new Vector2(0, 22);
            Text(anchor, z.Level == PirateIntelLevel.Known ? z.Name : $"{z.Name}?", z.Color.Lightened(0.35f));
        }
        foreach (var at in _contested)
            Text(transform * (at * px), "Contested waters", new Color(1f, 0.85f, 0.6f));
    }

    /// <summary>Pixels per tile: the map diagonal fits the control, so the map fits at every rotation.</summary>
    private float PxFor(float size) => (size - 8f) / Mathf.Sqrt((float)Sim.Map.Width * Sim.Map.Width + (float)Sim.Map.Height * Sim.Map.Height);

    /// <summary>How a map is laid out in a control: map pixels to control pixels (<see cref="Transform"/>), pixels per
    /// tile and the marker scale. <see cref="Small"/> is the zoomed HUD minimap (no clamping of the camera view).</summary>
    private readonly record struct MapView(Transform2D Transform, float Px, float IconScale, bool Small)
    {
        /// <summary>Draw transform of map pixels: the HUD layers carry the map transform themselves.</summary>
        public Transform2D Local => Small ? Transform2D.Identity : Transform;
        /// <summary>Draw transform of upright control pixels.</summary>
        public Transform2D Upright => Small ? Transform.AffineInverse() : Transform2D.Identity;
    }

    private static Texture2D? _dot;

    /// <summary>Filled circle from one shared texture. CanvasItem.DrawCircle creates its own GPU buffers for every circle, which cost
    /// milliseconds per frame with a hundred ships on the map; textured rectangles are batched into one draw.</summary>
    private static void Dot(CanvasItem target, Vector2 centre, float radius, Color color)
    {
        if (_dot is null)
        {
            const int size = 32;
            using var image = Image.CreateEmpty(size, size, true, Image.Format.Rgba8);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).Length();
                image.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp(size / 2f - 1f - d + 0.5f, 0, 1)));
            }
            image.GenerateMipmaps();
            _dot = ImageTexture.CreateFromImage(image);
        }
        var r = radius * 16f / 15f; // the disc keeps one texel of margin
        target.DrawTextureRect(_dot, new Rect2(centre - new Vector2(r, r), new Vector2(2 * r, 2 * r)), false, color);
    }

    /// <summary>The whole map in a square of side <paramref name="size"/> (large map): rotated about the map centre by
    /// the camera yaw so that the camera's ground-forward direction points up and its right points right (DD-023).</summary>
    private MapView WholeView(Vector2 center, float size)
    {
        var px = PxFor(size);
        var half = new Vector2(Sim.Map.Width, Sim.Map.Height) * px * 0.5f;
        var transform = new Transform2D(_camera.YawRadians, center) * new Transform2D(0f, -half);
        return new MapView(transform, px, Mathf.Clamp(size / MapSize, 1f, 2f), false);
    }

    /// <summary>Tiles across the small minimap at which the whole map fits (zoom 1).</summary>
    private float WholeSpan => MapSize / PxFor(MapSize);

    /// <summary>Tiles across the small minimap at the saved zoom level, never more than the whole map.</summary>
    private float SmallSpan => Math.Min(AppSettings.MinimapSpan, WholeSpan);

    private Vector2? _frozenFocus;

    /// <summary>Centre of the small minimap in tiles: the camera focus, clamped by half the visible span so the frame
    /// does not show mostly open sea at the map edges (the map centre when the whole map fits). Frozen while
    /// left-dragging so the map does not slide under the cursor.</summary>
    private Vector2 SmallFocus()
    {
        if (_frozenFocus is { } frozen) return frozen;
        var half = SmallSpan * 0.5f;
        var f = _camera.Focus;
        static float Axis(float v, float half, float length) => length <= half * 2f ? length * 0.5f : Mathf.Clamp(v, half, length - half);
        return new Vector2(Axis(f.X, half, Sim.Map.Width), Axis(f.Z, half, Sim.Map.Height));
    }

    /// <summary>The HUD minimap: a section of <see cref="SmallSpan"/> tiles around <see cref="SmallFocus"/>, turned
    /// with the camera like the large map (DD-023).</summary>
    private MapView SmallView()
    {
        var size = MapSize;
        var px = Math.Max(PxFor(size), size / SmallSpan);
        var transform = new Transform2D(_camera.YawRadians, Center) * new Transform2D(0f, -SmallFocus() * px);
        return new MapView(transform, px, 1f, true);
    }

    internal Vector3 ToWorld(Vector2 p, Vector2 center, float size) => ToWorld(p, WholeView(center, size));

    private static Vector3 ToWorld(Vector2 p, MapView view)
    {
        var m = view.Transform.AffineInverse() * p;
        return new Vector3(m.X / view.Px, 0, m.Y / view.Px);
    }

    /// <summary>A scripted right-click on the minimap at the control point of <paramref name="world"/> (scenario tests).</summary>
    internal bool RightClickAt(Vector3 world, bool shift = false, bool alt = false)
    {
        var view = SmallView();
        var point = view.Transform * (new Vector2(world.X, world.Z) * view.Px);
        var click = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = point, ShiftPressed = shift, AltPressed = alt };
        var dragging = false;
        return HandleMapInput(click, view, ref dragging);
    }

    internal bool IsOnMap(Vector2 p, Vector2 center, float size) => IsOnMap(p, WholeView(center, size));

    private bool IsOnMap(Vector2 p, MapView view)
    {
        var m = view.Transform.AffineInverse() * p;
        return m.X >= 0 && m.Y >= 0 && m.X <= Sim.Map.Width * view.Px && m.Y <= Sim.Map.Height * view.Px;
    }

    /// <summary>Island under the pointer on the small minimap (null while dragging or when something covers it).</summary>
    internal IslandDefinition? HoveredIsland() =>
        _driver?.Sim is null || _dragging || GetViewport().GuiGetHoveredControl() != this ? null : IslandAt(GetLocalMousePosition(), SmallView());

    internal IslandDefinition? IslandAt(Vector2 p, Vector2 center, float size) => IslandAt(p, WholeView(center, size));

    /// <summary>Test hook: island at a world position, looked up through its point on the small minimap.</summary>
    internal IslandDefinition? IslandAtWorld(Vector3 world)
    {
        var view = SmallView();
        return IslandAt(view.Transform * (new Vector2(world.X, world.Z) * view.Px), view);
    }

    /// <summary>Point of a world position on the large map (tests and screenshots).</summary>
    internal Vector2 ToMap(Vector3 world, Vector2 center, float size)
    {
        var view = WholeView(center, size);
        return view.Transform * (new Vector2(world.X, world.Z) * view.Px);
    }

    /// <summary>How far beside the coast the pointer still means the island, in pixels and at most in tiles.</summary>
    private const float HoverReach = 4f;
    private const int HoverReachTiles = 12;

    /// <summary>Island at a control point, else the nearest one within <see cref="HoverReach"/>: small islands are only
    /// a few pixels wide.</summary>
    private IslandDefinition? IslandAt(Vector2 p, MapView view)
    {
        if (!IsOnMap(p, view)) return null;
        var world = ToWorld(p, view);
        var tile = new TilePos(Mathf.FloorToInt(world.X), Mathf.FloorToInt(world.Z));
        if (Sim.Map.GetIsland(tile) is { } island) return island;
        var reach = Math.Min(HoverReachTiles, Mathf.CeilToInt(HoverReach / view.Px));
        var best = -1;
        var bestDistance = reach * reach + 1;
        for (var dy = -reach; dy <= reach; dy++)
        for (var dx = -reach; dx <= reach; dx++)
        {
            var distance = dx * dx + dy * dy;
            if (distance >= bestDistance) continue;
            var index = Sim.Map.GetIslandIndex(tile.Offset(dx, dy));
            if (index < 0) continue;
            best = index;
            bestDistance = distance;
        }
        return best < 0 ? null : Sim.Map.Islands[best];
    }

    /// <summary>Over an island its card shows instead of the usage hint (DD-115).</summary>
    public override string _GetTooltip(Vector2 atPosition) =>
        _driver?.Sim is not null && IslandAt(atPosition, SmallView()) is not null ? "" : TooltipText;

    internal void DrawMap(CanvasItem target, Vector2 center, float size)
    {
        if (_driver?.Sim is null) return;
        var view = WholeView(center, size);
        DrawBase(target, view);
        DrawMarkers(target, view);
        DrawUnits(target, view);
    }

    /// <summary>Background panel, baked map texture and border.</summary>
    private void DrawBase(CanvasItem target, MapView view)
    {
        var rect = new Rect2(Vector2.Zero, new Vector2(Sim.Map.Width, Sim.Map.Height) * view.Px);
        if (target == this)
        {
            // Minimap frame: open sea all around, so the turned map never shows empty corners.
            target.DrawSetTransformMatrix(Transform2D.Identity);
            target.DrawRect(new Rect2(Vector2.Zero, Size), OceanColor);
            target.DrawSetTransformMatrix(view.Transform);
            target.DrawTextureRect(_texture, rect, false);
            return;
        }
        target.DrawSetTransformMatrix(view.Transform);
        target.DrawRect(rect.Grow(3), Palette.UiPanel);
        target.DrawTextureRect(_texture, rect, false);
        target.DrawRect(rect.Grow(1), Palette.UiBorder, false, 1.5f);
    }

    /// <summary>Static markers: ore and gold deposits of explored islands, traders.</summary>
    private void DrawMarkers(CanvasItem target, MapView view)
    {
        var px = view.Px;
        var iconScale = view.IconScale;
        Vector2 ToMini(float wx, float wz) => new(wx * px, wz * px);
        target.DrawSetTransformMatrix(view.Local);
        foreach (var island in Sim.Map.Islands)
        {
            if (!_driver.IsExplored(island.Id)) continue;
            foreach (var ore in Sim.Map.IronDeposits(island.Id))
            {
                var point = ToMini(ore.X + .5f, ore.Y + .5f);
                Dot(target, point, 3.2f * iconScale, Palette.StoneDark);
                Dot(target, point, 2.1f * iconScale, Colors.Orange);
            }
            foreach (var gold in Sim.Map.GoldDeposits(island.Id))
            {
                var point = ToMini(gold.X + .5f, gold.Y + .5f);
                Dot(target, point, 3.4f * iconScale, Palette.TimberDark);
                Dot(target, point, 2.3f * iconScale, BuildingMeshFactory.Gold);
            }
        }

        foreach (var t in Sim.State.Traders.Values)
        {
            var p = ToMini(t.Dock.X + 0.5f, t.Dock.Y + 0.5f);
            var half = 3f * iconScale;
            target.DrawRect(new Rect2(p - new Vector2(half, half), new Vector2(half * 2f, half * 2f)), new Color(0.95f, 0.95f, 1f));
            target.DrawRect(new Rect2(p - new Vector2(half, half), new Vector2(half * 2f, half * 2f)), new Color(0.25f, 0.42f, 0.65f), false, 1.5f);
        }
        if (AppSettings.ShowRoutes) DrawRoutes(target, px, iconScale);
        DrawPirateZones(target, px, iconScale);
        if (AppSettings.ShowFertility && !view.Small) DrawFertility(target, view); // DD-115: too crowded on the small minimap
    }

    /// <summary>Routes layer: the local player's trade routes as closed lines through their stops (player colour,
    /// paused routes dimmed), a dot per stop.</summary>
    private void DrawRoutes(CanvasItem target, float px, float iconScale)
    {
        var color = Sim.State.Players.TryGetValue(_driver.LocalPlayerId, out var me) ? Palette.FromHex(me.Color).Lightened(0.25f) : Colors.White;
        var points = _routePoints;
        foreach (var route in Sim.State.TradeRoutes.Values)
        {
            if (route.OwnerId != _driver.LocalPlayerId) continue;
            points.Clear();
            foreach (var stop in route.Stops)
                if (StopPosition(stop) is { } p) points.Add(p * px);
            if (points.Count == 0) continue;
            var c = route.Paused ? color with { A = 0.4f } : color with { A = 0.9f };
            if (points.Count >= 2)
            {
                points.Add(points[0]);
                for (var i = 0; i + 1 < points.Count; i++) DashedLine(target, points[i], points[i + 1], c, 1.4f * iconScale, 4f * iconScale);
                points.RemoveAt(points.Count - 1);
            }
            foreach (var p in points)
            {
                Dot(target, p, 2.6f * iconScale, new Color(0, 0, 0, 0.7f));
                Dot(target, p, 1.8f * iconScale, c);
            }
        }
    }

    private readonly List<Vector2> _routePoints = [];

    private Vector2? StopPosition(TradeRouteStop stop)
    {
        switch (stop.Kind)
        {
            case RouteStopKind.Trader:
                return Sim.State.Traders.TryGetValue(stop.TargetId, out var t) ? new Vector2(t.Dock.X + 0.5f, t.Dock.Y + 0.5f) : null;
            case RouteStopKind.NativeVillage:
                return NativeView.Tribe(Sim, stop.TargetId) is { } tribe ? BuildingCenter(tribe.ChiefHutBuildingId) : null;
            default:
                return Sim.State.Settlements.TryGetValue(stop.TargetId, out var s) ? BuildingCenter(s.TradingPostBuildingId) : null;
        }
    }

    private Vector2? BuildingCenter(int id)
    {
        if (!Sim.State.Buildings.TryGetValue(id, out var b) || Sim.Content.FindBuilding(b.DefId) is not { } def) return null;
        var (x, y) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector2((float)x, (float)y);
    }

    private static void DashedLine(CanvasItem target, Vector2 a, Vector2 b, Color color, float width, float dash)
    {
        var length = a.DistanceTo(b);
        if (length < 0.01f) return;
        var dir = (b - a) / length;
        for (var d = 0f; d < length; d += dash * 2)
            target.DrawLine(a + dir * d, a + dir * Math.Min(length, d + dash), color, width);
    }

    /// <summary>Fertility layer of the large map: goods icons of the crops each explored island can grow, upright at the island
    /// anchor (the map turns, the icons do not).</summary>
    private void DrawFertility(CanvasItem target, MapView view)
    {
        var (transform, px, iconScale) = (view.Transform, view.Px, view.IconScale);
        target.DrawSetTransformMatrix(view.Upright);
        var icon = (int)Math.Round(14 * iconScale);
        foreach (var island in Sim.Map.Islands)
        {
            if (!_driver.IsExplored(island.Id) || island.Fertilities.Count == 0) continue;
            var at = transform * (new Vector2(island.Anchor.X + 0.5f, island.Anchor.Y + 0.5f) * px);
            var n = island.Fertilities.Count;
            var x0 = at.X - (n * icon + (n - 1) * 2) / 2f;
            var back = new Rect2(x0 - 3, at.Y - icon / 2f - 3, n * icon + (n - 1) * 2 + 6, icon + 6);
            target.DrawRect(back, new Color(LabelBack, 0.82f));
            for (var i = 0; i < n; i++)
            {
                var rect = new Rect2(x0 + i * (icon + 2), at.Y - icon / 2f, icon, icon);
                if (FertilityIcon(island.Fertilities[i], icon) is { } tex) target.DrawTextureRect(tex, rect, false);
                else Dot(target, rect.GetCenter(), icon * 0.35f, Colors.White);
            }
        }
        target.DrawSetTransformMatrix(view.Local);
    }

    private static readonly Color LabelBack = Kit.UiTokens.Popup;

    private Texture2D? FertilityIcon(string fertility, int size)
    {
        var resource = IslandSurvey.CropResource(Sim, fertility);
        return Kit.UiIcons.HasGoods(resource) ? Kit.UiIcons.Goods(resource, size) : null;
    }

    /// <summary>Per-frame layer: ships, market carts and the camera view.</summary>
    private void DrawUnits(CanvasItem target, MapView view)
    {
        var px = view.Px;
        var iconScale = view.IconScale;
        Vector2 ToMini(float wx, float wz) => new(wx * px, wz * px);
        var rect = new Rect2(Vector2.Zero, new Vector2(Sim.Map.Width, Sim.Map.Height) * px);
        target.DrawSetTransformMatrix(view.Local);
        // The HUD frame clips the map: skip what lies outside it (reach = half diagonal plus a dot).
        var middle = view.Transform.AffineInverse() * Center;
        var reach = view.Small ? Size.Length() * 0.5f + 6f : float.MaxValue;
        bool Outside(Vector2 p) => Math.Abs(p.X - middle.X) > reach || Math.Abs(p.Y - middle.Y) > reach;
        foreach (var s in Sim.State.Ships.Values)
        {
            var pos = _ships.GetShipPosition(s.Id) ?? new Vector3((float)s.X, 0, (float)s.Y);
            var p = ToMini(pos.X, pos.Z);
            if (Outside(p)) continue;
            var color = Sim.State.Players.TryGetValue(s.OwnerId, out var owner) ? Palette.FromHex(owner.Color)
                : SimConstants.IsPirate(s.OwnerId) ? PirateView.CrewColor(Sim, s.OwnerId) : Colors.White;
            var selected = _selection.IsShipSelected(s.Id);
            Dot(target, p, (selected ? 3.6f : 2.8f) * iconScale, selected ? Colors.White : Colors.Black);
            Dot(target, p, (selected ? 2.4f : 2f) * iconScale, color);
        }
        // DD-062: market carts as small squares in the owner colour.
        foreach (var c in Sim.State.MarketCarts.Values)
        {
            var p = ToMini((float)c.X, (float)c.Y);
            if (Outside(p)) continue;
            var color = Sim.State.Players.TryGetValue(c.OwnerId, out var owner) ? Palette.FromHex(owner.Color) : Colors.White;
            var selected = _selection.MarketCartId == c.Id;
            var half = (selected ? 2.6f : 2f) * iconScale;
            target.DrawRect(new Rect2(p - new Vector2(half, half), new Vector2(half * 2f, half * 2f)), selected ? Colors.White : Colors.Black);
            half -= 0.9f * iconScale;
            target.DrawRect(new Rect2(p - new Vector2(half, half), new Vector2(half * 2f, half * 2f)), color);
        }
        // DD-071: land units as small dots in the owner colour (hidden aboard ships and while healing).
        foreach (var u in Sim.State.Units.Values)
        {
            if (!u.IsOnLand) continue;
            var p = ToMini((float)u.X, (float)u.Y);
            if (Outside(p)) continue;
            var color = Sim.State.Players.TryGetValue(u.OwnerId, out var owner) ? Palette.FromHex(owner.Color) : Colors.White;
            var selected = _selection.IsUnitSelected(u.Id);
            var half = (selected ? 1.6f : 1.2f) * iconScale;
            target.DrawRect(new Rect2(p - new Vector2(half, half), new Vector2(half * 2f, half * 2f)), selected ? Colors.White : color.Darkened(0.5f));
            half -= 0.5f * iconScale;
            target.DrawRect(new Rect2(p - new Vector2(half, half), new Vector2(half * 2f, half * 2f)), color);
        }

        // Camera view: viewport corners projected onto the ground.
        var vp = GetViewport().GetVisibleRect().Size;
        var corners = new[] { Vector2.Zero, new Vector2(vp.X, 0), vp, new Vector2(0, vp.Y) };
        var poly = new Vector2[5];
        for (var i = 0; i < 4; i++)
        {
            if (_camera.GroundPoint(corners[i]) is not { } g) return;
            // The zoomed minimap lets the view run past the frame (the control clips); the whole map keeps it on the map.
            poly[i] = view.Small ? ToMini(g.X, g.Z) : ToMini(g.X, g.Z).Clamp(Vector2.Zero, rect.Size);
        }
        poly[4] = poly[0];
        target.DrawPolyline(poly, new Color(1f, 0.95f, 0.75f, 0.95f), 1.5f);
    }

    internal bool HandleMapInput(InputEvent e, Vector2 center, float size, ref bool dragging) =>
        HandleMapInput(e, WholeView(center, size), ref dragging);

    private bool HandleMapInput(InputEvent e, MapView view, ref bool dragging)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                dragging = mb.Pressed;
                if (mb.Pressed) _camera.JumpTo(ToWorld(mb.Position, view));
                return true;
            case InputEventMouseMotion mm when dragging:
                _camera.JumpTo(ToWorld(mm.Position, view));
                return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } rb:
                if ((_selection.Units.Count > 0 || _selection.Ships.Count > 0) && IsOnMap(rb.Position, view))
                    OrderAtWorld?.Invoke(ToWorld(rb.Position, view), rb.ShiftPressed, rb.AltPressed);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Wheel steps of the small minimap: each step shows this factor more or fewer tiles.</summary>
    private const float ZoomStep = 1.5f;

    /// <summary>One wheel step on the small minimap: in towards <see cref="AppSettings.MinimapSpanMin"/> tiles, out
    /// until the whole map fits (saved as <see cref="AppSettings.MinimapSpanMax"/> so it fits on every map size).</summary>
    internal void ZoomSmall(int steps)
    {
        if (steps == 0) return;
        var whole = WholeSpan;
        var span = Math.Min(AppSettings.MinimapSpan, whole);
        span = steps > 0 ? span / MathF.Pow(ZoomStep, steps) : span * MathF.Pow(ZoomStep, -steps);
        span = span >= whole * 0.98f ? AppSettings.MinimapSpanMax : Math.Max(AppSettings.MinimapSpanMin, span);
        if (Mathf.IsEqualApprox(span, AppSettings.MinimapSpan)) return;
        AppSettings.MinimapSpan = span;
        AppSettings.Save();
        QueueRedraw();
        _markers.QueueRedraw();
    }

    /// <summary>Test hook: tiles across the small minimap at the current zoom.</summary>
    internal float VisibleSpan => SmallSpan;

    public override void _GuiInput(InputEvent e)
    {
        if (_driver?.Sim is null) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                // Wheel zooms the minimap only, never the world camera behind it.
                if (wheel.Pressed) ZoomSmall(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                AcceptEvent();
                return;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } when !_dragging:
                _frozenFocus = SmallFocus();
                break;
        }
        if (HandleMapInput(e, SmallView(), ref _dragging))
            AcceptEvent();
        if (!_dragging) _frozenFocus = null;
    }
}

/// <summary>A minimap draw layer that only redraws when asked (lets static markers skip the per-frame redraw).</summary>
public sealed partial class MinimapLayer : Control
{
    public Action<CanvasItem>? Drawer { get; init; }
    /// <summary>The owner places and turns the layer with the map instead of redrawing it.</summary>
    public bool FollowsMap { get; init; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        if (!FollowsMap) SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Draw() => Drawer?.Invoke(this);
}

/// <summary>Full-screen overlay showing the minimap at large scale (toggled with M).</summary>
public sealed partial class LargeMapOverlay : Control
{
    private Minimap _minimap = null!;
    private bool _dragging;

    public void Initialize(Minimap minimap)
    {
        _minimap = minimap;
        Visible = false;
        ZIndex = 20;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var hint = UiTheme.Label("Large map. Point at an island to see what it offers. Click to move the view, right click to send selected ships and units. M or Esc closes.", 14, Palette.UiText);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.MouseFilter = MouseFilterEnum.Ignore;
        hint.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        hint.OffsetTop = -36;
        hint.OffsetBottom = -10;
        hint.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
        hint.AddThemeConstantOverride("outline_size", 4);
        AddChild(hint);

        // DD-069: "Pirate waters" switch (persisted) and the legend of sighted crews.
        var panel = new PanelContainer { Position = new Vector2(16, 72) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        panel.AddChild(col);
        _pirateToggle = new CheckBox
        {
            Text = "Pirate waters",
            ButtonPressed = AppSettings.ShowPirateZones,
            FocusMode = FocusModeEnum.None,
            TooltipText = "Show pirate zones, nest markers and the crew legend (dashed circle: rumor, tinted with border: known waters, striped: contested waters)",
        };
        _pirateToggle.Toggled += on =>
        {
            AppSettings.ShowPirateZones = on;
            AppSettings.Save();
            _legendKey = int.MinValue;
        };
        // DD-115: the crop icons are on the large map only.
        _fertilityToggle = new CheckBox
        {
            Text = "Fertility",
            ButtonPressed = AppSettings.ShowFertility,
            FocusMode = FocusModeEnum.None,
            TooltipText = "Show the crops of every surveyed island as goods icons",
        };
        _fertilityToggle.Toggled += on =>
        {
            AppSettings.ShowFertility = on;
            AppSettings.Save();
        };
        col.AddChild(_fertilityToggle);
        col.AddChild(_pirateToggle);
        _legend = new VBoxContainer();
        _legend.AddThemeConstantOverride("separation", 2);
        col.AddChild(_legend);
        AddChild(panel);
    }

    private CheckBox _pirateToggle = null!, _fertilityToggle = null!;
    private VBoxContainer _legend = null!;
    private int _legendKey = int.MinValue;

    /// <summary>Test hook: the "Pirate waters" switch.</summary>
    internal CheckBox PirateToggle => _pirateToggle;

    private void RefreshLegend()
    {
        var zones = _minimap.PirateZones();
        var key = HashCode.Combine(AppSettings.ShowPirateZones, zones.Count, string.Join("|", zones.Select(z => $"{z.Crew.Id}:{z.Level}:{z.Nest.HasValue}:{z.Crew.NestStage}")));
        if (key == _legendKey) return;
        _legendKey = key;
        foreach (var c in _legend.GetChildren())
        {
            _legend.RemoveChild(c);
            c.QueueFree();
        }
        _legend.Visible = AppSettings.ShowPirateZones;
        if (!AppSettings.ShowPirateZones) return;
        if (zones.Count == 0)
        {
            _legend.AddChild(UiTheme.Label("No pirate crews sighted", 12, Palette.UiTextDim));
            return;
        }
        foreach (var z in zones)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            row.AddChild(new ColorRect { Color = z.Color, CustomMinimumSize = new Vector2(14, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var detail = z.Level == PirateIntelLevel.Known
                ? (z.Nest.HasValue ? $"{_minimap.StageName(z.Crew)}, waters known" : "waters known")
                : "rumored";
            row.AddChild(UiTheme.Label($"{z.Name}, {detail}", 12, Palette.UiText));
            _legend.AddChild(row);
        }
    }

    public void Toggle()
    {
        Visible = !Visible;
        if (!Visible) _dragging = false;
        else
        {
            _pirateToggle.SetPressedNoSignal(AppSettings.ShowPirateZones);
            _fertilityToggle.SetPressedNoSignal(AppSettings.ShowFertility);
            _legendKey = int.MinValue;
            QueueRedraw();
        }
    }

    /// <summary>Island under the pointer (null while closed, dragging or over the switches).</summary>
    internal IslandDefinition? HoveredIsland() =>
        !Visible || _dragging || GetViewport().GuiGetHoveredControl() != this ? null : IslandAt(GetLocalMousePosition());

    internal IslandDefinition? IslandAt(Vector2 p)
    {
        var (center, mapSize) = Layout();
        return _minimap.IslandAt(p, center, mapSize);
    }

    /// <summary>Point of a world position on the map (tests and screenshots).</summary>
    internal Vector2 PointOf(Vector3 world)
    {
        var (center, mapSize) = Layout();
        return _minimap.ToMap(world, center, mapSize);
    }

    private (Vector2 Center, float MapSize) Layout()
    {
        var vp = Size;
        var mapSize = Mathf.Max(260f, Mathf.Min(vp.X, vp.Y) - 96f);
        return (vp * 0.5f, mapSize);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        RefreshLegend();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Visible) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.55f));
        var (center, mapSize) = Layout();
        _minimap.DrawMap(this, center, mapSize);
        _minimap.DrawPirateLabels(this, center, mapSize);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (!Visible) return;
        var (center, mapSize) = Layout();
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb && !_minimap.IsOnMap(mb.Position, center, mapSize))
        {
            Visible = false;
            _dragging = false;
            AcceptEvent();
            return;
        }
        if (_minimap.HandleMapInput(e, center, mapSize, ref _dragging))
            AcceptEvent();
    }
}
