using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-156 aiming and firing of cannonballs (units, ships, towers). The shooter leads a moving target in a straight line
/// with its current course and speed: a target that keeps both is hit in the middle, one that turns or stops can get away.
/// Balls of a broadside land next to each other across the line of fire. No random numbers.</summary>
public static class CannonballRules
{
    /// <summary>Ticks between two balls of a broadside.</summary>
    public const int BroadsideStaggerTicks = 2;
    /// <summary>Balls aimed at a building land at least this far (tiles) inside its footprint.</summary>
    public const double FootprintInset = 0.3;

    /// <summary>Who fires: owner, kind, entity id, unit type (units only) and position.</summary>
    public readonly record struct Shooter(int OwnerId, CannonSource Source, int Id, string? UnitDefId, double X, double Y);

    public static CannonballDefinition Definition(GameSimulation sim) => sim.Content.Military.Cannonball;

    /// <summary>Balls a broadside of this many mounted cannons consists of.</summary>
    public static int BroadsideBalls(GameSimulation sim, int cannons) =>
        Math.Clamp((cannons + 1) / 2, 1, Definition(sim).MaxBroadsideBalls);

    public static void FireAtUnit(GameSimulation sim, in Shooter shooter, UnitState target, int damage, int balls = 1)
    {
        var heading = target.Rotation * Math.PI / 180.0;
        Fire(sim, shooter, target.Id, target.X, target.Y, Math.Cos(heading) * target.Speed, Math.Sin(heading) * target.Speed, damage, balls, null);
    }

    public static void FireAtShip(GameSimulation sim, in Shooter shooter, ShipState target, int damage, int balls = 1) =>
        Fire(sim, shooter, target.Id, target.X, target.Y, Math.Cos(target.Rotation) * target.Speed, Math.Sin(target.Rotation) * target.Speed, damage, balls, null);

    public static void FireAtBuilding(GameSimulation sim, in Shooter shooter, BuildingState target, BuildingDefinition def, int damage, int balls = 1)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, target.Rotation);
        var area = (target.Origin.X + FootprintInset, target.Origin.Y + FootprintInset, target.Origin.X + w - FootprintInset, target.Origin.Y + h - FootprintInset);
        var (x, y) = LandCombatRules.NearestFootprintPoint(shooter.X, shooter.Y, target, def);
        Fire(sim, shooter, target.Id, x, y, 0, 0, damage, balls, area);
    }

    private static void Fire(GameSimulation sim, in Shooter shooter, int targetId, double x, double y, double vx, double vy, int damage, int balls,
        (double MinX, double MinY, double MaxX, double MaxY)? area)
    {
        const double dt = SimConstants.FixedDeltaSeconds;
        var state = sim.State;
        var def = Definition(sim);
        for (var i = 0; i < balls; i++)
        {
            var delay = i * BroadsideStaggerTicks;
            var flight = FlightTicks(def, UnitRules.Distance(shooter.X, shooter.Y, x, y));
            var (tx, ty) = (x, y);
            for (var step = 0; step < 3; step++)
            {
                (tx, ty) = (x + vx * (delay + flight) * dt, y + vy * (delay + flight) * dt);
                flight = FlightTicks(def, UnitRules.Distance(shooter.X, shooter.Y, tx, ty));
            }
            (tx, ty) = (x + vx * (delay + flight) * dt, y + vy * (delay + flight) * dt);

            var distance = UnitRules.Distance(shooter.X, shooter.Y, tx, ty);
            if (balls > 1 && distance > 1e-9)
            {
                var side = (2.0 * i / (balls - 1) - 1) * def.BroadsideSpread;
                (tx, ty) = (tx - (ty - shooter.Y) / distance * side, ty + (tx - shooter.X) / distance * side);
            }
            if (area is { } a) (tx, ty) = (Math.Clamp(tx, a.MinX, a.MaxX), Math.Clamp(ty, a.MinY, a.MaxY));

            var ball = new CannonballState
            {
                Id = state.AllocateEntityId(),
                OwnerId = shooter.OwnerId,
                Source = shooter.Source,
                ShooterId = shooter.Id,
                UnitDefId = shooter.UnitDefId,
                TargetId = targetId,
                Shot = i,
                Damage = damage * (i + 1) / balls - damage * i / balls,
                FromX = shooter.X,
                FromY = shooter.Y,
                ToX = tx,
                ToY = ty,
                LaunchTick = state.Tick + delay,
                ImpactTick = state.Tick + delay + flight,
            };
            state.Cannonballs[ball.Id] = ball;
        }
        sim.Emit(new SimEvent(state.Tick, SimEventType.CannonFired, shooter.OwnerId) { EntityId = shooter.Id, Value = targetId });
    }

    private static int FlightTicks(CannonballDefinition def, double distance) =>
        Math.Max(1, SimTime.SecondsToTicks(Math.Max(def.MinFlightSeconds, distance / def.Speed)));

    /// <summary>Distance from a point to the hull of a ship (rounded at bow and stern), below 0 inside.</summary>
    public static double DistanceToHull(GameSimulation sim, ShipState ship, double x, double y)
    {
        var def = sim.Content.GetShip(ship.DefId);
        var (dx, dy) = (x - ship.X, y - ship.Y);
        var (cos, sin) = (Math.Cos(ship.Rotation), Math.Sin(ship.Rotation));
        var half = (def.HullLength - def.HullBeam) / 2;
        var along = dx * cos + dy * sin;
        var across = dy * cos - dx * sin;
        return UnitRules.Distance(along, across, Math.Clamp(along, -half, half), 0) - def.HullBeam / 2;
    }

    /// <summary>Share of the damage at this distance (tiles) from the impact to the edge of what is hit: full in the middle, then
    /// falling evenly to the edge of the splash, 0 beyond.</summary>
    public static double DamageShare(CannonballDefinition def, double distance)
    {
        if (distance <= def.FullDamageRadius) return 1;
        if (distance > def.SplashRadius) return 0;
        return 1 - (1 - def.EdgeDamageFraction) * (distance - def.FullDamageRadius) / (def.SplashRadius - def.FullDamageRadius);
    }
}
