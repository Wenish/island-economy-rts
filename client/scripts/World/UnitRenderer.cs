using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-071 land units in the owner colour (swordsman, rider with sword, musketeer, gunner with a small cannon, native with spear).
/// Positions are interpolated between ticks, the heading turns smoothly and the height follows the terrain bilinearly (DD-074).
/// <see cref="UnitMotion"/> says how they walk and fight (DD-152): legs follow the distance walked, blows the attack clock of the simulation.
/// Units hop in from a puff of dust when they appear, hop away when they board a ship or enter a healing building (DD-122) and fall over
/// when they die. Provides positions, head points (health bars) and screen picking for selection and orders. Presentation only.</summary>
public sealed partial class UnitRenderer : Node3D
{
    /// <summary>Height of a figure above its feet (selection picks the middle of the body).</summary>
    public const float BodyHeight = 0.60f;
    private const float TurnRate = 10f, HorseTurnRate = 7f, SlopeRate = 8f;
    private const float SpawnSeconds = 0.4f, LeaveSeconds = 0.35f;
    /// <summary>Tiles around the view in which units still move smoothly.</summary>
    private const float OffscreenMargin = 16f;
    /// <summary>A target this much out of reach makes a unit raise its weapon.</summary>
    private const float AlertDistance = 1.2f;
    /// <summary>A rider turns the side of his sword to the enemy.</summary>
    private const float RiderAside = 0.45f;

    private sealed class Entry
    {
        public required UnitParts Parts;
        public required UnitDefinition Def;
        public int Seed;
        public float Head;
        public double PrevX, PrevY;
        public float Yaw, Slope, Way, Fight, Recoil;
        public UnitGait Gait;
        public UnitPose Pose;
        /// <summary>Place and direction of the gunner beside his cannon.</summary>
        public Vector2 Man;
        public float ManYaw;
        public bool Fresh = true, Offscreen, Visible;
        public Vector3 Position;
        public Vector3? Muzzle;
        public int Cooldown;
        public long Blows;
        /// <summary>Real time for hopping in, game time for hits.</summary>
        public double SpawnTime = double.MinValue, HitTime = double.MinValue;
    }

    /// <summary>A unit that is gone but still shown: dying (game time) or hopping away (real time).</summary>
    private sealed record Ghost(Entry Entry, double Start);

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private UnitBatch _batch = null!;
    private readonly Dictionary<(UnitKind, string), UnitParts> _parts = new();
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private readonly List<Ghost> _dying = new();
    /// <summary>Copies of units that just went aboard or inside; the unit itself is hidden at once.</summary>
    private readonly List<Ghost> _leaving = new();
    /// <summary>Units that are there when the match opens do not pop in.</summary>
    private bool _opened;
    /// <summary>Game time (stands still while paused) and real time.</summary>
    private double _time, _clock;

