using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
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
        private static readonly ArrayMesh Body = BuildBody(Palette.RoofBlue);
        private static readonly ArrayMesh SecondBody = BuildBody(Palette.RoofTile);
        // DD-011 harvest workers: green-coated forester, straw-coated farmer.
        internal static readonly ArrayMesh ForesterBody = BuildBody(new Color(.24f, .42f, .2f));
        internal static readonly ArrayMesh FarmerBody = BuildBody(new Color(.78f, .66f, .34f));
        private readonly ArrayMesh _coat;
        private readonly MeshInstance3D _body;
        private static readonly ArrayMesh Boot = Limb(false);
        private static readonly ArrayMesh Sleeve = Limb(true);
        internal bool HasLoad => _load.Visible;
        internal bool Visible => _root.Visible;
        internal Vector3 Position => _root.GlobalPosition;
        private static readonly ArrayMesh Pack = BuildPack();
        private readonly Node3D _root = new() { Name = "Miner", Visible = false };
        private readonly MeshInstance3D _left, _right, _arm, _other, _load;
        private Vector2 _carrierLast = new(float.NaN, float.NaN), _carrierHeading = Vector2.Down;

        public Miner(Node3D parent, ArrayMesh? coat = null)
        {
            _coat = coat ?? Body;
            parent.AddChild(_root);
            _body = Part(Body, Vector3.Zero);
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

        private static ArrayMesh BuildBody(Color coat)
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, .2f, 0), new Vector3(.21f, .24f, .15f), coat);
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

        private static ArrayMesh BuildPack()
        {
            var k = new MeshKit();
            k.Box(Vector3.Zero, new Vector3(.22f, .15f, .15f), Palette.Timber);
            k.Cylinder(new Vector3(0, .15f, 0), .09f, .07f, Palette.Stone, 6, .05f);
            return k.ToMesh(Materials.VertexLit);
        }

        public void Update(GameSimulation sim, BuildingState b, MeshInstance3D site, TerrainHeights heights, int slot)
        {
            // Workers of every player are shown wherever their building is drawn (buildings are never hidden by
            // exploration, which only reveals deposits and fertility, DD-006).
            _root.Visible = false;
            if (b.CarrierPath is not null)
            {
                // DD-009 carrier: heading follows its own movement; the load shows only when goods are carried.
                if (CarrierRules.GetCarrier(sim, b) is not { } carrier) return;
                var position = new Vector2((float)carrier.X, (float)carrier.Y);
                var moved = position - _carrierLast;
                if (moved.LengthSquared() > 1e-6f) _carrierHeading = moved.Normalized();
                _carrierLast = position;
                PoseCarrier(carrier, carrier.Returning && b.CarrierAmount > 0, b.CarrierTicks, _carrierHeading,
                    heights.TileTop((int)carrier.X, (int)carrier.Y));
                return;
            }
            if (b.QuarryId != 0 && b.QuarryPath is { Count: > 0 } path)
            {
                if (QuarryRules.GetWorker(sim, b) is not { } mason) return;
                // Face the rock while cutting, otherwise the actual movement (diagonal steps included, DD-010).
                var position = new Vector2((float)mason.X, (float)mason.Y);
                var moved = position - _carrierLast;
                if (mason.Extracting) _carrierHeading = new Vector2(mason.Target.X - path[^1].X, mason.Target.Y - path[^1].Y);
                else if (moved.LengthSquared() > 1e-6f) _carrierHeading = mason.Returning ? -moved.Normalized() : moved.Normalized();
                _carrierLast = position;
                var ground = heights.TileTop((int)mason.X, (int)mason.Y);
                Pose(mason, b.ProductionTicks, _carrierHeading, ground, slot);
                return;
            }
            if (b.HarvestPath is { Count: > 0 })
            {
                // DD-011 forester / farmer: walks to the plant, works on its tile, carries the goods back.
                if (HarvestRules.GetWorker(sim, b) is not { } harvester) return;
                var position = new Vector2((float)harvester.X, (float)harvester.Y);
                var moved = position - _carrierLast;
                if (!harvester.Extracting && moved.LengthSquared() > 1e-6f)
                    _carrierHeading = harvester.Returning ? -moved.Normalized() : moved.Normalized();
                _carrierLast = position;
                Pose(harvester, b.ProductionTicks, _carrierHeading, heights.TileTop((int)harvester.X, (int)harvester.Y));
                return;
            }
            _carrierLast = new Vector2(float.NaN, float.NaN);
            if (MiningRules.GetWorker(sim, b) is not { } worker) return;
            var edge = MiningRules.Entrance(b.Origin, b.Rotation);
            var distance = Math.Abs(worker.X - site.Position.X) + Math.Abs(worker.Y - site.Position.Z);
            var height = Mathf.Lerp(site.Position.Y, heights.TileTop(edge.X, edge.Y), (float)distance * 2);
            Pose(worker, b.ProductionTicks, new Vector2(-site.Basis.X.X, -site.Basis.X.Z), height);
        }

        /// <summary>Poses a processor carrier walking along <paramref name="heading"/> (its actual direction).</summary>
        internal void PoseCarrier(CarrierWalker carrier, bool loaded, int ticks, Vector2 heading, float height)
        {
            // Pose flips returning workers around, so pass the outward-facing heading.
            Pose(new MiningWorker(carrier.X, carrier.Y, default, false, carrier.Returning), ticks,
                carrier.Returning ? -heading : heading, height);
            _load.Visible = loaded;
        }

        internal void Pose(MiningWorker worker, int ticks, Vector2 heading, float height, int slot = -1)
        {
            // Opposite sides of the path and different coats distinguish two masons on a shared route.
            var offset = slot < 0 ? Vector2.Zero : heading.Orthogonal() * (slot == 0 ? -.19f : .19f);
            var coat = slot > 0 ? SecondBody : _coat;
            if (_body.Mesh != coat) _body.Mesh = coat;
            var swing = Mathf.Sin(ticks * .33f);
            var stride = worker.Extracting ? 0f : .58f * swing;
            _root.Visible = true;
            _root.GlobalPosition = new Vector3((float)worker.X + offset.X, height + .04f + Math.Abs(stride) * .055f, (float)worker.Y + offset.Y);
            _root.GlobalRotation = Vector3.Up * (Mathf.Atan2(heading.X, heading.Y) + (worker.Returning ? Mathf.Pi : 0));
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
    private readonly HashSet<int> _activeQuarries = new();
    private readonly List<int> _remove = new();
    private int _version = -1;
    private double _resyncTimer;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        Sync();
    }

    /// <summary>Test hook (scenario test): whether the building's walker figure is currently shown.</summary>
    internal bool IsWorkerVisible(int buildingId) => _entries.TryGetValue(buildingId, out var e) && e.Worker?.Visible == true;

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
        _activeQuarries.Clear();
        foreach (var (id, e) in _entries)
        {
            if (!e.UnderConstruction && e.Worker == null) continue;
            if (!_sim.State.Buildings.TryGetValue(id, out var b)) continue;
            if (!e.UnderConstruction)
            {
                var slot = b.QuarryId == 0 ? -1 : _activeQuarries.Add(b.QuarryId) ? 0 : 1;
                e.Worker!.Update(_sim, b, e.Node, _heights, slot);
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
            if (def.Harvest is { } harvest)
                e.Worker = new Miner(node, harvest.Target == HarvestTarget.Tree ? Miner.ForesterBody : Miner.FarmerBody);
            else if (def.Mining != null || def.QuarryRange > 0 || def.FetchRadius > 0) e.Worker = new Miner(node);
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
