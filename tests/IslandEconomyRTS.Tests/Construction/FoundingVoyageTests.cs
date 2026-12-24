using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>DD-109: founding out of range sends the ship to the site, where it founds on its own.</summary>
public class FoundingVoyageTests
{
    private const double FarX = 85.5;

    /// <summary>Quick Play with player 1's ship east of west_isle, out of founding range of <see cref="Sites.TradingPost"/>.</summary>
    private static (GameSimulation Sim, ShipState Ship) Far()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        ship.X = FarX;
        Assert.True(sim.Map.IsWater(new TilePos((int)ship.X, (int)ship.Y)));
        Assert.False(PlacementCheck.InFoundingRange(sim, ship, Sites.TradingPost, Sites.TradingPostRotation));
        return (sim, ship);
    }

    private static FoundSettlementCommand Found(ShipState ship) => new(ship.Id, Sites.TradingPost, Sites.TradingPostRotation);

    private static void SetSail(GameSimulation sim, ShipState ship)
    {
        Sea.Ok(sim, 1, Found(ship));
        Assert.Equal(ShipOrderKind.FoundSettlement, ship.Orders.Single().Kind);
        Assert.Empty(sim.State.Settlements);
        for (var i = 0; i < 25; i++) sim.Tick();
        Assert.True(ship.X < FarX);
        Assert.Empty(sim.State.Settlements);
    }

    private static bool Settled(GameSimulation sim) => sim.State.Settlements.Values.Any(s => s.OwnerId == 1);

    /// <summary>Runs until the voyage is over and returns the notification about its failure, if any.</summary>
    private static SimEvent? RunVoyage(GameSimulation sim, ShipState ship)
    {
        SimEvent? failure = null;
        for (var i = 0; i < 3000 && ship.Orders.Any(o => o.Kind == ShipOrderKind.FoundSettlement); i++)
        {
            sim.Tick();
            failure ??= sim.PendingEvents.FirstOrDefault(e => e.Type == SimEventType.Notification && e.CommandType == nameof(FoundSettlementCommand));
        }
        Assert.DoesNotContain(ship.Orders, o => o.Kind == ShipOrderKind.FoundSettlement);
        return failure;
    }

    [Fact]
    public void Ship_sails_into_range_and_founds()
    {
        var (sim, ship) = Far();
        SetSail(sim, ship);
        Assert.Equal(80, ship.CargoAmount("wood")); // nothing is paid or reserved on the way
        Assert.Null(RunVoyage(sim, ship));

        var s = Sites.Settlement(sim);
        Assert.Equal(Sites.TradingPost, sim.State.Buildings[s.TradingPostBuildingId].Origin);
        Assert.Equal(100, sim.State.Players[1].Finance.Lifetime.Construction);
        Assert.Equal(80 - 6, s.GetAmount("wood") + ship.CargoAmount("wood"));
        Assert.True(PlacementCheck.InFoundingRange(sim, ship, Sites.TradingPost, Sites.TradingPostRotation));
        Assert.Empty(ship.Orders);
    }

    [Fact]
    public void Another_order_cancels_the_voyage()
    {
        foreach (var order in new Func<ShipState, IGameCommand>[] { s => new MoveShipCommand([s.Id], FarX, 42.5), s => new StopShipCommand([s.Id]) })
        {
            var (sim, ship) = Far();
            SetSail(sim, ship);
            Sea.Ok(sim, 1, order(ship));
            Assert.DoesNotContain(ship.Orders, o => o.Kind == ShipOrderKind.FoundSettlement);
            for (var i = 0; i < 1000; i++) sim.Tick();
            Assert.False(Settled(sim));
        }
    }

    [Fact]
    public void Founding_elsewhere_replaces_the_voyage()
    {
        var (sim, ship) = Far();
        SetSail(sim, ship);
        // Out of range: the new site takes over.
        Sea.Ok(sim, 1, new FoundSettlementCommand(ship.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation));
        Assert.Equal(Sites.SouthTradingPost, ship.Orders.Single().Site);
        // In range: founds at once and forgets the voyage.
        (ship.X, ship.Y) = (64.5, 42.5);
        Sea.Ok(sim, 1, Found(ship));
        Assert.True(Settled(sim));
        Assert.Empty(ship.Orders);
    }

    [Fact]
    public void Queued_order_continues_after_founding()
    {
        var (sim, ship) = Far();
        SetSail(sim, ship);
        Sea.Ok(sim, 1, new QueueShipCommand([ship.Id], FarX, 42.5));
        Assert.Equal(2, ship.Orders.Count);
        Assert.Null(RunVoyage(sim, ship));
        Assert.True(Settled(sim));
        Assert.Equal(ShipOrderKind.Move, ship.Orders.Single().Kind);
        Assert.True(Sea.RunUntil(sim, () => ship.Orders.Count == 0, 3000));
        Assert.InRange(ship.X, FarX - 1, FarX + 1);
    }

    [Fact]
    public void Missing_goods_or_coins_are_rejected_out_of_range()
    {
        var (sim, ship) = Far();
        Sea.Ok(sim, 1, new MoveShipCommand([ship.Id], FarX + 5, 42.5));
        foreach (var slot in ship.Cargo) if (slot.Resource == "tools") slot.Amount = 2;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, Found(ship)).Reason);
        sim.State.Players[1].Treasury = 99;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, Found(ship)).Reason);
        Assert.Equal(ShipOrderKind.Move, ship.Orders.Single().Kind);
    }

    [Fact]
    public void Site_taken_on_the_way_ends_the_voyage_early()
    {
        var (sim, ship) = Far();
        SetSail(sim, ship);
        var rival = Sites.Ship(sim, 2);
        (rival.X, rival.Y) = (64.5, 42.5);
        Sea.Ok(sim, 2, new FoundSettlementCommand(rival.Id, Sites.TradingPost, Sites.TradingPostRotation));
        var failure = RunVoyage(sim, ship);
        Assert.NotNull(failure);
        Assert.Equal(1, failure.PlayerId);
        Assert.Equal(ship.Id, failure.EntityId);
        Assert.False(Settled(sim));
        Assert.False(PlacementCheck.InFoundingRange(sim, ship, Sites.TradingPost, Sites.TradingPostRotation));
    }

    [Fact]
    public void Cargo_lost_on_the_way_is_reported_on_arrival()
    {
        var (sim, ship) = Far();
        SetSail(sim, ship);
        foreach (var slot in ship.Cargo) (slot.Resource, slot.Amount) = (null, 0);
        Assert.Equal(CommandRejectReason.InsufficientResources, RunVoyage(sim, ship)?.Reason);
        Assert.False(Settled(sim));
        Assert.True(PlacementCheck.InFoundingRange(sim, ship, Sites.TradingPost, Sites.TradingPostRotation));
    }

    [Fact]
    public void Site_without_a_water_way_is_unreachable()
    {
        var (sim, ship) = Far();
        (ship.X, ship.Y) = (40.5, 42.5); // inland, no open water near the ship
        Assert.Equal(CommandRejectReason.Unreachable, sim.ExecuteNow(1, Found(ship)).Reason);
        Assert.Empty(ship.Orders);
    }

    [Fact]
    public void Voyage_continues_after_loading()
    {
        var (sim, ship) = Far();
        SetSail(sim, ship);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        for (var i = 0; i < 1000; i++) { sim.Tick(); loaded.Tick(); }
        Assert.True(Settled(loaded));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Guest_voyage_replays_identically()
    {
        using var wire = new InProcessTransport();
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(true));
        var ship = Sites.Ship(sim, 2);
        (ship.X, ship.Y) = (FarX, 42.5);
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        using var guest = new ClientSession(InProcessTransport.ConnectClient(wire, 1002),
            new ClientSessionOptions { Content = TestUtil.Content, ContentHash = TestUtil.Content.ContentHash });
        guest.Poll();
        host.Poll();
        guest.Poll();
        guest.SubmitCommand(Found(ship));
        host.Poll();
        for (var i = 0; i < 1000; i++)
        {
            host.TickOnce();
            guest.Poll();
            host.Poll();
        }
        Assert.Equal(new[] { true }, guest.DrainCommandAcks().Select(a => a.Success));
        Assert.Contains(host.Simulation.State.Settlements.Values, s => s.OwnerId == 2);
        Assert.Equal(0, guest.ResyncRequests);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(host.Simulation.State), SaveGameSerializer.SerializeStateJson(guest.Replica!.State));
    }
}
