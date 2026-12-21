using Godot;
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
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private UnitRenderer _units = null!;
    private ShipRenderer _ships = null!;
    private readonly List<Flight> _flights = new(MaxFlights);
    private Mesh _tracer = null!, _ball = null!;
    private double _time;

    private GameSimulation Sim => _driver.Sim;

    public void Initialize(SimDriver driver, TerrainHeights heights, UnitRenderer units, ShipRenderer ships)
    {
        _driver = driver;
        _heights = heights;
        _units = units;
        _ships = ships;
        _tracer = new BoxMesh
        {
            Size = new Vector3(0.025f, 0.025f, 0.4f),
            Material = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.92f, 0.6f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
        };
        _ball = new SphereMesh
        {
            Radius = 0.06f,
            Height = 0.12f,
            RadialSegments = 8,
            Rings = 4,
            Material = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Roughness = 0.6f },
        };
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
        if (!TryPoint(shooterId, out var from) || !TryPoint(targetId, out var to)) return;
        var distance = from.DistanceTo(to);
        if (distance < 0.2f) return;
        var flight = Acquire();
        if (flight is null) return;
        flight.Kind = kind;
        flight.From = from;
        flight.To = to;
        flight.Start = _time;
        flight.Duration = kind == Kind.Tracer ? Mathf.Clamp(distance / 30f, 0.06f, 0.2f) : Mathf.Clamp(distance / 12f, 0.25f, 0.8f);
        flight.Arc = kind == Kind.Tracer ? 0f : Mathf.Min(1.2f, distance * 0.12f);
        flight.Node.Mesh = kind == Kind.Tracer ? _tracer : _ball;
        flight.Node.Visible = true;
        flight.Node.Position = from;
        flight.Active = true;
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

    /// <summary>Where a shot leaves or hits an entity: unit chest or cannon muzzle, ship deck, building top.</summary>
    private bool TryPoint(int id, out Vector3 point)
    {
        if (_units.TryGetMuzzle(id, out point)) return true;
        if (_ships.GetShipPosition(id) is { } ship)
        {
            point = ship + new Vector3(0, 0.45f, 0);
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
            if (p >= 1f)
            {
                f.Active = false;
                f.Node.Visible = false;
                continue;
            }
            var pos = f.From.Lerp(f.To, p);
            pos.Y += f.Arc * 4f * p * (1f - p);
            f.Node.Position = pos;
        }
    }
}
