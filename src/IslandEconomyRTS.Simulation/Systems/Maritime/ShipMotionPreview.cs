using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Maritime;

public readonly record struct ShipPose(double X, double Y, double Rotation);

/// <summary>Detached motion only. No path requests, gameplay ticks, events or changes to snapshot ships.</summary>
public sealed class ShipMotionPreview
{
    private readonly ShipDefinition _definition;
    private readonly ShipState _copy;
    public int Id => _copy.Id;
    public ShipPose Pose => new(_copy.X, _copy.Y, _copy.Rotation);

    private ShipMotionPreview(GameSimulation sim, ShipState source)
    {
        _definition = sim.Content.GetShip(source.DefId);
        _copy = new ShipState { Id = source.Id, OwnerId = source.OwnerId, DefId = source.DefId };
        Reset(source);
    }

    public void Reset(ShipState source)
    {
        _copy.X = source.X;
        _copy.Y = source.Y;
        _copy.Speed = source.Speed;
        _copy.Rotation = source.Rotation;
        _copy.DockedAtId = source.DockedAtId;
        _copy.Activity = source.Activity;
        _copy.PathRequested = source.PathRequested;
        _copy.PathIndex = source.PathIndex;
        _copy.Path.Clear();
        _copy.Path.AddRange(source.Path);
        _copy.Orders.Clear();
        // Step mutates the detached list, and the target position of an order that follows a ship.
        foreach (var o in source.Orders)
            _copy.Orders.Add(o.Kind is ShipOrderKind.AttackShip or ShipOrderKind.Pursue
                ? new ShipOrder { Kind = o.Kind, TargetId = o.TargetId, TargetX = o.TargetX, TargetY = o.TargetY } : o);
        _copy.Cargo.Clear();
        foreach (var slot in source.Cargo) _copy.Cargo.Add(new CargoSlot { Resource = slot.Resource, Amount = slot.Amount });
    }

    public void Step(GameSimulation sim, WaterNavigation navigation) =>
        ShipMovementSystem.Step(sim, navigation, _copy, _definition);

    // A second order may arrive before any snapshot includes the first. Preserve visual momentum.
    public void ContinueFrom(ShipMotionPreview previous, ShipPose displayed)
    {
        _copy.X = displayed.X;
        _copy.Y = displayed.Y;
        _copy.Rotation = displayed.Rotation;
        _copy.Speed = previous._copy.Speed;
    }

    public static IEnumerable<ShipMotionPreview> Create(GameSimulation sim, int player, IGameCommand command)
    {
        var plan = new List<(ShipState Ship, ShipOrder Order)>();
        var result = command switch
        {
            MoveShipCommand m => ShipOrderPlanner.Plan(sim, player, m.ShipIds, m.X, m.Y, m.DockAtId, m.Formation, plan),
            QueueShipCommand q => ShipOrderPlanner.Plan(sim, player, q.ShipIds, q.X, q.Y, q.DockAtId, q.Formation, plan),
            AttackMoveShipsCommand a => ShipOrderPlanner.Plan(sim, player, a.ShipIds, a.X, a.Y, 0, a.Formation, plan),
            StopShipCommand stop => stop.Validate(sim, player),
            _ => throw new ArgumentException("Expected a ship movement command", nameof(command))
        };
        if (!result.Success) yield break;
        if (command is StopShipCommand halt)
        {
            foreach (var id in halt.ShipIds)
            {
                var preview = new ShipMotionPreview(sim, sim.State.Ships[id]);
                MaritimeRules.StopShip(preview._copy, manual: true);
                yield return preview;
            }
        }
        foreach (var (ship, order) in plan)
        {
            if (command is QueueShipCommand or AttackMoveShipsCommand { Queue: true } && ship.Orders.Count > 0 && !ship.Orders[0].FromRoute) continue;
            var preview = new ShipMotionPreview(sim, ship);
            // As on a pending path tick, steer towards the target until the host supplies the waypoints.
            MaritimeRules.IssueOrder(sim, preview._copy, order, append: false);
            yield return preview;
        }
    }
}
