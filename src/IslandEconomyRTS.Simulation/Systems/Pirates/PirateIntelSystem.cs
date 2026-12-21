using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 pipeline step after the pirate ships, once per second: player intel (see
/// <see cref="PirateIntelRules"/>) and removal of expired tributes and contracts. Crews in list order, players and
/// entities in ascending id.
/// <list type="bullet">
/// <item>Rumor: a living ship of an active crew within behaviour.sightRadius of an own ship, of an own firing tower's
/// footprint or of an own Trading Post's footprint.</item>
/// <item>Known: an own ship whose tile lies within intel.surveyRadius of a tile of the nest island (ships farther than
/// survey radius from the circle around the revier's bounding box, <see cref="PirateIntelRules.RevierCircle"/>, are
/// skipped; old saves without an island list: revier radius + survey radius from the nest Kontor).</item>
/// </list></summary>
public sealed class PirateIntelSystem : ISimulationSystem
{
    private readonly List<(BuildingState Building, Content.BuildingDefinition Def)> _observers = [];

    public string Name => "PirateIntel";

    public void Update(GameSimulation sim)
    {
        var state = sim.State;
        if (!state.Match.PiratesEnabled || state.PirateCrews.Count == 0 || !SimTime.IsDue(state.Tick, SimConstants.TicksPerSecond)) return;
        PruneAgreements(state);
        _observers.Clear();
        var collected = false;
        foreach (var crew in state.PirateCrews)
        {
            if (crew.Status != PirateCrewStatus.Active || !crew.HasRevier) continue;
            if (!collected) { CollectObservers(sim); collected = true; }
            Sightings(sim, crew);
            Surveys(sim, crew);
        }
    }

    private static void PruneAgreements(GameState state)
    {
        foreach (var crew in state.PirateCrews)
        {
            crew.Tributes.RemoveAll(t => t.ExpiresTick <= state.Tick);
            crew.Contracts.RemoveAll(c => c.ExpiresTick <= state.Tick);
        }
    }

    private void CollectObservers(GameSimulation sim)
    {
        var state = sim.State;
        foreach (var b in state.Buildings.Values)
        {
            if (b.IsRuin || b.Construction != ConstructionState.Completed || !state.Players.ContainsKey(b.OwnerId)) continue;
            if (sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var kontor = state.Settlements.TryGetValue(b.SettlementId, out var s) && s.TradingPostBuildingId == b.Id;
            if (kontor || def.Defense is { CanFire: true }) _observers.Add((b, def));
        }
    }

    private void Sightings(GameSimulation sim, PirateCrewState crew)
    {
        var state = sim.State;
        var sight = sim.Content.Pirates.Behaviour.SightRadius;
        var sightSq = sight * sight;
        List<ShipState>? pirates = null;
        foreach (var s in state.Ships.Values)
            if (s.OwnerId == crew.Id && s.Health > 0) (pirates ??= []).Add(s);
        if (pirates is null) return;

        foreach (var player in state.Players.Values)
        {
            if (PirateIntelRules.Get(player, crew.Id) is not null) continue;
            if (Sees(player.Id)) PirateIntelRules.NoteSighting(sim, player.Id, crew.Id);
        }

        bool Sees(int playerId)
        {
            foreach (var own in state.Ships.Values)
            {
                if (own.OwnerId != playerId || own.Health <= 0) continue;
                foreach (var p in pirates)
                {
                    var dx = p.X - own.X;
                    var dy = p.Y - own.Y;
                    if (dx * dx + dy * dy <= sightSq) return true;
                }
            }
            foreach (var (b, def) in _observers)
            {
                if (b.OwnerId != playerId) continue;
                foreach (var p in pirates)
                    if (FleetRules.DistanceToFootprint(p, b, def) <= sight) return true;
            }
            return false;
        }
    }

    private static void Surveys(GameSimulation sim, PirateCrewState crew)
    {
        var state = sim.State;
        if (PirateNestRules.NestSettlement(state, crew) is not { } nest || !state.Buildings.TryGetValue(crew.NestBuildingId, out var kontor)
            || sim.Content.FindBuilding(kontor.DefId) is not { } kontorDef)
            return;
        var map = sim.Map;
        var islandIndex = map.GetIslandIndex(nest.IslandId);
        if (islandIndex < 0) return;
        var radius = (int)Math.Ceiling(sim.Content.Pirates.Intel.SurveyRadius);
        var radiusSq = sim.Content.Pirates.Intel.SurveyRadius * sim.Content.Pirates.Intel.SurveyRadius;
        var (cx, cy, revier) = PirateIntelRules.RevierCircle(sim, crew);
        var reach = revier + radius;
        foreach (var player in state.Players.Values)
        {
            if (PirateIntelRules.Get(player, crew.Id) is { Level: PirateIntelLevel.Known }) continue;
            foreach (var ship in state.Ships.Values)
            {
                if (ship.OwnerId != player.Id || ship.Health <= 0) continue;
                if (crew.RevierIslands is null ? FleetRules.DistanceToFootprint(ship, kontor, kontorDef) > reach
                        : (ship.X - cx) * (ship.X - cx) + (ship.Y - cy) * (ship.Y - cy) > reach * reach) continue;
                if (!NearIsland(map, WaterNavigation.TileAt(ship.X, ship.Y), islandIndex, radius, radiusSq)) continue;
                PirateIntelRules.MarkKnown(sim, player.Id, crew.Id);
                break;
            }
        }
    }

    private static bool NearIsland(TileMap map, TilePos centre, int islandIndex, int radius, double radiusSq)
    {
        for (var dy = -radius; dy <= radius; dy++)
        for (var dx = -radius; dx <= radius; dx++)
        {
            if (dx * dx + dy * dy > radiusSq) continue;
            var t = centre.Offset(dx, dy);
            if (map.GetIslandIndex(t) == islandIndex) return true;
        }
        return false;
    }
}
