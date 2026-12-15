using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ships (few entities → one node each). Positions are interpolated between the previous and the
/// current tick using <see cref="SimDriver.InterpolationAlpha"/>; bobbing is presentation only.</summary>
public sealed partial class ShipRenderer : Node3D
{
    private sealed class Entry
    {
        public required Node3D Root;
        public double PrevX, PrevY, PrevRot;
    }

    private SimDriver _driver = null!;
    private Selection _selection = null!;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private MeshInstance3D _ring = null!;
    private double _time;

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, Selection selection)
    {
        _driver = driver;
        _selection = selection;
        _driver.BeforeTick += CapturePrevious;
        _ring = new MeshInstance3D
        {
            Name = "SelectionRing",
            Mesh = new TorusMesh { InnerRadius = 0.95f, OuterRadius = 1.08f, Rings = 32, RingSegments = 4 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.88f, 0.35f, 0.9f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            },
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_ring);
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

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        _time += delta;
        var alpha = _driver.InterpolationAlpha;
        foreach (var ship in Sim.State.Ships.Values)
        {
            if (!_entries.TryGetValue(ship.Id, out var e))
            {
                e = Create(ship.Id, ship.OwnerId);
                e.PrevX = ship.X;
                e.PrevY = ship.Y;
                e.PrevRot = ship.Rotation;
                _entries[ship.Id] = e;
            }
            var x = Mathf.Lerp(e.PrevX, ship.X, alpha);
            var z = Mathf.Lerp(e.PrevY, ship.Y, alpha);
            var rot = Mathf.LerpAngle(e.PrevRot, ship.Rotation, alpha);
            var bob = (float)Math.Sin(_time * 1.7 + ship.Id) * 0.03f;
            var roll = (float)Math.Sin(_time * 1.3 + ship.Id * 2) * 0.04f;
            e.Root.Position = new Vector3((float)x, TerrainHeights.WaterLevel + bob + 0.02f, (float)z);
            // Sim rotation: 0 = +X, counter-clockwise towards +Y (= world +Z) → negative Godot yaw.
            e.Root.Rotation = new Vector3(roll, -(float)rot, 0);
        }
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.Ships.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            _entries[id].Root.QueueFree();
            _entries.Remove(id);
        }

        if (_selection.ShipId != 0 && _entries.TryGetValue(_selection.ShipId, out var sel))
        {
            _ring.Visible = true;
            _ring.Position = new Vector3(sel.Root.Position.X, 0.03f, sel.Root.Position.Z);
        }
        else _ring.Visible = false;
    }

    private Entry Create(int id, int ownerId)
    {
        var root = new Node3D { Name = $"Ship_{id}" };
        var mesh = new MeshInstance3D { Mesh = ScatterMeshes.Ship, Scale = new Vector3(1.3f, 1.3f, 1.3f) };
        if (Sim.State.Players.TryGetValue(ownerId, out var owner))
            mesh.SetSurfaceOverrideMaterial(1, Materials.ForPlayerColor(owner.Color));
        root.AddChild(mesh);
        AddChild(root);
        return new Entry { Root = root };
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
