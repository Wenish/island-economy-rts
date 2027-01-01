using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>How far a boat is beside its route. <paramref name="X"/>, <paramref name="Y"/> in tiles, <paramref name="SpeedX"/>,
/// <paramref name="SpeedY"/> in tiles a second, <paramref name="Rowed"/> = tiles rowed for it since the boat left the landing.</summary>
public readonly record struct BoatOffset(double X, double Y, double SpeedX, double SpeedY, double Rowed)
{
    public double Speed => Math.Sqrt(SpeedX * SpeedX + SpeedY * SpeedY);
}

/// <summary>DD-173: boats of the fishing huts row calmly aside when a ship would pass too close, and go back to their route behind it. Only
/// for showing them, like <see cref="FishingTrips"/>: no rule reads it and it is not part of the match state. It is stepped once per tick
/// on every machine and reads only ships, huts and map, so everybody sees the same without a message and at any frame rate. A machine that
/// starts in the middle of a manoeuvre agrees again when the ships are gone, because then every offset is exactly zero.
/// In a crowd of ships a boat does what it can, nothing guarantees that no ship touches it.</summary>
public sealed class FishingGiveWay
{
    /// <summary>Largest distance from the route, and speeds on the way there and back (tiles a second). Rowing is <see cref="FishingTrips.Speed"/>.</summary>
    public const double Most = 1.6, Speed = 0.6, BackSpeed = 0.35;
    /// <summary>Largest change of the speed (tiles a second²).</summary>
    public const double Pull = 0.6;
    /// <summary>A ship is noticed this many seconds before it arrives, and taken seriously from the second value on.</summary>
    private const double Notice = 5, Serious = 3.5;
    /// <summary>Water between the sides of ship and boat.</summary>
    private const double Gap = 0.35;
    /// <summary>Tiles behind the stern in which the boat starts to go back.</summary>
    private const double Astern = 1.0;
    /// <summary>No boat gets further away from its hut.</summary>
    private const double Range = 8.5;
    /// <summary>Tiles per cell of the ship index: no ship further away than this from a hut matters to its boat.</summary>
    private const int Cell = 30;
    /// <summary>Ticks between two looks at the map after something was built somewhere.</summary>
    private const int LookTicks = 20;
    /// <summary>Routes that are chosen in one tick at most. A hut that has to wait loses nothing: at the start of a cycle the fisher is ashore
    /// for two seconds or more.</summary>
    private const int LooksPerTick = 3;
    private const double Dt = SimConstants.FixedDeltaSeconds;

    private sealed class Boat
    {
        public required int Id, Facing;
        public required TilePos Hut;
        public (GridIndex Grid, int Layout, ulong Seed)? Found;
        public FishingTrip? Trip;
        public FishingMoment? Home;
        public BoatOffset Last, Now;
        /// <summary>Not stepped yet: it starts where it would be by now.</summary>
        public bool Fresh = true;
        /// <summary>Ship it gives way to, and the side of its course that was chosen.</summary>
        public int Ship, Side;
    }

    private readonly record struct Hull(int Id, double X, double Y, double DirX, double DirY, double Half, double Beam, double Speed);

    private readonly Dictionary<int, Boat> _boats = [];
    private Hull[] _ships = [];
    private int[] _next = [], _cells = [];
    private int _columns, _rows;
    private long _tick = long.MinValue;
    private int _looks;

    /// <summary>Boats that are beside their route.</summary>
    public int Busy { get; private set; }

    /// <summary>A hut with a boat whose front looks to <paramref name="facing"/>.</summary>
    public void Add(BuildingState hut, int facing) => _boats[hut.Id] = new Boat { Id = hut.Id, Facing = facing, Hut = hut.Origin };

    public void Remove(int id) => _boats.Remove(id);

