using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-071 shots as pooled visuals: musket tracers and cannon balls (gunners, ships, towers) fly from the
/// shooter to the target of UnitAttacked, ShipAttacked, BuildingFired and BuildingAttacked events. Damage is applied
/// by the sim when the event is raised; the flight is presentation only.</summary>
public sealed partial class ProjectileRenderer : Node3D
{
    private const int MaxFlights = 96;

    private enum Kind { Tracer, Ball }

    private sealed class Flight
    {
        public required MeshInstance3D Node;
        public Kind Kind;
        public Vector3 From, To;
        public double Start;
        public float Duration, Arc;
        public bool Active;
        /// <summary>Ship and number of its gun; the ball leaves from there when its turn comes.</summary>
        public int ShipId, Gun;
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private UnitRenderer _units = null!;
    private ShipRenderer _ships = null!;
    private readonly List<Flight> _flights = new(MaxFlights);
    private Mesh _tracer = null!, _ball = null!;
    private double _time;

    private GameSimulation Sim => _driver.Sim;

    public PuffRenderer? Puffs { get; init; }

    /// <summary>Balls fired from ship guns so far (scenario test).</summary>
    internal int ShipShots { get; private set; }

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

    private void OnSimEvent(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.UnitAttacked:
            case SimEventType.ShipAttacked:
                Shoot(e.EntityId, (int)e.Value);
                break;
            case SimEventType.BuildingFired:
                Shoot(e.EntityId, (int)e.Value);
                break;
            case SimEventType.BuildingAttacked:
                Shoot((int)e.Value, e.EntityId);
                break;
        }
    }

    private void Shoot(int shooterId, int targetId)
    {
        Kind kind;
        if (Sim.State.Units.TryGetValue(shooterId, out var unit))
        {
            if (unit.DefId == "musketeer") kind = Kind.Tracer;
            else if (unit.DefId == "cannoneer") kind = Kind.Ball;
            else return; // melee: the lunge is the attack
        }
        else if (Sim.State.Ships.ContainsKey(shooterId) || Sim.State.Buildings.ContainsKey(shooterId)) kind = Kind.Ball;
        else return;
        if (!TryPoint(shooterId, true, out var from) || !TryPoint(targetId, false, out var to)) return;
        var distance = from.DistanceTo(to);
        if (distance < 0.2f) return;
        if (_ships.GetFigure(shooterId) is { } ship)
        {
            // A broadside: up to four guns on the side of the target, one after the other. The match knows one hit.
            var guns = ship.GunsTowards(to);
            var balls = Math.Clamp(guns, 1, 4);
            _broadside++;
            for (var i = 0; i < balls; i++)
            {
                var spread = new Vector3(TerrainHeights.Hash01(_broadside, i, 5) - 0.5f, 0, TerrainHeights.Hash01(_broadside, i, 6) - 0.5f) * 0.5f;
                Launch(Kind.Ball, from, i == 0 ? to : to + spread, i * 0.09f, shooterId, i * Math.Max(1, guns / balls));
            }
        }
        else
        {
            Launch(kind, from, to);
            if (unit is not null) Puffs?.Add(from + (to - from) / distance * 0.06f, kind == Kind.Ball ? 0.9f : 0.6f);
        }
    }

    private int _broadside;

    private void Launch(Kind kind, Vector3 from, Vector3 to, float delay = 0f, int shipId = 0, int gun = 0)
    {
        var distance = from.DistanceTo(to);
        var flight = Acquire();
        if (flight is null) return;
        (flight.ShipId, flight.Gun) = (shipId, gun);
        flight.Kind = kind;
        flight.From = from;
        flight.To = to;
        flight.Start = _time + delay;
        flight.Duration = kind == Kind.Tracer ? Mathf.Clamp(distance / 30f, 0.06f, 0.2f) : Mathf.Clamp(distance / 12f, 0.25f, 0.8f);
        flight.Arc = kind == Kind.Tracer ? 0f : Mathf.Min(1.2f, distance * 0.12f);
        flight.Node.Mesh = kind == Kind.Tracer ? _tracer : _ball;
        flight.Node.Visible = shipId == 0;
        flight.Node.Position = from;
        flight.Active = true;
        if (shipId == 0) WorldAudio.Active?.Play(kind == Kind.Tracer ? SoundId.Musket : SoundId.Cannon, from);
        if (kind == Kind.Tracer && Mathf.Abs((to - from).Normalized().Y) < 0.98f) flight.Node.LookAtFromPosition(from, to, Vector3.Up);
    }

    private Flight? Acquire()
    {
        foreach (var f in _flights)
            if (!f.Active) return f;
        if (_flights.Count >= MaxFlights) return null;
        var node = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(node);
        var flight = new Flight { Node = node };
        _flights.Add(flight);
        return flight;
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
        _time += delta;
        foreach (var f in _flights)
        {
            if (!f.Active) continue;
            var p = (float)((_time - f.Start) / f.Duration);
            if (p < 0f) continue;
            if (f.ShipId != 0)
            {
                if (_ships.GetFigure(f.ShipId) is { } ship)
                {
                    var (muzzle, ahead) = ship.Muzzle(f.To, f.Gun);
                    f.From = muzzle;
                    Puffs?.Add(muzzle + ahead * 0.08f, 0.85f);
                }
                WorldAudio.Active?.Play(SoundId.Cannon, f.From);
                ShipShots++;
                f.ShipId = 0;
                f.Node.Visible = true;
            }
            if (p >= 1f)
            {
                f.Active = false;
                f.Node.Visible = false;
                if (f.Kind == Kind.Ball) WorldAudio.Active?.Play(SoundId.Impact, f.To);
                continue;
            }
            var pos = f.From.Lerp(f.To, p);
            pos.Y += f.Arc * 4f * p * (1f - p);
            f.Node.Position = pos;
        }
    }
}
