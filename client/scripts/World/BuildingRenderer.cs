using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>One shared-mesh MeshInstance3D per building (meshes cached per visual id). Synced when the grid
/// version changes (place/demolish/complete/upgrade) and periodically; construction progress animates the
/// under-construction buildings only.</summary>
public sealed partial class BuildingRenderer : Node3D
{
    private sealed class Entry
    {
        public required MeshInstance3D Node;
        public required string DefId;
        public int OwnerId;
        public Vector2 Position;
        public bool UnderConstruction;
        public int TotalTicks;
        public WorkerFigure? Worker;
        public bool IsRuin;
        public MeshInstance3D? Scaffold;
        public MeshInstance3D? Flames;
        public Node3D? Plague;
        public FireCart? Cart;
        public MillWheel? Wheel;
        public MeshInstance3D? Gate;
        public float GateLintel, GateShut;
        public float Top;
        public Sprite3D? HealthBar;
        public int HealthStep = -1;
    }

    // DD-069: hit point bar over damaged defensive buildings (towers, nest Kontore): one cached texture per 5 %.
    private const int HealthSteps = 20;
    /// <summary>Render layer of these bars alone, so the camera can leave them out (DD-131).</summary>
    public const int HealthBarLayer = 11;
    private static readonly ImageTexture[] HealthTextures = new ImageTexture[HealthSteps + 1];

    private static ImageTexture HealthTexture(int step)
    {
        if (HealthTextures[step] is { } cached) return cached;
        const int w = 64, h = 8;
        var image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        image.Fill(new Color(0.05f, 0.04f, 0.03f, 0.9f));
        var fraction = step / (float)HealthSteps;
        var fill = fraction > 0.6f ? new Color(0.45f, 0.85f, 0.35f) : fraction > 0.3f ? new Color(0.95f, 0.78f, 0.25f) : new Color(0.9f, 0.3f, 0.22f);
        var filled = Mathf.RoundToInt((w - 2) * fraction);
        if (filled > 0) image.FillRect(new Rect2I(1, 1, filled, h - 2), fill);
        return HealthTextures[step] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>Shown while the building is damaged or repairing; hidden at full health.</summary>
    private void ApplyHealth(Entry e, BuildingState b)
    {
        var def = _sim.Content.FindBuilding(b.DefId);
        var max = def?.Defense?.MaxHealth ?? 0;
        var show = max > 0 && !b.IsRuin && b.Construction == ConstructionState.Completed && (b.Damage > 0 || b.RepairTicksRemaining > 0);
        if (!show)
        {
            if (e.HealthBar is not null) e.HealthBar.Visible = false;
            return;
        }
        var step = Math.Clamp((int)Math.Round((max - Math.Min(max, b.Damage)) / (double)max * HealthSteps), 0, HealthSteps);
        if (e.HealthBar is null)
        {
            e.HealthBar = new Sprite3D
            {
                Name = "HealthBar",
                Layers = 1u << (HealthBarLayer - 1),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                PixelSize = 0.02f,
                Shaded = false,
                NoDepthTest = true,
                RenderPriority = 4,
                Position = new Vector3(0, e.Top + 0.2f, 0),
            };
            e.Node.AddChild(e.HealthBar);
        }
        e.HealthBar.Visible = true;
        if (e.HealthStep == step) return;
        e.HealthStep = step;
        e.HealthBar.Texture = HealthTexture(step);
    }

    /// <summary>DD-049 fire cart: a red water cart pushed by a fire fighter along the fire station's road path.
    /// Position comes from <see cref="FireRules.GetFireCart"/> (authoritative tick state).</summary>
    internal sealed class FireCart
    {
        private static readonly ArrayMesh Coat = FigureKit.Body(ArtStyle.SignalRed, Hat.FireHelmet);
        private static readonly ArrayMesh CartMesh = FigureKit.FireEngine();
        private readonly WorkerFigure _pusher;
        private readonly MeshInstance3D _cart;
        private Heading _heading = Heading.Start;
        /// <summary>How far the cart has pulled back from the house to work, 0 to 1.</summary>
        private float _height, _back;
        /// <summary>It has left the station: the next ways out start at a house, not at home.</summary>
        private bool _out;

        public FireCart(Node3D parent, PuffRenderer? puffs = null, WildlifeRenderer? wild = null)
        {
            _pusher = new WorkerFigure(parent, coat: Coat) { Puffs = puffs, PuffSize = 1.5f, Wild = wild };
            _cart = new MeshInstance3D { Name = "FireCart", Mesh = CartMesh, Visible = false };
            parent.AddChild(_cart);
        }

        /// <summary>DD-129: at a fire the cart turns to the house, the fire fighter pumps and a jet goes to <paramref name="fire"/>.</summary>
        public void Update(GameSimulation sim, BuildingState station, TerrainHeights heights, FrameTime time, Vector3? fire, SprayRenderer? spray)
        {
            var behind = 1f - time.Alpha;
            if (FireRules.GetFireCart(sim, station, behind) is not { } cart)
            {
                _cart.Visible = false;
                _pusher.Hide();
                _heading.Forget();
                _back = 0f;
                _out = false;
                return;
            }
            var position = new Vector2((float)cart.X, (float)cart.Y);
            _heading.Move(position);
            if (!_heading.Settled) time = FrameTime.AtOnce;
            var target = cart.Extinguishing && sim.State.Buildings.TryGetValue(cart.TargetId, out var burning) ? burning : null;
            _heading.Turn(target is null ? _heading.Step : Towards(sim, target, position), time);
            _back = Mathf.Lerp(_back, target is null ? 0f : 1f, time.Ease(8f));
            var facing = _heading.Facing;
            var height = heights.TileTop((int)cart.X, (int)cart.Y);
            _height = Mathf.Lerp(_height, height, time.Ease(WorkerFigure.ClimbRate));
            // The fire fighter walks behind the cart and pushes it ahead.
            var ahead = .26f - .15f * _back;
            var (x, y) = (cart.X - facing.X * (.48f - ahead), cart.Y - facing.Y * (.48f - ahead));
            // The first path and the way home start on the road in front of the station, so the first steps count as the way out.
            var home = station.FireCartPath![0];
            var left = Doorstep.Presence(position.DistanceTo(new Vector2(home.X + .5f, home.Y + .5f)));
            _out |= cart.Extinguishing || left >= 1f;
            var presence = Mathf.Min(_out && !cart.Returning ? 1f : left, Doorstep.Presence(sim.Grid, position.X, position.Y));
            var total = SimTime.TicksToSeconds(FireRules.ExtinguishTicks(sim));
            var seconds = Math.Max(0, SimTime.TicksToSeconds(station.FireCartWorkTicks - 1) - behind / SimConstants.TicksPerSecond);
            if (target is null) _pusher.PoseCarrier(new CarrierWalker(x, y, false, null, 0), false, facing, _height, time, presence);
            else _pusher.Pose(new MiningWorker(x, y, target.Origin, true, false), new WorkTime(Trade.Firefighter, (float)seconds, (float)total), facing, _height, -1, time, presence: presence);
            _cart.Visible = presence > 0f;
            if (!_cart.Visible) return;
            var (scale, lift) = Doorstep.Pose(presence, Doorstep.CartHop);
            _cart.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _heading.Yaw).ScaledLocal(scale),
                new Vector3(position.X + facing.X * ahead, _height + .04f + lift, position.Y + facing.Y * ahead));
            if (target is not null && fire is { } goal) spray?.Add(_cart.GlobalTransform * FigureKit.FireNozzle, goal, (float)seconds, (float)total);
        }

