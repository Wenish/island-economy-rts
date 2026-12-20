using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>Goods carts on roads: one MultiMesh for the carts (pony + wagon) and one for the goods crates
/// (tinted per good, only while loaded). Positions are interpolated between ticks; idle carts parked inside
/// their warehouse are hidden. Presentation only.</summary>
public sealed partial class CartRenderer : Node3D
{
    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private MultiMeshInstance3D _carts = null!, _crates = null!;
    private readonly Dictionary<int, (double X, double Y)> _prev = new();
    private readonly Dictionary<int, float> _yaw = new();
    private readonly List<int> _stale = new();

    private GameSimulation Sim => _driver.Sim;

    /// <summary>Carts drawn in the last frame (smoke test / diagnostics).</summary>
    public int VisibleCarts { get; private set; }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _driver.BeforeTick += CapturePrevious;
        _carts = new MultiMeshInstance3D
        {
            Name = "Carts",
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = BuildCart() },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
        };
        _crates = new MultiMeshInstance3D
        {
            Name = "Crates",
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = BuildCrate() },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_carts);
        AddChild(_crates);
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.BeforeTick -= CapturePrevious;
    }

    private void CapturePrevious()
    {
        foreach (var c in Sim.State.Carts.Values) _prev[c.Id] = (c.X, c.Y);
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Carts", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        var carts = Sim.State.Carts;
        Ensure(_carts.Multimesh, carts.Count);
        Ensure(_crates.Multimesh, carts.Count);
        var alpha = _driver.InterpolationAlpha;
        int n = 0, m = 0;
        foreach (var c in carts.Values)
        {
            if (c.Activity == CartActivity.Idle) continue;
            var (px, py) = _prev.TryGetValue(c.Id, out var p) ? p : (c.X, c.Y);
            var x = (float)Mathf.Lerp(px, c.X, alpha);
            var z = (float)Mathf.Lerp(py, c.Y, alpha);
            var dx = (float)(c.X - px);
            var dz = (float)(c.Y - py);
            if (dx * dx + dz * dz > 1e-6f) _yaw[c.Id] = Mathf.Atan2(-dz, dx);
            var yaw = _yaw.TryGetValue(c.Id, out var yv) ? yv : 0f;
            var tx = Mathf.Clamp(Mathf.FloorToInt(x), 0, _heights.Width - 1);
            var tz = Mathf.Clamp(Mathf.FloorToInt(z), 0, _heights.Height - 1);
            var y = _heights.TileTop(tx, tz) + 0.01f;
            var basis = new Basis(Vector3.Up, yaw);
            var xf = new Transform3D(basis, new Vector3(x, y, z));
            _carts.Multimesh.SetInstanceTransform(n++, xf);
            if (c.CargoResource is { } res && c.CargoAmount > 0)
            {
                _crates.Multimesh.SetInstanceTransform(m, xf);
                _crates.Multimesh.SetInstanceColor(m, GoodColor(res));
                m++;
            }
        }
        _carts.Multimesh.VisibleInstanceCount = n;
        _crates.Multimesh.VisibleInstanceCount = m;
        VisibleCarts = n;

        if (_prev.Count > carts.Count + 16)
        {
            _stale.Clear();
            foreach (var id in _prev.Keys)
                if (!carts.ContainsKey(id)) _stale.Add(id);
            foreach (var id in _stale) { _prev.Remove(id); _yaw.Remove(id); }
        }
    }

    private static void Ensure(MultiMesh mm, int count)
    {
        if (mm.InstanceCount >= count) return;
        mm.InstanceCount = Math.Max(16, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)count));
    }

    /// <summary>Stable colour per good (crate tint).</summary>
    public static Color GoodColor(string resource) => resource switch
    {
        "wood" => new Color(0.62f, 0.42f, 0.24f),
        "food" => new Color(0.55f, 0.75f, 0.85f),
        "fish" => new Color(0.55f, 0.75f, 0.85f),
        "tools" => new Color(0.55f, 0.57f, 0.62f),
        "wool" => new Color(0.97f, 0.96f, 0.92f),
        "cloth" => new Color(0.55f, 0.35f, 0.65f),
        "sugarcane" => new Color(0.6f, 0.82f, 0.35f),
        "stone" => Palette.Stone,
        "bricks" => Palette.RoofTile,
        "iron_ore" => Palette.Copper,
        "iron" => Palette.StoneDark,
        "cattle" => Palette.TimberDark,
        "grain" => Palette.Thatch,
        "flour" => Palette.Canvas,
        "alcohol" => new Color(0.75f, 0.3f, 0.25f),
        "tobacco" => new Color(0.45f, 0.58f, 0.24f),
        "tobacco_products" => new Color(0.52f, 0.34f, 0.18f),
        "spices" => new Color(0.82f, 0.30f, 0.16f),
        "cocoa" => new Color(0.45f, 0.28f, 0.16f),
        "clothes" => new Color(0.35f, 0.45f, 0.70f),
        "gold" => BuildingMeshFactory.Gold,
        "jewelry" => new Color(0.98f, 0.88f, 0.45f),
        "swords" => new Color(0.70f, 0.73f, 0.78f),
        "muskets" => new Color(0.40f, 0.30f, 0.22f),
        "cannons" => new Color(0.25f, 0.25f, 0.27f),
        _ => Color.FromHsv(TerrainHeights.Hash01(resource.Length, resource[0]), 0.45f, 0.85f),
    };

    /// <summary>Pony + wagon facing +X (also used for DD-062 market carts).</summary>
    internal static ArrayMesh BuildCart()
    {
        // Facing +X: pony in front, wagon behind.
        var k = new MeshKit();
        var wood = Palette.Timber;
        k.Box(new Vector3(-0.08f, 0.07f, 0), new Vector3(0.34f, 0.06f, 0.22f), wood, wood.Lightened(0.12f));
        k.Box(new Vector3(-0.08f, 0.13f, 0.105f), new Vector3(0.34f, 0.06f, 0.02f), Palette.TimberDark);
        k.Box(new Vector3(-0.08f, 0.13f, -0.105f), new Vector3(0.34f, 0.06f, 0.02f), Palette.TimberDark);
        foreach (var wx in new[] { -0.18f, 0.03f })
        foreach (var wz in new[] { -0.13f, 0.13f })
            k.Box(new Vector3(wx, 0f, wz), new Vector3(0.11f, 0.11f, 0.03f), Palette.TimberDark);
        k.Box(new Vector3(0.14f, 0.09f, 0), new Vector3(0.14f, 0.02f, 0.02f), Palette.TimberDark); // shaft
        var pony = new Color(0.45f, 0.33f, 0.24f);
        k.Box(new Vector3(0.27f, 0.08f, 0), new Vector3(0.16f, 0.09f, 0.08f), pony);
        k.Box(new Vector3(0.36f, 0.14f, 0), new Vector3(0.06f, 0.09f, 0.05f), pony.Darkened(0.1f));
        foreach (var lx in new[] { 0.21f, 0.32f })
            k.Box(new Vector3(lx, 0f, 0), new Vector3(0.03f, 0.08f, 0.07f), pony.Darkened(0.3f));
        return k.ToMesh(Materials.VertexLit);
    }

    private static ArrayMesh BuildCrate()
    {
        var k = new MeshKit();
        k.Box(new Vector3(-0.09f, 0.10f, 0), new Vector3(0.16f, 0.13f, 0.16f), Colors.White.Darkened(0.12f), Colors.White);
        k.Box(new Vector3(-0.09f, 0.10f, 0), new Vector3(0.17f, 0.02f, 0.17f), Colors.White.Darkened(0.35f));
        return k.ToMesh(Materials.VertexLit);
    }
}
