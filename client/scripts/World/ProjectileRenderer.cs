using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Shots as pooled visuals. Cannonballs are the ones of the match (DD-156, <see cref="GameState.Cannonballs"/>): they fly
/// by match time from the muzzle to the point where the simulation lets them land, so they stand still while paused, follow the game
/// speed and are right after loading. Where they land <see cref="ImpactRenderer"/> shows what they hit (DD-157). Musket
/// tracers are drawn for the hits of musketeers, which count at once.</summary>
public sealed partial class ProjectileRenderer : Node3D
{
    private const int MaxFlights = 256;

    private sealed class Tracer
    {
        public required MeshInstance3D Node;
        public Vector3 From, To;
        public double Start;
        public float Duration;
    }

    private sealed class Ball
    {
        /// <summary>Null when too many shots are in the air.</summary>
        public MeshInstance3D? Node;
        public required CannonballState State;
        public Vector3 From, To;
        public float Arc;
        public bool Launched;
        /// <summary>Already in the air when the match was opened: no smoke and no bang.</summary>
        public bool Silent;
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private UnitRenderer _units = null!;
    private ShipRenderer _ships = null!;
    private readonly List<Tracer> _tracers = [];
    private readonly Dictionary<int, Ball> _balls = [];
    private readonly List<int> _landed = [];
    private readonly Stack<MeshInstance3D> _free = new();
    private Mesh _tracer = null!, _ball = null!;
    private double _time;
    private int _nodes;
    private bool _opened;

    private GameSimulation Sim => _driver.Sim;

    public PuffRenderer? Puffs { get; init; }
    public ImpactRenderer? Effects { get; init; }

    /// <summary>Balls fired from ship guns so far (scenario test).</summary>
    internal int ShipShots { get; private set; }

    /// <summary>Balls that landed so far, and those among them that fell into the water (scenario test).</summary>
    internal int Impacts { get; private set; }
    internal int WaterImpacts { get; private set; }

    public void Initialize(SimDriver driver, TerrainHeights heights, UnitRenderer units, ShipRenderer ships)
    {
        _driver = driver;
        _heights = heights;
        _units = units;
        _ships = ships;
        var k = new MeshKit();
        k.Box(new Vector3(0, -0.012f, 0), new Vector3(0.024f, 0.024f, 0.40f), ArtStyle.Lantern);
        _tracer = k.ToMesh(Materials.Painted);
        k.Clear();
        k.Lump(Vector3.Zero, Vector3.One * 0.075f, ArtStyle.Iron, 1, 0f);
        _ball = k.ToMesh(Materials.Painted);
        _driver.EventRaised += OnSimEvent;
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.EventRaised -= OnSimEvent;
    }

    // ---- musket tracers ----

    private void OnSimEvent(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.UnitAttacked or SimEventType.ShipAttacked:
                Trace(e.EntityId, (int)e.Value);
                break;
            case SimEventType.BuildingAttacked:
                Trace((int)e.Value, e.EntityId);
                break;
        }
    }

    private void Trace(int shooterId, int targetId)
    {
        if (!Sim.State.Units.TryGetValue(shooterId, out var unit) || unit.DefId != "musketeer") return;
        if (!TryPoint(shooterId, true, out var from) || !TryPoint(targetId, false, out var to)) return;
        var distance = from.DistanceTo(to);
        if (distance < 0.2f || Acquire(_tracer) is not { } node) return;
        node.Position = from;
        node.Visible = true;
        if (Mathf.Abs((to - from).Normalized().Y) < 0.98f) node.LookAtFromPosition(from, to, Vector3.Up);
        _tracers.Add(new Tracer { Node = node, From = from, To = to, Start = _time, Duration = Mathf.Clamp(distance / 30f, 0.06f, 0.2f) });
        WorldAudio.Active?.Play(SoundId.Musket, from);
        Puffs?.Add(from + (to - from) / distance * 0.06f, 0.6f);
    }

    // ---- pool ----

    private MeshInstance3D? Acquire(Mesh mesh)
    {
        if (!_free.TryPop(out var node))
        {
            if (_nodes >= MaxFlights) return null;
            _nodes++;
            node = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(node);
        }
        node.Mesh = mesh;
        node.Basis = Basis.Identity;
        node.Visible = false;
        return node;
    }

    private void Release(MeshInstance3D? node)
    {
        if (node is null) return;
        node.Visible = false;
        _free.Push(node);
    }

    /// <summary>Where a shot leaves or hits an entity: muzzle or chest of a unit, ship deck, building top.</summary>
    private bool TryPoint(int id, bool muzzle, out Vector3 point)
    {
        if (_units.TryGetPoint(id, muzzle, out point)) return true;
        if (_ships.GetFigure(id) is { } ship)
        {
            point = ship.Position + new Vector3(0, 0.45f, 0);
            return true;
        }
        if (Sim.State.Buildings.TryGetValue(id, out var b) && Sim.Content.FindBuilding(b.DefId) is { } def)
        {
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var (cx, cy) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
            point = new Vector3((float)cx, _heights.FootprintBase(b.Origin.X, b.Origin.Y, w, h) + 0.6f + 0.25f * Math.Max(w, h), (float)cy);
            return true;
        }
        point = default;
        return false;
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        _time += delta;
        for (var i = _tracers.Count - 1; i >= 0; i--)
        {
            var t = _tracers[i];
            var p = (float)((_time - t.Start) / t.Duration);
            if (p < 1f)
            {
                t.Node.Position = t.From.Lerp(t.To, p);
                continue;
            }
            Release(t.Node);
            _tracers.RemoveAt(i);
        }
        DrawBalls();
    }

