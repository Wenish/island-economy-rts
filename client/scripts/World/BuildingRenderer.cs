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
        public Miner? Worker;
        public bool IsRuin;
        public MeshInstance3D? Scaffold;
        public MeshInstance3D? Flames;
        public Node3D? Plague;
        public FireCart? Cart;
        public MeshInstance3D? Gate;
        public float GateLintel, GateShut;
        public float Top;
        public Sprite3D? HealthBar;
        public int HealthStep = -1;
    }

    // DD-069: hit point bar over damaged defensive buildings (towers, nest Kontore): one cached texture per 5 %.
    private const int HealthSteps = 20;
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
        private readonly Miner _pusher;
        private readonly MeshInstance3D _cart;
        private Vector2 _last = new(float.NaN, float.NaN), _heading = Vector2.Down;

        public FireCart(Node3D parent)
        {
            _pusher = new Miner(parent, Coat);
            _cart = new MeshInstance3D { Name = "FireCart", Mesh = CartMesh, Visible = false };
            parent.AddChild(_cart);
        }

        public void Update(GameSimulation sim, BuildingState station, TerrainHeights heights)
        {
            if (FireRules.GetFireCart(sim, station) is not { } cart)
            {
                _cart.Visible = false;
                _pusher.Hide();
                _last = new Vector2(float.NaN, float.NaN);
                return;
            }
            var position = new Vector2((float)cart.X, (float)cart.Y);
            var moved = position - _last;
            if (moved.LengthSquared() > 1e-6f) _heading = moved.Normalized();
            _last = position;
            var height = heights.TileTop((int)cart.X, (int)cart.Y);
            // The fire fighter walks behind the cart and pushes it ahead.
            var walker = new CarrierWalker(cart.X - _heading.X * .22f, cart.Y - _heading.Y * .22f, cart.Returning, null, 0);
            _pusher.PoseCarrier(walker, false, station.FireCartTicks, _heading, height);
            _cart.Visible = true;
            _cart.GlobalPosition = new Vector3(position.X + _heading.X * .26f, height + .04f, position.Y + _heading.Y * .26f);
            _cart.GlobalRotation = Vector3.Up * Mathf.Atan2(_heading.X, _heading.Y);
        }
    }

    // Shared limb meshes. All poses come from the authoritative production clock,
    // so pausing, saving and changing speed also affect the walk and extraction.
    internal sealed class Miner
    {
        private static readonly ArrayMesh Body = FigureKit.Body(ArtStyle.ShutterBlue.On(Surface.Plain), Hat.Cap, null, ArtStyle.WoodLight.On(Surface.Plain));
        private static readonly ArrayMesh SecondBody = FigureKit.Body(ArtStyle.RoofBrown.On(Surface.Plain), Hat.Felt, null, ArtStyle.Canvas.On(Surface.Plain));
        // DD-011 harvest workers: green-coated forester, straw-coated farmer.
        internal static readonly ArrayMesh ForesterBody = FigureKit.Body(ArtStyle.ShutterGreen.On(Surface.Plain), Hat.Felt);
        internal static readonly ArrayMesh FarmerBody = FigureKit.Body(ArtStyle.Ochre.Darkened(0.05f), Hat.Straw, null, ArtStyle.Canvas.On(Surface.Plain));
        private readonly ArrayMesh _coat;
        private readonly MeshInstance3D _body;
        private static readonly ArrayMesh Boot = FigureKit.Leg();
        private static readonly ArrayMesh Sleeve = FigureKit.Arm(ArtStyle.Canvas.On(Surface.Plain));
        internal bool HasLoad => _load.Visible;
        internal bool Visible => _root.Visible;
        internal void Hide() => _root.Visible = false;
        internal Vector3 Position => _root.GlobalPosition;
        private static readonly ArrayMesh Pick = FigureKit.Tool(ToolKind.Pick), Axe = FigureKit.Tool(ToolKind.Axe), Hoe = FigureKit.Tool(ToolKind.Hoe);
        private static readonly ArrayMesh Pack = FigureKit.Pack();
        private readonly Node3D _root = new() { Name = "Miner", Visible = false };
        private readonly MeshInstance3D _left, _right, _arm, _other, _load, _tool;
        private Vector2 _carrierLast = new(float.NaN, float.NaN), _carrierHeading = Vector2.Down;

        public Miner(Node3D parent, ArrayMesh? coat = null)
        {
            _coat = coat ?? Body;
            parent.AddChild(_root);
            _body = Part(Body, Vector3.Zero);
            _left = Part(Boot, new Vector3(-.052f, FigureKit.Hip, 0));
            _right = Part(Boot, new Vector3(.052f, FigureKit.Hip, 0));
            _arm = Part(Sleeve, new Vector3(.114f, FigureKit.Shoulder, 0));
            _other = Part(Sleeve, new Vector3(-.114f, FigureKit.Shoulder, 0));
            _load = Part(Pack, new Vector3(0, .24f, -.165f));
            _tool = new MeshInstance3D { Mesh = coat == ForesterBody ? Axe : coat == FarmerBody ? Hoe : Pick, Visible = false };
            _arm.AddChild(_tool);
        }

        private MeshInstance3D Part(Mesh mesh, Vector3 offset)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = offset };
            _root.AddChild(part);
            return part;
        }

        public void Update(GameSimulation sim, BuildingState b, MeshInstance3D site, TerrainHeights heights, int slot)
        {
            // Workers of every player are shown wherever their building is drawn (buildings are never hidden by
            // exploration, which only reveals deposits and fertility, DD-006).
            _root.Visible = false;
            if (b.CarrierPath is not null)
            {
                // DD-009 carrier: heading follows its own movement; the load shows only when goods are carried.
                if (CarrierRules.GetCarrier(sim, b) is not { } carrier) return;
                var position = new Vector2((float)carrier.X, (float)carrier.Y);
                var moved = position - _carrierLast;
                if (moved.LengthSquared() > 1e-6f) _carrierHeading = moved.Normalized();
                _carrierLast = position;
                PoseCarrier(carrier, carrier.Returning && b.CarrierAmount > 0, b.CarrierTicks, _carrierHeading,
                    heights.TileTop((int)carrier.X, (int)carrier.Y));
                return;
            }
            if (b.QuarryId != 0 && b.QuarryPath is { Count: > 0 } path)
            {
                if (QuarryRules.GetWorker(sim, b) is not { } mason) return;
                // Face the rock while cutting, otherwise the actual movement (diagonal steps included, DD-010).
                var position = new Vector2((float)mason.X, (float)mason.Y);
                var moved = position - _carrierLast;
                if (mason.Extracting) _carrierHeading = new Vector2(mason.Target.X - path[^1].X, mason.Target.Y - path[^1].Y);
                else if (moved.LengthSquared() > 1e-6f) _carrierHeading = mason.Returning ? -moved.Normalized() : moved.Normalized();
                _carrierLast = position;
                var ground = heights.TileTop((int)mason.X, (int)mason.Y);
                Pose(mason, b.ProductionTicks, _carrierHeading, ground, slot);
                return;
            }
            if (b.HarvestPath is { Count: > 0 })
            {
                // DD-011 forester / farmer: walks to the plant, works on its tile, carries the goods back.
                if (HarvestRules.GetWorker(sim, b) is not { } harvester) return;
                var position = new Vector2((float)harvester.X, (float)harvester.Y);
                var moved = position - _carrierLast;
                if (!harvester.Extracting && moved.LengthSquared() > 1e-6f)
                    _carrierHeading = harvester.Returning ? -moved.Normalized() : moved.Normalized();
                _carrierLast = position;
                Pose(harvester, b.ProductionTicks, _carrierHeading, heights.TileTop((int)harvester.X, (int)harvester.Y));
                if (b.HarvestPlanting) _load.Visible = false;
                return;
            }
            _carrierLast = new Vector2(float.NaN, float.NaN);
            if (MiningRules.GetWorker(sim, b) is not { } worker) return;
            var edge = MiningRules.Entrance(b.Origin, sim.Content.GetBuilding(b.DefId), b.Rotation);
            var distance = Math.Abs(worker.X - site.Position.X) + Math.Abs(worker.Y - site.Position.Z);
            var height = Mathf.Lerp(site.Position.Y, heights.TileTop(edge.X, edge.Y), (float)distance * 2);
            Pose(worker, b.ProductionTicks, new Vector2(-site.Basis.Z.X, -site.Basis.Z.Z), height);
        }

        /// <summary>Poses a processor carrier walking along <paramref name="heading"/> (its actual direction).</summary>
        internal void PoseCarrier(CarrierWalker carrier, bool loaded, int ticks, Vector2 heading, float height)
        {
            // Pose flips returning workers around, so pass the outward-facing heading.
            Pose(new MiningWorker(carrier.X, carrier.Y, default, false, carrier.Returning), ticks,
                carrier.Returning ? -heading : heading, height);
            _load.Visible = loaded;
        }

        internal void Pose(MiningWorker worker, int ticks, Vector2 heading, float height, int slot = -1)
        {
            // Opposite sides of the path and different coats distinguish two masons on a shared route.
            var offset = slot < 0 ? Vector2.Zero : heading.Orthogonal() * (slot == 0 ? -.19f : .19f);
            var coat = slot > 0 ? SecondBody : _coat;
            if (_body.Mesh != coat) _body.Mesh = coat;
            var swing = Mathf.Sin(ticks * .33f);
            var stride = worker.Extracting ? 0f : .58f * swing;
            _root.Visible = true;
            _root.GlobalPosition = new Vector3((float)worker.X + offset.X, height + .04f + Math.Abs(stride) * .055f, (float)worker.Y + offset.Y);
            _root.GlobalRotation = Vector3.Up * (Mathf.Atan2(heading.X, heading.Y) + (worker.Returning ? Mathf.Pi : 0));
            _left.Rotation = Vector3.Right * stride;
            _right.Rotation = -_left.Rotation;
            _arm.Rotation = Vector3.Right * (worker.Extracting ? -1.68f + .7f * swing : stride);
            _other.Rotation = worker.Extracting ? _arm.Rotation : -_arm.Rotation;
            _load.Visible = worker.Returning;
            _tool.Visible = worker.Extracting;
        }
    }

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
        Sync();
    }

    /// <summary>Walkers, carts and construction progress of buildings well outside the camera view are not updated
    /// (they are posed from the simulation state, so they are correct again on the first frame in view).</summary>
    internal bool CullOffscreen { get; set; } = true;
    private const float CullMargin = 16f;

    /// <summary>Test hook (scenario test): whether the building's walker figure is currently shown.</summary>
    internal bool IsWorkerVisible(int buildingId) => _entries.TryGetValue(buildingId, out var e) && e.Worker?.Visible == true;

    /// <summary>World transform of a building or its preview; waterfront buildings turn to the sea.</summary>
    public static Transform3D BuildingTransform(TerrainHeights heights, BuildingDefinition def, TilePos origin, int rotation) =>
        FootprintTransform(heights, origin, def.Footprint.Width, def.Footprint.Height, ShoreDocks.Facing(heights.Map, def, origin, rotation), ShoreDocks.IsLow(def) ? ArtStyle.HarbourBase : null);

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
        _activeQuarries.Clear();
        var view = CullOffscreen ? ViewRect() : null;
        foreach (var (id, e) in _entries)
        {
            if (view is { } r && !r.HasPoint(e.Position))
            {
                if (e.Worker != null && !e.UnderConstruction && _sim.State.Buildings.TryGetValue(id, out var hidden) && hidden.QuarryId != 0)
                    _activeQuarries.Add(hidden.QuarryId);
                continue;
            }
            if (!e.UnderConstruction && e.Worker == null && e.Cart == null && e.Gate == null) continue;
            if (!_sim.State.Buildings.TryGetValue(id, out var b)) continue;
            if (e.Gate != null) MoveGate(e, b.GateClosed && !e.UnderConstruction, delta);
            if (e.Cart != null && !e.UnderConstruction) e.Cart.Update(_sim, b, _heights);
            if (!e.UnderConstruction && e.Worker == null) continue;
            if (!e.UnderConstruction)
            {
                var slot = b.QuarryId == 0 ? -1 : _activeQuarries.Add(b.QuarryId) ? 0 : 1;
                e.Worker!.Update(_sim, b, e.Node, _heights, slot);
                continue;
            }
            var progress = e.TotalTicks <= 0 ? 1f : 1f - (float)b.ConstructionTicksRemaining / e.TotalTicks;
            // The walls rise inside the scaffold, which is always one storey ahead.
            var built = 0.10f + Mathf.Clamp(progress, 0f, 1f) * (e.Top - 0.4f);
            e.Node.SetInstanceShaderParameter("built", built);
            e.Scaffold?.SetInstanceShaderParameter("built", built + 0.60f);
        }
    }

    /// <summary>Ground rectangle (x, z) seen by the camera, grown by <see cref="CullMargin"/>; null if unknown.</summary>
    private Rect2? ViewRect()
    {
        var viewport = GetViewport();
        if (viewport.GetCamera3D() is not { } camera) return null;
        var size = viewport.GetVisibleRect().Size;
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        for (var i = 0; i < 4; i++)
        {
            var screen = new Vector2(i % 2 * size.X, i / 2 * size.Y);
            var from = camera.ProjectRayOrigin(screen);
            var dir = camera.ProjectRayNormal(screen);
            if (dir.Y > -1e-3f) return null;
            var hit = from + dir * (-from.Y / dir.Y);
            min = min.Min(new Vector2(hit.X, hit.Z));
            max = max.Max(new Vector2(hit.X, hit.Z));
        }
        return new Rect2(min, max - min).Grow(CullMargin);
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
            }
            var def = _sim.Content.FindBuilding(b.DefId);
            if (def is null) continue;
            var visual = b.IsRuin ? BuildingMeshFactory.RuinVisualId : BuildingMeshFactory.VisualIdFor(def);
            var node = new MeshInstance3D
            {
                Name = $"Building_{b.Id}",
                Mesh = BuildingMeshFactory.Get(visual, def.Footprint.Width, def.Footprint.Height, BuildingMeshFactory.VariantAt(visual, b.Origin.X, b.Origin.Y)),
            };
            AddChild(node);
            e = new Entry { Node = node, DefId = b.DefId, TotalTicks = SimTime.SecondsToTicks(def.BuildTimeSeconds), IsRuin = b.IsRuin };
            e.Top = node.Mesh.GetAabb().End.Y + .4f;
            if (!b.IsRuin)
            {
                if (def.ServiceId is { } service && service == _sim.Content.Balance.FireStationServiceId) e.Cart = new FireCart(node);
                else if (def.Harvest is { } harvest)
                    e.Worker = new Miner(node, harvest.Target == HarvestTarget.Tree ? Miner.ForesterBody : Miner.FarmerBody);
                else if (def.Mining != null || def.QuarryRange > 0 || def.FetchRadius > 0) e.Worker = new Miner(node);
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