    /// <summary>Where the boat is beside its route, between the last two ticks (0 = the one before, 1 = the current one).</summary>
    public BoatOffset Get(int id, double alpha)
    {
        if (!_boats.TryGetValue(id, out var boat)) return default;
        var (a, b) = (boat.Last, boat.Now);
        if (a == b) return b;
        return new BoatOffset(a.X + (b.X - a.X) * alpha, a.Y + (b.Y - a.Y) * alpha, a.SpeedX + (b.SpeedX - a.SpeedX) * alpha,
            a.SpeedY + (b.SpeedY - a.SpeedY) * alpha, a.Rowed + (b.Rowed - a.Rowed) * alpha);
    }

    /// <summary>Trip and mooring of the current production cycle, null for a hut that was not added.</summary>
    /// <param name="atOnce">Also look at what was built elsewhere. Otherwise the huts do that one after the other.</param>
    public (FishingTrip? Trip, FishingMoment? Home) Plan(GameSimulation sim, BuildingState b, bool atOnce) =>
        _boats.TryGetValue(b.Id, out var boat) ? Plan(sim, b, boat, atOnce) : default;

    private static (FishingTrip? Trip, FishingMoment? Home) Plan(GameSimulation sim, BuildingState b, Boat boat, bool atOnce)
    {
        var key = (sim.Grid, sim.Grid.LayoutVersion, FishingTrips.Seed(sim, b));
        if (boat.Found == key) return (boat.Trip, boat.Home);
        var elsewhere = boat.Found is { } found && found.Grid == key.Grid && found.Seed == key.Item3;
        if (!elsewhere || atOnce || (sim.State.Tick + b.Id) % LookTicks == 0)
        {
            boat.Found = key;
            boat.Home = FishingTrips.Moored(sim, b, boat.Facing);
            boat.Trip = FishingTrips.Find(sim, b, boat.Facing);
        }
        return (boat.Trip, boat.Home);
    }

    /// <summary>Moves the boats on to the current tick. Nothing happens if that was done before.</summary>
    public void Step(GameSimulation sim)
    {
        var tick = sim.State.Tick;
        if (tick == _tick) return;
        var jumped = _tick == long.MinValue || Math.Abs(tick - _tick) > SimConstants.TicksPerSecond;
        _tick = tick;
        (Busy, _looks) = (0, LooksPerTick);
        if (_boats.Count == 0) return;
        Index(sim);
        foreach (var boat in _boats.Values)
        {
            if (jumped) boat.Fresh = true;
            boat.Last = boat.Now;
            if (boat.Now == default && !AnyNear(boat)) boat.Fresh = false;
            else Step(sim, boat);
            if (boat.Now != default) Busy++;
        }
    }

    /// <summary>Whether the route of this cycle is known or may be chosen in this tick.</summary>
    private bool Look(GameSimulation sim, BuildingState b, Boat boat)
    {
        if (boat.Found is { } found && found.Grid == sim.Grid && found.Seed == FishingTrips.Seed(sim, b)) return true;
        return _looks-- > 0;
    }

    // ---------------------------------------------------------------- ships

    private void Index(GameSimulation sim)
    {
        (_columns, _rows) = (sim.Map.Width / Cell + 1, sim.Map.Height / Cell + 1);
        if (_cells.Length != _columns * _rows) _cells = new int[_columns * _rows];
        Array.Fill(_cells, -1);
        if (_ships.Length < sim.State.Ships.Count) (_ships, _next) = (new Hull[sim.State.Ships.Count + 16], new int[sim.State.Ships.Count + 16]);
        var i = 0;
        foreach (var ship in sim.State.Ships.Values)
        {
            if (sim.Content.FindShip(ship.DefId) is not { } def) continue;
            var (sin, cos) = Math.SinCos(ship.Rotation);
            _ships[i] = new Hull(ship.Id, ship.X, ship.Y, cos, sin, (def.HullLength - def.HullBeam) / 2, def.HullBeam, Math.Abs(ship.Speed));
            var cell = Math.Clamp((int)ship.Y / Cell, 0, _rows - 1) * _columns + Math.Clamp((int)ship.X / Cell, 0, _columns - 1);
            (_next[i], _cells[cell]) = (_cells[cell], i);
            i++;
        }
    }

