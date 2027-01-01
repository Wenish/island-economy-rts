using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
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
    private static readonly ArrayMesh Game = FigureKit.Prey(), BoarGame = FigureKit.BoarPrey();
    private static readonly ArrayMesh DarkArm = FigureKit.Arm(ArtStyle.SkinDark, ArtStyle.SkinDark);
    private static readonly ArrayMesh Line = FigureKit.Line(), Float = FigureKit.Catch(false), Fish = FigureKit.Catch(true);
    private static readonly ArrayMesh Bundle = FigureKit.FleeceBundle();
    private static readonly ArrayMesh SecondBody = FigureKit.Body(ArtStyle.RoofBrown.On(Surface.Plain), Hat.Felt, null, ArtStyle.Canvas.On(Surface.Plain));
    private static readonly Dictionary<ToolKind, ArrayMesh> Tools = [];
    private static readonly Dictionary<Trade, ArrayMesh> Bodies = [];

    private readonly ArrayMesh _coat;
    private readonly Node3D _root = new() { Name = "Worker", Visible = false };
    /// <summary>Everything above the hips, turns around them.</summary>
    private readonly Node3D _upper = new() { Position = Vector3.Up * FigureKit.Hip };
    private readonly MeshInstance3D _body, _left, _right, _arm, _other, _load;
    /// <summary>What the hands hold, only for trades that need it: every node of a moving figure costs time.</summary>
    private readonly MeshInstance3D? _tool, _prop;
    /// <summary>Line and float or fish of a fisher.</summary>
    private readonly MeshInstance3D? _line, _catch;
    /// <summary>Trip of a hunter in the current production cycle, null if there is no way.</summary>
    private HuntingTrip? _hunt;
    private int _huntTicks = int.MaxValue, _huntLayout;
    /// <summary>How far the fisher has come out, and the last seconds of the hunter's work.</summary>
    private float _there = 1f, _aimed;
    private bool _caught;
    /// <summary>The fisher stands still and waits for a bite, his pose is done.</summary>
    private bool _waiting;
    private int _frames;
    /// <summary>Frames and game time that a far away boat was not moved.</summary>
    private int _pauses;
    private float _skipped;
    /// <summary>Zoom from which limbs move in every third frame only and the fishing line keeps still.</summary>
    internal const float FarZoom = 40f;
    private Heading _heading = Heading.Start;
    /// <summary>Way out of the building of the current trip; the way back is the opposite direction.</summary>
    private Vector2 _outward = Vector2.Down;
    private Vector2 _side, _ground;
    private float _height, _gait, _walking, _working;
    /// <summary>Trade of the building, and of the work it does at the moment (a woodcutter also plants).</summary>
    private readonly Trade _own;
    private Trade _trade;
    /// <summary>The limbs hang straight: no need to touch their nodes.</summary>
    private bool _still;
    private const int Whole = 1, Load = 2, MainHand = 4, OtherHand = 8;
    /// <summary>Parts that are visible at the moment.</summary>
    private int _shown = Load;
    private ToolKind? _mainTool, _otherTool;
    private ArrayMesh _worn;
    private WorkPose _pose;
    private long _tick = -1;
    private int _clock;
    private bool _held, _returning;
    /// <summary>Presence of the last frame; null until the figure was posed once.</summary>
    private float? _presence;
    /// <summary>Work seconds and seconds since the last blow of the previous frame, for the sound of the strokes.</summary>
    private float _strokeClock = -1f, _sinceBlow = -1f;

    internal bool HasLoad => _load.Visible;
    internal bool HasTool => _tool?.Visible == true;
    internal bool Visible => _root.Visible;
    internal Vector3 Position => _root.GlobalPosition;
    internal PuffRenderer? Puffs { get; init; }
    /// <summary>Game that is afraid of this worker, or that he hunts (DD-163).</summary>
    internal WildlifeRenderer? Wild { get; init; }
    internal float PuffSize { get; init; } = 1f;
    internal FellingRenderer? Felling { get; init; }
    /// <summary>Boat of a fisher, null if his hut has none (DD-151).</summary>
    internal FishingBoat? Boat { get; init; }

    /// <summary>A figure in the clothes of its trade, or in <paramref name="coat"/>.</summary>
    public WorkerFigure(Node3D parent, Trade trade = Trade.Carrier, ArrayMesh? coat = null, bool native = false)
    {
        _own = trade;
        native |= trade == Trade.Archer;
        _coat = coat ?? BodyOf(native ? Trade.Archer : trade);
        var sleeve = native ? DarkArm : Sleeve;
        parent.AddChild(_root);
        _root.AddChild(_upper);
        MeshInstance3D Part(Node3D to, Mesh? mesh, Vector3 at)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = at };
            to.AddChild(part);
            return part;
        }
        var hips = Vector3.Up * FigureKit.Hip;
        _body = Part(_upper, _worn = _coat, -hips);
        _left = Part(_root, Boot, new Vector3(-.052f, FigureKit.Hip, 0));
        _right = Part(_root, Boot, new Vector3(.052f, FigureKit.Hip, 0));
        _arm = Part(_upper, sleeve, new Vector3(.114f, FigureKit.Shoulder, 0) - hips);
        _other = Part(_upper, sleeve, new Vector3(-.114f, FigureKit.Shoulder, 0) - hips);
        _load = Part(_upper, trade switch { Trade.Shepherd => Bundle, Trade.Hunter or Trade.Archer => Game, _ => Pack }, new Vector3(0, .24f, -.165f) - hips);
        var gear = Gear(trade);
        if (gear.Main is not null) (_tool = Part(_arm, null, FigureKit.Hand)).Visible = false;
        if (gear.Other is not null) (_prop = Part(_other, null, FigureKit.Hand)).Visible = false;
        if (trade != Trade.Angler) return;
        _line = Part(_root, Line, Vector3.Zero);
        _catch = Part(_root, Float, Vector3.Zero);
        _line.CastShadow = _catch.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    private static ArrayMesh BodyOf(Trade trade)
    {
        // Workers in the fields and masons, miners and carriers wear the same.
        var look = trade switch
        {
            Trade.Woodcutter or Trade.Planter or Trade.Hunter => Trade.Woodcutter,
            Trade.Carrier or Trade.Mason or Trade.Miner => Trade.Carrier,
            Trade.Shepherd or Trade.Angler or Trade.Archer => trade,
            _ => Trade.Reaper,
        };
        if (Bodies.TryGetValue(look, out var body)) return body;
        return Bodies[look] = look switch
        {
            Trade.Woodcutter => FigureKit.Body(ArtStyle.ShutterGreen.On(Surface.Plain), Hat.Felt),
            Trade.Shepherd => FigureKit.Body(ArtStyle.RoofBrown.On(Surface.Plain), Hat.Felt, null, ArtStyle.Canvas.On(Surface.Plain)),
            Trade.Angler => FigureKit.Body(ArtStyle.ShutterBlue.On(Surface.Plain), Hat.Straw, null, ArtStyle.Canvas.On(Surface.Plain)),
            Trade.Archer => FigureKit.Body(ArtStyle.Hide.On(Surface.Plain), Hat.Feathers, ArtStyle.SkinDark),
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
        Trade.Angler => (ToolKind.Rod, null, false),
        Trade.Hunter => (ToolKind.Musket, null, false),
        Trade.Archer => (ToolKind.Arrow, ToolKind.Bow, false),
        _ => (null, null, false),
    };

    internal void Free() => _root.QueueFree();

    internal void Hide()
    {
        if ((_shown & Whole) != 0) Puffs?.Add(_root.GlobalPosition, PuffSize); // called off on the way
        Show(_root, Whole, false);
        _presence = _there = 0f;
        _waiting = false;
        _strokeClock = -1f;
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
        if (TryPose(sim, b, site, heights, slot, time)) return;
        Hide();
        if (b.Status != ProductionStatus.Producing) Boat?.Update(sim, b, 0, time, Puffs); // waits at the landing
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
            var work = new WorkTime(b.HarvestPlanting ? Trade.Planter : _own, Seconds(ticks - HarvestRules.WalkTicks(trip)), Seconds(HarvestRules.WorkTicks(def.Harvest!)));
            WorkSpot? spot = harvester.Extracting ? WorkMotion.Spot(work, harvester.Target) : null;
            if (work.Trade == Trade.Woodcutter && spot is { } at)
                Felling?.Chop(harvester.Target, new Vector2((float)harvester.X, (float)harvester.Y) + at.Offset, work);
            Pose(harvester, work, spot?.Facing, heights.TileTop((int)harvester.X, (int)harvester.Y), -1, time, !b.HarvestPlanting,
                Doorstep.Presence(sim.Grid, (float)harvester.X, (float)harvester.Y), spot);
            return true;
        }
        switch (_own)
        {
            case Trade.Angler:
                GoFishing(sim, b, def, site, behind, ticks, time);
                return true;
            case Trade.Hunter or Trade.Archer:
                return TryHunt(sim, b, heights, behind, ticks, time);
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

    /// <summary>DD-151: fishes from the landing, or takes the boat. All of it follows from the building and its production clock, so every
    /// player sees the same; only the easing between two poses belongs to this screen.</summary>
    private void GoFishing(GameSimulation sim, BuildingState b, BuildingDefinition def, MeshInstance3D site, double behind, double ticks, FrameTime time)
    {
        // Like the miner he works at his own building: on the landing, where he pops up.
        var spot = site.Transform * BuildingModels.FisherSpot(def.FactionOnly == "natives");
        var sea = new Vector2(site.Basis.Z.X, site.Basis.Z.Z);
        var seed = FishingTrips.Seed(sim, b);
        if (Boat is not null && ViewDetail.Zoom > FarZoom && time.Seconds >= 0f && Visible)
        {
            // Rows a pixel in three frames at most.
            _skipped += time.Seconds;
            if (++_pauses % 3 != 0) return;
            time = time with { Seconds = _skipped };
        }
        _skipped = 0f;
        _there = time.Seconds < 0f ? 1f : Mathf.Min(1f, _there + time.Seconds / 0.35f);
        if (Boat?.Update(sim, b, behind, time, Puffs) is { } now)
        {
            _waiting = false;
            Sail(b, Boat, now, seed, spot, sea, time);
            return;
        }
        var fishing = new WorkTime(Trade.Angler, Seconds(Math.Max(0, ticks)), Seconds(ProductionRules.CycleTicks(def, b)), seed);
        var waits = WorkMotion.Waits(fishing);
        ShowLine(true);
        if (!waits || !_waiting)
        {
            var aside = 0.35f * ((float)FishingTrips.Unit(seed, 500 + WorkMotion.CastIndex(fishing)) * 2f - 1f);
            Pose(new MiningWorker(spot.X, spot.Z, b.Origin, true, false), fishing, (sea + sea.Orthogonal() * aside).Normalized(), spot.Y, -1, time, presence: _there);
        }
        if (!waits || !_waiting || ViewDetail.Zoom < FarZoom) DrawLine(fishing, TerrainHeights.WaterLevel);
        _waiting = waits && _there >= 1f && _working > 0.998f && _walking < 0.002f;
    }

    /// <summary>The fisher at, in and on the way to his boat.</summary>
    private void Sail(BuildingState b, FishingBoat boat, in FishingMoment now, ulong seed, Vector3 spot, Vector2 sea, FrameTime time)
    {
        var ahead = new Vector2((float)now.DirX, (float)now.DirY);
        // Pose stands figures a little above the ground.
        var seat = boat.Floor + Vector3.Down * 0.04f;
        var seconds = (float)now.Seconds;
        var (at, facing, work) = (seat, sea, default(WorkTime));
        switch (now.Phase)
        {
            case FishingPhase.Ashore or FishingPhase.Unloading:
                (at, work) = (spot, new WorkTime(Trade.Boatman, seconds, (float)now.Length));
                break;
            case FishingPhase.Boarding or FishingPhase.Landing:
                // One hop between landing and boat.
                var share = Mathf.SmoothStep(0f, 1f, seconds / (float)now.Length);
                if (now.Phase == FishingPhase.Landing) (share, facing) = (1f - share, -sea);
                at = spot.Lerp(seat, share) + Vector3.Up * (0.14f * Mathf.Sin(share * Mathf.Pi));
                work = new WorkTime(Trade.Boatman, 0f, 1f);
                break;
            case FishingPhase.Rowing:
            case FishingPhase.Fishing when boat.GivesWay:
                (facing, work) = (boat.RowsForward ? ahead : -ahead, new WorkTime(Trade.Rower, FishingBoat.Strokes(now), 1f));
                break;
            default:
                work = new WorkTime(Trade.Angler, seconds, (float)now.Length, seed + (ulong)(now.Leg + 1), now.Leg == boat.Places - 1);
                // Over one side of the boat, for every cast a bit more ahead or astern.
                var question = 520 + now.Leg * 20;
                var side = FishingTrips.Unit(seed, question) < 0.5 ? 1f : -1f;
                var lean = 0.5f * ((float)FishingTrips.Unit(seed, question + 1 + WorkMotion.CastIndex(work)) * 2f - 1f);
                facing = (ahead.Orthogonal() * side + ahead * lean).Normalized();
                break;
        }
        Pose(new MiningWorker(at.X, at.Z, b.Origin, true, false), work, facing, at.Y, -1, time, presence: _there);
        ShowLine(work.Trade == Trade.Angler);
        if (work.Trade == Trade.Angler) DrawLine(work, TerrainHeights.WaterLevel);
    }

    private void ShowLine(bool visible)
    {
        if (_line!.Visible == visible) return;
        _line.Visible = _catch!.Visible = visible;
    }

    private bool TryHunt(GameSimulation sim, BuildingState b, TerrainHeights heights, double behind, double ticks, FrameTime time)
    {
        // Another place in every production cycle.
        if (b.ProductionTicks < _huntTicks)
        {
            _hunt = HuntingTrips.Find(sim, b, b.Id + (int)(sim.State.Tick / 97));
            _huntLayout = sim.Grid.LayoutVersion;
            if (_huntTicks != int.MaxValue) Wild?.Forget(b.Id);
            _load.Mesh = Game;
        }
        _huntTicks = b.ProductionTicks;
        if (_hunt is not null && _huntLayout != sim.Grid.LayoutVersion)
        {
            _huntLayout = sim.Grid.LayoutVersion;
            if (!HuntingTrips.IsOpen(sim, b, _hunt)) _hunt = null; // built over, he sets out again with the next cycle
        }
        if (_hunt is not { } trip || HuntingTrips.GetWorker(sim, b, trip, behind) is not { } hunter) return false;
        var work = new WorkTime(_own, Seconds(ticks - HarvestRules.WalkTicks(trip.Path)), Seconds(HuntingTrips.WorkTicks));
        var at = new Vector2((float)hunter.X, (float)hunter.Y);
        var aim = new Vector2(trip.Target.X - trip.Path[^1].X, trip.Target.Y - trip.Path[^1].Y);
        // DD-163: rather at an animal in front of him than just into the wood.
        if (Wild is not null)
        {
            if (hunter.Returning)
            {
                if (Wild.Take(b.Id) is { } prey) _load.Mesh = prey == Species.Boar ? BoarGame : Game;
            }
            else if (!hunter.Extracting) Wild.Stalk(b.Id, new Vector2(trip.Path[^1].X + 0.5f, trip.Path[^1].Y + 0.5f));
            else if (Wild.Aim(b.Id, at) is { } game) aim = (game - at).Normalized();
        }
        var height = heights.TileTop((int)hunter.X, (int)hunter.Y);
        Pose(hunter, work, hunter.Extracting ? aim : null, height, -1, time, presence: Doorstep.Presence(sim.Grid, at.X, at.Y));
        var shot = WorkMotion.ShotAt * work.Total;
        var shoots = _aimed < shot && work.Seconds >= shot && work.Seconds - _aimed < 1f;
        if (shoots) Wild?.Shoot(b.Id, at);
        if (shoots && _own == Trade.Hunter)
        {
            Puffs?.Add(new Vector3(at.X + aim.X * 0.55f, height + 0.30f, at.Y + aim.Y * 0.55f), 0.7f);
            WorldAudio.Active?.Play(SoundId.Musket, new Vector3(at.X, height + 0.3f, at.Y), 0.5f);
        }
        _aimed = work.Seconds;
        return true;
    }

    /// <summary>The line hangs from the tip of the rod, out to the float on the water or down to the fish.</summary>
    private void DrawLine(WorkTime work, float water)
    {
        var (reach, fish) = WorkMotion.Line(work);
        var ahead = new Vector3(_heading.Facing.X, 0f, _heading.Facing.Y);
        var tip = _tool!.GlobalTransform * FigureKit.RodTip;
        var swim = new Vector3(_ground.X, water + 0.02f + 0.012f * Mathf.Sin(work.Seconds * 2.4f), _ground.Y) + ahead * 1.05f;
        var end = (tip + Vector3.Down * 0.22f).Lerp(swim, reach) + Vector3.Up * (0.25f * Mathf.Sin(reach * Mathf.Pi));
        var along = tip - end;
        var side = along.Cross(ahead.Cross(Vector3.Up)).Normalized();
        _line!.GlobalTransform = new Transform3D(new Basis(side.Cross(along.Normalized()), along, side), end);
        _catch!.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _heading.Yaw + (fish ? 0.5f * Mathf.Sin(work.Seconds * 14f) : 0f)), end);
        if (_caught == fish) return;
        _caught = fish;
        _catch.Mesh = fish ? Fish : Float;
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
        if (WorldAudio.Active is { } audio) Stroke(audio, worker, work, height, time.Seconds);
        if (!_heading.Settled) time = FrameTime.AtOnce;
        // Inside the building it is posed too, so it faces the right way when it comes out.
        Show(_root, Whole, presence > 0f);
        var hidden = presence <= 0f && _presence is <= 0f;
        _heading.Turn(worker.Returning ? -_outward : _outward, time);

        // Opposite sides of the path and different coats distinguish two masons on a shared route.
        var side = spot?.Offset ?? (slot < 0 ? Vector2.Zero : _outward.Orthogonal() * (slot == 0 ? -.19f : .19f));
        var coat = slot > 0 ? SecondBody : _coat;
        if (_worn != coat) _body.Mesh = _worn = coat;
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
        if (hidden) return; // goes on inside the building
        var (scale, lift) = Doorstep.Pose(presence, Doorstep.WalkerHop);
        _root.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _heading.Yaw).ScaledLocal(scale), ground + Vector3.Up * (lift - sink * scale.Y));
        if (_presence is { } before && Doorstep.Crosses(before, presence)) Puffs?.Add(ground, PuffSize);
        _presence = presence;
        // Hunters stalk, only their shot is heard.
        if (_own is not (Trade.Hunter or Trade.Archer)) Wild?.Notice(_ground);

        if (ViewDetail.Zoom > FarZoom && time.Seconds >= 0f && _frames++ % 3 != 0) return;
        // Kneeling: one foot ahead, the other shin on the ground.
        _left.Rotation = Vector3.Right * Mathf.Lerp(stride - stand, -1.10f, kneel);
        _right.Rotation = Vector3.Right * Mathf.Lerp(-stride + stand, 1.25f, kneel);
        // Every call to a node costs time, and most figures in view only walk.
        var upright = _working < 0.002f;
        if (!upright || !_still) _upper.Rotation = upright ? Vector3.Zero : new Vector3(_pose.Lean, _pose.Twist, 0f) * _working;
        _still = upright;
        _arm.Rotation = (Vector3.Right * (stride * .8f)).Lerp(_pose.Main, _working);
        _other.Rotation = (Vector3.Right * (-stride * .8f)).Lerp(_pose.Other, _working);
        var gear = worker.Extracting ? Gear(_trade) : default;
        if (_tool is not null && gear.Main is not null) _tool.Rotation = _pose.Grip;
        Show(_load, Load, worker.Returning && loaded || worker.Extracting && gear.Basket);
        Hold(_tool, MainHand, ref _mainTool, worker.Extracting && _pose.Tool ? gear.Main : null);
        Hold(_prop, OtherHand, ref _otherTool, worker.Extracting ? gear.Other : null);
    }

    /// <summary>DD-135: the sound of a blow in the frame it lands.</summary>
    private void Stroke(WorldAudio audio, MiningWorker worker, in WorkTime work, float height, float seconds)
    {
        var (sound, scale) = work.Trade switch
        {
            Trade.Woodcutter => (SoundId.Chop, 1f),
            Trade.Miner => (SoundId.Pickaxe, 1f),
            Trade.Mason => (SoundId.Pickaxe, 0.7f),
            Trade.CaneCutter => (SoundId.Chop, 0.35f),
            _ => (SoundId.Chop, 0f),
        };
        if (scale <= 0f || !worker.Extracting || work.Total <= 0f)
        {
            _strokeClock = -1f;
            return;
        }
        var since = WorkMotion.SinceBlow(work) ?? -1f;
        var passed = work.Seconds - _strokeClock;
        if (_strokeClock >= 0f && seconds > 0f && passed > 0f && passed < 1f && since >= 0f && (_sinceBlow < 0f || since < _sinceBlow))
            audio.Play(sound, new Vector3((float)worker.X, height + 0.3f, (float)worker.Y), scale);
        (_strokeClock, _sinceBlow) = (work.Seconds, since);
    }

    private void Hold(MeshInstance3D? hand, int part, ref ToolKind? held, ToolKind? tool)
    {
        if (hand is null) return;
        Show(hand, part, tool is not null);
        if (tool is null || held == tool) return;
        held = tool;
        hand.Mesh = MeshOf(tool);
    }

    /// <summary>Only calls the node when something changes: asking it costs as much as telling it.</summary>
    private void Show(Node3D node, int part, bool visible)
    {
        if ((_shown & part) != 0 == visible) return;
        _shown ^= part;
        node.Visible = visible;
    }
}
