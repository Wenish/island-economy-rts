using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-071 land units: one low-poly figure per unit in the owner colour (pike man with shield, rider on a
/// horse, musketeer with hat and musket, gunner with a small cannon). Positions are interpolated between ticks, the
/// heading turns smoothly and the height follows the terrain bilinearly (DD-074). Walking bobs, attacks lunge (melee)
/// or recoil (ranged), hits shake; units pop in when they appear and fall over when they die. Units aboard a ship
/// or inside a healing building are hidden. Provides positions, head points (health bars) and screen picking for
/// selection and orders. Presentation only: all timing comes from sim events and real time.</summary>
public sealed partial class UnitRenderer : Node3D
{
    /// <summary>Height of a figure above its feet (selection picks the middle of the body).</summary>
    public const float BodyHeight = 0.42f;
    private const float TurnSmoothing = 14f;
    private const float SpawnSeconds = 0.35f;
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
        public bool Fresh = true;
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
    private double _time;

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
                if (_entries.TryGetValue(e.EntityId, out var attacker)) attacker.AttackTime = _time;
                if (_entries.TryGetValue((int)e.Value, out var target)) target.HitTime = _time;
                break;
            case SimEventType.ShipAttacked:
                if (_entries.TryGetValue(e.EntityId, out var shooter)) shooter.AttackTime = _time;
                break;
            case SimEventType.BuildingAttacked:
                if (_entries.TryGetValue((int)e.Value, out var sapper)) sapper.AttackTime = _time;
                break;
        }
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
            ? e.Root.Position + forward * 0.42f + new Vector3(0, 0.1f, 0)
            : e.Root.Position + forward * 0.2f + new Vector3(0, e.Head * 0.6f, 0);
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
                e.Root.Visible = false;
                e.Fresh = true;
                continue;
            }
            e.Root.Visible = true;
            var x = (float)Mathf.Lerp(e.PrevX, u.X, alpha);
            var z = (float)Mathf.Lerp(e.PrevY, u.Y, alpha);
            if (e.Fresh) (x, z) = ((float)u.X, (float)u.Y);
            // Sim rotation: degrees, 0 = +X, 90 = +Z; Godot yaw turns the other way round.
            var yaw = -Mathf.DegToRad((float)u.Rotation);
            e.Yaw = e.Fresh ? yaw : Mathf.LerpAngle(e.Yaw, yaw, turn);
            var pos = new Vector3(x, _heights.HeightAt(x, z), z);
            if (e.Fresh)
            {
                e.SpawnTime = _time;
                e.LastPos = pos;
                e.Speed = 0;
            }
            e.Fresh = false;
            var step = new Vector2(pos.X - e.LastPos.X, pos.Z - e.LastPos.Z).Length() / dt;
            e.Speed = Mathf.Lerp(e.Speed, step, 1f - Mathf.Exp(-10f * dt));
            e.LastPos = pos;
            e.Root.Position = pos;
            e.Root.Rotation = new Vector3(0, e.Yaw, 0);
            Animate(e, u.Id);
        }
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
        var scale = spawn >= 1 ? 1f : Mathf.Lerp(0.2f, 1f, spawn * spawn * (3 - 2 * spawn));
        e.Body.Position = offset;
        e.Body.Rotation = new Vector3(roll, 0, 0);
        e.Body.Scale = new Vector3(scale, scale, scale);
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
        body.AddChild(new MeshInstance3D { Mesh = Figure(u.DefId, color) });
        root.AddChild(body);
        AddChild(root);
        var head = u.DefId switch
        {
            "cavalry" => 0.68f,
            "musketeer" => 0.5f,
            "cannoneer" => 0.44f,
            _ => 0.48f,
        };
        return new Entry { Root = root, Body = body, DefId = u.DefId, Head = head };
    }

    private static readonly Color Skin = new(0.93f, 0.78f, 0.62f);
    private static readonly Color Steel = new(0.62f, 0.64f, 0.68f);
    private static readonly Color Iron = new(0.2f, 0.2f, 0.22f);
    private static readonly Color Horse = new(0.45f, 0.3f, 0.18f);
    private static readonly Color Trousers = new(0.28f, 0.24f, 0.2f);

    /// <summary>Figure facing +X, feet at y = 0, in the owner colour; cached per type and colour.</summary>
    private ArrayMesh Figure(string defId, string hex)
    {
        var key = defId + hex;
        if (_meshes.TryGetValue(key, out var mesh)) return mesh;
        var color = Palette.FromHex(hex);
        var k = new MeshKit();
        switch (defId)
        {
            case "cavalry":
                Cavalry(k, color);
                break;
            case "musketeer":
                Soldier(k, color, 0f, 0f);
                k.Box(new Vector3(0, 0.37f, 0), new Vector3(0.2f, 0.025f, 0.2f), Palette.TimberDark); // brim
                k.Box(new Vector3(0, 0.39f, 0), new Vector3(0.1f, 0.06f, 0.1f), Palette.TimberDark);
                k.Box(new Vector3(0.1f, 0.2f, 0.07f), new Vector3(0.36f, 0.03f, 0.03f), Palette.TimberDark); // musket
                k.Box(new Vector3(0.26f, 0.205f, 0.07f), new Vector3(0.1f, 0.02f, 0.02f), Iron);
                break;
            case "cannoneer":
                Soldier(k, color, -0.12f, 0f);
                k.Box(new Vector3(-0.12f, 0.37f, 0), new Vector3(0.12f, 0.05f, 0.12f), color.Darkened(0.35f)); // cap
                k.Box(new Vector3(0.2f, 0.05f, 0), new Vector3(0.22f, 0.07f, 0.12f), Palette.TimberDark); // carriage
                k.LogX(new Vector3(0.24f, 0.13f, 0), 0.04f, 0.32f, Iron, 8);
                foreach (var z in new[] { -0.08f, 0.08f })
                    k.Box(new Vector3(0.16f, 0f, z), new Vector3(0.12f, 0.12f, 0.025f), Palette.TimberDark.Darkened(0.2f)); // wheels
                break;
            case "native_warrior":
                // DD-083: bare-chested defender with a loincloth in the tribe colour, feather headband and a spear.
                foreach (var z in new[] { -0.035f, 0.035f })
                    k.Box(new Vector3(0, 0, z), new Vector3(0.06f, 0.14f, 0.05f), Skin.Darkened(0.25f));
                k.Box(new Vector3(0, 0.12f, 0), new Vector3(0.13f, 0.06f, 0.16f), color);
                k.Box(new Vector3(0, 0.17f, 0), new Vector3(0.11f, 0.14f, 0.14f), Skin.Darkened(0.2f));
                foreach (var z in new[] { -0.09f, 0.09f })
                    k.Box(new Vector3(0, 0.19f, z), new Vector3(0.045f, 0.12f, 0.04f), Skin.Darkened(0.25f));
                k.Box(new Vector3(0, 0.31f, 0), new Vector3(0.09f, 0.08f, 0.09f), Skin.Darkened(0.2f));
                k.Box(new Vector3(0, 0.36f, 0), new Vector3(0.1f, 0.02f, 0.1f), color.Darkened(0.2f)); // headband
                k.Box(new Vector3(-0.05f, 0.37f, 0), new Vector3(0.02f, 0.1f, 0.03f), Palette.Plaster); // feather
                k.Box(new Vector3(0.05f, 0.02f, 0.1f), new Vector3(0.02f, 0.52f, 0.02f), Palette.Timber); // spear
                k.Pyramid(new Vector3(0.05f, 0.54f, 0.1f), 0.035f, 0.035f, 0.07f, Palette.StoneDark);
                break;
            default:
                Soldier(k, color, 0f, 0f);
                k.Box(new Vector3(0, 0.37f, 0), new Vector3(0.11f, 0.05f, 0.11f), Steel); // helmet
                k.Box(new Vector3(0.04f, 0.02f, 0.1f), new Vector3(0.025f, 0.5f, 0.025f), Palette.TimberDark); // pike
                k.Pyramid(new Vector3(0.04f, 0.52f, 0.1f), 0.04f, 0.04f, 0.08f, Steel);
                k.Box(new Vector3(0.06f, 0.12f, -0.1f), new Vector3(0.1f, 0.14f, 0.03f), color.Darkened(0.3f), color.Lightened(0.2f)); // shield
                break;
        }
        mesh = k.ToMesh(Materials.VertexLit);
        _meshes[key] = mesh;
        return mesh;
    }

    /// <summary>Standing soldier: legs, coat in the owner colour, belt, arms and head.</summary>
    private static void Soldier(MeshKit k, Color color, float x, float baseY)
    {
        foreach (var z in new[] { -0.035f, 0.035f })
            k.Box(new Vector3(x, baseY, z), new Vector3(0.06f, 0.14f, 0.05f), Trousers);
        k.Box(new Vector3(x, baseY + 0.14f, 0), new Vector3(0.12f, 0.16f, 0.15f), color.Darkened(0.1f), color);
        k.Box(new Vector3(x, baseY + 0.15f, 0), new Vector3(0.125f, 0.025f, 0.155f), Palette.TimberDark);
        foreach (var z in new[] { -0.09f, 0.09f })
            k.Box(new Vector3(x, baseY + 0.17f, z), new Vector3(0.05f, 0.12f, 0.04f), color.Darkened(0.2f));
        k.Box(new Vector3(x, baseY + 0.3f, 0), new Vector3(0.09f, 0.08f, 0.09f), Skin);
    }

    private static void Cavalry(MeshKit k, Color color)
    {
        foreach (var (lx, lz) in new[] { (-0.14f, -0.05f), (-0.14f, 0.05f), (0.13f, -0.05f), (0.13f, 0.05f) })
            k.Box(new Vector3(lx, 0, lz), new Vector3(0.05f, 0.16f, 0.05f), Horse.Darkened(0.25f));
        k.Box(new Vector3(0, 0.15f, 0), new Vector3(0.4f, 0.14f, 0.15f), Horse);
        k.Box(new Vector3(0.2f, 0.22f, 0), new Vector3(0.08f, 0.14f, 0.08f), Horse); // neck
        k.Box(new Vector3(0.27f, 0.3f, 0), new Vector3(0.13f, 0.07f, 0.07f), Horse.Darkened(0.1f)); // head
        k.Box(new Vector3(-0.22f, 0.18f, 0), new Vector3(0.05f, 0.1f, 0.03f), Palette.TimberDark); // tail
        k.Box(new Vector3(-0.02f, 0.29f, 0), new Vector3(0.16f, 0.02f, 0.17f), color.Darkened(0.2f)); // saddle cloth
        k.Box(new Vector3(-0.02f, 0.3f, 0), new Vector3(0.11f, 0.15f, 0.13f), color.Darkened(0.1f), color); // rider
        k.Box(new Vector3(-0.02f, 0.45f, 0), new Vector3(0.08f, 0.08f, 0.08f), Skin);
        k.Box(new Vector3(-0.02f, 0.53f, 0), new Vector3(0.1f, 0.04f, 0.1f), Steel);
        k.Box(new Vector3(0.12f, 0.38f, 0.08f), new Vector3(0.5f, 0.02f, 0.02f), Palette.TimberDark); // lance
        k.Pyramid(new Vector3(0.37f, 0.38f, 0.08f), 0.03f, 0.03f, 0.03f, Steel);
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