    /// <summary>Dust where units come and go.</summary>
    public PuffRenderer? Puffs { get; set; }

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _batch = new UnitBatch(this, new Vector2(heights.Width, heights.Height));
        _driver.BeforeTick += CapturePrevious;
        _driver.EventRaised += OnSimEvent;
    }

    public override void _ExitTree()
    {
        if (_driver is null) return;
        _driver.BeforeTick -= CapturePrevious;
        _driver.EventRaised -= OnSimEvent;
    }

    /// <summary>Starts over without a trace of the units so far (pictures).</summary>
    internal void Forget()
    {
        _entries.Clear();
        _dying.Clear();
        _leaving.Clear();
        _opened = false;
    }

    private void CapturePrevious()
    {
        foreach (var u in Sim.State.Units.Values)
        {
            if (!_entries.TryGetValue(u.Id, out var e)) continue;
            e.PrevX = u.X;
            e.PrevY = u.Y;
        }
    }

    private void OnSimEvent(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.UnitAttacked:
                if (_entries.TryGetValue(e.EntityId, out var attacker)) Attack(attacker);
                if (_entries.TryGetValue((int)e.Value, out var target)) target.HitTime = _time;
                break;
            case SimEventType.ShipAttacked:
                if (_entries.TryGetValue(e.EntityId, out var shooter)) Attack(shooter);
                break;
            case SimEventType.BuildingAttacked:
                if (_entries.TryGetValue((int)e.Value, out var sapper)) Attack(sapper);
                break;
        }
    }

    private void Attack(Entry e)
    {
        // Shots sound from ProjectileRenderer. Cannonballs raise this when they hit (DD-156), the blow follows the cooldown.
        if (WorldAudio.Active is { } audio && e.Parts.Kind is not (UnitKind.Musketeer or UnitKind.Gunner) && !e.Fresh)
            audio.Play(SoundId.Sword, e.Position + Vector3.Up * 0.4f);
    }

    /// <summary>Interpolated feet position of a unit on land (with terrain height), null when hidden or unknown.</summary>
    public Vector3? GetPosition(int unitId) =>
        _entries.TryGetValue(unitId, out var e) && e.Visible ? e.Position : null;

    /// <summary>Point just above the head of a visible unit (health bars, projectiles).</summary>
    public bool TryGetHead(int unitId, out Vector3 head)
    {
        if (_entries.TryGetValue(unitId, out var e) && e.Visible)
        {
            head = e.Position + new Vector3(0, e.Head, 0);
            return true;
        }
        head = default;
        return false;
    }

    /// <summary>Point a shot leaves from (<paramref name="muzzle"/>) or hits (chest height).</summary>
    public bool TryGetPoint(int unitId, bool muzzle, out Vector3 point)
    {
        if (!_entries.TryGetValue(unitId, out var e) || !e.Visible)
        {
            point = default;
            return false;
        }
        point = muzzle && !e.Offscreen && e.Muzzle is { } at ? at : e.Position + new Vector3(0, e.Head * 0.6f, 0);
        return true;
    }

    public override void _Process(double delta) { var t = FrameProfile.Now(); ProcessTimed(delta); FrameProfile.Add("Units", t); }

    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        _clock += delta;
        var seconds = Sim.IsPaused ? 0f : (float)(Math.Min(delta, 0.1) * Sim.TicksPerRealSecond / SimConstants.TicksPerSecond);
        _time += seconds;
        var alpha = _driver.InterpolationAlpha;
        ViewDetail.Update(this);
        _batch.Begin();
        foreach (var u in Sim.State.Units.Values)
        {
            if (!_entries.TryGetValue(u.Id, out var e))
            {
                e = Create(u);
                e.PrevX = u.X;
                e.PrevY = u.Y;
                _entries[u.Id] = e;
            }
            if (!u.IsOnLand)
            {
                if (e.Visible && !e.Fresh && !e.Offscreen) Leave(e);
                e.Visible = false;
                e.Fresh = true;
                continue;
            }
            e.Visible = true;
            var x = (float)Mathf.Lerp(e.PrevX, u.X, alpha);
            var z = (float)Mathf.Lerp(e.PrevY, u.Y, alpha);
            if (e.Fresh) (x, z) = ((float)u.X, (float)u.Y);
            else if (!ViewDetail.Sees(x, z, OffscreenMargin))
            {
                e.Offscreen = true;
                if (ViewDetail.Turn(u.Id)) e.Position = new Vector3(x, _heights.HeightAt(x, z), z);
                continue;
            }
            var pos = new Vector3(x, _heights.HeightAt(x, z), z);
            if (e.Fresh && _opened)
            {
                e.SpawnTime = _clock;
                Puffs?.Add(pos, PuffSize(e));
            }
            Move(e, u, pos, seconds, alpha);
            var spawn = Mathf.Clamp((float)((_clock - e.SpawnTime) / SpawnSeconds), 0f, 1f);
            Draw(e, Doorstep.Pose(spawn, Doorstep.WalkerHop), Transform3D.Identity, UnitMotion.Flinch(e.Pose, (float)(_time - e.HitTime)));
        }
        _opened = true;
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.Units.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            _entries.Remove(id, out var e);
            if (e!.Visible && !e.Offscreen) _dying.Add(new Ghost(e, _time));
        }
        DrawDying();
        DrawLeaving();
        _batch.End();
    }

    private static float PuffSize(Entry e) => e.Parts.Kind is UnitKind.Rider or UnitKind.Gunner ? 1.6f : 1.1f;

    private void Leave(Entry e)
    {
        // The unit itself may come back while its picture still hops away.
        var copy = new Entry { Parts = e.Parts, Def = e.Def, Position = e.Position, Yaw = e.Yaw, Slope = e.Slope, Way = e.Way, Gait = e.Gait, Pose = e.Pose, Man = e.Man, ManYaw = e.ManYaw };
        _leaving.Add(new Ghost(copy, _clock));
        Puffs?.Add(e.Position, PuffSize(e));
    }

    private void DrawLeaving()
    {
        for (var i = _leaving.Count - 1; i >= 0; i--)
        {
            var left = 1f - (float)((_clock - _leaving[i].Start) / LeaveSeconds);
            if (left <= 0f) _leaving.RemoveAt(i);
            else Draw(_leaving[i].Entry, Doorstep.Pose(left, Doorstep.WalkerHop), Transform3D.Identity, _leaving[i].Entry.Pose);
        }
    }

    private void DrawDying()
    {
        for (var i = _dying.Count - 1; i >= 0; i--)
        {
            var (e, start) = _dying[i];
            var since = (float)(_time - start);
            if (since >= UnitMotion.DeathSeconds)
            {
                _dying.RemoveAt(i);
                continue;
            }
            var (pose, fall, depth) = UnitMotion.Death(e.Pose, since);
            e.Gait.Walking = Mathf.MoveToward(e.Gait.Walking, 0f, 0.05f);
            Draw(e, (Vector3.One, 0f), UnitFigure.Fallen(e.Parts.Kind, fall, e.Seed % 2 == 0 ? 1f : -1f, depth), pose, depth);
        }
    }

    /// <summary>Lets a unit walk to where it is drawn in this frame and takes the pose for it.</summary>
    private void Move(Entry e, UnitState u, Vector3 pos, float seconds, float alpha)
    {
        var kind = e.Parts.Kind;
        var start = e.Fresh || e.Offscreen;
        var walked = start ? 0f : new Vector2(pos.X - e.Position.X, pos.Z - e.Position.Z).Length();
        e.Position = pos;
        e.Fresh = e.Offscreen = false;
        if (start) e.Cooldown = u.AttackCooldownTicks;

        // The attack clock, drawn as far behind the current tick as the positions.
        if (u.AttackCooldownTicks > e.Cooldown) e.Blows++;
        e.Cooldown = u.AttackCooldownTicks;
        var cooldown = Math.Max(1, SimTime.SecondsToTicks(e.Def.CooldownSeconds));
        var comes = u.Engaged || InReach(u, e.Def, AlertDistance);
        var strike = new UnitStrike((float)SimTime.TicksToSeconds(cooldown - e.Cooldown) - (e.Cooldown > 0 ? (1f - alpha) / SimConstants.TicksPerSecond : 0f),
            (float)SimTime.TicksToSeconds(cooldown), comes, e.Blows);
        var swings = e.Cooldown > 0 && (kind == UnitKind.Gunner || strike.Since < 0.5f);
        var fights = comes || swings ? 1f : 0f;
        e.Fight = start ? fights : Mathf.MoveToward(e.Fight, fights, seconds * (fights > e.Fight ? 9f : 3f));

        // Sim rotation: degrees, 0 = +X, 90 = +Z. Models face +Z.
        var yaw = Mathf.Pi / 2f - Mathf.DegToRad((float)u.Rotation) + (kind == UnitKind.Rider ? RiderAside * e.Fight * (1f - e.Gait.Walking) : 0f);
        var before = e.Yaw;
        e.Yaw = start ? yaw : Mathf.LerpAngle(e.Yaw, yaw, 1f - Mathf.Exp(-(kind == UnitKind.Rider ? HorseTurnRate : TurnRate) * seconds));
        if (start) e.Gait = default;
        e.Gait.Advance(kind, walked, Mathf.AngleDifference(before, e.Yaw), seconds);
        e.Way += walked;
        if (kind is UnitKind.Rider or UnitKind.Gunner)
        {
            // Horse and cannon stand on the slope, people stay upright.
            var ahead = new Vector2(Mathf.Sin(e.Yaw), Mathf.Cos(e.Yaw)) * 0.22f;
            var slope = -Mathf.Atan2(_heights.HeightAt(pos.X + ahead.X, pos.Z + ahead.Y) - _heights.HeightAt(pos.X - ahead.X, pos.Z - ahead.Y), 0.44f);
            e.Slope = start ? slope : Mathf.Lerp(e.Slope, slope, 1f - Mathf.Exp(-SlopeRate * seconds));
        }

        var walk = UnitMotion.Walk(kind, e.Gait, (float)_time, e.Seed);
        // Someone who walks into the fight has his arms ready, but his legs walk on.
        var stands = e.Fight * (1f - e.Gait.Walking);
        if (kind == UnitKind.Gunner)
        {
            var drill = UnitMotion.Drill(strike);
            e.Man = UnitMotion.GunnerPlace(e.Gait.Walking).Lerp(drill.At, stands);
            e.ManYaw = drill.Yaw * stands;
            e.Recoil = drill.Recoil * (e.Cooldown > 0 ? 1f : 0f);
            e.Pose = UnitPose.Lerp(walk, drill.Pose, stands);
            return;
        }
        var fight = UnitMotion.Fight(kind, strike);
        var upper = UnitPose.Lerp(walk, fight, e.Fight);
        var lower = UnitPose.Lerp(walk, fight, stands);
        e.Pose = upper with { Ahead = lower.Ahead, Sink = lower.Sink, FootRight = lower.FootRight, FootLeft = lower.FootLeft, LiftRight = lower.LiftRight, LiftLeft = lower.LiftLeft };
    }

    private bool InReach(UnitState u, UnitDefinition def, double more)
    {
        if (u.AttackTargetUnitId == 0 || !Sim.State.Units.TryGetValue(u.AttackTargetUnitId, out var target)) return false;
        var (dx, dy) = (target.X - u.X, target.Y - u.Y);
        var reach = def.Range + more;
        return dx * dx + dy * dy < reach * reach;
    }

    private void Draw(Entry e, (Vector3 Scale, float Lift) hop, in Transform3D fallen, in UnitPose pose, float depth = 0f)
    {
        var upright = new Transform3D(new Basis(Vector3.Up, e.Yaw).ScaledLocal(hop.Scale), e.Position + Vector3.Up * hop.Lift);
        switch (e.Parts.Kind)
        {
            case UnitKind.Rider:
                UnitFigure.Rider(_batch, e.Parts, pose, e.Gait, e.Fight, upright * new Transform3D(new Basis(Vector3.Right, e.Slope), Vector3.Zero) * fallen);
                break;
            case UnitKind.Gunner:
                e.Muzzle = UnitFigure.Cannon(_batch, e.Parts, e.Recoil, e.Way, upright * new Transform3D(new Basis(Vector3.Right, e.Slope), Vector3.Down * depth));
                UnitFigure.Man(_batch, e.Parts, pose, upright * new Transform3D(new Basis(Vector3.Up, e.ManYaw), new Vector3(e.Man.X, 0, e.Man.Y)) * fallen);
                break;
            default:
                var weapon = UnitFigure.Man(_batch, e.Parts, pose, upright * fallen);
                if (e.Parts.Kind == UnitKind.Musketeer) e.Muzzle = weapon * FigureKit.MusketMuzzle;
                break;
        }
    }

    private Entry Create(UnitState u)
    {
        var color = Sim.State.Players.TryGetValue(u.OwnerId, out var owner) ? owner.Color
            : SimConstants.IsNative(u.OwnerId) ? NativeView.ColorHex(Sim) : "#d0d0d0";
        var parts = PartsOf(FigureKit.KindOf(u.DefId), color);
        var head = parts.Kind switch
        {
            UnitKind.Rider => 0.86f,
            UnitKind.Musketeer => 0.66f,
            UnitKind.Gunner => 0.64f,
            _ => 0.68f,
        };
        return new Entry { Parts = parts, Def = Sim.Content.GetUnit(u.DefId), Seed = u.Id, Head = head };
    }

    /// <summary>Meshes in the owner colour, cached per type and colour. Legs, weapons and the like are the same for all colours.</summary>
    private UnitParts PartsOf(UnitKind kind, string hex)
    {
        if (_parts.TryGetValue((kind, hex), out var parts)) return parts;
        _parts[(kind, hex)] = parts = FigureKit.Unit(kind, Palette.FromHex(hex));
        _batch.Register(parts.Upper, true);
        _batch.Register(parts.Leg, true);
        _batch.Register(parts.Weapon, true);
        _batch.Register(parts.Arm, false);
        foreach (var part in new[] { parts.Horse, parts.Carriage, parts.Shield, parts.Neck })
            if (part is not null) _batch.Register(part, true);
        foreach (var part in new[] { parts.Tail, parts.Axle })
            if (part is not null) _batch.Register(part, false);
        return parts;
    }

    /// <summary>Visible unit whose body projects closest to <paramref name="screen"/> (within <paramref name="pixels"/>)
    /// among those passing <paramref name="filter"/>, or 0. Projects the 3D body position including terrain height.</summary>
    public int PickScreen(Camera3D cam, Vector2 screen, Func<UnitState, bool>? filter = null, float pixels = 16f)
    {
        var best = 0;
        var bestD = pixels * pixels;
        foreach (var (id, e) in _entries)
        {
            if (!e.Visible || !Sim.State.Units.TryGetValue(id, out var u) || (filter is not null && !filter(u))) continue;
            var body = e.Position + Vector3.Up * (BodyHeight * 0.5f);
            if (cam.IsPositionBehind(body)) continue;
            var d = cam.UnprojectPosition(body).DistanceSquaredTo(screen);
            if (d < bestD)
            {
                bestD = d;
                best = id;
            }
        }
        return best;
    }

    /// <summary>Visible units whose body projects into <paramref name="rect"/> (screen pixels), ascending id.</summary>
    public List<int> InScreenRect(Camera3D cam, Rect2 rect, Func<UnitState, bool> filter)
    {
        var hits = new List<int>();
        foreach (var (id, e) in _entries)
        {
            if (!e.Visible || !Sim.State.Units.TryGetValue(id, out var u) || !filter(u)) continue;
            var body = e.Position + Vector3.Up * (BodyHeight * 0.5f);
            if (cam.IsPositionBehind(body) || !rect.HasPoint(cam.UnprojectPosition(body))) continue;
            hits.Add(id);
        }
        hits.Sort();
        return hits;
    }
}
