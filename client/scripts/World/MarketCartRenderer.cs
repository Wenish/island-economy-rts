using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-062: market carts (few entities → one node each): the goods cart mesh, slightly larger, with a canvas
/// cover in the owner colour. Positions are interpolated between ticks, the heading follows the simulated rotation
/// smoothly and the height is interpolated bilinearly over the terrain (DD-074). New carts hop in from a puff of dust, removed ones hop away (DD-122). Presentation only.</summary>
public sealed partial class MarketCartRenderer : Node3D
{
    private const float Size = 1.2f;
    /// <summary>Exponential smoothing rate (1/s) of the displayed heading towards the simulated one.</summary>
    private const float TurnSmoothing = 14f;
    /// <summary>Tiles around the view in which carts still move smoothly.</summary>
    private const float OffscreenMargin = 16f;
    private const float PopSeconds = 0.4f, PuffSize = 1.8f;

    private sealed class Entry
    {
        public required Node3D Root, Body, Canopy;
        public WagonMotion Motion;
        public required MeshInstance3D Cover;
        /// <summary>How much of the cart is there (<see cref="Doorstep"/>), towards 1 or, once removed, towards 0.</summary>
        public float Presence = 1f;
        public required int CartId;
        public int OwnerId;
        public double PrevX, PrevY;
        public float Yaw;
        public bool Fresh = true, Offscreen;
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private WagonBatch _wagons = null!;
    private ArrayMesh _trim = null!, _tilt = null!;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();
    private readonly List<Entry> _leaving = new();
    /// <summary>Carts that are there when the match opens do not pop in.</summary>
    private bool _opened;

    /// <summary>Dust where carts come and go.</summary>
    public PuffRenderer? Puffs { get; set; }

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _wagons = new WagonBatch(this, heights);
        _trim = FigureKit.WagonTiltTrim();
        _tilt = FigureKit.WagonTilt(Materials.AccentDefault);
        _driver.BeforeTick += CapturePrevious;
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.BeforeTick -= CapturePrevious;
    }

    private void CapturePrevious()
    {
        foreach (var c in Sim.State.MarketCarts.Values)
        {
            if (!_entries.TryGetValue(c.Id, out var e)) continue;
            e.PrevX = c.X;
            e.PrevY = c.Y;
        }
    }

    /// <summary>Interpolated world position of a market cart (picking, selection ring, camera focus).</summary>
    public Vector3? GetPosition(int cartId) => _entries.TryGetValue(cartId, out var e) ? e.Root.Position : null;

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        var alpha = _driver.InterpolationAlpha;
        ViewDetail.Update(this);
        _wagons.Begin(_entries.Count + Sim.State.MarketCarts.Count + _leaving.Count);
        var seconds = Sim.IsPaused ? 0f : Math.Min((float)delta, 0.1f) * Sim.State.Speed;
        foreach (var c in Sim.State.MarketCarts.Values)
        {
            if (!_entries.TryGetValue(c.Id, out var e))
            {
                e = Create(c.Id, c.OwnerId);
                e.PrevX = c.X;
                e.PrevY = c.Y;
                _entries[c.Id] = e;
            }
            else if (e.OwnerId != c.OwnerId)
            {
                e.OwnerId = c.OwnerId;
                e.Cover.MaterialOverride = OwnerCloth(c.OwnerId);
            }
            var x = (float)Mathf.Lerp(e.PrevX, c.X, alpha);
            var z = (float)Mathf.Lerp(e.PrevY, c.Y, alpha);
            if (!e.Fresh && !ViewDetail.Sees(x, z, OffscreenMargin))
            {
                e.Offscreen = true;
                e.Motion = default;
                if (ViewDetail.Turn(c.Id)) e.Root.Position = new Vector3(x, _heights.HeightAt(x, z) + 0.01f, z);
                continue;
            }
            // Sim rotation: degrees, 0 = +X, 90 = +Z; Godot yaw turns the other way round.
            var yaw = -Mathf.DegToRad((float)c.Rotation);
            if (e.Fresh && _opened)
            {
                e.Presence = 0f;
                Puffs?.Add(new Vector3(x, _heights.HeightAt(x, z), z), PuffSize);
            }
            if (e.Presence < 1f) Pop(e, Mathf.Min(1f, e.Presence + (float)delta / PopSeconds));
            e.Yaw = e.Fresh || e.Offscreen ? yaw : Mathf.LerpAngle(e.Yaw, yaw, 1f - Mathf.Exp(-TurnSmoothing * (float)delta));
            e.Fresh = e.Offscreen = false;
            e.Root.Position = new Vector3(x, _heights.HeightAt(x, z) + 0.01f, z);
            e.Root.Rotation = new Vector3(0, e.Yaw, 0);
            e.Motion.Advance(new Vector2(x, z), seconds, Size);
            Draw(e);
        }
        _opened = true;
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.MarketCarts.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            var e = _entries[id];
            _leaving.Add(e);
            Puffs?.Add(e.Root.Position, PuffSize);
            _entries.Remove(id);
        }
        for (var i = _leaving.Count - 1; i >= 0; i--)
        {
            Pop(_leaving[i], _leaving[i].Presence - (float)delta / PopSeconds);
            if (_leaving[i].Presence > 0f)
            {
                Draw(_leaving[i]);
                continue;
            }
            _leaving[i].Root.QueueFree();
            _leaving.RemoveAt(i);
        }
        _wagons.End();
    }

    private void Draw(Entry e) =>
        e.Canopy.Transform = _wagons.Draw(e.CartId, e.Root.Transform * e.Body.Transform, e.Motion);

    private static void Pop(Entry e, float presence)
    {
        e.Presence = presence;
        var (scale, lift) = Doorstep.Pose(Mathf.Max(0f, presence), Doorstep.CartHop);
        e.Body.Scale = scale * Size;
        e.Body.Position = Vector3.Up * lift;
    }

    private Entry Create(int id, int ownerId)
    {
        var root = new Node3D { Name = $"MarketCart_{id}" };
        // The models face +Z, the simulation's zero heading is +X.
        var turned = new Node3D { Rotation = new Vector3(0, Mathf.Pi / 2f, 0), Scale = Vector3.One * Size };
        root.AddChild(turned);
        var canopy = new Node3D();
        turned.AddChild(canopy);
        canopy.AddChild(new MeshInstance3D { Mesh = _trim });
        var cover = new MeshInstance3D { Mesh = _tilt, MaterialOverride = OwnerCloth(ownerId) };
        canopy.AddChild(cover);
        AddChild(root);
        return new Entry { CartId = id, Root = root, Body = turned, Canopy = canopy, Cover = cover, OwnerId = ownerId };
    }

    private ShaderMaterial OwnerCloth(int ownerId) =>
        Sim.State.Players.TryGetValue(ownerId, out var owner) ? Materials.ForPlayerColor(owner.Color) : Materials.AccentDefault;

    /// <summary>Market cart closest to a ground point within <paramref name="radius"/> tiles (0 = any owner), or 0.</summary>
    public int Pick(Vector3 ground, int ownerId, float radius = 0.8f)
    {
        var best = 0;
        var bestD = radius * radius;
        foreach (var (id, e) in _entries)
        {
            if (!Sim.State.MarketCarts.TryGetValue(id, out var c) || (ownerId != 0 && c.OwnerId != ownerId)) continue;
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
