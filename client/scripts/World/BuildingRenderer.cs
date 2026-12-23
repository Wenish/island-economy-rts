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
        public MeshInstance3D? Flames;
        public Node3D? Plague;
        public FireCart? Cart;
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
        private static readonly ArrayMesh Coat = BuildCoat();
        private static readonly ArrayMesh CartMesh = BuildCart();
        private readonly Miner _pusher;
        private readonly MeshInstance3D _cart;
        private Vector2 _last = new(float.NaN, float.NaN), _heading = Vector2.Down;

        public FireCart(Node3D parent)
        {
            _pusher = new Miner(parent, Coat);
            _cart = new MeshInstance3D { Name = "FireCart", Mesh = CartMesh, Visible = false };
            parent.AddChild(_cart);
        }

        private static ArrayMesh BuildCoat()
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, .2f, 0), new Vector3(.21f, .24f, .15f), BuildingMeshFactory.FireRed);
            k.Box(new Vector3(0, .44f, 0), new Vector3(.16f, .16f, .16f), new Color(.88f, .65f, .46f));
            k.Cylinder(new Vector3(0, .56f, 0), .12f, .1f, BuildingMeshFactory.Gold, 8, .09f);
            return k.ToMesh(Materials.Painted);
        }

        private static ArrayMesh BuildCart()
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, .12f, 0), new Vector3(.3f, .06f, .44f), Palette.TimberDark);
            k.Cylinder(new Vector3(0, .18f, 0), .13f, .26f, BuildingMeshFactory.FireRed, 8);
            k.Box(new Vector3(0, .44f, 0), new Vector3(.06f, .06f, .06f), Palette.Copper);
            foreach (var x in new[] { -.17f, .17f })
                k.Box(new Vector3(x, 0, 0), new Vector3(.03f, .2f, .2f), Palette.Timber);
            k.Box(new Vector3(0, .14f, -.3f), new Vector3(.22f, .03f, .2f), Palette.Timber);
            return k.ToMesh(Materials.Painted);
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
            _cart.GlobalPosition = new Vector3(position.X + _heading.X * .18f, height + .04f, position.Y + _heading.Y * .18f);
            _cart.GlobalRotation = Vector3.Up * Mathf.Atan2(_heading.X, _heading.Y);
        }
    }

    // Shared presentation-only effects (DD-049): flames on burning buildings, a plague banner over infected houses.
    private static readonly StandardMaterial3D FlameMaterial = new()
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
    };
    private static readonly Dictionary<(int, int), ArrayMesh> FlameMeshes = new();
    private static readonly ArrayMesh PlagueMesh = BuildPlagueMarker();

    private static ArrayMesh FlameMesh(int w, int h)
    {
        if (FlameMeshes.TryGetValue((w, h), out var mesh)) return mesh;
        var k = new MeshKit();
        var outer = new Color(.95f, .38f, .08f);
        var inner = new Color(1f, .78f, .25f);
        // Deterministic layout: one tongue per tile plus a central one (no RNG needed for a fixed pattern).
        for (var x = 0; x < w; x++)
            for (var y = 0; y < h; y++)
            {
                var c = new Vector3(x + .5f - w / 2f, .25f, y + .5f - h / 2f) * .8f;
                var tall = .6f + .25f * ((x + 2 * y) % 3);
                k.Cylinder(c, .2f, tall, outer, 6, 0);
                k.Cylinder(c + new Vector3(.03f, 0, .02f), .11f, tall * .7f, inner, 5, 0);
            }
        k.Cylinder(new Vector3(0, .45f, 0), .26f, 1.0f, outer, 6, 0);
        k.Cylinder(new Vector3(0, .45f, 0), .14f, .75f, inner, 5, 0);
        mesh = k.ToMesh(FlameMaterial);
        FlameMeshes[(w, h)] = mesh;
        return mesh;
    }

    // Dark banner on a black pole with a pale skull, the Anno-style plague sign.
    private static ArrayMesh BuildPlagueMarker()
    {
        var k = new MeshKit();
        var bone = new Color(.9f, .88f, .78f);
        var dark = new Color(.08f, .08f, .07f);
        k.Cylinder(new Vector3(0, -.2f, 0), .03f, 1.0f, dark, 5);
        k.Box(new Vector3(.2f, .3f, 0), new Vector3(.38f, .44f, .03f), new Color(.16f, .32f, .14f));
        k.Box(new Vector3(.2f, .44f, .02f), new Vector3(.16f, .14f, .04f), bone);
        k.Box(new Vector3(.2f, .38f, .02f), new Vector3(.1f, .06f, .04f), bone);
        foreach (var x in new[] { .16f, .24f }) k.Box(new Vector3(x, .5f, .045f), new Vector3(.04f, .04f, .01f), dark);
        return k.ToMesh(FlameMaterial);
    }

    // Shared limb meshes. All poses come from the authoritative production clock,
    // so pausing, saving and changing speed also affect the walk and extraction.
    internal sealed class Miner
    {
        private static readonly ArrayMesh Body = BuildBody(Palette.RoofBlue);
        private static readonly ArrayMesh SecondBody = BuildBody(Palette.RoofTile);
        // DD-011 harvest workers: green-coated forester, straw-coated farmer.
        internal static readonly ArrayMesh ForesterBody = BuildBody(new Color(.24f, .42f, .2f));
        internal static readonly ArrayMesh FarmerBody = BuildBody(new Color(.78f, .66f, .34f));
        private readonly ArrayMesh _coat;
        private readonly MeshInstance3D _body;
        private static readonly ArrayMesh Boot = Limb(false);
        private static readonly ArrayMesh Sleeve = Limb(true);
        internal bool HasLoad => _load.Visible;
        internal bool Visible => _root.Visible;
        internal void Hide() => _root.Visible = false;
        internal Vector3 Position => _root.GlobalPosition;
        private static readonly ArrayMesh Pack = BuildPack();
        private readonly Node3D _root = new() { Name = "Miner", Visible = false };
        private readonly MeshInstance3D _left, _right, _arm, _other, _load;
        private Vector2 _carrierLast = new(float.NaN, float.NaN), _carrierHeading = Vector2.Down;

        public Miner(Node3D parent, ArrayMesh? coat = null)
        {
            _coat = coat ?? Body;
            parent.AddChild(_root);
            _body = Part(Body, Vector3.Zero);
            _left = Part(Boot, new Vector3(-.054f, .22f, 0));
            _right = Part(Boot, new Vector3(.054f, .22f, 0));
            _arm = Part(Sleeve, new Vector3(.139f, .42f, 0));
            _other = Part(Sleeve, new Vector3(-.139f, .42f, 0));
            _load = Part(Pack, new Vector3(0, .26f, -.13f));
        }

        private MeshInstance3D Part(Mesh mesh, Vector3 offset)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = offset };
            _root.AddChild(part);
            return part;
        }

        private static ArrayMesh BuildBody(Color coat)
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, .2f, 0), new Vector3(.21f, .24f, .15f), coat);
            k.Box(new Vector3(0, .44f, 0), new Vector3(.16f, .16f, .16f), new Color(.88f, .65f, .46f));
            k.Cylinder(new Vector3(0, .58f, 0), .14f, .04f, Colors.Goldenrod, 8);
            k.Cylinder(new Vector3(0, .62f, 0), .11f, .08f, Colors.Gold, 8, .08f);
            return k.ToMesh(Materials.Painted);
        }

        private static ArrayMesh Limb(bool arm)
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, -.21f, 0), new Vector3(.075f, .22f, .08f), arm ? Palette.Canvas : Palette.TimberDark);
            return k.ToMesh(Materials.Painted);
        }

        private static ArrayMesh BuildPack()
        {
            var k = new MeshKit();
            k.Box(Vector3.Zero, new Vector3(.22f, .15f, .15f), Palette.Timber);
            k.Cylinder(new Vector3(0, .15f, 0), .09f, .07f, Palette.Stone, 6, .05f);
            return k.ToMesh(Materials.Painted);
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
    private double _time;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        Sync();
    }

    /// <summary>Walkers, carts and construction scaling of buildings well outside the camera view are not updated
    /// (they are posed from the simulation state, so they are correct again on the first frame in view).</summary>
    internal bool CullOffscreen { get; set; } = true;
    private const float CullMargin = 16f;

    /// <summary>Test hook (scenario test): whether the building's walker figure is currently shown.</summary>
    internal bool IsWorkerVisible(int buildingId) => _entries.TryGetValue(buildingId, out var e) && e.Worker?.Visible == true;

    /// <summary>World transform for a footprint (DD-001 grid conventions: centre of the rotated footprint).</summary>
    public static Transform3D FootprintTransform(TerrainHeights heights, TilePos origin, int width, int height, int rotation)
    {
        var (w, h) = Footprint.RotatedSize(width, height, rotation);
        var y = heights.FootprintBase(origin.X, origin.Y, w, h);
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
        ProcessEntries(delta);
        FrameProfile.Add("Buildings.walkers", profileStart);
    }

    private void ProcessEntries(double delta)
    {
        _activeQuarries.Clear();
        _time += delta;
        var view = CullOffscreen ? ViewRect() : null;
        foreach (var (id, e) in _entries)
        {
            if (view is { } r && !r.HasPoint(e.Position))
            {
                if (e.Worker != null && !e.UnderConstruction && _sim.State.Buildings.TryGetValue(id, out var hidden) && hidden.QuarryId != 0)
                    _activeQuarries.Add(hidden.QuarryId);
                continue;
            }
            if (e.Flames is { Visible: true } flames)
            {
                // Presentation-only flicker on the frame clock (independent of tick and game speed).
                var f = (float)(_time * 9 + id * 1.7);
                flames.Scale = new Vector3(1 + .08f * Mathf.Sin(f * 1.3f), .8f + .25f * Mathf.Sin(f) * Mathf.Sin(f * .37f), 1 + .08f * Mathf.Cos(f));
            }
            if (e.Plague is { Visible: true } plague)
                plague.Position = new Vector3(0, e.Top + .15f * Mathf.Sin((float)(_time * 2 + id)), 0);
            if (!e.UnderConstruction && e.Worker == null && e.Cart == null) continue;
            if (!_sim.State.Buildings.TryGetValue(id, out var b)) continue;
            if (e.Cart != null && !e.UnderConstruction) e.Cart.Update(_sim, b, _heights);
            if (!e.UnderConstruction && e.Worker == null) continue;
            if (!e.UnderConstruction)
            {
                var slot = b.QuarryId == 0 ? -1 : _activeQuarries.Add(b.QuarryId) ? 0 : 1;
                e.Worker!.Update(_sim, b, e.Node, _heights, slot);
                continue;
            }
            var progress = e.TotalTicks <= 0 ? 1f : 1f - (float)b.ConstructionTicksRemaining / e.TotalTicks;
            var s = 0.2f + 0.8f * Mathf.Clamp(progress, 0f, 1f);
            var t = e.Node.Transform;
            e.Node.Transform = new Transform3D(t.Basis.Orthonormalized().Scaled(new Vector3(1, s, 1)), t.Origin);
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
            }
            _entries[b.Id] = e;
            ApplyAccent(e, b);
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
        e.Node.SetSurfaceOverrideMaterial(BuildingMeshFactory.AccentSurface, accent is not null ? Materials.ForPlayerColor(accent) : null);
    }

    private void Apply(Entry e, BuildingState b)
    {
        var def = _sim.Content.GetBuilding(b.DefId);
        e.UnderConstruction = b.Construction == ConstructionState.UnderConstruction;
        e.Node.Transform = FootprintTransform(_heights, b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        e.Position = new Vector2(e.Node.Transform.Origin.X, e.Node.Transform.Origin.Z);
        e.Node.MaterialOverride = e.UnderConstruction ? Materials.Scaffold : null;
    }

    // DD-049: flames while burning, plague banner while infected (synced on grid version changes).
    private void ApplyDisasters(Entry e, BuildingState b)
    {
        var burning = FireRules.IsBurning(b) && !b.IsRuin;
        if (burning && e.Flames is null)
        {
            var def = _sim.Content.GetBuilding(b.DefId);
            e.Flames = new MeshInstance3D { Name = "Flames", Mesh = FlameMesh(def.Footprint.Width, def.Footprint.Height), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            e.Node.AddChild(e.Flames);
        }
        if (e.Flames is not null) e.Flames.Visible = burning;
        var infected = PlagueRules.IsInfected(b) && !b.IsRuin;
        if (infected && e.Plague is null)
        {
            e.Plague = new MeshInstance3D { Name = "Plague", Mesh = PlagueMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            e.Node.AddChild(e.Plague);
        }
        if (e.Plague is not null) e.Plague.Visible = infected;
    }
}
