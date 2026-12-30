using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-064: renaming settlements, ships and market carts; the mine depletion event.</summary>
public class RenameTests
{
    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    [Fact]
    public void RenameCommands_RoundTripAsJson()
    {
        IGameCommand[] cmds = [new RenameSettlementCommand(3, "Port Royal"), new RenameShipCommand(4, "Seagull"), new RenameMarketCartCommand(5, "Mule")];
        foreach (var cmd in cmds) Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
    }

    [Fact]
    public void RenameSettlement_TrimsAndStoresTheName()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        Assert.False(string.IsNullOrWhiteSpace(s.Name));
        Eco.Ok(sim, new RenameSettlementCommand(s.Id, "  New Amsterdam  "));
        Assert.Equal("New Amsterdam", s.Name);
        Eco.Ok(sim, new RenameSettlementCommand(s.Id, new string('a', NameRules.MaxLength)));
        Assert.Equal(NameRules.MaxLength, s.Name.Length);
    }

    [Fact]
    public void Rename_RejectsForeignMissingAndInvalidNames()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        var name = s.Name;
        var shipName = ship.Name;
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new RenameSettlementCommand(s.Id, "Mine")).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new RenameSettlementCommand(999999, "X")).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new RenameShipCommand(ship.Id, "Mine")).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new RenameShipCommand(999999, "X")).Reason);
        foreach (var bad in new[] { "", "   ", new string('b', NameRules.MaxLength + 1), "Tab\there", "Line\nbreak", "Nul\0" })
        {
            Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new RenameSettlementCommand(s.Id, bad)).Reason);
            Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new RenameShipCommand(ship.Id, bad)).Reason);
        }
        Assert.Equal(name, s.Name);
        Assert.Equal(shipName, ship.Name);
    }

    [Fact]
    public void RenameShipAndMarketCart_AreOwnerOnly()
    {
        var sim = Eco.WithRoads();
        var ship = Sites.Ship(sim, 1);
        Eco.Ok(sim, new RenameShipCommand(ship.Id, "Seagull"));
        Assert.Equal("Seagull", ship.Name);

        var tp = sim.State.Buildings[Sites.Settlement(sim).TradingPostBuildingId];
        Eco.Ok(sim, new RequestMarketCartCommand(tp.Id));
        var cart = sim.State.MarketCarts.Values.Single();
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new RenameMarketCartCommand(cart.Id, "Mule")).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new RenameMarketCartCommand(cart.Id, " ")).Reason);
        Eco.Ok(sim, new RenameMarketCartCommand(cart.Id, "Mule"));
        Assert.Equal("Mule", cart.Name);
    }

    [Fact]
    public void Names_SurviveSave_AndTheGameContinuesIdentically()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        Eco.Ok(sim, new RenameSettlementCommand(s.Id, "Port Royal"));
        Eco.Ok(sim, new RenameShipCommand(ship.Id, "Seagull"));

        var loaded = Reload(sim);
        Assert.Equal("Port Royal", loaded.State.Settlements[s.Id].Name);
        Assert.Equal("Seagull", loaded.State.Ships[ship.Id].Name);
        Eco.Ok(loaded, new RenameShipCommand(ship.Id, "Albatross"));
        Eco.Ok(sim, new RenameShipCommand(ship.Id, "Albatross"));
        Eco.RunSeconds(sim, 30);
        Eco.RunSeconds(loaded, 30);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void OldSaveWithoutNames_GetsDeterministicDefaults()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        var state = SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State));
        state.Settlements[s.Id].Name = "";
        state.Ships[ship.Id].Name = "";
        var loaded = GameSimulation.FromState(sim.Content, state);
        Assert.Equal(sim.Map.GetIsland(s.IslandId)!.Name, loaded.State.Settlements[s.Id].Name);
        Assert.Equal(ship.Name, loaded.State.Ships[ship.Id].Name);
    }

    [Fact]
    public void ShipNames_AreDistinctTwoWordNamesByRole_AndContinueAfterReload()
    {
        var sim = Eco.WithRoads();
        var loaded = Reload(sim);
        var names = new HashSet<string>();
        var nouns = new Dictionary<string, string>();
        (string Role, string Hull, int Owner)[] cases =
        [
            ("merchant", "small_trading_ship", 1), ("merchant", "large_trading_ship", 2),
            ("war", "small_warship", 1), ("war", "large_warship", 2),
            ("transport", "troop_transport", 1), ("free", "small_trading_ship", 0),
            ("pirate", "pirate_ship", -1), ("pirate", "pirate_settler_ship", -2)
        ];
        foreach (var (role, hull, owner) in cases)
        {
            var def = sim.Content.GetShip(hull);
            for (var i = 0; i < 48; i++)
            {
                var ship = GameSimulation.CreateShip(sim.State, def, owner, 0, 0, 0);
                Assert.Equal(ship.Name, GameSimulation.CreateShip(loaded.State, def, owner, 0, 0, 0).Name);
                Assert.Matches("^[A-Z][a-z]+ [A-Z][a-z]+$", ship.Name);
                Assert.True(NameRules.Check(ship.Name, out _).Success);
                Assert.True(names.Add(ship.Name), ship.Name);
                if (ship.Name == "Black Pearl")
                {
                    Assert.Equal("pirate", role);
                    continue;
                }
                var noun = ship.Name.Split(' ')[1];
                if (!nouns.TryAdd(noun, role)) Assert.Equal(role, nouns[noun]);
            }
        }
    }

    [Fact]
    public void PirateNames_IncludeBlackPearlOncePerFullPool()
    {
        var state = new GameState();
        var def = Eco.WithRoads().Content.GetShip("pirate_ship");
        for (var i = 0; i < 145; i++)
            GameSimulation.CreateShip(state, def, -1, 0, 0, 0);

        var names = state.Ships.Values.Select(s => s.Name).ToArray();
        Assert.Equal(145, names.Distinct().Count());
        Assert.Equal("Black Pearl", Assert.Single(names, n => n.EndsWith(" Pearl", StringComparison.Ordinal)));
    }

    [Fact]
    public void MineDepletion_EmitsAnEventForTheOwner()
    {
        var sim = Eco.WithRoads();
        Sites.SetResidents(sim, Eco.Force(sim, "settler_residence", new TilePos(53, 40)), 120);
        var site = new TilePos(45, 36);
        sim.State.MineReserves[MineRules.MountainAt(sim, site)!.Key] = new MineReserveState { Remaining = 1 };
        var mine = Eco.Force(sim, "iron_mine", site, rotation: 3);
        sim.DrainEvents();
        Eco.RunSeconds(sim, 200);
        var events = sim.DrainEvents().Where(e => e.Type == SimEventType.MineDepleted).ToList();
        var e = Assert.Single(events);
        Assert.Equal(1, e.PlayerId);
        Assert.Equal(mine.Id, e.EntityId);
    }
}
