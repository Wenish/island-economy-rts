using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>Goods carts on roads: one MultiMesh for the carts (pony + wagon) and one for the goods
/// (tinted per good, only while loaded). Positions are interpolated between ticks, turns and steps in the ground are eased. Carts are hidden inside
/// a warehouse, at home or on the way through, and hop out in front of it (<see cref="Doorstep"/>). Presentation only.</summary>
public sealed partial class CartRenderer : Node3D
{
    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private MultiMeshInstance3D _carts = null!, _crates = null!;
    private readonly Dictionary<int, (double X, double Y)> _prev = new();
    /// <summary>Eased heading and height of each cart on the road, and how much of it was there in the last frame.</summary>
    private readonly Dictionary<int, (float Yaw, float Height, float Presence)> _pose = new();
    private const float PuffSize = 1.6f;
    /// <summary>Easing rates (1/s of game time).</summary>
    private const float TurnRate = 10f, ClimbRate = 12f;
    private readonly List<int> _stale = new();

    private GameSimulation Sim => _driver.Sim;

    /// <summary>Carts on the road in the last frame, in view or not (smoke test / diagnostics).</summary>
    public int DrivingCarts { get; private set; }
    /// <summary>Dust in front of buildings.</summary>
    public PuffRenderer? Puffs { get; set; }
    /// <summary>Test hook (scenario test): takes the places of the carts drawn in the last frame, and draws those out of view too.</summary>
    internal List<Vector3>? Drawn { get; set; }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _driver.BeforeTick += CapturePrevious;
        _carts = new MultiMeshInstance3D
        {
            Name = "Carts",
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = FigureKit.Wagon() },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
        };
        _crates = new MultiMeshInstance3D
        {
            Name = "Crates",
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = FigureKit.WagonLoad() },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        // The carts move all the time: one box for the map is cheaper than measuring them every frame.
        _carts.CustomAabb = _crates.CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(heights.Width, 12, heights.Height));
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
        ViewDetail.Update(this);
        var driving = 0;
        var seconds = Sim.IsPaused ? 0f : Math.Min((float)delta, 0.1f) * Sim.State.Speed;
        var turn = 1f - Mathf.Exp(-TurnRate * seconds);
        var climb = 1f - Mathf.Exp(-ClimbRate * seconds);
        int n = 0, m = 0;
        Drawn?.Clear();
        foreach (var c in carts.Values)
        {
            if (c.Activity == CartActivity.Idle)
            {
                // Cut off from its warehouse, it goes home at once.
                if (_pose.Remove(c.Id, out var last) && last.Presence > 0f && _prev.TryGetValue(c.Id, out var at))
                    Puffs?.Add(new Vector3((float)at.X, last.Height, (float)at.Y), PuffSize);
                continue;
            }
            var (px, py) = _prev.TryGetValue(c.Id, out var p) ? p : (c.X, c.Y);
            var x = (float)Mathf.Lerp(px, c.X, alpha);
            var z = (float)Mathf.Lerp(py, c.Y, alpha);
            driving++;
            if (Drawn is null && !ViewDetail.Sees(x, z))
            {
                _pose.Remove(c.Id);
                continue;
            }
            var dx = (float)(c.X - px);
            var dz = (float)(c.Y - py);
            var tx = Mathf.Clamp(Mathf.FloorToInt(x), 0, _heights.Width - 1);
            var tz = Mathf.Clamp(Mathf.FloorToInt(z), 0, _heights.Height - 1);
            var y = (_heights.Map.GetTerrain(tx, tz) == Simulation.World.TerrainType.Beach ? _heights.HeightAt(x, z) : _heights.TileTop(tx, tz)) + 0.01f;
            var moving = dx * dx + dz * dz > 1e-6f;
            var heading = Mathf.Atan2(-dz, dx);
            var yaw = moving ? heading : 0f;
            var presence = Doorstep.Presence(Sim.Grid, x, z);
            if (_pose.TryGetValue(c.Id, out var pose))
            {
                yaw = moving ? Mathf.LerpAngle(pose.Yaw, heading, turn) : pose.Yaw;
                y = Mathf.Lerp(pose.Height, y, climb);
                if (Doorstep.Crosses(pose.Presence, presence)) Puffs?.Add(new Vector3(x, y, z), PuffSize);
            }
            // Leaving the warehouse the cart faces the road from its first step on.
            if (moving || pose != default) _pose[c.Id] = (yaw, y, presence);
            if (presence <= 0f) continue;
            var (scale, lift) = Doorstep.Pose(presence, Doorstep.CartHop);
            var basis = new Basis(Vector3.Up, yaw + Mathf.Pi / 2f).ScaledLocal(scale); // the model faces +Z
            var xf = new Transform3D(basis, new Vector3(x, y + lift, z));
            Drawn?.Add(xf.Origin);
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
        DrivingCarts = driving;

        if (_prev.Count > carts.Count + 16)
        {
            _stale.Clear();
            foreach (var id in _prev.Keys)
                if (!carts.ContainsKey(id)) _stale.Add(id);
            foreach (var id in _stale) { _prev.Remove(id); _pose.Remove(id); }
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
}
