using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-071 land units: one figure per unit in the owner colour (pike man with shield, rider on a
/// horse, musketeer with hat and musket, gunner with a small cannon). Positions are interpolated between ticks, the
/// heading turns smoothly and the height follows the terrain bilinearly (DD-074). Walking bobs, attacks lunge (melee)
/// or recoil (ranged), hits shake; units hop in from a puff of dust when they appear, hop away when they
/// board a ship or enter a healing building (DD-122) and fall over when they die. Provides positions, head points (health bars) and screen picking for
/// selection and orders. Presentation only: all timing comes from sim events and real time.</summary>
public sealed partial class UnitRenderer : Node3D
{
    /// <summary>Height of a figure above its feet (selection picks the middle of the body).</summary>
    public const float BodyHeight = 0.60f;
    private const float TurnSmoothing = 14f;
    private const float SpawnSeconds = 0.4f, LeaveSeconds = 0.35f;
    /// <summary>Tiles around the view in which units still move smoothly.</summary>
    private const float OffscreenMargin = 16f;
    private const float DeathSeconds = 0.9f;
    private const float AttackSeconds = 0.35f;
    private const float HitSeconds = 0.18f;

    private sealed class Entry
    {
        public required Node3D Root;
        public required Node3D Body;
        public required string DefId;
        public float Head;
        public double PrevX, PrevY;
        public float Yaw;
        public bool Fresh = true, Offscreen;
        public Vector3 LastPos;
        public float Speed;
        public double SpawnTime = double.MinValue;
        public double AttackTime = double.MinValue;
        public double HitTime = double.MinValue;
    }

    private sealed class Dying
    {
        public required Node3D Root;
        public double Start;
        public float Yaw;
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private readonly Dictionary<string, ArrayMesh> _meshes = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private readonly List<Dying> _dying = new();
    /// <summary>Copies of units that just went aboard or inside; the unit itself is hidden at once.</summary>
    private readonly List<Dying> _leaving = new();
    /// <summary>Units that are there when the match opens do not pop in.</summary>
    private bool _opened;
    private double _time;

    /// <summary>Dust where units come and go.</summary>
    public PuffRenderer? Puffs { get; set; }

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _driver.BeforeTick += CapturePrevious;
        _driver.EventRaised += OnSimEvent;
    }

    public override void _ExitTree()
    {
        if (_driver is null) return;
        _driver.BeforeTick -= CapturePrevious;
        _driver.EventRaised -= OnSimEvent;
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
        e.AttackTime = _time;
        // Shots sound from ProjectileRenderer.
        if (WorldAudio.Active is { } audio && e.DefId is not ("musketeer" or "cannoneer") && !e.Fresh)
            audio.Play(SoundId.Sword, e.LastPos + Vector3.Up * 0.4f);
    }

    /// <summary>Interpolated feet position of a unit on land (with terrain height), null when hidden or unknown.</summary>
    public Vector3? GetPosition(int unitId) =>
        _entries.TryGetValue(unitId, out var e) && e.Root.Visible ? e.Root.Position : null;

    /// <summary>Point just above the head of a visible unit (health bars, projectiles).</summary>
    public bool TryGetHead(int unitId, out Vector3 head)
    {
        if (_entries.TryGetValue(unitId, out var e) && e.Root.Visible)
        {
            head = e.Root.Position + new Vector3(0, e.Head, 0);
            return true;
        }
        head = default;
        return false;
    }

    /// <summary>Point a shot leaves from or hits (chest height; the cannon muzzle for gunners).</summary>
    public bool TryGetMuzzle(int unitId, out Vector3 point)
    {
        if (!_entries.TryGetValue(unitId, out var e) || !e.Root.Visible)
        {
            point = default;
            return false;
        }
        var forward = new Vector3(Mathf.Cos(e.Yaw), 0, -Mathf.Sin(e.Yaw));
        point = e.DefId == "cannoneer"
            ? e.Root.Position + forward * 0.52f + new Vector3(0, 0.19f, 0)
            : e.Root.Position + forward * 0.45f + new Vector3(0, e.Head * 0.6f, 0);
        return true;
    }

    public override void _Process(double delta) { var t = FrameProfile.Now(); ProcessTimed(delta); FrameProfile.Add("Units", t); }

    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        _time += delta;
        var dt = (float)Math.Max(delta, 1e-4);
        var alpha = _driver.InterpolationAlpha;
        var turn = 1f - Mathf.Exp(-TurnSmoothing * dt);
        ViewDetail.Update(this);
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
                if (e.Root.Visible && !e.Fresh && !e.Offscreen) Leave(e);
                e.Root.Visible = false;
                e.Fresh = true;
                continue;
            }
            e.Root.Visible = true;
            var x = (float)Mathf.Lerp(e.PrevX, u.X, alpha);
            var z = (float)Mathf.Lerp(e.PrevY, u.Y, alpha);
            if (e.Fresh) (x, z) = ((float)u.X, (float)u.Y);
            else if (!ViewDetail.Sees(x, z, OffscreenMargin))
            {
                e.Offscreen = true;
                if (ViewDetail.Turn(u.Id)) e.Root.Position = e.LastPos = new Vector3(x, _heights.HeightAt(x, z), z);
                continue;
            }
            // Sim rotation: degrees, 0 = +X, 90 = +Z; Godot yaw turns the other way round.
            var yaw = -Mathf.DegToRad((float)u.Rotation);
            e.Yaw = e.Fresh || e.Offscreen ? yaw : Mathf.LerpAngle(e.Yaw, yaw, turn);
            var pos = new Vector3(x, _heights.HeightAt(x, z), z);
            if (e.Fresh)
            {
                if (_opened)
                {
                    e.SpawnTime = _time;
                    Puffs?.Add(pos, PuffSize(e));
                }
                e.LastPos = pos;
                e.Speed = 0;
            }
            if (e.Offscreen) e.LastPos = pos;
            e.Fresh = e.Offscreen = false;
            var step = new Vector2(pos.X - e.LastPos.X, pos.Z - e.LastPos.Z).Length() / dt;
            e.Speed = Mathf.Lerp(e.Speed, step, 1f - Mathf.Exp(-10f * dt));
            e.LastPos = pos;
            e.Root.Position = pos;
            e.Root.Rotation = new Vector3(0, e.Yaw, 0);
            Animate(e, u.Id);
        }
        _opened = true;
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.Units.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            var e = _entries[id];
            _entries.Remove(id);
            if (e.Root.Visible) _dying.Add(new Dying { Root = e.Root, Start = _time, Yaw = e.Yaw });
            else e.Root.QueueFree();
        }
        AnimateDying();
        AnimateLeaving();
    }

    private static float PuffSize(Entry e) => e.DefId is "cavalry" or "cannoneer" ? 1.6f : 1.1f;

    private void Leave(Entry e)
    {
        var root = new Node3D { Position = e.Root.Position, Rotation = e.Root.Rotation };
        var body = new Node3D();
        body.AddChild(e.Body.GetChild(0).Duplicate());
        root.AddChild(body);
        AddChild(root);
        _leaving.Add(new Dying { Root = root, Start = _time, Yaw = e.Yaw });
        Puffs?.Add(e.Root.Position, PuffSize(e));
    }

    private void AnimateLeaving()
    {
        for (var i = _leaving.Count - 1; i >= 0; i--)
        {
            var root = _leaving[i].Root;
            var left = 1f - (float)((_time - _leaving[i].Start) / LeaveSeconds);
            if (left <= 0f)
            {
                root.QueueFree();
                _leaving.RemoveAt(i);
                continue;
            }
            var (scale, lift) = Doorstep.Pose(left, Doorstep.WalkerHop);
            var body = root.GetChild<Node3D>(0);
            body.Scale = scale;
            body.Position = Vector3.Up * lift;
        }
    }

    /// <summary>Walk bob and sway, attack lunge or recoil, hit shake and spawn pop on the body node.</summary>
    private void Animate(Entry e, int id)
    {
        var offset = Vector3.Zero;
        var roll = 0f;
        var horse = e.DefId == "cavalry";
        if (e.Speed > 0.25f)
        {
            var phase = (float)(_time * (horse ? 14.0 : 10.0) + id * 1.7);
            offset.Y += Mathf.Abs(Mathf.Sin(phase)) * (horse ? 0.05f : 0.035f);
            roll = Mathf.Sin(phase) * (horse ? 0.03f : 0.07f);
        }
        var attack = (float)((_time - e.AttackTime) / AttackSeconds);
        if (attack is >= 0 and < 1)
        {
            offset.X += e.DefId switch
            {
                "infantry" or "cavalry" => Mathf.Sin(attack * Mathf.Pi) * 0.14f,
                "cannoneer" => -(1 - attack) * (1 - attack) * 0.12f,
                _ => -(1 - attack) * (1 - attack) * 0.05f,
            };
        }
        var hit = (float)((_time - e.HitTime) / HitSeconds);
        if (hit is >= 0 and < 1) offset.Z += Mathf.Sin(hit * Mathf.Pi * 4) * 0.025f * (1 - hit);
        var spawn = Mathf.Clamp((float)((_time - e.SpawnTime) / SpawnSeconds), 0f, 1f);
        var (scale, lift) = Doorstep.Pose(spawn, Doorstep.WalkerHop);
        e.Body.Position = offset + Vector3.Up * lift;
        e.Body.Rotation = new Vector3(roll, 0, 0);
        e.Body.Scale = scale;
    }

    /// <summary>Killed units tip over, sink into the ground and shrink, then their node is freed.</summary>
    private void AnimateDying()
    {
        for (var i = _dying.Count - 1; i >= 0; i--)
        {
            var d = _dying[i];
            var p = (float)((_time - d.Start) / DeathSeconds);
            if (p >= 1)
            {
                d.Root.QueueFree();
                _dying.RemoveAt(i);
                continue;
            }
            var fall = Mathf.Min(1f, p * 2.5f);
            var sink = Mathf.Max(0f, p - 0.5f) * 2f;
            d.Root.Rotation = new Vector3(fall * fall * Mathf.Pi * 0.5f, d.Yaw, 0);
            if (d.Root.GetChild(0) is Node3D body)
            {
                body.Position = new Vector3(0, -sink * 0.25f, 0);
                var s = 1f - sink * 0.6f;
                body.Scale = new Vector3(s, s, s);
            }
        }
    }

    private Entry Create(UnitState u)
    {
        var root = new Node3D { Name = $"Unit_{u.Id}" };
        var body = new Node3D { Name = "Body" };
        var color = Sim.State.Players.TryGetValue(u.OwnerId, out var owner) ? owner.Color
            : SimConstants.IsNative(u.OwnerId) ? NativeView.ColorHex(Sim) : "#d0d0d0";
        body.AddChild(new MeshInstance3D { Mesh = Figure(u.DefId, color), Rotation = new Vector3(0, Mathf.Pi / 2f, 0) }); // the model faces +Z
        root.AddChild(body);
        AddChild(root);
        var head = u.DefId switch
        {
            "cavalry" => 0.86f,
            "musketeer" => 0.66f,
            "cannoneer" => 0.64f,
            _ => 0.68f,
        };
        return new Entry { Root = root, Body = body, DefId = u.DefId, Head = head };
    }

    /// <summary>Figure in the owner colour, cached per type and colour.</summary>
    private ArrayMesh Figure(string defId, string hex)
    {
        var key = defId + hex;
        if (!_meshes.TryGetValue(key, out var mesh)) _meshes[key] = mesh = FigureKit.Unit(defId, Palette.FromHex(hex));
        return mesh;
    }

    /// <summary>Visible unit whose body projects closest to <paramref name="screen"/> (within <paramref name="pixels"/>)
    /// among those passing <paramref name="filter"/>, or 0. Projects the 3D body position including terrain height.</summary>
    public int PickScreen(Camera3D cam, Vector2 screen, Func<UnitState, bool>? filter = null, float pixels = 16f)
    {
        var best = 0;
        var bestD = pixels * pixels;
        foreach (var (id, e) in _entries)
        {
            if (!e.Root.Visible || !Sim.State.Units.TryGetValue(id, out var u) || (filter is not null && !filter(u))) continue;
            var body = e.Root.Position + Vector3.Up * (BodyHeight * 0.5f);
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
            if (!e.Root.Visible || !Sim.State.Units.TryGetValue(id, out var u) || !filter(u)) continue;
            var body = e.Root.Position + Vector3.Up * (BodyHeight * 0.5f);
            if (cam.IsPositionBehind(body) || !rect.HasPoint(cam.UnprojectPosition(body))) continue;
            hits.Add(id);
        }
        hits.Sort();
        return hits;
    }
}
