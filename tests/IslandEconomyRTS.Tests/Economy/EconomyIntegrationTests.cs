using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>Scope integration tests 1–4, driven only through submitted commands and ticks.</summary>
public class EconomyIntegrationTests
{
    private static void Cmd(GameSimulation sim, IGameCommand cmd)
    {
        sim.DrainEvents();
        var v = sim.Validate(1, cmd);
        Assert.True(v.Success, $"{cmd.GetType().Name}: {v}");
        sim.Submit(1, cmd);
        sim.Tick();
        Assert.DoesNotContain(sim.PendingEvents, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);
    }

    private static GameSimulation FoundWithRoads()
    {
        var sim = TestUtil.NewQuickPlay();
        Cmd(sim, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        // DD-034 test setup: tier IV storage holds the whole starting cargo (stands in for unloading it step by step).
        Sites.ToLargeStorage(sim, Sites.Settlement(sim), Sites.Ship(sim, 1));
        Cmd(sim, new PlaceRoadCommand(Eco.MainRoad()));
        return sim;
    }

    private static int Pioneers(GameSimulation sim) => ConstructionRules.ResidentsAtOrAbove(sim, Sites.Settlement(sim).Id, "pioneers");

    private static void RunUntil(GameSimulation sim, Func<bool> condition, double maxSeconds)
    {
        var max = (int)(maxSeconds * 20);
        for (var i = 0; i < max && !condition(); i++) sim.Tick();
        Assert.True(condition(), $"condition not reached within {maxSeconds} s");
    }

    [Fact]
    public void T1_FoundSettlement_AndRunBasicEconomy()
    {
        var sim = FoundWithRoads();
        Cmd(sim, new PlaceBuildingCommand("forester", Eco.Forester));
        Cmd(sim, new PlaceBuildingCommand("fishermans_hut", Eco.Fisherman));
        // DD-033: goods reach the residences only through the Marketplace.
        Cmd(sim, new PlaceBuildingCommand("marketplace", Eco.Marketplace));
        Cmd(sim, new PlaceBuildingsCommand("pioneer_residence", [Eco.LeftResidences[0], Eco.LeftResidences[1]]));
        var wood = Eco.Inv(sim, "wood");
        var food = Eco.Inv(sim, "food");

        Eco.RunSeconds(sim, 480);

        var s = Sites.Settlement(sim);
        Assert.True(Eco.Inv(sim, "wood") >= wood + 5, $"wood {Eco.Inv(sim, "wood")} (was {wood})");
        Assert.True(Eco.Inv(sim, "food") > food, $"food {Eco.Inv(sim, "food")} (was {food})");
        Assert.Equal(4, Pioneers(sim)); // DD-045: 2 houses × 2 pioneers
        Assert.All(sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && b.DefId is "forester" or "fishermans_hut"),
            b => Assert.Equal(1.0, b.Efficiency));
        Assert.Equal(4, sim.State.Carts.Values.Count(c => c.SettlementId == s.Id)); // Trading Post + Marketplace
    }

    [Fact]
    public void T2_WoolToCloth_ProductionChain()
    {
        var sim = FoundWithRoads();
        Cmd(sim, new PlaceBuildingCommand("fishermans_hut", Eco.Fisherman));
        Cmd(sim, new PlaceBuildingsCommand("pioneer_residence", Eco.LeftResidences));
        Assert.True(sim.Validate(1, new PlaceBuildingCommand("sheep_farm", Eco.SheepFarm)).Success);

        Cmd(sim, new PlaceBuildingsCommand("pioneer_residence", Eco.RightResidences));
        Cmd(sim, new PlaceBuildingCommand("sheep_farm", new(53, 34)));
        Cmd(sim, new PlaceBuildingCommand("sheep_farm", Eco.SheepFarm));
        Cmd(sim, new PlaceBuildingCommand("weaver", Eco.Weaver));

        Eco.RunSeconds(sim, 300);
        Assert.True(Eco.Inv(sim, "cloth") >= 3, $"cloth {Eco.Inv(sim, "cloth")}");
        var weaver = sim.State.Buildings.Values.Single(b => b.DefId == "weaver");
        Assert.True(weaver.IsRoadConnected);
    }

    [Fact]
    public void T3_Growth_AndUpgradeToSettlers()
    {
        var sim = FoundWithRoads();
        Cmd(sim, new PlaceBuildingCommand("fishermans_hut", Eco.Fisherman));
        Cmd(sim, new PlaceBuildingCommand("marketplace", Eco.Marketplace));
        Cmd(sim, new PlaceBuildingsCommand("pioneer_residence", [Eco.LeftResidences[0], Eco.LeftResidences[1]]));
        var residences = sim.State.Buildings.Values.Where(b => b.Residence is not null).ToList();
        Assert.Equal(2, residences.Count);
        var first = residences[0];
        Assert.Equal(CommandRejectReason.InvalidState, sim.Validate(1, new UpgradeResidenceCommand(first.Id)).Reason);

        RunUntil(sim, () => first.Residence!.UpgradeEligible, 360);
        Assert.Equal(2, first.Residence!.Residents);
        Assert.True(first.Residence.Happiness >= 70);

        Cmd(sim, new UpgradeResidenceCommand(first.Id));
        Assert.Equal("settler_residence", first.DefId);
        Assert.Equal("settlers", first.Residence.TierId);

        // Auto-upgrade for the second one.
        Cmd(sim, new SetAutoUpgradeCommand(residences[1].Id, true));
        RunUntil(sim, () => residences[1].DefId == "settler_residence", 60);
        Assert.Equal(4, ConstructionRules.ResidentsAtOrAbove(sim, Sites.Settlement(sim).Id, "settlers"));
    }

    [Fact]
    public void T4_ProfitableSettlement()
    {
        var sim = FoundWithRoads();
        Cmd(sim, new PlaceBuildingCommand("fishermans_hut", Eco.Fisherman));
        Cmd(sim, new PlaceBuildingCommand("forester", Eco.Forester));
        Cmd(sim, new PlaceBuildingCommand("marketplace", Eco.Marketplace));
        Cmd(sim, new PlaceBuildingsCommand("pioneer_residence", Eco.LeftResidences));
        Cmd(sim, new PlaceBuildingsCommand("pioneer_residence", Eco.RightResidences));
        Assert.Equal(9, sim.State.Buildings.Values.Count(b => b.Residence is not null));

        Eco.RunSeconds(sim, 420);
        var player = sim.State.Players[1];
        var rates = FinanceRules.GetRates(sim, 1);
        Assert.True(rates.Net > 0, $"projected net {rates.Net}");
        var treasury = player.Treasury;
        Eco.RunSeconds(sim, 60);
        Assert.True(player.Finance.LastWindow.OperatingNet > 0, $"operating net {player.Finance.LastWindow.OperatingNet}");
        Assert.True(player.Treasury > treasury, $"treasury {player.Treasury} (was {treasury})");
        Assert.True(Eco.Inv(sim, "food") > 0);
    }
}
