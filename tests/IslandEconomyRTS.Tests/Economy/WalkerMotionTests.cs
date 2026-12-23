using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-092: carts and carriers move at the pace of Anno 1602, and the client can draw walkers between two ticks without
/// gaps.</summary>
public class WalkerMotionTests
{
    private const int Frames = 4;

    /// <summary>Follows a walker for some trips in quarter ticks and returns the longest step and the number of turns.</summary>
    private static (double Longest, int Turns) Follow(GameSimulation sim, Func<double, (double X, double Y, bool Returning)?> at, int ticks)
    {
        double longest = 0;
        var turns = 0;
        (double X, double Y, bool Returning)? last = null;
        for (var i = 0; i < ticks; i++)
        {
            sim.Tick();
            for (var frame = 1; frame <= Frames; frame++)
            {
                var now = at(1 - frame / (double)Frames);
                // A delivery and the start of the next trip can share a tick, inside the building.
                if (now is { } n && last is { } l && !(l.Returning && !n.Returning))
                {
                    longest = Math.Max(longest, Math.Sqrt((n.X - l.X) * (n.X - l.X) + (n.Y - l.Y) * (n.Y - l.Y)));
                    if (n.Returning && !l.Returning) turns++;
                }
                last = now;
            }
        }
        return (longest, turns);
    }

    [Fact]
    public void Carrier_WalksWithoutGaps_AlsoWhereItTurns()
    {
        var sim = Eco.WithRoads();
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        Sites.Settlement(sim).Inventory["wool"] = 20;
        Assert.Equal(18, CarrierRules.StepTicks(sim)); // 1.1 tiles per second

        var (longest, turns) = Follow(sim, behind => CarrierRules.GetCarrier(sim, weaver, behind) is { } c ? (c.X, c.Y, c.Returning) : null, 1500);
        Assert.True(turns > 0);
        Assert.InRange(longest, 0.9 / 18 / Frames, 1.02 / 18 / Frames);
    }

    [Fact]
    public void Forester_WalksWithoutGaps()
    {
        var sim = Eco.WithRoads();
        var forester = Eco.Force(sim, "forester", Eco.Forester);
        Eco.PlantRipe(sim, forester, 3);

        var (longest, turns) = Follow(sim, behind => HarvestRules.GetWorker(sim, forester, behind) is { } w ? (w.X, w.Y, w.Returning) : null, 1500);
        Assert.True(turns > 0);
        Assert.InRange(longest, 0.9 / 20 / Frames, 1.02 / 20 / Frames);
    }

    [Fact]
    public void Cart_DrivesOneAndAHalfTilesPerSecondOnADirtRoad()
    {
        var sim = Eco.WithRoads();
        var sheep = Eco.Force(sim, "sheep_farm", Eco.SheepFarm);
        sheep.OutputStorage["wool"] = 4;
        CartState? cart = null;
        for (var i = 0; i < 100 && cart is null; i++)
        {
            sim.Tick();
            cart = sim.State.Carts.Values.FirstOrDefault(c => c.Activity == CartActivity.ToSource);
        }
        Assert.NotNull(cart);
        var (x, y) = (cart.X, cart.Y);
        sim.RunTicks(SimConstants.TicksPerSecond);
        Assert.Equal(1.5, Math.Abs(cart.X - x) + Math.Abs(cart.Y - y), 6);
    }
}
