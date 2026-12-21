using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-071 land units (placeholder figures in the owner colour; one node each). Positions are interpolated
/// between ticks, the heading turns smoothly and the height follows the terrain bilinearly (DD-074). Units aboard a
/// ship or inside a healing building are hidden. Provides positions and screen picking for selection and orders.
/// Presentation only.</summary>
public sealed partial class UnitRenderer : Node3D
{
    /// <summary>Height of a figure above its feet (selection picks the middle of the body).</summary>
    public const float BodyHeight = 0.42f;
    private const float TurnSmoothing = 14f;

    private sealed class Entry
    {
        public required Node3D Root;
        public double PrevX, PrevY;
        public float Yaw;
        public bool Fresh = true;
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private readonly Dictionary<string, ArrayMesh> _meshes = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _remove = new();

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _driver.BeforeTick += CapturePrevious;
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.BeforeTick -= CapturePrevious;
    }

    private void CapturePrevious()
    {
        foreach (var u in Sim.State.Units.Values)
        {
            if (!_entries.TryGetValue(u.Id, out var e)) continue;
            e.PrevX = u.X;
            e.PrevY = u.Y;
        }
    }

    /// <summary>Interpolated feet position of a unit on land (with terrain height), null when hidden or unknown.</summary>
    public Vector3? GetPosition(int unitId) =>
        _entries.TryGetValue(unitId, out var e) && e.Root.Visible ? e.Root.Position : null;

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        var alpha = _driver.InterpolationAlpha;
        foreach (var u in Sim.State.Units.Values)
        {
            if (!_entries.TryGetValue(u.Id, out var e))
            {
                e = Create(u);
                e.PrevX = u.X;
                e.PrevY = u.Y;
                _entries[u.Id] = e;
            }
            if (!u.IsOnLand)
            {
                e.Root.Visible = false;
                e.Fresh = true;
                continue;
            }
            e.Root.Visible = true;
            var x = (float)Mathf.Lerp(e.PrevX, u.X, alpha);
            var z = (float)Mathf.Lerp(e.PrevY, u.Y, alpha);
            if (e.Fresh) (x, z) = ((float)u.X, (float)u.Y);
            // Sim rotation: degrees, 0 = +X, 90 = +Z; Godot yaw turns the other way round.
            var yaw = -Mathf.DegToRad((float)u.Rotation);
            e.Yaw = e.Fresh ? yaw : Mathf.LerpAngle(e.Yaw, yaw, 1f - Mathf.Exp(-TurnSmoothing * (float)delta));
            e.Fresh = false;
            e.Root.Position = new Vector3(x, _heights.HeightAt(x, z), z);
            e.Root.Rotation = new Vector3(0, e.Yaw, 0);
        }
        _remove.Clear();
        foreach (var id in _entries.Keys)
            if (!Sim.State.Units.ContainsKey(id)) _remove.Add(id);
        foreach (var id in _remove)
        {
            _entries[id].Root.QueueFree();
            _entries.Remove(id);
        }
    }

    private Entry Create(UnitState u)
    {
        var root = new Node3D { Name = $"Unit_{u.Id}" };
        var color = Sim.State.Players.TryGetValue(u.OwnerId, out var owner) ? owner.Color : "#d0d0d0";
        root.AddChild(new MeshInstance3D { Mesh = Figure(u.DefId, color) });
        AddChild(root);
        return new Entry { Root = root };
    }

    /// <summary>Placeholder figure: body in the owner colour, a head and a type hint (lance, musket, cannon, horse).</summary>
    private ArrayMesh Figure(string defId, string hex)
    {
        var key = defId + hex;
        if (_meshes.TryGetValue(key, out var mesh)) return mesh;
        var color = Palette.FromHex(hex);
        var k = new MeshKit();
        var horse = defId == "cavalry";
        var baseY = horse ? 0.16f : 0f;
        if (horse) k.Box(new Vector3(0, 0, 0), new Vector3(0.42f, 0.2f, 0.16f), Palette.TimberDark);
        k.Box(new Vector3(0, baseY, 0), new Vector3(0.14f, 0.26f, 0.16f), color.Darkened(0.15f), color);
        k.Box(new Vector3(0, baseY + 0.26f, 0), new Vector3(0.1f, 0.1f, 0.1f), new Color(0.93f, 0.78f, 0.62f));
        switch (defId)
        {
            case "musketeer":
                k.Box(new Vector3(0.12f, baseY + 0.12f, 0.06f), new Vector3(0.3f, 0.03f, 0.03f), Palette.TimberDark);
                break;
            case "cannoneer":
                k.Cylinder(new Vector3(0.2f, 0.02f, 0), 0.06f, 0.08f, new Color(0.2f, 0.2f, 0.22f), 6);
                k.Box(new Vector3(0.28f, 0.06f, 0), new Vector3(0.28f, 0.06f, 0.06f), new Color(0.25f, 0.25f, 0.27f));
                break;
            default:
                k.Box(new Vector3(0.1f, baseY + 0.05f, 0.08f), new Vector3(0.02f, 0.4f, 0.02f), Palette.TimberDark);
                break;
        }
        mesh = k.ToMesh(Materials.VertexLit);
        _meshes[key] = mesh;
        return mesh;
    }

    /// <summary>Visible unit whose body projects closest to <paramref name="screen"/> (within <paramref name="pixels"/>)
    /// among those passing <paramref name="filter"/>, or 0. Projects the 3D body position including terrain height.</summary>
    public int PickScreen(Camera3D cam, Vector2 screen, Func<UnitState, bool>? filter = null, float pixels = 16f)
    {
        var best = 0;
        var bestD = pixels * pixels;
        foreach (var (id, e) in _entries)
        {
            if (!e.Root.Visible || !Sim.State.Units.TryGetValue(id, out var u) || (filter is not null && !filter(u))) continue;
            var body = e.Root.Position + Vector3.Up * (BodyHeight * 0.5f);
            if (cam.IsPositionBehind(body)) continue;
            var d = cam.UnprojectPosition(body).DistanceSquaredTo(screen);
            if (d < bestD)
            {
                bestD = d;
                best = id;
            }
        }
        return best;
    }

    /// <summary>Visible units whose body projects into <paramref name="rect"/> (screen pixels), ascending id.</summary>
    public List<int> InScreenRect(Camera3D cam, Rect2 rect, Func<UnitState, bool> filter)
    {
        var hits = new List<int>();
        foreach (var (id, e) in _entries)
        {
            if (!e.Root.Visible || !Sim.State.Units.TryGetValue(id, out var u) || !filter(u)) continue;
            var body = e.Root.Position + Vector3.Up * (BodyHeight * 0.5f);
            if (cam.IsPositionBehind(body) || !rect.HasPoint(cam.UnprojectPosition(body))) continue;
            hits.Add(id);
        }
        hits.Sort();
        return hits;
    }
}
