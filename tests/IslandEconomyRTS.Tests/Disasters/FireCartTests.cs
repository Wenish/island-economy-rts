using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Disasters;

/// <summary>DD-129: the fire cart goes from fire to fire, works at each one for fireExtinguishSeconds while the fire holds
/// still, and drives home only when no fire is left. Layout as in <see cref="FireTests"/> (road column x=55).</summary>
public sealed class FireCartTests
{
    private const int Limit = 4000;

    /// <summary>Ticks once and checks that the cart moves at most one step: it never jumps while it is out.</summary>
    private static FireCartWalker? Tick(GameSimulation sim, BuildingState station)
    {
        var before = FireRules.GetFireCart(sim, station);
        sim.Tick();
        var now = FireRules.GetFireCart(sim, station);
        if (before is null || now is null) return now;
        Assert.InRange(Math.Abs(now.X - before.X) + Math.Abs(now.Y - before.Y), 0, 1.0 / CarrierRules.StepTicks(sim) + 1e-9);
        // The picture at the start of the tick is where the last one ended.
        var drawn = FireRules.GetFireCart(sim, station, 1)!;
        Assert.InRange(Math.Abs(drawn.X - before.X) + Math.Abs(drawn.Y - before.Y), 0, 1e-9);
        return now;
    }

    private static void RunUntil(GameSimulation sim, BuildingState station, Func<FireCartWalker?, bool> done)
    {
        for (var i = 0; i < Limit; i++)
            if (done(Tick(sim, station))) return;
        Assert.Fail("the fire cart did not get there");
    }

