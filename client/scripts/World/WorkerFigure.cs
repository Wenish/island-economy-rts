using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.World;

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
internal struct Heading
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

/// <summary>A person that walks and works. Position and phase come from the authoritative production clock, so pausing, saving and
/// changing speed also affect the walk and the work. The legs follow the distance walked, so feet do not slide. What the figure does
/// at its work comes from <see cref="WorkMotion"/>.</summary>
internal sealed class WorkerFigure
{
    /// <summary>Tiles walked with one step of each leg. A carrier of Anno 1602 walks 1.1 tiles a second with 8 pictures of 85 ms.</summary>
    private const float StrideLength = 0.75f;
    private const float StrideSwing = 0.62f;
    internal const float ClimbRate = 12f;
    private const float PoseRate = 10f;
    /// <summary>How far the hips drop when a figure kneels.</summary>
    private const float KneelDrop = 0.095f;

    // Shared limb meshes.
    private static readonly ArrayMesh Boot = FigureKit.Leg();
    private static readonly ArrayMesh Sleeve = FigureKit.Arm(ArtStyle.Canvas.On(Surface.Plain));
    private static readonly ArrayMesh Pack = FigureKit.Pack();
    private static readonly ArrayMesh Bundle = FigureKit.FleeceBundle();
    private static readonly ArrayMesh SecondBody = FigureKit.Body(ArtStyle.RoofBrown.On(Surface.Plain), Hat.Felt, null, ArtStyle.Canvas.On(Surface.Plain));
    private static readonly Dictionary<ToolKind, ArrayMesh> Tools = [];
    private static readonly Dictionary<Trade, ArrayMesh> Bodies = [];

    private readonly ArrayMesh _coat;
    private readonly Node3D _root = new() { Name = "Worker", Visible = false };
    /// <summary>Everything above the hips, turns around them.</summary>
    private readonly Node3D _upper = new() { Position = Vector3.Up * FigureKit.Hip };
    private readonly MeshInstance3D _body, _left, _right, _arm, _other, _load, _tool, _prop;
    private Heading _heading = Heading.Start;
    /// <summary>Way out of the building of the current trip; the way back is the opposite direction.</summary>
    private Vector2 _outward = Vector2.Down;
    private Vector2 _side, _ground;
    private float _height, _gait, _walking, _working;
    private Trade _trade;
    private WorkPose _pose;
    private long _tick = -1;
    private int _clock;
    private bool _held, _returning;
    /// <summary>Presence of the last frame; null until the figure was posed once.</summary>
    private float? _presence;

    internal bool HasLoad => _load.Visible;
    internal bool HasTool => _tool.Visible;
    internal bool Visible => _root.Visible;
    internal Vector3 Position => _root.GlobalPosition;
    internal PuffRenderer? Puffs { get; init; }
    internal float PuffSize { get; init; } = 1f;
    internal FellingRenderer? Felling { get; init; }

