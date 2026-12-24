using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-099: one tile in the reach of a service building is enough.</summary>
public class ServiceReachTests
{
    /// <summary>The reach as the client draws it: tiles whose centre lies within the radius of the footprint centre.</summary>
    private static bool AnyTileInCircle(BuildingDefinition service, TilePos origin, int rotation, BuildingDefinition target, TilePos at, int targetRotation)
    {
        var (w, h) = Footprint.RotatedSize(service.Footprint.Width, service.Footprint.Height, rotation);
        var (tw, th) = Footprint.RotatedSize(target.Footprint.Width, target.Footprint.Height, targetRotation);
        for (var y = at.Y; y < at.Y + th; y++)
        for (var x = at.X; x < at.X + tw; x++)
        {
            var dx = x + 0.5 - (origin.X + w / 2.0);
            var dy = y + 0.5 - (origin.Y + h / 2.0);
            if (dx * dx + dy * dy <= service.ServiceRadius * service.ServiceRadius) return true;
        }
        return false;
    }

    private static bool CentreInCircle(BuildingDefinition service, TilePos origin, BuildingDefinition target, TilePos at)
    {
        var dx = at.X + target.Footprint.Width / 2.0 - origin.X - service.Footprint.Width / 2.0;
        var dy = at.Y + target.Footprint.Height / 2.0 - origin.Y - service.Footprint.Height / 2.0;
        return dx * dx + dy * dy <= service.ServiceRadius * service.ServiceRadius;
    }

    [Fact]
    public void EveryServiceBuilding_ReachesABuildingWithOneTileInTheDrawnArea()
    {
        var sim = Eco.WithRoads();
        var services = sim.Content.Buildings.Where(b => b.ServiceRadius > 0).ToList();
        Assert.True(services.Count >= 10);
        var origin = new TilePos(100, 100);
        foreach (var service in services)
        foreach (var target in sim.Content.Buildings.Where(b => b.IsResidence || b.Id == "tavern"))
        for (var rotation = 0; rotation < 2; rotation++)
        {
            var edge = service.ServiceRadius + 6;
            for (var dy = -edge; dy <= edge; dy++)
            for (var dx = -edge; dx <= edge; dx++)
            {
                var at = origin.Offset(dx, dy);
                Assert.Equal(AnyTileInCircle(service, origin, rotation, target, at, rotation),
                    ServiceReach.Touches(service, origin, rotation, target, at, rotation));
            }
        }
    }

    [Fact]
    public void House_TouchingTheReachWithItsEdge_IsServed()
    {
        var edgeCases = 0;
        for (var chapelY = 34; chapelY <= 38; chapelY++)
        {
            var sim = Eco.WithRoads();
            var chapel = Eco.Force(sim, "chapel", new TilePos(56, chapelY));
            var houses = Eco.LeftResidences.Select(p => Eco.Force(sim, "settler_residence", p)).ToList();
            var service = sim.Content.GetBuilding(chapel.DefId);
            var def = sim.Content.GetBuilding("settler_residence");
            var reached = new List<ReachedBuilding>();
            ServiceReach.Collect(sim, service, chapel, reached);
            sim.RunTicks(2 * SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds));
            foreach (var house in houses)
            {
                var expected = AnyTileInCircle(service, chapel.Origin, 0, def, house.Origin, 0);
                if (expected && !CentreInCircle(service, chapel.Origin, def, house.Origin)) edgeCases++;
                Assert.Equal(expected, PopulationRules.IsCovered(sim, house, "chapel"));
                // The population interval works with prepared providers and must agree.
                Assert.Equal(expected, PopulationRules.IsNeedMet(sim, house.Residence!, "chapel"));
                Assert.Equal(expected, reached.Contains(new ReachedBuilding(house.Id, true)));
            }
        }
        Assert.True(edgeCases > 0);
    }

    [Fact]
    public void Collect_WorksForAPreview_AndTellsHousesWithoutSharedRoadApart()
    {
        var sim = Eco.WithRoads();
        var connected = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        var isolated = Eco.Force(sim, "pioneer_residence", new TilePos(49, 40));
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        var ruin = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[1]);
        ruin.IsRuin = true;
        var def = sim.Content.GetBuilding("marketplace");
        var preview = new BuildingState { DefId = def.Id, Origin = Eco.Marketplace, OwnerId = 1, SettlementId = connected.SettlementId };
        var reached = new List<ReachedBuilding>();
        ServiceReach.Collect(sim, def, preview, reached);
        Assert.Equal([new ReachedBuilding(connected.Id, true), new ReachedBuilding(isolated.Id, false)], reached);

        // The fire station protects workshops too.
        var station = sim.Content.GetBuilding("fire_station");
        var beside = new TilePos(55 - station.Footprint.Width, Eco.Marketplace.Y); // touches the main road
        ServiceReach.Collect(sim, station, new BuildingState { DefId = station.Id, Origin = beside, OwnerId = 1, SettlementId = connected.SettlementId }, reached);
        Assert.Contains(new ReachedBuilding(weaver.Id, true), reached);
        Assert.Contains(new ReachedBuilding(connected.Id, true), reached);

        // Buildings without a service and other settlements reach nothing.
        ServiceReach.Collect(sim, sim.Content.GetBuilding("weaver"), weaver, reached);
        Assert.Empty(reached);
        preview.SettlementId = 0;
        ServiceReach.Collect(sim, def, preview, reached);
        Assert.Empty(reached);
    }
}