    /// <summary>Ships whose cell is next to the one of the hut, as numbers in <see cref="_ships"/>.</summary>
    private Nearby Around(TilePos hut) => new(this, hut.X / Cell, hut.Y / Cell);

    private struct Nearby(FishingGiveWay owner, int column, int row)
    {
        private int _around = -1, _ship = -1;

        public readonly int Current => _ship;
        public readonly Nearby GetEnumerator() => this;

        public bool MoveNext()
        {
            if (_ship >= 0) _ship = owner._next[_ship];
            while (_ship < 0)
            {
                if (++_around >= 9) return false;
                var (x, y) = (column + _around % 3 - 1, row + _around / 3 - 1);
                if (x >= 0 && y >= 0 && x < owner._columns && y < owner._rows) _ship = owner._cells[y * owner._columns + x];
            }
            return true;
        }
    }

    private bool AnyNear(Boat boat)
    {
        foreach (var i in Around(boat.Hut))
        {
            ref readonly var s = ref _ships[i];
            var (rx, ry) = (boat.Hut.X + 0.5 - s.X, boat.Hut.Y + 0.5 - s.Y);
            var along = rx * s.DirX + ry * s.DirY;
            if (along > -s.Half - Range && along < s.Half + s.Speed * Notice + Range && Math.Abs(ry * s.DirX - rx * s.DirY) < Range) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- one boat

    private void Step(GameSimulation sim, Boat boat)
    {
        if (!sim.State.Buildings.TryGetValue(boat.Id, out var b) || b.Status != ProductionStatus.Producing || !Look(sim, b, boat)
            || Plan(sim, b, boat, false) is not { Trip: { } trip, Home: { } home })
        {
            // He is at the landing.
            (boat.Now, boat.Last, boat.Ship) = (default, default, 0);
            return;
        }
        var at = FishingTrips.At(sim, b, trip);
        var away = Length(at.X - home.X, at.Y - home.Y);
        // He leaves and reaches the landing on his route, whoever comes along.
        var limit = Math.Clamp(0.6 * (away - 0.6), 0, Most);
        var (tx, ty) = limit > 0 ? Wanted(boat, at.X, at.Y) : (0, 0);
        if (tx != 0 || ty != 0) (tx, ty) = OverWater(sim, b, boat, trip, at, tx, ty, limit);
        var now = boat.Now;
        if (boat.Fresh)
        {
            boat.Fresh = false;
            boat.Last = boat.Now = new BoatOffset(tx, ty, 0, 0, 0);
            return;
        }
        // Gathers speed, glides and slows down in front of the place where it wants to be.
        var (dx, dy) = (tx - now.X, ty - now.Y);
        var left = Length(dx, dy);
        var beside = Length(now.X, now.Y);
        var most = Length(tx, ty) >= beside || beside > limit ? Speed : BackSpeed;
        var speed = Math.Min(most, Math.Min(Math.Sqrt(Pull * left), 3 * left));
        var (vx, vy) = left > 0 ? (dx / left * speed, dy / left * speed) : (0, 0);
        var (ax, ay) = (vx - now.SpeedX, vy - now.SpeedY);
        var change = Length(ax, ay);
        if (change > Pull * Dt) (vx, vy) = (now.SpeedX + ax * (Pull * Dt / change), now.SpeedY + ay * (Pull * Dt / change));
        var (x, y) = (now.X + vx * Dt, now.Y + vy * Dt);
        if (left < 0.01 && Length(vx, vy) < 0.04) (x, y, vx, vy) = (tx, ty, 0, 0);
        // The last resort, close to the landing and to the shore.
        var hard = Math.Clamp(0.75 * (away - 0.2), 0, Most + 0.2);
        var size = Length(x, y);
        if (size > hard) (x, y, size) = (x * hard / size, y * hard / size, hard);
        var front = FishingTrips.Axes(boat.Facing).Front;
        while (size > 0)
        {
            var (hx, hy) = Heading(at, new BoatOffset(x, y, vx, vy, 0));
            if (FishingTrips.HullFree(sim, boat.Hut, front, at.X + x, at.Y + y, hx, hy)) break;
            var shorter = Math.Max(0, size - 0.03);
            (x, y, vx, vy, size) = (x * shorter / size, y * shorter / size, vx * 0.8, vy * 0.8, shorter);
        }
        if (size <= 0 && limit <= 0) (x, y, vx, vy) = (0, 0, 0, 0);
        var still = x == 0 && y == 0 && vx == 0 && vy == 0;
        if (still && tx == 0 && ty == 0) boat.Ship = 0;
        boat.Now = still ? default : new BoatOffset(x, y, vx, vy, now.Rowed + Length(vx, vy) * Dt);
    }

    /// <summary>Bow of a boat that rows aside: turned a bit to where it goes.</summary>
    public static (double X, double Y) Heading(in FishingMoment at, in BoatOffset aside)
    {
        var (x, y) = (at.DirX + 1.2 * aside.SpeedX, at.DirY + 1.2 * aside.SpeedY);
        var size = Length(x, y);
        return (x / size, y / size);
    }

    /// <summary>Offset with which the boat would be out of the way of all ships around. They add up, so between two ships it stays in the middle.</summary>
    private (double X, double Y) Wanted(Boat boat, double x, double y)
    {
        double sx = 0, sy = 0, strongest = 0;
        var (ship, side) = (0, 0);
        foreach (var i in Around(boat.Hut))
        {
            ref readonly var s = ref _ships[i];
            var (rx, ry) = (x - s.X, y - s.Y);
            var along = rx * s.DirX + ry * s.DirY;
            if (along < -s.Half - Astern || along > s.Half + s.Speed * Notice + 1) continue;
            var across = ry * s.DirX - rx * s.DirY;
            var clear = s.Beam / 2 + Gap + FishingTrips.HalfLength;
            if (Math.Abs(across) >= clear) continue;
            // 1 beside the ship and close in front of it, fading out behind it and far ahead.
            var (soon, late) = (s.Half + s.Speed * Serious + 0.5, s.Half + s.Speed * Notice + 1);
            var weight = along < -s.Half ? 1 + (along + s.Half) / Astern : along > soon ? (late - along) / (late - soon) : 1;
            // To the side on which it is already. It changes its mind only if it is clearly on the other one.
            var shown = across + boat.Now.Y * s.DirX - boat.Now.X * s.DirY;
            var to = boat.Ship == s.Id && Math.Abs(shown) < 0.5 ? boat.Side : Math.Abs(shown) < 1e-6 ? boat.Id % 2 == 0 ? 1 : -1 : shown > 0 ? 1 : -1;
            var push = (to * clear - across) * weight;
            sx -= push * s.DirY;
            sy += push * s.DirX;
            if (weight <= strongest) continue;
            (strongest, ship, side) = (weight, s.Id, to);
        }
        if (ship != 0) (boat.Ship, boat.Side) = (ship, side);
        return (sx, sy);
    }

    /// <summary>Shortens an offset until it leads over free water, now and in a second.</summary>
    private static (double X, double Y) OverWater(GameSimulation sim, BuildingState b, Boat boat, FishingTrip trip, in FishingMoment at, double x, double y, double limit)
    {
        var size = Length(x, y);
        if (size > limit) (x, y) = (x * limit / size, y * limit / size);
        var soon = FishingTrips.At(sim, b, trip, -SimConstants.TicksPerSecond);
        for (var part = 4; part > 0; part--)
        {
            var (px, py) = (x * part / 4, y * part / 4);
            if (Wide(at.X + px, at.Y + py) && Wide(soon.X + px, soon.Y + py)) return (px, py);
        }
        return (0, 0);

        bool Wide(double cx, double cy)
        {
            const double around = 0.36;
            return Water(cx - around, cy - around) && Water(cx + around, cy - around) && Water(cx - around, cy + around) && Water(cx + around, cy + around);
        }

        bool Water(double wx, double wy) => FishingTrips.Open(sim, (int)Math.Floor(wx), (int)Math.Floor(wy));
    }

    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
}