    /// <summary>A figure in the clothes of its trade, or in <paramref name="coat"/>.</summary>
    public WorkerFigure(Node3D parent, Trade trade = Trade.Carrier, ArrayMesh? coat = null)
    {
        _coat = coat ?? BodyOf(trade);
        parent.AddChild(_root);
        _root.AddChild(_upper);
        MeshInstance3D Part(Node3D to, Mesh? mesh, Vector3 at)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = at };
            to.AddChild(part);
            return part;
        }
        var hips = Vector3.Up * FigureKit.Hip;
        _body = Part(_upper, _coat, -hips);
        _left = Part(_root, Boot, new Vector3(-.052f, FigureKit.Hip, 0));
        _right = Part(_root, Boot, new Vector3(.052f, FigureKit.Hip, 0));
        _arm = Part(_upper, Sleeve, new Vector3(.114f, FigureKit.Shoulder, 0) - hips);
        _other = Part(_upper, Sleeve, new Vector3(-.114f, FigureKit.Shoulder, 0) - hips);
        _load = Part(_upper, trade == Trade.Shepherd ? Bundle : Pack, new Vector3(0, .24f, -.165f) - hips);
        _tool = Part(_arm, null, FigureKit.Hand);
        _prop = Part(_other, null, FigureKit.Hand);
        _tool.Visible = _prop.Visible = false;
    }

    private static ArrayMesh BodyOf(Trade trade)
    {
        // Workers in the fields and masons, miners and carriers wear the same.
        var look = trade switch
        {
            Trade.Woodcutter or Trade.Planter => Trade.Woodcutter,
            Trade.Carrier or Trade.Mason or Trade.Miner => Trade.Carrier,
            Trade.Shepherd => Trade.Shepherd,
            _ => Trade.Reaper,
        };
        if (Bodies.TryGetValue(look, out var body)) return body;
        return Bodies[look] = look switch
        {
            Trade.Woodcutter => FigureKit.Body(ArtStyle.ShutterGreen.On(Surface.Plain), Hat.Felt),
            Trade.Shepherd => FigureKit.Body(ArtStyle.RoofBrown.On(Surface.Plain), Hat.Felt, null, ArtStyle.Canvas.On(Surface.Plain)),
            Trade.Reaper => FigureKit.Body(ArtStyle.Ochre.Darkened(0.05f), Hat.Straw, null, ArtStyle.Canvas.On(Surface.Plain)),
            _ => FigureKit.Body(ArtStyle.ShutterBlue.On(Surface.Plain), Hat.Cap, null, ArtStyle.WoodLight.On(Surface.Plain)),
        };
    }

    private static ArrayMesh? MeshOf(ToolKind? tool)
    {
        if (tool is not { } kind) return null;
        if (!Tools.TryGetValue(kind, out var mesh)) Tools[kind] = mesh = FigureKit.Tool(kind);
        return mesh;
    }

    /// <summary>What a trade holds in the hand of the main arm and in the other one, and whether it collects into the basket on its back.</summary>
    private static (ToolKind? Main, ToolKind? Other, bool Basket) Gear(Trade trade) => trade switch
    {
        Trade.Woodcutter => (ToolKind.Axe, null, false),
        Trade.Planter => (ToolKind.Spade, null, false),
        Trade.Reaper => (ToolKind.Scythe, null, false),
        Trade.CaneCutter => (ToolKind.Machete, null, false),
        Trade.LeafPicker or Trade.CottonPicker => (null, null, true),
        Trade.SpicePicker => (null, ToolKind.Bowl, false),
        Trade.VineDresser => (ToolKind.Knife, null, true),
        Trade.CocoaPicker => (ToolKind.Pole, null, true),
        Trade.Mason => (ToolKind.Hammer, ToolKind.Chisel, false),
        Trade.Miner => (ToolKind.Pick, null, false),
        Trade.Shepherd => (ToolKind.Shears, null, false),
        _ => (null, null, false),
    };

    internal void Free() => _root.QueueFree();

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

    private static float Seconds(double ticks) => (float)(ticks / Simulation.Core.SimConstants.TicksPerSecond);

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
            if (CarrierRules.GetCarrier(sim, b, Behind(sim, b.CarrierTicks, time)) is not { } carrier) return false;
            PoseCarrier(carrier, carrier.Returning && b.CarrierAmount > 0, null, heights.TileTop((int)carrier.X, (int)carrier.Y), time,
                Doorstep.Presence(sim.Grid, (float)carrier.X, (float)carrier.Y));
            return true;
        }
        if (b.Status != ProductionStatus.Producing) return false;
        var behind = Behind(sim, b.ProductionTicks, time);
        var ticks = b.ProductionTicks - behind;
        var def = sim.Content.GetBuilding(b.DefId);
        if (b.QuarryId != 0 && b.QuarryPath is { Count: > 0 } path)
        {
            if (QuarryRules.GetWorker(sim, b, behind) is not { } mason) return false;
            var walk = QuarryRules.WalkTicks(path);
            // The second mason strikes between the blows of the first one.
            var work = new WorkTime(Trade.Mason, Seconds(ticks - walk) + (slot > 0 ? 0.27f : 0f), Seconds(ProductionRules.CycleTicks(def, b) - 2 * walk));
            // Face the rock while cutting, otherwise the actual movement (diagonal steps included, DD-010).
            Vector2? rock = mason.Extracting ? new Vector2(mason.Target.X - path[^1].X, mason.Target.Y - path[^1].Y) : null;
            Pose(mason, work, rock, heights.TileTop((int)mason.X, (int)mason.Y), slot, time,
                presence: Doorstep.Presence(sim.Grid, (float)mason.X, (float)mason.Y));
            return true;
        }
        if (b.HarvestPath is { Count: > 0 } trip)
        {
            // DD-011 forester / farmer: walks to the plant, works on its tile, carries the goods back.
            if (HarvestRules.GetWorker(sim, b, behind) is not { } harvester) return false;
            var work = new WorkTime(WorkMotion.TradeOf(def, b.HarvestPlanting), Seconds(ticks - HarvestRules.WalkTicks(trip)), Seconds(HarvestRules.WorkTicks(def.Harvest!)));
            WorkSpot? spot = harvester.Extracting ? WorkMotion.Spot(work, harvester.Target) : null;
            if (work.Trade == Trade.Woodcutter && spot is { } at)
                Felling?.Chop(harvester.Target, new Vector2((float)harvester.X, (float)harvester.Y) + at.Offset, work);
            Pose(harvester, work, spot?.Facing, heights.TileTop((int)harvester.X, (int)harvester.Y), -1, time, !b.HarvestPlanting,
                Doorstep.Presence(sim.Grid, (float)harvester.X, (float)harvester.Y), spot);
            return true;
        }
        if (MiningRules.GetWorker(sim, b, behind) is not { } worker) return false;
        var edge = MiningRules.Entrance(b.Origin, def, b.Rotation);
        var distance = Math.Abs(worker.X - site.Position.X) + Math.Abs(worker.Y - site.Position.Z);
        var height = Mathf.Lerp(site.Position.Y, heights.TileTop(edge.X, edge.Y), (float)distance * 2);
        // Miners walk from the front edge into an open, dark tunnel: they only pop up at that edge.
        var mouth = def.Footprint.Height * .5f + .5f;
        var presence = Mathf.Clamp((.48f - (float)distance / mouth) / .16f, 0f, 1f);
        var into = Simulation.Core.SimTime.SecondsToTicks(def.Mining!.WalkSeconds);
        Pose(worker, new WorkTime(Trade.Miner, Seconds(ticks - into), Seconds(ProductionRules.CycleTicks(def, b) - 2 * into)),
            new Vector2(-site.Basis.Z.X, -site.Basis.Z.Z), height, -1, time, presence: presence);
        return true;
    }

    /// <summary>Poses a processor carrier. <paramref name="facing"/> is the direction it looks in, null for the way it moves.</summary>
    internal void PoseCarrier(CarrierWalker carrier, bool loaded, Vector2? facing, float height, FrameTime time, float presence = 1f) =>
        // Pose turns returning workers around, so pass the way out of the building.
        Pose(new MiningWorker(carrier.X, carrier.Y, default, false, carrier.Returning), default,
            carrier.Returning ? -facing : facing, height, -1, time, loaded, presence);

    /// <summary>Shows the worker at its position. <paramref name="outward"/> is the direction from the building to the work, null to
    /// take it from the movement. <paramref name="presence"/> is how much of it is there (<see cref="Doorstep"/>),
    /// <paramref name="spot"/> where it works on the tile it walked to.</summary>
    internal void Pose(MiningWorker worker, WorkTime work, Vector2? outward, float height, int slot, FrameTime time, bool loaded = true,
        float presence = 1f, WorkSpot? spot = null)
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
        var side = spot?.Offset ?? (slot < 0 ? Vector2.Zero : _outward.Orthogonal() * (slot == 0 ? -.19f : .19f));
        var coat = slot > 0 ? SecondBody : _coat;
        if (_body.Mesh != coat) _body.Mesh = coat;
        var ease = time.Ease(PoseRate);
        _side = _side.Lerp(side, ease);
        _height = Mathf.Lerp(_height, height, time.Ease(ClimbRate));
        _working = Mathf.Lerp(_working, worker.Extracting ? 1f : 0f, ease);
        if (worker.Extracting)
        {
            _trade = work.Trade;
            _pose = WorkMotion.Pose(work);
            // Steps between two plants and to the side of a tree count as walking too.
            var shuffle = new Vector2((float)worker.X, (float)worker.Y) + _side;
            var moved = shuffle.DistanceTo(_ground);
            if (moved < 0.5f) walked = moved;
            _walking = Mathf.Lerp(_walking, spot?.Step ?? 0f, ease);
        }
        else if (walked > 0f || time.Seconds < 0f) _walking = Mathf.Lerp(_walking, 1f, ease);
        _ground = new Vector2((float)worker.X, (float)worker.Y) + _side;

        _gait = Mathf.PosMod(_gait + walked / StrideLength * Mathf.Tau, Mathf.Tau);
        var stride = StrideSwing * Mathf.Sin(_gait) * _walking;
        var kneel = _pose.Kneel * _working;
        var stand = _pose.Stand * _working * (1f - _walking);
        // With the legs apart the hips are lower.
        var sink = FigureKit.Hip * (1f - Mathf.Cos(Mathf.Max(Mathf.Abs(stride), stand))) * (1f - kneel) + kneel * KneelDrop;
        var ground = new Vector3(_ground.X, _height + .04f, _ground.Y);
        var (scale, lift) = Doorstep.Pose(presence, Doorstep.WalkerHop);
        _root.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _heading.Yaw).ScaledLocal(scale), ground + Vector3.Up * (lift - sink * scale.Y));
        if (_presence is { } before && Doorstep.Crosses(before, presence)) Puffs?.Add(ground, PuffSize);
        _presence = presence;

        // Kneeling: one foot ahead, the other shin on the ground.
        _left.Rotation = Vector3.Right * Mathf.Lerp(stride - stand, -1.10f, kneel);
        _right.Rotation = Vector3.Right * Mathf.Lerp(-stride + stand, 1.25f, kneel);
        _upper.Rotation = new Vector3(_pose.Lean, _pose.Twist, 0f) * _working;
        _arm.Rotation = (Vector3.Right * (stride * .8f)).Lerp(_pose.Main, _working);
        _other.Rotation = (Vector3.Right * (-stride * .8f)).Lerp(_pose.Other, _working);
        _tool.Rotation = _pose.Grip;
        var gear = Gear(_trade);
        Show(_load, worker.Returning && loaded || worker.Extracting && gear.Basket);
        Hold(_tool, worker.Extracting && _pose.Tool ? gear.Main : null);
        Hold(_prop, worker.Extracting ? gear.Other : null);
    }

    private static void Hold(MeshInstance3D hand, ToolKind? tool)
    {
        Show(hand, tool is not null);
        if (MeshOf(tool) is { } mesh && hand.Mesh != mesh) hand.Mesh = mesh;
    }

    private static void Show(Node3D part, bool visible)
    {
        if (part.Visible != visible) part.Visible = visible;
    }
}
