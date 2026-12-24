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

    /// <summary>Time of one frame for moving figures. Simulation ticks come 20 times a second, frames more often: figures are drawn
    /// where they were <c>1 - Alpha</c> ticks ago, which is somewhere between the last two ticks.</summary>
    /// <param name="Alpha">Progress from the previous to the current tick, 0 to 1.</param>
    /// <param name="Seconds">Game time since the last frame for turning and changing the pose; 0 while paused, negative to show
    /// the target pose at once.</param>
    internal readonly record struct FrameTime(float Alpha, float Seconds)
    {
        public static readonly FrameTime AtOnce = new(1f, -1f);
        /// <summary>Share of the way to a target that is covered in this frame, at any frame rate.</summary>
        public float Ease(float rate) => Seconds < 0f ? 1f : 1f - Mathf.Exp(-rate * Seconds);
    }

    /// <summary>Direction of a figure, from the way it moves. Turns take a moment instead of one frame.</summary>
    private struct Heading
    {
        private const float TurnRate = 11f;
        private Vector2 _at;
        private bool _seen, _known, _turned;
        /// <summary>False until the direction of the first step after a start or a jump is shown: take the target pose at once.</summary>
        public readonly bool Settled => _turned;
        /// <summary>Direction of the current step.</summary>
        public Vector2 Step;
        public float Yaw;
        public readonly Vector2 Facing => new(Mathf.Sin(Yaw), Mathf.Cos(Yaw));

        public static Heading Start => new() { Step = Vector2.Down };

        /// <summary>The next position is a new start, not a step.</summary>
        public void Forget() => _seen = _known = _turned = false;

        /// <summary>Takes the position of this frame and returns the distance since the last one (0 after a jump).</summary>
        public float Move(Vector2 at)
        {
            var step = at - _at;
            var length = _seen ? step.Length() : float.MaxValue;
            if (length < 1e-3f) return 0f; // too short for a direction, counted with the next frame
            _at = at;
            _seen = true;
            _known = length <= 1f;
            if (!_known)
            {
                _turned = false;
                return 0f;
            }
            Step = step / length;
            return length;
        }

        public void Turn(Vector2 to, FrameTime time)
        {
            var yaw = Mathf.Atan2(to.X, to.Y);
            Yaw = _turned ? Mathf.LerpAngle(Yaw, yaw, time.Ease(TurnRate)) : yaw;
            _turned = _known;
        }
    }

    /// <summary>DD-049 fire cart: a red water cart pushed by a fire fighter along the fire station's road path.
    /// Position comes from <see cref="FireRules.GetFireCart"/> (authoritative tick state).</summary>
    internal sealed class FireCart
    {
        private static readonly ArrayMesh Coat = FigureKit.Body(ArtStyle.SignalRed, Hat.FireHelmet);
        private static readonly ArrayMesh CartMesh = FigureKit.FireEngine();
        private readonly Miner _pusher;
        private readonly MeshInstance3D _cart;
        private Heading _heading = Heading.Start;
        private float _height;

        public FireCart(Node3D parent, PuffRenderer? puffs = null)
        {
            _pusher = new Miner(parent, Coat) { Puffs = puffs, PuffSize = 1.5f };
            _cart = new MeshInstance3D { Name = "FireCart", Mesh = CartMesh, Visible = false };
            parent.AddChild(_cart);
        }

        public void Update(GameSimulation sim, BuildingState station, TerrainHeights heights, FrameTime time)
        {
            if (FireRules.GetFireCart(sim, station, 1f - time.Alpha) is not { } cart)
            {
                _cart.Visible = false;
                _pusher.Hide();
                _heading.Forget();
                return;
            }
            var position = new Vector2((float)cart.X, (float)cart.Y);
            _heading.Move(position);
            if (!_heading.Settled) time = FrameTime.AtOnce;
            _heading.Turn(_heading.Step, time);
            var facing = _heading.Facing;
            var height = heights.TileTop((int)cart.X, (int)cart.Y);
            _height = Mathf.Lerp(_height, height, time.Ease(Miner.ClimbRate));
            // The fire fighter walks behind the cart and pushes it ahead.
            var walker = new CarrierWalker(cart.X - facing.X * .22f, cart.Y - facing.Y * .22f, false, null, 0);
            // The path starts on the road in front of the station, so the first steps count as the way out.
            var home = station.FireCartPath![0];
            var presence = Mathf.Min(Doorstep.Presence(position.DistanceTo(new Vector2(home.X + .5f, home.Y + .5f))),
                Doorstep.Presence(sim.Grid, position.X, position.Y));
            _pusher.PoseCarrier(walker, false, station.FireCartTicks, facing, _height, time, presence);
            _cart.Visible = presence > 0f;
            if (!_cart.Visible) return;
            var (scale, lift) = Doorstep.Pose(presence, Doorstep.CartHop);
            _cart.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _heading.Yaw).ScaledLocal(scale),
                new Vector3(position.X + facing.X * .26f, _height + .04f + lift, position.Y + facing.Y * .26f));
        }
    }

    // Shared limb meshes. Position and phase come from the authoritative production clock, so pausing, saving and
    // changing speed also affect the walk and extraction. The legs follow the distance walked, so feet do not slide.
    internal sealed class Miner
    {
        /// <summary>Tiles walked with one step of each leg. A carrier of Anno 1602 walks 1.1 tiles a second with 8 pictures of 85 ms.</summary>
        private const float StrideLength = 0.75f;
        private const float StrideSwing = 0.62f;
        internal const float ClimbRate = 12f;
        private const float PoseRate = 10f;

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
        internal Vector3 Position => _root.GlobalPosition;
        private static readonly ArrayMesh Pick = FigureKit.Tool(ToolKind.Pick), Axe = FigureKit.Tool(ToolKind.Axe), Hoe = FigureKit.Tool(ToolKind.Hoe);
        private static readonly ArrayMesh Pack = FigureKit.Pack();
        private readonly Node3D _root = new() { Name = "Miner", Visible = false };
        private readonly MeshInstance3D _left, _right, _arm, _other, _load, _tool;
        private Heading _heading = Heading.Start;
        /// <summary>Way out of the building of the current trip; the way back is the opposite direction.</summary>
        private Vector2 _outward = Vector2.Down;
        private Vector2 _side;
        private float _height, _gait, _walking, _working;
        private long _tick = -1;
        private int _clock;
        private bool _held, _returning;
        /// <summary>Presence of the last frame; null until the figure was posed once.</summary>
        private float? _presence;
        internal PuffRenderer? Puffs { get; init; }
        internal float PuffSize { get; init; } = 1f;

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

        internal void Hide()
        {
            if (_root.Visible)
            {
                Puffs?.Add(_root.GlobalPosition, PuffSize); // called off on the way
                _root.Visible = false;
            }
            _presence = 0f;
            _heading.Forget();
        }

        /// <summary>Ticks to look back for this frame. 0 while the clock of the trip stands still (pirates without rum work every
        /// other tick), otherwise the figure would swing between two positions.</summary>
        private double Behind(GameSimulation sim, int clock, FrameTime time)
        {
            if (sim.CurrentTick != _tick)
            {
                _held = _tick >= 0 && clock == _clock;
                (_tick, _clock) = (sim.CurrentTick, clock);
            }
            return _held ? 0 : 1f - time.Alpha;
        }

        /// <summary>Shows the worker of a building on its trip. Workers of every player are shown wherever their building is drawn
        /// (buildings are never hidden by exploration, which only reveals deposits and fertility, DD-006).</summary>
        public void Update(GameSimulation sim, BuildingState b, MeshInstance3D site, TerrainHeights heights, int slot, FrameTime time)
        {
            if (!TryPose(sim, b, site, heights, slot, time)) Hide();
        }

        private bool TryPose(GameSimulation sim, BuildingState b, MeshInstance3D site, TerrainHeights heights, int slot, FrameTime time)
        {
            if (b.CarrierPath is not null)
            {
                // DD-009 carrier: heading follows its own movement; the load shows only when goods are carried.
                var clock = b.CarrierTicks;
                if (CarrierRules.GetCarrier(sim, b, Behind(sim, clock, time)) is not { } carrier) return false;
                PoseCarrier(carrier, carrier.Returning && b.CarrierAmount > 0, clock, null, heights.TileTop((int)carrier.X, (int)carrier.Y), time,
                    Doorstep.Presence(sim.Grid, (float)carrier.X, (float)carrier.Y));
                return true;
            }
            var ticks = b.ProductionTicks;
            var behind = Behind(sim, ticks, time);
            if (b.QuarryId != 0 && b.QuarryPath is { Count: > 0 } path)
            {
                if (QuarryRules.GetWorker(sim, b, behind) is not { } mason) return false;
                // Face the rock while cutting, otherwise the actual movement (diagonal steps included, DD-010).
                Vector2? rock = mason.Extracting ? new Vector2(mason.Target.X - path[^1].X, mason.Target.Y - path[^1].Y) : null;
                Pose(mason, ticks - behind, rock, heights.TileTop((int)mason.X, (int)mason.Y), slot, time,
                    presence: Doorstep.Presence(sim.Grid, (float)mason.X, (float)mason.Y));
                return true;
            }
            if (b.HarvestPath is { Count: > 0 })
            {
                // DD-011 forester / farmer: walks to the plant, works on its tile, carries the goods back.
                if (HarvestRules.GetWorker(sim, b, behind) is not { } harvester) return false;
                Pose(harvester, ticks - behind, null, heights.TileTop((int)harvester.X, (int)harvester.Y), -1, time, !b.HarvestPlanting,
                    Doorstep.Presence(sim.Grid, (float)harvester.X, (float)harvester.Y));
                return true;
            }
            if (MiningRules.GetWorker(sim, b, behind) is not { } worker) return false;
            var edge = MiningRules.Entrance(b.Origin, sim.Content.GetBuilding(b.DefId), b.Rotation);
            var distance = Math.Abs(worker.X - site.Position.X) + Math.Abs(worker.Y - site.Position.Z);
            var height = Mathf.Lerp(site.Position.Y, heights.TileTop(edge.X, edge.Y), (float)distance * 2);
            // Miners walk from the front edge into an open, dark tunnel: they only pop up at that edge.
            var mouth = sim.Content.GetBuilding(b.DefId).Footprint.Height * .5f + .5f;
            var presence = Mathf.Clamp((.48f - (float)distance / mouth) / .16f, 0f, 1f);
            Pose(worker, ticks - behind, new Vector2(-site.Basis.Z.X, -site.Basis.Z.Z), height, -1, time, presence: presence);
            return true;
        }

        /// <summary>Poses a processor carrier. <paramref name="facing"/> is the direction it looks in, null for the way it moves.</summary>
        internal void PoseCarrier(CarrierWalker carrier, bool loaded, double ticks, Vector2? facing, float height, FrameTime time,
            float presence = 1f) =>
            // Pose turns returning workers around, so pass the way out of the building.
            Pose(new MiningWorker(carrier.X, carrier.Y, default, false, carrier.Returning), ticks,
                carrier.Returning ? -facing : facing, height, -1, time, loaded, presence);

        /// <summary>Shows the worker at its position. <paramref name="outward"/> is the direction from the building to the work, null to
        /// take it from the movement. <paramref name="presence"/> is how much of it is there (<see cref="Doorstep"/>).</summary>
        internal void Pose(MiningWorker worker, double ticks, Vector2? outward, float height, int slot, FrameTime time, bool loaded = true,
            float presence = 1f)
        {
            // Home and off again in the same tick, maybe through another door: a new start.
            if (_returning && !worker.Returning) _heading.Forget();
            _returning = worker.Returning;
            var walked = _heading.Move(new Vector2((float)worker.X, (float)worker.Y));
            if (outward is { } given) _outward = given;
            else if (!worker.Extracting && walked > 0f) _outward = worker.Returning ? -_heading.Step : _heading.Step;
            if (!_heading.Settled) time = FrameTime.AtOnce;
            // Inside the building it is posed too, so it faces the right way when it comes out.
            Show(_root, presence > 0f);
            _heading.Turn(worker.Returning ? -_outward : _outward, time);

            // Opposite sides of the path and different coats distinguish two masons on a shared route.
            var side = slot < 0 ? Vector2.Zero : _outward.Orthogonal() * (slot == 0 ? -.19f : .19f);
            var coat = slot > 0 ? SecondBody : _coat;
            if (_body.Mesh != coat) _body.Mesh = coat;
            var ease = time.Ease(PoseRate);
            _side = _side.Lerp(side, ease);
            _height = Mathf.Lerp(_height, height, time.Ease(ClimbRate));
            _working = Mathf.Lerp(_working, worker.Extracting ? 1f : 0f, ease);
            if (walked > 0f || worker.Extracting || time.Seconds < 0f)
                _walking = Mathf.Lerp(_walking, worker.Extracting ? 0f : 1f, ease);

            _gait = Mathf.PosMod(_gait + walked / StrideLength * Mathf.Tau, Mathf.Tau);
            var stride = StrideSwing * Mathf.Sin(_gait) * _walking;
            // With the legs apart the hips are lower.
            var sink = FigureKit.Hip * (1f - Mathf.Cos(stride));
            var ground = new Vector3((float)worker.X + _side.X, _height + .04f, (float)worker.Y + _side.Y);
            var (scale, lift) = Doorstep.Pose(presence, Doorstep.WalkerHop);
            _root.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _heading.Yaw).ScaledLocal(scale), ground + Vector3.Up * (lift - sink * scale.Y));
            if (_presence is { } before && Doorstep.Crosses(before, presence)) Puffs?.Add(ground, PuffSize);
            _presence = presence;
            _left.Rotation = Vector3.Right * stride;
            _right.Rotation = Vector3.Right * -stride;
            var stroke = -1.68f + .7f * (float)Math.Sin(ticks * .33);
            _arm.Rotation = Vector3.Right * Mathf.Lerp(stride * .8f, stroke, _working);
            _other.Rotation = Vector3.Right * Mathf.Lerp(-stride * .8f, stroke, _working);
            Show(_load, worker.Returning && loaded);
            Show(_tool, worker.Extracting);
        }

        private static void Show(Node3D part, bool visible)
        {
            if (part.Visible != visible) part.Visible = visible;
        }
    }

    /// <summary>Dust in front of buildings; set before <see cref="Initialize"/>.</summary>
    public PuffRenderer? Puffs { get; set; }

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
        BuildingMeshFactory.Prepare(_sim.Content, _sim.State.Buildings.Values);
        Sync();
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
            if (!e.UnderConstruction && e.Worker == null && e.Cart == null && e.Gate == null) continue;
            if (!_sim.State.Buildings.TryGetValue(id, out var b)) continue;
            if (e.Gate != null) MoveGate(e, b.GateClosed && !e.UnderConstruction, delta);
            if (e.Cart != null && !e.UnderConstruction) e.Cart.Update(_sim, b, _heights, time);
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
                Mesh = BuildingMeshFactory.Get(visual, def.Footprint.Width, def.Footprint.Height, BuildingMeshFactory.VariantOf(visual, b)),
            };
            AddChild(node);
            e = new Entry { Node = node, DefId = b.DefId, TotalTicks = SimTime.SecondsToTicks(def.BuildTimeSeconds), IsRuin = b.IsRuin };
            e.Top = node.Mesh.GetAabb().End.Y + .4f;
            if (!b.IsRuin)
            {
                if (def.ServiceId is { } service && service == _sim.Content.Balance.FireStationServiceId) e.Cart = new FireCart(node, Puffs);
                else if (def.Harvest is { } harvest)
                    e.Worker = new Miner(node, harvest.Target == HarvestTarget.Tree ? Miner.ForesterBody : Miner.FarmerBody) { Puffs = Puffs };
                else if (def.Mining != null || def.QuarryRange > 0 || def.FetchRadius > 0) e.Worker = new Miner(node) { Puffs = Puffs };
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
