using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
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
        public bool UnderConstruction;
        public int TotalTicks;
        public Miner? Worker;
    }

    // Shared limb meshes. All poses come from the authoritative production clock,
    // so pausing, saving and changing speed also affect the walk and extraction.
    internal sealed class Miner
    {
        private static readonly ArrayMesh Body = BuildBody();
        private static readonly ArrayMesh Boot = Limb(false);
        private static readonly ArrayMesh Sleeve = Limb(true);
        private static readonly ArrayMesh Portal = BuildPortal();
        private readonly MeshInstance3D _portal = new() { Name = "Portal", Mesh = Portal, Visible = false };
        internal bool HasLoad => _load.Visible;
        internal Vector3 Position => _root.GlobalPosition;
        private static readonly ArrayMesh Pack = BuildPack();
        private readonly Node3D _root = new() { Name = "Miner", Visible = false };
        private readonly MeshInstance3D _left, _right, _arm, _other, _load;

        public Miner(Node3D parent)
        {
            parent.AddChild(_root);
            parent.AddChild(_portal);
            Part(Body, Vector3.Zero);
            _left = Part(Boot, new Vector3(-.054f, .22f, 0));
            _right = Part(Boot, new Vector3(.054f, .22f, 0));
            _arm = Part(Sleeve, new Vector3(.139f, .42f, 0));
            _other = Part(Sleeve, new Vector3(-.139f, .42f, 0));
            _load = Part(Pack, new Vector3(0, .26f, -.13f));
        }

        private MeshInstance3D Part(Mesh mesh, Vector3 offset)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = offset };
            _root.AddChild(part);
            return part;
        }

        private static ArrayMesh BuildBody()
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, .2f, 0), new Vector3(.21f, .24f, .15f), Palette.RoofBlue);
            k.Box(new Vector3(0, .44f, 0), new Vector3(.16f, .16f, .16f), new Color(.88f, .65f, .46f));
            k.Cylinder(new Vector3(0, .58f, 0), .14f, .04f, Colors.Goldenrod, 8);
            k.Cylinder(new Vector3(0, .62f, 0), .11f, .08f, Colors.Gold, 8, .08f);
            return k.ToMesh(Materials.VertexLit);
        }

        private static ArrayMesh Limb(bool arm)
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, -.21f, 0), new Vector3(.075f, .22f, .08f), arm ? Palette.Canvas : Palette.TimberDark);
            return k.ToMesh(Materials.VertexLit);
        }

        private static ArrayMesh BuildPortal()
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, -.05f, .16f), new Vector3(.97f, 1.05f, .42f), Palette.StoneDark);
            k.Box(new Vector3(0, 0, -.075f), new Vector3(.67f, .84f, .08f), new Color(.035f, .027f, .022f));
            foreach (var side in new[] { -.39f, .39f })
                k.Box(new Vector3(side, 0, -.1f), new Vector3(.12f, .88f, .18f), Palette.Timber);
            k.Box(new Vector3(0, .83f, -.1f), new Vector3(.96f, .13f, .21f), Palette.Timber);
            k.Box(new Vector3(0, .91f, -.22f), new Vector3(.2f, .13f, .08f), Colors.Orange);
            return k.ToMesh(Materials.VertexLit);
        }

        private static ArrayMesh BuildPack()
        {
            var k = new MeshKit();
            k.Box(Vector3.Zero, new Vector3(.22f, .15f, .15f), Palette.Timber);
            k.Cylinder(new Vector3(0, .15f, 0), .09f, .07f, Palette.Stone, 6, .05f);
            return k.ToMesh(Materials.VertexLit);
        }

        public void Update(GameSimulation sim, int player, BuildingState b, MeshInstance3D site)
        {
            var surveyed = sim.Map.GetIsland(b.Origin) is { } island && ExplorationRules.IsExplored(sim, player, island.Id);
            var def = sim.Content.GetBuilding(b.DefId);
            var worker = surveyed ? MiningRules.GetWorker(sim, b) : null;
            var face = worker?.Target ?? (surveyed ? MiningRules.FindTarget(sim, b.OwnerId, def, b.Origin, b.Rotation) : null);
            Pose(site, face, worker, b.ProductionTicks, def.Mining!.RequiresIron);
        }

        internal void Pose(MeshInstance3D site, TilePos? face, MiningWorker? pose, int ticks, bool iron)
        {
            _root.Visible = false;
            _portal.Visible = iron && face.HasValue;
            if (face is not { } target) return;
            var dx = target.X + .5f - site.Position.X;
            var dz = target.Y + .5f - site.Position.Z;
            var angle = Math.Abs(dx) > Math.Abs(dz) ? Math.Sign(dx) * Mathf.Pi / 2f : dz > 0 ? 0 : Mathf.Pi;
            site.Rotation = Vector3.Up * angle;
            if (iron)
            {
                var local = site.Basis.Inverse() * new Vector3(dx, 0, dz);
                _portal.Position = new Vector3(local.X, .04f, local.Z - .42f);
            }
            if (pose is not { } worker) return;
            var swing = Mathf.Sin(ticks * .33f);
            var stride = worker.Extracting ? 0f : .58f * swing;
            _root.Visible = true;
            _root.GlobalPosition = new Vector3((float)worker.X, site.Position.Y + .04f + Math.Abs(stride) * .055f, (float)worker.Y);
            _root.GlobalRotation = Vector3.Up * (Mathf.Atan2(dx, dz) + (worker.Returning ? Mathf.Pi : 0));
            _left.Rotation = Vector3.Right * stride;
            _right.Rotation = -_left.Rotation;
            _arm.Rotation = Vector3.Right * (worker.Extracting ? -1.68f + .7f * swing : stride);
            _other.Rotation = worker.Extracting ? _arm.Rotation : -_arm.Rotation;
            _load.Visible = worker.Returning;
        }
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
            if (!e.UnderConstruction && e.Worker == null) continue;
            if (!_sim.State.Buildings.TryGetValue(id, out var b)) continue;
            if (!e.UnderConstruction)
            {
                e.Worker!.Update(_sim, _driver.LocalPlayerId, b, e.Node);
                continue;
            }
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
            if (def.Mining != null) e.Worker = new Miner(node);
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
