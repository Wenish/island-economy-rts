using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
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
        public bool UnderConstruction;
        public int TotalTicks;
    }

    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private int _version = -1;
    private double _resyncTimer;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        Sync();
    }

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
        if (_driver.GridVersion != _version || _resyncTimer <= 0) Sync();
        foreach (var (id, e) in _entries)
        {
            if (!e.UnderConstruction) continue;
            if (!_sim.State.Buildings.TryGetValue(id, out var b)) continue;
            var progress = e.TotalTicks <= 0 ? 1f : 1f - (float)b.ConstructionTicksRemaining / e.TotalTicks;
            var s = 0.2f + 0.8f * Mathf.Clamp(progress, 0f, 1f);
            var t = e.Node.Transform;
            e.Node.Transform = new Transform3D(t.Basis.Orthonormalized().Scaled(new Vector3(1, s, 1)), t.Origin);
        }
    }

    private void Sync()
    {
        _version = _driver.GridVersion;
        _resyncTimer = 0.5;
        foreach (var b in _sim.State.Buildings.Values)
        {
            var underConstruction = b.Construction == ConstructionState.UnderConstruction;
            if (_entries.TryGetValue(b.Id, out var e))
            {
                if (e.DefId == b.DefId)
                {
                    if (e.UnderConstruction != underConstruction) Apply(e, b);
                    continue;
                }
                e.Node.QueueFree();
                _entries.Remove(b.Id);
            }
            var def = _sim.Content.FindBuilding(b.DefId);
            if (def is null) continue;
            var node = new MeshInstance3D
            {
                Name = $"Building_{b.Id}",
                Mesh = BuildingMeshFactory.Get(def.VisualId, def.Footprint.Width, def.Footprint.Height),
            };
            AddChild(node);
            e = new Entry { Node = node, DefId = b.DefId, TotalTicks = SimTime.SecondsToTicks(def.BuildTimeSeconds) };
            _entries[b.Id] = e;
            if (_sim.State.Players.TryGetValue(b.OwnerId, out var owner) && BuildingMeshFactory.HasAccent((ArrayMesh)node.Mesh))
                node.SetSurfaceOverrideMaterial(BuildingMeshFactory.AccentSurface, Materials.ForPlayerColor(owner.Color));
            Apply(e, b);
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

    private void Apply(Entry e, BuildingState b)
    {
        var def = _sim.Content.GetBuilding(b.DefId);
        e.UnderConstruction = b.Construction == ConstructionState.UnderConstruction;
        e.Node.Transform = FootprintTransform(_heights, b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        e.Node.MaterialOverride = e.UnderConstruction ? Materials.Scaffold : null;
    }
}
