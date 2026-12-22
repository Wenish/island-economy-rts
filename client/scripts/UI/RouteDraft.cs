using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Client-side editable copy of a trade route (presentation state). The editor changes the draft; saving
/// submits Create/UpdateTradeRouteCommand through <see cref="UiActions.SaveRoute"/>.</summary>
public sealed class RouteDraft
{
    public sealed class Instruction
    {
        public string Resource = "";
        public CargoAction Action;
        public int Amount;
        public int MinSourceStock;
        public int MaxDestinationStock;
    }

    public sealed class Stop
    {
        public RouteStopKind Kind;
        public int TargetId;
        public List<Instruction> Instructions = new();
    }

    // Mirrors the sim's route limits (validation stays in the sim; these only keep the editor sensible).
    public const int MinStops = 2;
    public const int MaxStops = 12;
    public const int MaxInstructionsPerStop = 8;
    public const int MaxNameLength = 40;

    /// <summary>0 = not created yet.</summary>
    public int RouteId;
    public string Name = "";
    /// <summary>DD-083: ships or market carts; fixed once the route exists.</summary>
    public TradeVehicle Vehicle;
    public List<Stop> Stops = new();
    public bool Dirty;

    public static RouteDraft From(TradeRouteState route) => new()
    {
        RouteId = route.Id,
        Name = route.Name,
        Vehicle = route.Vehicle,
        Stops = route.Stops.Select(s => new Stop
        {
            Kind = s.Kind,
            TargetId = s.TargetId,
            Instructions = s.Instructions.Select(i => new Instruction
            {
                Resource = i.Resource,
                Action = i.Action,
                Amount = i.Amount,
                MinSourceStock = i.MinSourceStock,
                MaxDestinationStock = i.MaxDestinationStock,
            }).ToList(),
        }).ToList(),
    };

    public void AddStop(RouteStopKind kind, int targetId)
    {
        if (Stops.Count >= MaxStops) return;
        Stops.Add(new Stop { Kind = kind, TargetId = targetId });
        Dirty = true;
    }

    public void RemoveStop(int index)
    {
        if (index < 0 || index >= Stops.Count) return;
        Stops.RemoveAt(index);
        Dirty = true;
    }

    /// <summary>Moves stop <paramref name="index"/> by <paramref name="delta"/> (−1 up, +1 down).</summary>
    public void MoveStop(int index, int delta)
    {
        var to = index + delta;
        if (index < 0 || index >= Stops.Count || to < 0 || to >= Stops.Count) return;
        (Stops[index], Stops[to]) = (Stops[to], Stops[index]);
        Dirty = true;
    }

    public Instruction? AddInstruction(int stopIndex, string resource, CargoAction action, int amount = 0, int minSource = 0, int maxDest = 0)
    {
        if (stopIndex < 0 || stopIndex >= Stops.Count) return null;
        var stop = Stops[stopIndex];
        if (stop.Instructions.Count >= MaxInstructionsPerStop) return null;
        var ins = new Instruction { Resource = resource, Action = action, Amount = amount, MinSourceStock = minSource, MaxDestinationStock = maxDest };
        stop.Instructions.Add(ins);
        Dirty = true;
        return ins;
    }

    public void RemoveInstruction(int stopIndex, int index)
    {
        if (stopIndex < 0 || stopIndex >= Stops.Count) return;
        var list = Stops[stopIndex].Instructions;
        if (index < 0 || index >= list.Count) return;
        list.RemoveAt(index);
        Dirty = true;
    }

    public IReadOnlyList<RouteStopSpec> ToSpecs() =>
        Stops.Select(s => new RouteStopSpec(s.Kind, s.TargetId,
            s.Instructions.Select(i => new CargoInstructionSpec(i.Resource, i.Action, i.Amount, i.MinSourceStock, i.MaxDestinationStock)).ToList())).ToList();
}