    private static (GameSimulation Sim, BuildingState Station, BuildingState Near, BuildingState Far) Town()
    {
        var sim = Eco.WithRoads();
        var station = Eco.Force(sim, "fire_station", Eco.Chapel);
        return (sim, station, Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[2]), Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[5]));
    }

    [Fact]
    public void Cart_GoesFromFireToFire_ThenHome()
    {
        var (sim, station, near, far) = Town();
        Assert.True(FireRules.Ignite(sim, far));
        Assert.True(FireRules.Ignite(sim, near));
        RunUntil(sim, station, c => c is { Extinguishing: true });
        Assert.Equal(near.Id, station.FireCartTargetId);
        RunUntil(sim, station, _ => near.FireTicks == 0);
        Assert.True(far.FireTicks > 0);
        RunUntil(sim, station, c =>
        {
            if (far.FireTicks == 0) return true;
            Assert.True(c is { Returning: false } && c.TargetId == far.Id, "the cart must go straight to the next fire");
            return false;
        });
        Assert.False(near.IsRuin || far.IsRuin);
        Assert.True(station.FireCartReturning);

        // The whole way home, along the road to the station.
        var last = FireRules.GetFireCart(sim, station)!;
        RunUntil(sim, station, c =>
        {
            last = c ?? last;
            return c is null;
        });
        Assert.InRange(last.Y, station.Origin.Y - 1, station.Origin.Y + 3);
    }

    [Fact]
    public void Cart_OnTheWayHome_TakesANewFire()
    {
        var (sim, station, near, far) = Town();
        Assert.True(FireRules.Ignite(sim, near));
        RunUntil(sim, station, c => c is { Returning: true });
        for (var i = 0; i < CarrierRules.StepTicks(sim) + 5; i++) Tick(sim, station); // between two tiles
        Assert.True(station.FireCartReturning);
        Assert.True(FireRules.Ignite(sim, far));
        for (var i = 0; i < CarrierRules.StepTicks(sim); i++) Assert.NotNull(Tick(sim, station));
        Assert.False(station.FireCartReturning);
        Assert.Equal(far.Id, station.FireCartTargetId);
        RunUntil(sim, station, c =>
        {
            Assert.NotNull(c);
            return far.FireTicks == 0;
        });
        Assert.False(far.IsRuin);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Extinguishing_TakesItsTime_AndTheFireHoldsStill(bool nearlyBurntDown)
    {
        var (sim, station, house, _) = Town();
        var neighbour = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[3]);
        Assert.True(FireRules.Ignite(sim, house));
        RunUntil(sim, station, c => c is { Extinguishing: true });
        // One tick before it would spread or burn down.
        var age = (nearlyBurntDown ? FireRules.BurnDownTicks(sim) : FireRules.SpreadTicks(sim)) - 1;
        house.FireTicks = age;
        neighbour.FireTicks = 0;
        var at = FireRules.GetFireCart(sim, station)!;
        for (var i = 1; i < FireRules.ExtinguishTicks(sim); i++)
        {
            Assert.Equal(at, Tick(sim, station));
            Assert.Equal(age, house.FireTicks);
            Assert.Equal(ProductionStatus.Burning, house.Status);
        }
        Tick(sim, station);
        Assert.Equal(0, house.FireTicks);
        Assert.False(house.IsRuin);
        Assert.Equal(0, neighbour.FireTicks);
        Assert.Equal(SimTime.SecondsToTicks(5), FireRules.ExtinguishTicks(sim));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TargetDemolished_CartGoesOnToTheNextFire(bool atWork)
    {
        var (sim, station, near, far) = Town();
        Assert.True(FireRules.Ignite(sim, near));
        Assert.True(FireRules.Ignite(sim, far));
        RunUntil(sim, station, c => c is not null && c.Extinguishing == atWork);
        if (!atWork)
            for (var i = 0; i < 5; i++) Tick(sim, station);
        Eco.Ok(sim, new DemolishBuildingCommand(near.Id));
        RunUntil(sim, station, c =>
        {
            if (far.FireTicks == 0) return true;
            Assert.True(c is { Returning: false }, "the cart must go on to the other fire");
            return false;
        });
        Assert.False(far.IsRuin);
    }

    [Fact]
    public void TargetDemolished_WithoutAnotherFire_CartGoesHome()
    {
        var (sim, station, near, _) = Town();
        Assert.True(FireRules.Ignite(sim, near));
        RunUntil(sim, station, c => c is not null);
        for (var i = 0; i < CarrierRules.StepTicks(sim) + 5; i++) Tick(sim, station);
        Eco.Ok(sim, new DemolishBuildingCommand(near.Id));
        RunUntil(sim, station, c => c is { Returning: true });
        RunUntil(sim, station, c => c is null);
    }

    [Fact]
    public void RoadCut_WhileExtinguishing_TheFireGoesOn()
    {
        var (sim, station, house, _) = Town();
        Assert.True(FireRules.Ignite(sim, house));
        RunUntil(sim, station, c => c is { Extinguishing: true });
        var age = house.FireTicks;
        Eco.Ok(sim, new RemoveRoadCommand([station.FireCartPath![1]]));
        sim.Tick();
        Assert.Null(station.FireCartPath);
        Assert.Equal(0, station.FireCartWorkTicks);
        sim.RunTicks(FireRules.BurnDownTicks(sim) - age);
        Assert.True(house.IsRuin);
    }

    [Fact]
    public void TwoStations_NeverShareAFire()
    {
        var (sim, first, near, far) = Town();
        var second = Eco.Force(sim, "fire_station", Eco.RightResidences[1]);
        Assert.True(FireRules.Ignite(sim, near));
        Assert.True(FireRules.Ignite(sim, far));
        for (var i = 0; i < Limit && near.FireTicks + far.FireTicks > 0; i++)
        {
            sim.Tick();
            if (first.FireCartTargetId != 0) Assert.NotEqual(first.FireCartTargetId, second.FireCartTargetId);
        }
        Assert.False(near.IsRuin || far.IsRuin);
        Assert.Equal(2, sim.DrainEvents().Where(e => e.Type == SimEventType.FireExtinguished).Select(e => e.Value).Distinct().Count());
    }

    [Fact]
    public void SaveWhileExtinguishing_ContinuesIdentically()
    {
        var (sim, station, near, far) = Town();
        Assert.True(FireRules.Ignite(sim, near));
        Assert.True(FireRules.Ignite(sim, far));
        RunUntil(sim, station, c => c is { Extinguishing: true });
        sim.RunTicks(10);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(11, loaded.State.Buildings[station.Id].FireCartWorkTicks);
        sim.RunTicks(SimTime.SecondsToTicks(60));
        loaded.RunTicks(SimTime.SecondsToTicks(60));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.False(near.IsRuin || far.IsRuin);
    }
}
