using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>DD-132: remembers what the guide suggests, so it stays in place until it is built. A site is followed by the road it
/// still needs, and the next site only comes when the guide asks for one more or the player picks the building again.
/// <see cref="GuideSites"/> finds the places. Reads the simulation only and stays free of Godot.</summary>
public sealed class GuidePlan(Func<GameSimulation> sim, int player, GuideSites sites)
{
    private readonly PlacementPreview _scratch = new();
    private string _def = "";
    private int _settlement;

    /// <summary>Suggested sites nobody built on yet.</summary>
    private List<SitePlan> _open = [];

    /// <summary>What is left of the road for the buildings in <see cref="_waiting"/>.</summary>
    private readonly List<TilePos> _roads = [], _quays = [], _bridges = [];

    /// <summary>Buildings the road is for.</summary>
    private readonly List<int> _waiting = [];

    /// <summary>Highest building id looked at so far, newer ones were built since.</summary>
    private int _seen;

    /// <summary>The player built the suggested kind since he picked it.</summary>
    private bool _spent;

    /// <summary>Finds the places and remembers nothing.</summary>
    public GuideSites Sites { get; } = sites;

    private GameSimulation Sim => sim();

    /// <summary>The player picked a building himself: he may get a new site even if the guide asks for something else.</summary>
    public void Pick()
    {
        Match();
        _spent = false;
    }

    /// <summary>What to show while the player holds a building.</summary>
    /// <param name="defId">Building in hand.</param>
    /// <param name="s">Settlement to build in.</param>
    /// <param name="wanted">How many of this building the guide asks for right now, 0 for none. Only called when a new site is due.</param>
    public (IReadOnlyList<SitePlan> Sites, GuideRoad? Road) ForBuilding(string defId, SettlementState s, Func<int> wanted)
    {
        if (_def != defId || _settlement != s.Id) Start(defId, s);
        Match();
        CheckSites(s);
        var road = Rest(s);
        if (_open.Count > 0 && Sites.CanPay(defId, s)) return (_open.ToList(), road);
        road ??= Sites.Unconnected(s).Where(b => b.DefId == defId).Select(b => Keep(s, b)).FirstOrDefault(r => r is not null);
        // Sites the player cannot pay right now come back in the same place.
        if (road is not null || _open.Count > 0) return ([], road);
        var count = wanted();
        if (_spent && count == 0) return ([], null);
        _open = Sites.Suggest(defId, s, count).ToList();
        if (_open.Count > 0) _spent = false;
        return (_open.ToList(), null);
    }

    /// <summary>What to show while the player holds the road or quay tool.</summary>
    public GuideRoad? ForRoad(SettlementState s)
    {
        if (_settlement != s.Id) Start("", s);
        Match();
        CheckSites(s);
        return _waiting.Count > 0 && Rest(s) is { } rest ? rest
            : Sites.Unconnected(s).Select(b => Keep(s, b)).FirstOrDefault(r => r is not null);
    }

    private void Start(string defId, SettlementState s)
    {
        (_def, _settlement, _spent) = (defId, s.Id, false);
        _open = [];
        _waiting.Clear();
        ClearRoad();
        _seen = Sim.State.Buildings.Values.Select(b => b.Id).DefaultIfEmpty().Max();
    }

    private void ClearRoad()
    {
        _roads.Clear();
        _quays.Clear();
        _bridges.Clear();
    }

    /// <summary>Takes note of what the player built since the last look.</summary>
    private void Match()
    {
        if (_def.Length == 0) return;
        var seen = _seen;
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.Id <= seen) continue;
            _seen = Math.Max(_seen, b.Id);
            if (b.OwnerId != player || b.SettlementId != _settlement || b.DefId != _def) continue;
            _spent = true;
            if (_open.Find(p => p.Origin == b.Origin && Size(p.Rotation) == Size(b.Rotation)) is { } site)
            {
                _open.Remove(site);
                _waiting.Add(b.Id);
                _roads.AddRange(site.Roads);
                _quays.AddRange(site.Quays);
                _bridges.AddRange(site.Bridges);
            }
            // The player has found his own place. A group of houses goes on, the others are not needed any more.
            else if (b.Residence is null) _open.Clear();
        }
    }

    private (int W, int H) Size(int rotation)
    {
        var f = Sim.Content.GetBuilding(_def).Footprint;
        return Footprint.RotatedSize(f.Width, f.Height, rotation);
    }

    /// <summary>Drops the open sites once one of them does not work any more. They share their roads, so they go together.</summary>
    private void CheckSites(SettlementState s)
    {
        foreach (var site in _open) Trim(site.Roads, site.Quays, site.Bridges);
        if (!_open.TrueForAll(p => (PlacementCheck.CheckBuilding(Sim, player, p.BuildingId, p.Origin, p.Rotation, _scratch) || OnlyMissing(_scratch.PrimaryReason))
            && IsFree(p.Roads, p.Quays, p.Bridges))) _open.Clear();
    }

    /// <summary>What is left of the remembered road, null when nothing needs it.</summary>
    private GuideRoad? Rest(SettlementState s)
    {
        _waiting.RemoveAll(id => !Sim.State.Buildings.TryGetValue(id, out var b) || b.IsRuin || b.IsRoadConnected || !Sites.NeedsRoad(b));
        if (_waiting.Count == 0 && _open.Count == 0) ClearRoad();
        Trim(_roads, _quays, _bridges);
        if (!IsFree(_roads, _quays, _bridges)) ClearRoad();
        var left = _roads.Count + _quays.Count + _bridges.Count;
        if (_waiting.Count == 0) return null;
        var first = Sim.State.Buildings[_waiting[0]];
        // The player may lead the road another way. Once his own is the shorter one, the marks follow it.
        if (left == 0 || _waiting.Count == 1 && _open.Count == 0 && Sites.RoadTo(s, first) is { } other && Length(other) is > 0 and var length && length < left)
            return Keep(s, first);
        return new GuideRoad(first, _roads.ToList(), _quays.ToList(), _bridges.ToList());
    }

    /// <summary>Remembers the road to a building. Null when none can reach it or nothing is missing.</summary>
    private GuideRoad? Keep(SettlementState s, BuildingState b)
    {
        if (Sites.RoadTo(s, b) is not { } road || Length(road) == 0) return null;
        ClearRoad();
        _roads.AddRange(road.Roads);
        _quays.AddRange(road.Quays);
        _bridges.AddRange(road.Bridges);
        if (!_waiting.Contains(b.Id)) _waiting.Add(b.Id);
        return road;
    }

    private static int Length(GuideRoad road) => road.Roads.Count + road.Quays.Count + road.Bridges.Count;

    private void Trim(params List<TilePos>[] ways)
    {
        foreach (var way in ways) way.RemoveAll(t => Sim.Grid.RoadOwner(t) == player);
    }

    private bool IsFree(List<TilePos> roads, List<TilePos> quays, List<TilePos> bridges) =>
        IsFree(roads, RoadKind.Road) && IsFree(quays, RoadKind.Quay) && IsFree(bridges, RoadKind.Bridge);

    private bool IsFree(List<TilePos> tiles, RoadKind kind)
    {
        if (tiles.Count == 0) return true;
        PlacementCheck.CheckRoads(Sim, player, tiles, _scratch, kind);
        return _scratch.Items.All(i => i.IsValid || OnlyMissing(i.Reason));
    }

    /// <summary>The place is fine, the player only lacks coins or goods.</summary>
    private static bool OnlyMissing(CommandRejectReason reason) => reason is CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources;
}
