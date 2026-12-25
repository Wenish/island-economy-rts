using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-124: the way the hunter is shown on. It only reads the match.</summary>
public class HuntingTripTests
{
    private static readonly TilePos Site = new(53, 48);

    private static (GameSimulation Sim, BuildingState Lodge) Lodge()
    {
        var sim = Eco.WithRoads();
        var lodge = Eco.Force(sim, "hunting_lodge", Site);
        TilePos[] wood = [new(50, 47), new(50, 48), new(50, 49), new(51, 50), new(52, 51)];
        using (Eco.Unlocks(sim)) Eco.Ok(sim, new PlantCommand([.. wood], null));
        lodge.Status = ProductionStatus.Producing;
        return (sim, lodge);
    }

    [Fact]
    public void Trips_EndBesideTheWood_AndFitIntoTheCycle()
    {
        var (sim, lodge) = Lodge();
        var cycle = SimTime.SecondsToTicks(sim.Content.GetBuilding("hunting_lodge").Recipe!.CycleSeconds);
        var ends = new HashSet<TilePos>();
        for (var pick = 0; pick < 40; pick++)
        {
            var trip = HuntingTrips.Find(sim, lodge, pick);
            Assert.NotNull(trip);
            Assert.True(sim.Grid.HasTree(sim.Map.Index(trip.Target)));
            Assert.False(sim.Grid.HasTree(sim.Map.Index(trip.Path[^1])));
            Assert.Equal(1, Math.Abs(trip.Target.X - trip.Path[^1].X) + Math.Abs(trip.Target.Y - trip.Path[^1].Y));
            Assert.True(HuntingTrips.IsOpen(sim, lodge, trip));
            Assert.True(2 * HarvestRules.WalkTicks(trip.Path) + HuntingTrips.WorkTicks <= cycle);
            ends.Add(trip.Path[^1]);
        }
        Assert.True(ends.Count >= 3, "always the same place");
    }

    [Fact]
    public void Hunter_WalksOut_Shoots_AndIsHomeBeforeTheCycleEnds()
    {
        var (sim, lodge) = Lodge();
        var trip = HuntingTrips.Find(sim, lodge, 1)!;
        var walk = HarvestRules.WalkTicks(trip.Path);
        lodge.ProductionTicks = walk - 1;
        Assert.True(HuntingTrips.GetWorker(sim, lodge, trip) is { Extracting: false, Returning: false });
        lodge.ProductionTicks = walk;
        var there = HuntingTrips.GetWorker(sim, lodge, trip)!.Value;
        Assert.True(there.Extracting);
        Assert.Equal((trip.Path[^1].X + 0.5, trip.Path[^1].Y + 0.5), (there.X, there.Y));
        lodge.ProductionTicks = walk + HuntingTrips.WorkTicks;
        Assert.True(HuntingTrips.GetWorker(sim, lodge, trip) is { Extracting: false, Returning: true });
        lodge.ProductionTicks = 2 * walk + HuntingTrips.WorkTicks;
        Assert.Null(HuntingTrips.GetWorker(sim, lodge, trip));
        lodge.ProductionTicks = walk;
        lodge.Status = ProductionStatus.OutputFull;
        Assert.Null(HuntingTrips.GetWorker(sim, lodge, trip));
    }

    [Fact]
    public void LookingForATrip_ChangesNothing()
    {
        var (sim, lodge) = Lodge();
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        for (var pick = 0; pick < 5; pick++) HuntingTrips.Find(sim, lodge, pick);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
    }

    [Fact]
    public void NoWood_NoTrip()
    {
        var sim = Eco.WithRoads();
        var lodge = Eco.Force(sim, "hunting_lodge", new TilePos(53, 48));
        for (var y = 40; y < 58; y++)
        for (var x = 44; x < 64; x++)
            Assert.True(!HarvestRules.InReach(Math.Abs(x - 53), Math.Abs(y - 48), 5) || !sim.Grid.HasTree(sim.Map.Index(new TilePos(x, y))));
        Assert.Null(HuntingTrips.Find(sim, lodge, 3));
        Assert.Null(HuntingTrips.Find(sim, Eco.Force(sim, "forester", new TilePos(57, 48)), 3));
    }
}
