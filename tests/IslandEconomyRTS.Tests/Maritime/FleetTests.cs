using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-060: large ship and shipyard, fleet limit with harbour offices, load slowdown, repairs.</summary>
public class FleetTests(ITestOutputHelper output)
{
    /// <summary>Founded settlement with a completed, road-connected shipyard of the given kind at (56,45) (test setup
    /// bypasses the unlock) and plenty of goods and coins.</summary>
    private static (GameSimulation Sim, BuildingState Yard, SettlementState S) WithYard(string yardId = "small_shipyard")
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        var yard = ConstructionRules.CreateBuilding(sim, sim.Content.GetBuilding(yardId), 1, s.Id, new TilePos(56, 45), 0);
        Sea.Ok(sim, 1, new PlaceRoadCommand([new TilePos(57, 43), new TilePos(57, 44)]));
        Sites.CompleteAll(sim);
        sim.Tick();
        Assert.Equal(ConstructionState.Completed, yard.Construction);
        Assert.True(yard.IsRoadConnected);
        Stock(sim, s);
        return (sim, yard, s);
    }

    private static void Stock(GameSimulation sim, SettlementState s)
    {
        sim.State.Players[1].Treasury = 1_000_000;
        foreach (var good in new[] { "wood", "tools", "cloth", "bricks" }) s.Inventory[good] = 100;
    }

    /// <summary>Completed harbour office (test setup, no placement rules) on a distinct tile row.</summary>
    private static BuildingState AddOffice(GameSimulation sim, SettlementState s, int index, bool complete = true)
    {
        var def = sim.Content.GetBuilding("harbour_office");
        var b = ConstructionRules.CreateBuilding(sim, def, 1, s.Id, new TilePos(40 + 2 * index, 52), 0);
        if (complete) ConstructionRules.OnCompleted(sim, b, def);
        return b;
    }

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    [Fact]
    public void Content_defines_large_ship_yard_and_harbour_office()
    {
        var content = TestUtil.Content;
        var small = content.GetShip("small_trading_ship");
        var large = content.GetShip("large_trading_ship");
        Assert.Equal((6, 50), (large.CargoSlots, large.SlotCapacity));
        Assert.Equal(0.76, large.MaxSpeed / small.MaxSpeed, 2);
        Assert.Equal(1600, large.BuildCost.Coins);
        var yard = content.GetBuilding("large_shipyard");
        Assert.Equal((4, 4), (yard.Footprint.Width, yard.Footprint.Height));
        Assert.True(yard.RequiresCoast);
        Assert.Equal(["small_trading_ship", "large_trading_ship", "small_warship", "large_warship", "troop_transport"], yard.BuildableShips);
        Assert.Equal(("merchants", 500), (yard.Unlock!.TierId, yard.Unlock.MinResidents));
        Assert.Equal(4, content.GetBuilding("harbour_office").FleetLimitBonus);
        Assert.Equal(4, content.Balance.FleetLimitBase);
        Assert.Equal(20, content.Balance.FleetLimitMax);
    }

    [Fact]
    public void Fleet_limit_counts_ships_and_queued_orders_and_rejects_when_full()
    {
        var (sim, yard, s) = WithYard();
        Assert.Equal(4, FleetRules.FleetLimit(sim, 1));
        Assert.Equal(1, FleetRules.FleetCount(sim, 1));
        Sea.Spawn(sim, 1, 70.5, 42.5);
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, "small_trading_ship"));
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, "small_trading_ship"));
        Assert.Equal(4, FleetRules.FleetCount(sim, 1));
        var treasury = sim.State.Players[1].Treasury;
        var r = sim.ExecuteNow(1, new BuildShipCommand(yard.Id, "small_trading_ship"));
        Assert.Equal(CommandRejectReason.LimitReached, r.Reason);
        Assert.Contains("fleet limit", r.Detail);
        Assert.Equal(2, yard.Shipyard!.Queue.Count);
        Assert.Equal(treasury, sim.State.Players[1].Treasury);
        // Another player's ships don't count.
        Assert.Equal(1, FleetRules.FleetCount(sim, 2));
    }

    [Fact]
    public void Harbour_offices_raise_the_limit_by_four_up_to_twenty()
    {
        var (sim, yard, s) = WithYard();
        var pending = AddOffice(sim, s, 0, complete: false);
        Assert.Equal(4, FleetRules.FleetLimit(sim, 1)); // under construction: no bonus
        ConstructionRules.OnCompleted(sim, pending, sim.Content.GetBuilding("harbour_office"));
        Assert.Equal(8, FleetRules.FleetLimit(sim, 1));
        for (var i = 1; i < 6; i++) AddOffice(sim, s, i);
        Assert.Equal(20, FleetRules.FleetLimit(sim, 1));
        Assert.Equal(4, FleetRules.FleetLimit(sim, 2));

        for (var i = 0; i < 6; i++) Sea.Spawn(sim, 1, 70.5 + i, 30.5);
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, "small_trading_ship"));
        Assert.Equal(8, FleetRules.FleetCount(sim, 1));
    }

    [Fact]
    public void Existing_ships_above_the_limit_are_kept_but_block_new_builds()
    {
        var (sim, yard, _) = WithYard();
        for (var i = 0; i < 5; i++) Sea.Spawn(sim, 1, 70.5 + i, 30.5);
        Assert.Equal(6, FleetRules.FleetCount(sim, 1));
        sim.RunTicks(20);
        Assert.Equal(6, sim.State.Ships.Values.Count(x => x.OwnerId == 1));
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new BuildShipCommand(yard.Id, "small_trading_ship")).Reason);
    }

    [Fact]
    public void Large_ship_only_at_large_shipyard_which_builds_small_ships_faster()
    {
        var (smallSim, smallYard, _) = WithYard();
        Assert.Equal(CommandRejectReason.InvalidArgument, smallSim.ExecuteNow(1, new BuildShipCommand(smallYard.Id, "large_trading_ship")).Reason);

        var (sim, yard, s) = WithYard("large_shipyard");
        var small = sim.Content.GetShip("small_trading_ship");
        var large = sim.Content.GetShip("large_trading_ship");
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, small.Id));
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, large.Id));
        var smallTicks = SimTime.SecondsToTicks(small.BuildTimeSeconds);
        Assert.Equal(smallTicks / 1.8, yard.Shipyard!.Queue[0].TotalTicks, 0);
        Assert.Equal(SimTime.SecondsToTicks(large.BuildTimeSeconds), yard.Shipyard.Queue[1].TotalTicks);
        Assert.Equal(100 - 25 - 45, s.GetAmount("wood"));

        var before = sim.State.Ships.Count;
        sim.RunTicks(yard.Shipyard.Queue[0].TotalTicks + 2);
        Assert.Equal(before + 1, sim.State.Ships.Count);
        sim.RunTicks(yard.Shipyard.Queue[0].TotalTicks + 2);
        var built = sim.State.Ships.Values.Last();
        Assert.Equal(large.Id, built.DefId);
        Assert.Equal(6, built.Cargo.Count);
        Assert.Equal(large.MaxHealth, built.Health);
    }

    [Fact]
    public void Loaded_ship_sails_slower_and_preview_matches()
    {
        var sim = Sites.NewSim();
        var def = sim.Content.GetShip("small_trading_ship");
        var empty = Sea.Spawn(sim, 1, 64.5, 42.5);
        Assert.Equal(def.MaxSpeed, FleetRules.MaxSpeed(sim, empty, def), 6);
        var full = Sea.Spawn(sim, 1, 64.5, 44.5);
        foreach (var slot in full.Cargo) { slot.Resource = "wood"; slot.Amount = def.SlotCapacity; }
        Assert.Equal(def.MaxSpeed * 0.8, FleetRules.MaxSpeed(sim, full, def), 6);
        full.Cargo[0].Amount = 0;
        full.Cargo[0].Resource = null;
        Assert.Equal(def.MaxSpeed * (1 - 0.2 * 0.75), FleetRules.MaxSpeed(sim, full, def), 6);
        full.Cargo[0].Resource = "wood";
        full.Cargo[0].Amount = def.SlotCapacity;

        Sea.Ok(sim, 1, new MoveShipCommand([empty.Id], Sea.SugarApproachX, Sea.SugarApproachY));
        Sea.Ok(sim, 1, new MoveShipCommand([full.Id], Sea.SugarApproachX, Sea.SugarApproachY + 2));
        double emptyTop = 0, fullTop = 0;
        for (var i = 0; i < 200; i++)
        {
            sim.Tick();
            emptyTop = Math.Max(emptyTop, empty.Speed);
            fullTop = Math.Max(fullTop, full.Speed);
        }
        Assert.True(emptyTop > def.MaxSpeed * 0.95, $"empty top speed {emptyTop}");
        Assert.True(fullTop <= def.MaxSpeed * 0.8 + 1e-9, $"full top speed {fullTop}");
        Assert.True(fullTop > def.MaxSpeed * 0.75, $"full top speed {fullTop}");

        // The guest-side preview uses the same loaded speed as the authoritative step.
        var nav = WaterNavigation.For(sim);
        var target = new MoveShipCommand([full.Id], Sea.SugarApproachX, Sea.SugarApproachY + 2);
        var preview = ShipMotionPreview.Create(sim, 1, target).Single();
        var twin = Reload(sim);
        Assert.True(twin.ExecuteNow(1, target).Success);
        var twinShip = twin.State.Ships[full.Id];
        twinShip.PathRequested = false; // keep steering towards the target like the preview
        twinShip.Path.Clear();
        for (var i = 0; i < 60; i++)
        {
            preview.Step(sim, nav);
            ShipMovementSystem.Step(twin, WaterNavigation.For(twin), twinShip, def);
        }
        Assert.Equal(twinShip.X, preview.Pose.X, 9);
        Assert.Equal(twinShip.Y, preview.Pose.Y, 9);
    }

    [Fact]
    public void Repair_restores_health_for_proportional_cost_and_time()
    {
        var (sim, yard, s) = WithYard();
        var def = sim.Content.GetShip("small_trading_ship");
        var yardDef = sim.Content.GetBuilding(yard.DefId);
        var (cx, cy) = Footprint.Center(yard.Origin, yardDef.Footprint.Width, yardDef.Footprint.Height, yard.Rotation);
        var tile = ShipyardSystem.FindSpawnTile(sim, cx, cy)!.Value;
        var ship = Sea.Spawn(sim, 1, tile.X + 0.5, tile.Y + 0.5);
        ship.Health = def.MaxHealth / 2;
        var player = sim.State.Players[1];
        var coins = player.Treasury;
        Sea.Ok(sim, 1, new RepairShipCommand(ship.Id, yard.Id));
        Assert.Equal(coins - 300, player.Treasury); // half of the 600-coin full repair
        Assert.Equal(100 - 13, s.GetAmount("wood")); // ceil(25 / 2)
        Assert.Equal(100 - 3, s.GetAmount("cloth"));
        Assert.Equal(100, s.GetAmount("tools"));
        var order = Assert.Single(yard.Shipyard!.Queue);
        Assert.Equal(ShipyardOrderKind.Repair, order.Kind);
        Assert.Equal(SimTime.SecondsToTicks(def.BuildTimeSeconds) / 2, order.TotalTicks);
        // Repairs don't count towards the fleet limit, and a second repair of the same ship is rejected.
        Assert.Equal(2, FleetRules.FleetCount(sim, 1));
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new RepairShipCommand(ship.Id, yard.Id)).Reason);

        sim.DrainEvents();
        sim.RunTicks(order.TotalTicks + 1);
        Assert.Equal(def.MaxHealth, ship.Health);
        Assert.Empty(yard.Shipyard.Queue);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.ShipRepaired && e.EntityId == ship.Id);
    }

    [Fact]
    public void Repair_pauses_while_the_ship_is_away()
    {
        var (sim, yard, _) = WithYard();
        var def = sim.Content.GetShip("small_trading_ship");
        var yardDef = sim.Content.GetBuilding(yard.DefId);
        var (cx, cy) = Footprint.Center(yard.Origin, yardDef.Footprint.Width, yardDef.Footprint.Height, yard.Rotation);
        var tile = ShipyardSystem.FindSpawnTile(sim, cx, cy)!.Value;
        var ship = Sea.Spawn(sim, 1, tile.X + 0.5, tile.Y + 0.5);
        ship.Health = 10;
        Sea.Ok(sim, 1, new RepairShipCommand(ship.Id, yard.Id));
        var order = yard.Shipyard!.Queue[0];
        sim.RunTicks(10);
        Assert.Equal(order.TotalTicks - 10, order.TicksRemaining);
        ship.X = 80.5;
        sim.RunTicks(10);
        Assert.Equal(order.TotalTicks - 10, order.TicksRemaining);
        Assert.Equal(10, ship.Health);
    }

    [Fact]
    public void Repair_rejections_leave_state_unchanged()
    {
        var (sim, yard, s) = WithYard();
        var def = sim.Content.GetShip("small_trading_ship");
        var yardDef = sim.Content.GetBuilding(yard.DefId);
        var (cx, cy) = Footprint.Center(yard.Origin, yardDef.Footprint.Width, yardDef.Footprint.Height, yard.Rotation);
        var tile = ShipyardSystem.FindSpawnTile(sim, cx, cy)!.Value;
        var ship = Sea.Spawn(sim, 1, tile.X + 0.5, tile.Y + 0.5);
        var foreign = Sea.Spawn(sim, 2, tile.X + 1.5, tile.Y + 0.5);
        foreign.Health = 1;

        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new RepairShipCommand(ship.Id, yard.Id)).Reason); // not damaged
        ship.Health = 50;
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new RepairShipCommand(12345, yard.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(1, new RepairShipCommand(foreign.Id, yard.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new RepairShipCommand(foreign.Id, yard.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new RepairShipCommand(ship.Id, s.TradingPostBuildingId)).Reason);
        s.Inventory["wood"] = 0;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new RepairShipCommand(ship.Id, yard.Id)).Reason);
        s.Inventory["wood"] = 100;
        sim.State.Players[1].Treasury = 10;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new RepairShipCommand(ship.Id, yard.Id)).Reason);
        sim.State.Players[1].Treasury = 1_000_000;
        ship.X = 80.5;
        Assert.Equal(CommandRejectReason.OutOfRange, sim.ExecuteNow(1, new RepairShipCommand(ship.Id, yard.Id)).Reason);
        Assert.Empty(yard.Shipyard!.Queue);
        Assert.Equal(50, ship.Health);
    }

    [Fact]
    public void Repair_and_build_orders_continue_after_save()
    {
        var (sim, yard, _) = WithYard();
        var yardDef = sim.Content.GetBuilding(yard.DefId);
        var (cx, cy) = Footprint.Center(yard.Origin, yardDef.Footprint.Width, yardDef.Footprint.Height, yard.Rotation);
        var tile = ShipyardSystem.FindSpawnTile(sim, cx, cy)!.Value;
        var ship = Sea.Spawn(sim, 1, tile.X + 0.5, tile.Y + 0.5);
        ship.Health = 40;
        Sea.Ok(sim, 1, new RepairShipCommand(ship.Id, yard.Id));
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, "small_trading_ship"));
        sim.RunTicks(50);

        var loaded = Reload(sim);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Equal(ShipyardOrderKind.Repair, loaded.State.Buildings[yard.Id].Shipyard!.Queue[0].Kind);
        sim.RunTicks(SimConstants.TicksPerMinute * 2);
        loaded.RunTicks(SimConstants.TicksPerMinute * 2);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Equal(sim.Content.GetShip("small_trading_ship").MaxHealth, loaded.State.Ships[ship.Id].Health);
    }

    /// <summary>Content with a fleet limit of 1 and an immediately unlocked harbour office, so the medium AI hits the
    /// limit with its starting ship.</summary>
    private static readonly Lazy<ContentDatabase> TightFleet = new(() =>
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string balancePath = "Content/Data/balance.json";
        var balance = JsonNode.Parse(files[balancePath])!.AsObject();
        balance["fleetLimitBase"] = 1;
        files[balancePath] = balance.ToJsonString();
        const string buildingsPath = "Content/Data/buildings.json";
        var buildings = JsonNode.Parse(files[buildingsPath])!.AsArray();
        foreach (var b in buildings)
            if ((string?)b!["id"] == "harbour_office")
                b["unlock"] = JsonNode.Parse("{ \"tierId\": \"pioneers\", \"minResidents\": 1 }");
        files[buildingsPath] = buildings.ToJsonString();
        return ContentLoader.LoadFromFiles(files);
    });

    [Fact]
    public void Medium_ai_stays_within_the_fleet_limit_and_builds_a_harbour_office()
    {
        var sim = MatchFactory.Create(TightFleet.Value, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var office = false;
        for (var m = 0; m < 40 && !office; m++)
        {
            for (var t = 0; t < SimConstants.TicksPerMinute; t += SimConstants.TicksPerSecond)
            {
                sim.RunTicks(SimConstants.TicksPerSecond);
                Assert.True(FleetRules.FleetCount(sim, 1) <= Math.Max(1, FleetRules.FleetLimit(sim, 1)),
                    $"fleet {FleetRules.FleetCount(sim, 1)} over limit {FleetRules.FleetLimit(sim, 1)}");
            }
            office = sim.State.Buildings.Values.Any(b => b.OwnerId == 1 && b.DefId == "harbour_office");
        }
        foreach (var e in sim.State.AiStates[1].Log.TakeLast(10)) output.WriteLine($"{e.Tick / 20}s {e.Text}");
        Assert.True(office, "AI never placed a harbour office");
    }
}
