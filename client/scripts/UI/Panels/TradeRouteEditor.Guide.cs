using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Beginner guide part of the route editor (DD-130): the next click for a route that brings goods home.</summary>
public sealed partial class TradeRouteEditor
{
    private readonly Dictionary<RouteDraft.Stop, Control> _addGood = [];
    private readonly Dictionary<RouteDraft.Instruction, Control> _goodButtons = [];
    private readonly Dictionary<RouteDraft.Instruction, SegmentedControl> _actionButtons = [];
    private readonly RevealOnce _reveal = new(), _popupReveal = new();
    private ScrollRegion _scroll = null!;
    private Dictionary<string, Control>? _popupRows;
    private ScrollContainer? _popupScroll;
    private RouteDraft.Instruction? _pickingFor;

    private static string StopKey(RouteStopKind kind, int id) => $"{kind}:{id}";
    private static string RouteKey(int id) => $"route:{id}";

    /// <summary>What to press next so that a ship loads every good of <paramref name="loads"/> on its island and unloads it at
    /// <paramref name="home"/>. <paramref name="ready"/>: saved route that does it and only lacks a ship, 0 for none. An empty label: the
    /// next click is not in this window.</summary>
    internal (Control? Control, string Label) NextForRoute(IReadOnlyList<(int Settlement, string Good)> loads, int home, int ready)
    {
        if (Draft is not { Vehicle: TradeVehicle.Ship } draft || ready != 0 && draft.RouteId != ready)
            return ready == 0 ? (_newRoute, "Start a new route") : PopupRow(RouteKey(ready)) is { } row ? (row, "Pick this route") : (_selector, "Open your routes");
        if (_awaitNewAbove >= 0) return default;
        foreach (var (settlement, good) in loads)
            if (NextAt(draft, settlement, good, CargoAction.Load, loads, home) is { } step) return step;
        foreach (var (_, good) in loads)
            if (NextAt(draft, home, good, CargoAction.Unload, loads, home) is { } step) return step;
        if (draft.Dirty) return (_save, "Save the route");
        return SelectedOwnShips().Count > 0 ? (_reveal.In(_scroll, _assign), "Put your ship on the route") : default;
    }

    /// <summary>The next click for one good at one stop, null once the draft has it.</summary>
    private (Control? Control, string Label)? NextAt(RouteDraft draft, int settlement, string good, CargoAction action,
        IReadOnlyList<(int Settlement, string Good)> loads, int home)
    {
        var place = FleetText.StopName(Sim, RouteStopKind.Settlement, settlement);
        var name = GameText.ResourceName(Sim, good);
        var stops = draft.Stops.Where(s => s.Kind == RouteStopKind.Settlement && s.TargetId == settlement).ToList();
        if (stops.Count == 0)
            return PopupRow(StopKey(RouteStopKind.Settlement, settlement)) is { } row ? (row, $"Now click {place}") : (_reveal.In(_scroll, _addStop), $"Add a stop at {place}");
        var instructions = stops.SelectMany(s => s.Instructions).ToList();
        if (instructions.Any(i => i.Resource == good && i.Action == action)) return null;
        if (instructions.Find(i => i.Resource == good) is { } turned && _actionButtons.TryGetValue(turned, out var segments))
            return (_reveal.In(_scroll, segments.Segments[action == CargoAction.Load ? 0 : 1]), action == CargoAction.Load ? "Switch to Load" : "Switch to Unload");
        // A line the player just added starts with any good. Lines of the saved route stay.
        var saved = Sim.State.TradeRoutes.GetValueOrDefault(draft.RouteId)?.Stops.Where(s => s.Kind == RouteStopKind.Settlement && s.TargetId == settlement)
            .SelectMany(s => s.Instructions).Select(i => (i.Resource, i.Action)).ToHashSet() ?? [];
        bool Wanted(RouteDraft.Instruction i) => i.Action == CargoAction.Load ? loads.Contains((settlement, i.Resource)) : settlement == home && loads.Any(l => l.Good == i.Resource);
        if (instructions.Find(i => !Wanted(i) && !saved.Contains((i.Resource, i.Action))) is { } fresh && _goodButtons.TryGetValue(fresh, out var button))
            return _pickingFor == fresh && PopupRow(good) is { } tile ? (tile, $"Now click {name}") : (_reveal.In(_scroll, button), $"Click here to pick {name}");
        return _addGood.TryGetValue(stops[0], out var add) ? (_reveal.In(_scroll, add), action == CargoAction.Load ? "Choose what to load" : "Choose what to unload") : null;
    }

    /// <summary>Row of the open list, the whole list while the player scrolled it away.</summary>
    private Control? PopupRow(string key)
    {
        if (_popup?.IsOpen != true || _popupRows is null || !_popupRows.TryGetValue(key, out var row) || !IsInstanceValid(row) || !row.IsVisibleInTree()) return null;
        return _popupScroll is null ? row : _popupReveal.In(_popupScroll, row) ?? _popupScroll;
    }
}
