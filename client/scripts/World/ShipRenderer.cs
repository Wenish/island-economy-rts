using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ships (few entities → one node each). Positions are interpolated between the previous and the
/// current tick using <see cref="SimDriver.InterpolationAlpha"/>; bobbing is presentation only. Selection rings:
/// <see cref="SelectionRenderer"/>.</summary>
public sealed partial class ShipRenderer : Node3D
{
    private sealed class Entry
    {
        public required Node3D Root;
        public MeshInstance3D? WhiteFlag;
        public MeshInstance3D Wake = null!;
        public float Speed;
        public float LastX, LastZ, Length;
        public double PrevX, PrevY, PrevRot;
    }

    private SimDriver _driver = null!;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private double _time;

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, Selection selection)
    {
        _driver = driver;
        _ = selection; // rings are drawn by SelectionRenderer
        _driver.BeforeTick += CapturePrevious;
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.BeforeTick -= CapturePrevious;
    }

    private void CapturePrevious()
    {
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (!_entries.TryGetValue(ship.Id, out var e)) continue;
            e.PrevX = ship.X;
            e.PrevY = ship.Y;
            e.PrevRot = ship.Rotation;
        }
    }

    /// <summary>Interpolated world position of a ship (for camera focus / picking).</summary>
    public Vector3? GetShipPosition(int shipId) => _entries.TryGetValue(shipId, out var e) ? e.Root.Position : null;

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Ships", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        _time += delta;
        var alpha = _driver.InterpolationAlpha;
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (!_entries.TryGetValue(ship.Id, out var e))
            {
                e = Create(ship.Id, ship.OwnerId, ship.DefId);
                e.PrevX = ship.X;
                e.PrevY = ship.Y;
                e.PrevRot = ship.Rotation;
                _entries[ship.Id] = e;
            }
            var x = Mathf.Lerp(e.PrevX, ship.X, alpha);
            var z = Mathf.Lerp(e.PrevY, ship.Y, alpha);
            var rot = Mathf.LerpAngle(e.PrevRot, ship.Rotation, alpha);
            if (_driver.Prediction is { } prediction && prediction.TryGetPose(ship.Id, out var pose))
                (x, z, rot) = (pose.X, pose.Y, pose.Rotation);
            var bob = (float)Math.Sin(_time * 1.7 + ship.Id) * 0.03f;
            var roll = (float)Math.Sin(_time * 1.3 + ship.Id * 2) * 0.04f;
            e.Root.Position = new Vector3((float)x, TerrainHeights.WaterLevel + bob + 0.02f, (float)z);
            // Sim rotation: 0 = +X, counter-clockwise towards +Y (= world +Z) → negative Godot yaw.
            e.Root.Rotation = new Vector3(roll, -(float)rot, 0);
            // Wake: fades in and out with the speed over ground.
            var moved = delta > 0 ? new Vector2((float)x - e.LastX, (float)z - e.LastZ).Length() / (float)delta : 0f;
            (e.LastX, e.LastZ) = ((float)x, (float)z);
            e.Speed = Mathf.Lerp(e.Speed, Mathf.Clamp(moved * 1.2f, 0f, 1f), 1f - Mathf.Exp(-(float)delta * 2.5f));
            e.Wake.Visible = e.Speed > 0.03f;
            if (e.Wake.Visible)
            {
                e.Wake.SetInstanceShaderParameter("strength", e.Speed);
                e.Wake.GlobalTransform = new Transform3D(new Basis(Vector3.Up, -(float)rot).Scaled(new Vector3(e.Length, 1f, e.Length)), new Vector3((float)x, TerrainHeights.WaterLevel + 0.012f, (float)z));
            }
            if (e.WhiteFlag is { } flag) flag.Visible = ship.IsSurrendered(Sim.State.Tick);
        }
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.Ships.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            _entries[id].Root.QueueFree();
            _entries.Remove(id);
        }
    }

    private Entry Create(int id, int ownerId, string defId)
    {
        var root = new Node3D { Name = $"Ship_{id}" };
        var model = ShipModels.Get(Sim.Content.FindShip(defId)?.VisualId ?? "");
        var mesh = new MeshInstance3D { Mesh = model.Mesh };
        if (Sim.State.Players.TryGetValue(ownerId, out var owner))
            mesh.SetSurfaceOverrideMaterial(1, Materials.ForPlayerColor(owner.Color));
        else if (ownerId == 0)
            mesh.SetSurfaceOverrideMaterial(1, Materials.ForPlayerColor("#e6c36a"));
        else
        {
            // DD-069: crew-coloured sails plus a black skull flag on the main mast.
            mesh.SetSurfaceOverrideMaterial(1, Materials.ForPlayerColor(PirateRules.CrewDefinition(Sim, ownerId)?.Color ?? "#202020"));
            mesh.AddChild(new MeshInstance3D { Name = "SkullFlag", Mesh = SkullFlag, Position = model.MastTop, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        var whiteFlag = new MeshInstance3D { Name = "WhiteFlag", Mesh = WhiteFlag, Position = model.MastTop, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        mesh.AddChild(whiteFlag);
        root.AddChild(mesh);
        var wake = new MeshInstance3D { Name = "Wake", Mesh = WakeMesh, MaterialOverride = Materials.Wake, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        root.AddChild(wake);
        AddChild(root);
        return new Entry { Root = root, WhiteFlag = whiteFlag, Wake = wake, Length = model.Length };
    }

    private static readonly ArrayMesh SkullFlag = BuildFlag(ArtStyle.Tarred.On(Surface.Cloth), true);
    private static readonly ArrayMesh WhiteFlag = BuildFlag(ArtStyle.PlasterWhite.On(Surface.Cloth), false);
    /// <summary>Flat strip behind and beside a ship of length 1 (bow = +X); the wake shader draws the foam.</summary>
    private static readonly PlaneMesh WakeMesh = new() { Size = new Vector2(2.6f, 1.1f), CenterOffset = new Vector3(-0.8f, 0, 0) };

    /// <summary>Extra flag on a short staff above the main mast (origin = mast top); it flies aft. The skull shows on
    /// both sides.</summary>
    private static ArrayMesh BuildFlag(Paint cloth, bool skull)
    {
        var k = new MeshKit();
        k.Cylinder(new Vector3(0, -0.05f, 0), 0.018f, 0.50f, ArtStyle.WoodDark, 5);
        k.Box(new Vector3(-0.25f, 0.14f, 0), new Vector3(0.46f, 0.30f, 0.02f), cloth);
        if (skull)
            foreach (var z in new[] { -0.014f, 0.014f })
            {
                k.Lump(new Vector3(-0.25f, 0.33f, z), new Vector3(0.060f, 0.055f, 0.012f), ArtStyle.Bone, 0, 0f);
                k.Box(new Vector3(-0.25f, 0.255f, z), new Vector3(0.070f, 0.035f, 0.012f), ArtStyle.Bone);
                k.Box(new Vector3(-0.25f, 0.205f, z), new Vector3(0.24f, 0.026f, 0.012f), ArtStyle.Bone);
            }
        return k.ToMesh(Materials.Painted);
    }

    /// <summary>Own ship closest to a ground point within <paramref name="radius"/> tiles, or 0.</summary>
    public int PickShip(Vector3 ground, int ownerId, float radius = 1.6f)
    {
        var best = 0;
        var bestD = radius * radius;
        foreach (var (id, e) in _entries)
        {
            if (!Sim.State.Ships.TryGetValue(id, out var s) || (ownerId != 0 && s.OwnerId != ownerId)) continue;
            var d = new Vector2(e.Root.Position.X - ground.X, e.Root.Position.Z - ground.Z).LengthSquared();
            if (d < bestD)
            {
                bestD = d;
                best = id;
            }
        }
        return best;
    }
}
