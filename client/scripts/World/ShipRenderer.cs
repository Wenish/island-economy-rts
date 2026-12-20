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
        var visualId = Sim.Content.FindShip(defId)?.VisualId;
        var size = visualId switch
        {
            "ship_large_warship" => 1.95f,
            "ship_large_trading" => 1.7f,
            "ship_small_warship" => 1.45f,
            _ => 1.3f,
        };
        var mesh = new MeshInstance3D { Mesh = ScatterMeshes.Ship, Scale = new Vector3(size, size, size) };
        if (Sim.State.Players.TryGetValue(ownerId, out var owner))
            mesh.SetSurfaceOverrideMaterial(1, Materials.ForPlayerColor(owner.Color));
        else if (ownerId == 0)
            mesh.SetSurfaceOverrideMaterial(1, Materials.ForPlayerColor("#e6c36a"));
        else
            mesh.SetSurfaceOverrideMaterial(1, Materials.ForPlayerColor(PirateRules.CrewDefinition(Sim, ownerId)?.Color ?? "#202020"));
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
