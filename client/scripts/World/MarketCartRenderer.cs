using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-062: market carts (few entities → one node each): the goods cart mesh, slightly larger, with a canvas
/// cover in the owner colour. Positions are interpolated between ticks, the heading follows the simulated rotation
/// smoothly and the height is interpolated bilinearly over the terrain (DD-074). Presentation only.</summary>
public sealed partial class MarketCartRenderer : Node3D
{
    private const float Scale = 1.45f;
    /// <summary>Exponential smoothing rate (1/s) of the displayed heading towards the simulated one.</summary>
    private const float TurnSmoothing = 14f;

    private sealed class Entry
    {
        public required Node3D Root;
        public required MeshInstance3D Cover;
        public int OwnerId;
        public double PrevX, PrevY;
        public float Yaw;
        public bool Fresh = true;
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private ArrayMesh _cart = null!;
    private readonly Dictionary<string, ArrayMesh> _covers = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _cart = CartRenderer.BuildCart();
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
                var color = Sim.State.Players.TryGetValue(c.OwnerId, out var owner) ? owner.Color : "#ffffff";
                e.Cover.Mesh = Cover(color);
            }
            var x = (float)Mathf.Lerp(e.PrevX, c.X, alpha);
            var z = (float)Mathf.Lerp(e.PrevY, c.Y, alpha);
            // Sim rotation: degrees, 0 = +X, 90 = +Z; Godot yaw turns the other way round.
            var yaw = -Mathf.DegToRad((float)c.Rotation);
            e.Yaw = e.Fresh ? yaw : Mathf.LerpAngle(e.Yaw, yaw, 1f - Mathf.Exp(-TurnSmoothing * (float)delta));
            e.Fresh = false;
            e.Root.Position = new Vector3(x, _heights.HeightAt(x, z) + 0.01f, z);
            e.Root.Rotation = new Vector3(0, e.Yaw, 0);
        }
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.MarketCarts.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            _entries[id].Root.QueueFree();
            _entries.Remove(id);
        }
    }

    private Entry Create(int id, int ownerId)
    {
        var root = new Node3D { Name = $"MarketCart_{id}" };
        var scale = new Vector3(Scale, Scale, Scale);
        root.AddChild(new MeshInstance3D { Mesh = _cart, Scale = scale });
        var color = Sim.State.Players.TryGetValue(ownerId, out var owner) ? owner.Color : "#ffffff";
        var cover = new MeshInstance3D { Mesh = Cover(color), Scale = scale };
        root.AddChild(cover);
        AddChild(root);
        return new Entry { Root = root, Cover = cover, OwnerId = ownerId };
    }

    /// <summary>Canvas cover over the wagon, tinted in the owner colour (cached per colour).</summary>
    private ArrayMesh Cover(string hex)
    {
        if (_covers.TryGetValue(hex, out var mesh)) return mesh;
        var color = Palette.FromHex(hex);
        var canvas = Palette.Canvas.Lerp(color, 0.55f);
        var k = new MeshKit();
        k.Box(new Vector3(-0.08f, 0.16f, 0), new Vector3(0.30f, 0.10f, 0.20f), canvas.Darkened(0.1f), canvas);
        k.Box(new Vector3(-0.08f, 0.26f, 0), new Vector3(0.30f, 0.04f, 0.14f), canvas.Darkened(0.05f), canvas.Lightened(0.1f));
        k.Box(new Vector3(-0.08f, 0.31f, 0), new Vector3(0.02f, 0.08f, 0.02f), Palette.TimberDark);
        k.Box(new Vector3(-0.08f, 0.37f, 0.03f), new Vector3(0.01f, 0.05f, 0.06f), color, color);
        mesh = k.ToMesh(Materials.VertexLit);
        _covers[hex] = mesh;
        return mesh;
    }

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