    // ---- cannonballs ----

    private void DrawBalls()
    {
        foreach (var state in Sim.State.Cannonballs.Values)
            if (!_balls.ContainsKey(state.Id)) _balls[state.Id] = new Ball { State = state, Silent = !_opened && state.LaunchTick < Sim.State.Tick };
        _opened = true;
        if (_balls.Count == 0) return;

        // The same moment the units and ships are drawn at: between the last tick and the one before.
        var now = Sim.State.Tick - 1 + _driver.InterpolationAlpha;
        foreach (var (id, ball) in _balls)
        {
            var s = ball.State;
            if (now < s.LaunchTick) continue;
            if (!ball.Launched) Launch(ball);
            var p = (float)((now - s.LaunchTick) / (s.ImpactTick - s.LaunchTick));
            if (p >= 1f)
            {
                Land(ball);
                Release(ball.Node);
                _landed.Add(id);
                continue;
            }
            if (ball.Node is null) continue;
            var pos = ball.From.Lerp(ball.To, p);
            pos.Y += ball.Arc * 4f * p * (1f - p);
            ball.Node.Position = pos;
            ball.Node.Visible = true;
        }
        foreach (var id in _landed) _balls.Remove(id);
        _landed.Clear();
    }

    private void Launch(Ball ball)
    {
        var s = ball.State;
        ball.Launched = true;
        var (x, z) = ((float)s.ToX, (float)s.ToY);
        ball.To = new Vector3(x, _heights.MarkerHeight(x, z) + (HitBuilding(s) is { IsRuin: false } ? 0.5f : _ships.GetFigure(s.TargetId) is null ? 0.12f : 0.28f), z);
        ball.From = new Vector3((float)s.FromX, _heights.MarkerHeight((float)s.FromX, (float)s.FromY) + 0.45f, (float)s.FromY);
        var ahead = (ball.To - ball.From).Normalized();
        if (s.Source == CannonSource.Ship && _ships.GetFigure(s.ShooterId) is { } ship)
        {
            // One gun after the other, spread over the side of the target.
            (ball.From, ahead) = ship.Muzzle(ball.To, s.Shot * Math.Max(1, ship.GunsTowards(ball.To) / 4));
        }
        else if (TryPoint(s.ShooterId, true, out var muzzle)) ball.From = muzzle;
        ball.Arc = Mathf.Min(1.2f, ball.From.DistanceTo(ball.To) * 0.12f);
        ball.Node = Acquire(_ball);
        if (s.Source == CannonSource.Ship) ShipShots++;
        if (ball.Silent) return;
        WorldAudio.Active?.Play(SoundId.Cannon, ball.From);
        Puffs?.Add(ball.From + ahead * 0.08f, 0.9f);
    }

    private void Land(Ball ball)
    {
        var s = ball.State;
        Impacts++;
        if (!_ships.Strike(ball.To, ball.From, s.Id)) HitWorld(ball);
        WorldAudio.Active?.Play(SoundId.Impact, ball.To);
    }

    /// <summary>The ball hit no ship: building, water or ground.</summary>
    private void HitWorld(Ball ball)
    {
        var s = ball.State;
        var tile = LandNavigation.TileAt(s.ToX, s.ToY);
        var back = (ball.From - ball.To) with { Y = 0f };
        back = back.LengthSquared() > 0.01f ? back.Normalized() : Vector3.Right;
        if (HitBuilding(s) is { } b)
        {
            // Stone walls break into stones, wooden ones into boards: whatever they were built of.
            var def = Sim.Content.FindBuilding(b.DefId);
            Effects?.Building(ball.To, (back + Vector3.Up * 0.45f).Normalized(), _heights.MarkerHeight(ball.To.X, ball.To.Z), def?.BuildCost.Goods.Any(g => g.Resource == "bricks") != true);
        }
        else if (Sim.Map.InBounds(tile) && TerrainInfo.IsWater(Sim.Map.GetTerrain(tile)))
        {
            WaterImpacts++;
            Effects?.Water(ball.To with { Y = _heights.WaterAt(ball.To.X, ball.To.Z) });
        }
        else Effects?.Ground(ball.To with { Y = _heights.MarkerHeight(ball.To.X, ball.To.Z) }, back);
    }

    /// <summary>The building a ball lands on. A ruin counts on impact, it may be this very ball that made it one.</summary>
    private BuildingState? HitBuilding(CannonballState s) =>
        Sim.State.Buildings.GetValueOrDefault(Sim.Grid.BuildingAt(LandNavigation.TileAt(s.ToX, s.ToY)));
}