        /// <summary>Direction from the road to the wall of the house.</summary>
        private static Vector2 Towards(GameSimulation sim, BuildingState target, Vector2 from)
        {
            var (w, h) = EconomyUtil.Size(sim.Content.GetBuilding(target.DefId), target);
            var corner = new Vector2(target.Origin.X, target.Origin.Y);
            var way = from.Clamp(corner, corner + new Vector2(w, h)) - from;
            return way.LengthSquared() > 1e-4f ? way.Normalized() : (corner + new Vector2(w, h) / 2f - from).Normalized();
        }
    }

    /// <summary>Dust in front of buildings; set before <see cref="Initialize"/>.</summary>
    public PuffRenderer? Puffs { get; set; }
    /// <summary>Game of the woods, afraid of the workers and hunted by some of them (DD-163).</summary>
    public WildlifeRenderer? Wild { get; set; }
    /// <summary>Jets of the fire carts; set before <see cref="Initialize"/>.</summary>
    public SprayRenderer? Spray { get; set; }
    /// <summary>Trees under the axe; set before <see cref="Initialize"/>.</summary>
    public FellingRenderer? Felling { get; set; }

    /// <summary>Where the boats of the fishers are reported; set before <see cref="Initialize"/>.</summary>
    public FishingBoats? Boats { get; set; }

    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly HashSet<int> _activeQuarries = new();
    private readonly List<int> _remove = new();
    private int _version = -1;
    private double _resyncTimer;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        BuildingMeshFactory.Rivers = RiverFlow.For(heights.Map);
        BuildingMeshFactory.Prepare(_sim.Content, _sim.State.Buildings.Values);
        Sync();
        driver.BeforeTick += GiveWay;
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.BeforeTick -= GiveWay;
    }

    /// <summary>Called before every tick and once per frame, so that the boats make every step on every machine, whatever the frame rate (DD-173).</summary>
    private void GiveWay()
    {
        var t = FrameProfile.Now();
        Boats?.GiveWay.Step(_sim);
        FrameProfile.Add("Boats.giveway", t);
    }

    /// <summary>Walkers, carts and construction progress of buildings well outside the camera view are not updated
    /// (they are posed from the simulation state, so they are correct again on the first frame in view).</summary>
    internal bool CullOffscreen { get; set; } = true;
    private const float CullMargin = 16f;

    /// <summary>Test hook (scenario test): whether the building's walker figure is currently shown.</summary>
    internal bool IsWorkerVisible(int buildingId) => _entries.TryGetValue(buildingId, out var e) && e.Worker?.Visible == true;

    /// <summary>Test hook (scenario test): where the building's walker figure is shown, null while it is not.</summary>
    internal Vector3? WorkerPosition(int buildingId) =>
        _entries.TryGetValue(buildingId, out var e) && e.Worker is { Visible: true } worker ? worker.Position : null;

    /// <summary>Test hook (smoke test): the wheel of a water mill.</summary>
    internal MillWheel? WheelOf(int buildingId) => _entries.TryGetValue(buildingId, out var e) ? e.Wheel : null;

    /// <summary>World transform of a building or its preview; waterfront buildings turn to the sea.</summary>
    public static Transform3D BuildingTransform(TerrainHeights heights, BuildingDefinition def, TilePos origin, int rotation) =>
        FootprintTransform(heights, origin, def.Footprint.Width, def.Footprint.Height, ShoreDocks.Facing(heights.Map, def, origin, rotation), ShoreDocks.Base(def));

    /// <summary>World transform for a footprint (DD-001 grid conventions: centre of the rotated footprint).</summary>
    public static Transform3D FootprintTransform(TerrainHeights heights, TilePos origin, int width, int height, int rotation, float? level = null)
    {
        var (w, h) = Footprint.RotatedSize(width, height, rotation);
        var y = level ?? heights.FootprintBase(origin.X, origin.Y, w, h);
        var basis = new Basis(Vector3.Up, -Footprint.NormalizeRotation(rotation) * Mathf.Pi / 2f);
        return new Transform3D(basis, new Vector3(origin.X + w / 2f, y, origin.Y + h / 2f));
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        _resyncTimer -= delta;
        var profileStart = FrameProfile.Now();
        if (_driver.LayoutVersion != _version || _resyncTimer <= 0)
        {
            Sync();
            FrameProfile.Add("Buildings.sync", profileStart);
        }
        profileStart = FrameProfile.Now();
        GiveWay();
        ProcessEntries((float)delta);
        FrameProfile.Add("Buildings.walkers", profileStart);
    }

    /// <summary>Lowers or raises the leaves of a gate (DD-071). They hang from the lintel, so scaling them looks like a drop.</summary>
    private static void MoveGate(Entry e, bool closed, float delta)
    {
        var target = closed ? 1f : 0f;
        if (e.GateShut == target) return;
        e.GateShut = Mathf.MoveToward(e.GateShut, target, delta / GateSeconds);
        e.Gate!.Visible = e.GateShut > 0f;
        e.Gate.Scale = new Vector3(1f, Mathf.Max(e.GateShut, 0.01f), 1f);
        e.Gate.Position = Vector3.Up * (e.GateLintel * (1f - e.GateShut));
    }

    private const float GateSeconds = 0.45f;

    /// <summary>Test hook (military scenario): how far a gate is shut (0 open, 1 closed); null if the building has no gate.</summary>
    internal float? GateShut(int buildingId) => _entries.TryGetValue(buildingId, out var e) && e.Gate != null ? e.GateShut : null;

    private void ProcessEntries(float delta)
    {
        var time = new FrameTime(_driver.InterpolationAlpha, _sim.IsPaused ? 0f : Math.Min(delta, 0.1f) * _sim.State.Speed);
        _activeQuarries.Clear();
        ViewDetail.Update(this);
        foreach (var (id, e) in _entries)
        {
            if (CullOffscreen && !ViewDetail.Sees(e.Position.X, e.Position.Y, CullMargin))
            {
                if (e.Worker != null && !e.UnderConstruction && _sim.State.Buildings.TryGetValue(id, out var hidden) && hidden.QuarryId != 0)
                    _activeQuarries.Add(hidden.QuarryId);
                continue;
            }
            if (!e.UnderConstruction && e.Worker == null && e.Cart == null && e.Gate == null && e.Wheel == null) continue;
            if (!_sim.State.Buildings.TryGetValue(id, out var b)) continue;
            e.Wheel?.Update(b, delta);
            if (e.Gate != null) MoveGate(e, b.GateClosed && !e.UnderConstruction, delta);
            if (e.Cart != null && !e.UnderConstruction) e.Cart.Update(_sim, b, _heights, time, b.FireCartWorkTicks > 0 ? FireOf(b.FireCartTargetId, b.FireCartPath![^1]) : null, Spray);
            if (!e.UnderConstruction && e.Worker == null) continue;
            if (!e.UnderConstruction)
            {
                var slot = b.QuarryId == 0 ? -1 : _activeQuarries.Add(b.QuarryId) ? 0 : 1;
                e.Worker!.Update(_sim, b, e.Node, _heights, slot, time);
                continue;
            }
            var progress = e.TotalTicks <= 0 ? 1f : 1f - (float)b.ConstructionTicksRemaining / e.TotalTicks;
            // The walls rise inside the scaffold, which is always one storey ahead.
            var built = 0.10f + Mathf.Clamp(progress, 0f, 1f) * (e.Top - 0.4f);
            e.Node.SetInstanceShaderParameter("built", built);
            e.Scaffold?.SetInstanceShaderParameter("built", built + 0.60f);
        }
    }

    /// <summary>The seat of the fire on a burning building that is closest to a cart on the road.</summary>
    private Vector3? FireOf(int buildingId, TilePos road)
    {
        if (!_entries.TryGetValue(buildingId, out var e) || _sim.Content.FindBuilding(e.DefId) is not { } def) return null;
        var cart = new Vector3(road.X + 0.5f, e.Node.Position.Y, road.Y + 0.5f);
        Vector3? best = null;
        foreach (var seat in EffectMeshes.FireSmoke((ArrayMesh)e.Node.Mesh, def.Footprint.Width, def.Footprint.Height))
            if (e.Node.Transform * seat is var at && (best is null || at.DistanceSquaredTo(cart) < best.Value.DistanceSquaredTo(cart))) best = at;
        return best;
    }

    private void Sync()
    {
        _version = _driver.LayoutVersion;
        _resyncTimer = 0.5;
        foreach (var b in _sim.State.Buildings.Values)
        {
            var underConstruction = b.Construction == ConstructionState.UnderConstruction;
            if (_entries.TryGetValue(b.Id, out var e))
            {
                if (e.DefId == b.DefId && e.IsRuin == b.IsRuin)
                {
                    if (e.OwnerId != b.OwnerId) ApplyAccent(e, b);
                    if (e.UnderConstruction != underConstruction) Apply(e, b);
                    ApplyDisasters(e, b);
                    ApplyHealth(e, b);
                    continue;
                }
                e.Node.QueueFree();
                _entries.Remove(b.Id);
                Boats?.GiveWay.Remove(b.Id);
            }
            var def = _sim.Content.FindBuilding(b.DefId);
            if (def is null) continue;
            var visual = b.IsRuin ? BuildingMeshFactory.RuinIdFor(def) : BuildingMeshFactory.VisualIdFor(def);
            var node = new MeshInstance3D
            {
                Name = $"Building_{b.Id}",
                Mesh = BuildingMeshFactory.Get(visual, def.Footprint.Width, def.Footprint.Height, BuildingMeshFactory.VariantOf(visual, b)),
            };
            AddChild(node);
            e = new Entry { Node = node, DefId = b.DefId, TotalTicks = SimTime.SecondsToTicks(def.BuildTimeSeconds), IsRuin = b.IsRuin };
            e.Top = node.Mesh.GetAabb().End.Y + .4f;
            if (!b.IsRuin)
            {
                if (def.ServiceId is { } service && service == _sim.Content.Balance.FireStationServiceId) e.Cart = new FireCart(node, Puffs, Wild);
                else if (WorkMotion.TradeOf(def) is var trade && (trade != Trade.Carrier || def.FetchRadius > 0))
                    e.Worker = new WorkerFigure(node, trade, native: trade == Trade.Angler && def.FactionOnly == "natives")
                    {
                        Puffs = Puffs, Felling = Felling, Wild = Wild,
                        Boat = Boats is not null && trade == Trade.Angler && FishingTrips.HasBoat(b)
                            ? new FishingBoat(node, def.FactionOnly switch { "pirates" => BoatKind.Pirate, "natives" => BoatKind.Canoe, _ => BoatKind.Rowing }, Boats)
                            : null,
                    };
                if (e.Worker?.Boat is not null) Boats!.GiveWay.Add(b, ShoreDocks.Facing(_heights.Map, def, b.Origin, b.Rotation));
                if (visual == BuildingModels.WaterMillId) e.Wheel = new MillWheel(node, b, BuildingMeshFactory.VariantOf(visual, b) == 1);
                if (def.Gate && BuildingModels.ClosedGate(visual) is { } leaves)
                {
                    e.Gate = new MeshInstance3D { Name = "Gate", Mesh = leaves, Visible = false };
                    e.GateLintel = BuildingModels.GateLintel(visual);
                    node.AddChild(e.Gate);
                    MoveGate(e, b.GateClosed && b.Construction != ConstructionState.UnderConstruction, GateSeconds);
                }
            }
            _entries[b.Id] = e;
            Apply(e, b);
            ApplyDisasters(e, b);
            ApplyHealth(e, b);
        }
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!_sim.State.Buildings.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            _entries[id].Node.QueueFree();
            _entries.Remove(id);
            Boats?.GiveWay.Remove(id);
        }
    }

    private void ApplyAccent(Entry e, BuildingState b)
    {
        e.OwnerId = b.OwnerId;
        if (!BuildingMeshFactory.HasAccent((ArrayMesh)e.Node.Mesh)) return;
        var accent = _sim.State.Players.TryGetValue(b.OwnerId, out var owner) ? owner.Color
            : SimConstants.IsPirate(b.OwnerId) ? PirateView.CrewColorHex(_sim, b.OwnerId)
            : SimConstants.IsNative(b.OwnerId) ? NativeView.ColorHex(_sim) : null;
        e.Node.SetSurfaceOverrideMaterial(BuildingMeshFactory.AccentSurface, accent is not null ? Materials.ForPlayerColor(accent, e.UnderConstruction) : null);
    }

    private void Apply(Entry e, BuildingState b)
    {
        var def = _sim.Content.GetBuilding(b.DefId);
        e.UnderConstruction = b.Construction == ConstructionState.UnderConstruction;
        e.Node.Transform = BuildingTransform(_heights, def, b.Origin, b.Rotation);
        e.Position = new Vector2(e.Node.Transform.Origin.X, e.Node.Transform.Origin.Z);
        e.Node.SetSurfaceOverrideMaterial(0, e.UnderConstruction ? Materials.Construction : null);
        ApplyAccent(e, b);
        if (e.UnderConstruction && e.Scaffold is null)
        {
            e.Scaffold = new MeshInstance3D { Name = "Scaffold", Mesh = ScaffoldMeshes.Get((ArrayMesh)e.Node.Mesh, def.Footprint.Width, def.Footprint.Height) };
            e.Node.AddChild(e.Scaffold);
        }
        else if (!e.UnderConstruction && e.Scaffold is not null)
        {
            e.Scaffold.QueueFree();
            e.Scaffold = null;
        }
    }

    // DD-049: flames while burning, plague banner while infected (synced on grid version changes).
    private void ApplyDisasters(Entry e, BuildingState b)
    {
        var burning = FireRules.IsBurning(b) && !b.IsRuin;
        if (burning && e.Flames is null)
        {
            var def = _sim.Content.GetBuilding(b.DefId);
            e.Flames = new MeshInstance3D { Name = "Flames", Mesh = EffectMeshes.FlamesOn((ArrayMesh)e.Node.Mesh, def.Footprint.Width, def.Footprint.Height), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            e.Node.AddChild(e.Flames);
        }
        if (e.Flames is not null) e.Flames.Visible = burning;
        var infected = PlagueRules.IsInfected(b) && !b.IsRuin;
        if (infected && e.Plague is null)
        {
            e.Plague = new MeshInstance3D { Name = "Plague", Mesh = EffectMeshes.Plague(), Position = Vector3.Up * (e.Top - 0.5f), Scale = Vector3.One * 1.3f };
            e.Node.AddChild(e.Plague);
        }
        if (e.Plague is not null) e.Plague.Visible = infected;
    }
}
