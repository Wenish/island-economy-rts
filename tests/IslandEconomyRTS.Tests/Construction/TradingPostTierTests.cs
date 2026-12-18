using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>DD-028/DD-034: Trading Post tiers I..IV with base storage 30/50/75/100 per good, +50 per storage
/// extension; upgrade unlocks at 50/150/300 Settlers over all islands.</summary>
public class TradingPostTierTests
{
    private static ContentDatabase Db => TestUtil.Content;

    private static BuildingState TradingPost(GameSimulation sim) => sim.State.Buildings[Sites.Settlement(sim).TradingPostBuildingId];

    /// <summary>Test setup: one completed residence of player 1 turned into a house of the tier with the given residents.</summary>
    private static BuildingState SetSettlers(GameSimulation sim, int residents, string tier = "settlers")
    {
        PlacementTests.SetPioneers(sim, 0);
        var res = sim.State.Buildings.Values.First(b => b.OwnerId == 1 && b.Residence is not null);
        res.Residence!.TierId = tier;
        res.Residence.Residents = residents;
        return res;
    }

    /// <summary>Founded settlement with the next tier's goods in stock and plenty of coins.</summary>
    private static (GameSimulation Sim, SettlementState S) ReadyForUpgrade(int settlers = 30)
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        SetSettlers(sim, settlers);
        s.Inventory["wood"] = 30;
        s.Inventory["tools"] = 30;
        s.Inventory["bricks"] = 30;
        sim.State.Players[1].Treasury = 5000;
        return (sim, s);
    }

    [Fact]
    public void Content_TiersMatchDd034()
    {
        var tiers = Db.Balance.TradingPostTiers;
        Assert.Equal([30, 50, 75, 100], tiers.Select(t => t.StorageCapacity));
        Assert.Null(tiers[0].UpgradeCost);
        Assert.Null(tiers[0].Unlock);
        // DD-046: Anno thresholds, 30 Settlers, 100 Citizens, 250 Merchants.
        Assert.Equal([30, 100, 250], tiers.Skip(1).Select(t => t.Unlock!.MinResidents));
        Assert.Equal(["settlers", "citizens", "merchants"], tiers.Skip(1).Select(t => t.Unlock!.TierId));
        Assert.Equal([180, 250, 250], tiers.Skip(1).Select(t => t.UpgradeCost!.Coins));
        int Good(TradingPostTierDefinition t, string r) => t.UpgradeCost!.Goods.Where(g => g.Resource == r).Sum(g => g.Amount);
        Assert.Equal([7, 4, 4], tiers.Skip(1).Select(t => Good(t, "wood")));
        Assert.Equal([0, 6, 10], tiers.Skip(1).Select(t => Good(t, "bricks")));
        Assert.Equal([3, 4, 5], tiers.Skip(1).Select(t => Good(t, "tools")));
    }

    [Fact]
    public void Validation_RejectsShrinkingTierCapacity()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/balance.json"] = files["Content/Data/balance.json"].Replace("\"storageCapacity\": 75", "\"storageCapacity\": 40");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("tradingPostTiers[2]"));
    }

    [Theory]
    [InlineData("standard")]
    [InlineData("rich")]
    public void Found_StartsAtTierI_ExcessCargoStaysOnShip(string startId)
    {
        var start = Db.FindStartingConditions(startId)!;
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        Assert.Equal(start.ShipCargo.Count, ship.Cargo.Count);
        for (var i = 0; i < ship.Cargo.Count; i++)
        {
            ship.Cargo[i].Resource = start.ShipCargo[i].Resource;
            ship.Cargo[i].Amount = start.ShipCargo[i].Amount;
        }
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(ship.Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        var s = Sites.Settlement(sim);
        Assert.Equal(1, s.TradingPostTier);
        Assert.Equal(30, s.Capacity);
        var core = Db.SettlementCoreBuilding.BuildCost;
        foreach (var group in start.ShipCargo.GroupBy(c => c.Resource))
        {
            var carried = group.Sum(c => c.Amount) - core.Goods.Where(g => g.Resource == group.Key).Sum(g => g.Amount);
            Assert.Equal(Math.Min(carried, 30), s.GetAmount(group.Key));
            Assert.Equal(carried - Math.Min(carried, 30), ship.CargoAmount(group.Key)); // nothing lost
        }
    }

    [Fact]
    public void Capacity_PerTier_PlusStorageExtensions()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        PlacementTests.SetPioneers(sim, sim.Content.GetBuilding("storage_extension").Unlock!.MinResidents);
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("storage_extension", Sites.InlandGrass)).Success);
        Sites.CompleteAll(sim);
        var expected = new[] { 30, 50, 75, 100 };
        for (var tier = 1; tier <= 4; tier++)
        {
            Sites.SetTradingPostTier(sim, s, tier);
            Assert.Equal(expected[tier - 1] + 50, s.Capacity);
        }
    }

    [Fact]
    public void Upgrade_PaysCostRaisesTierAndCapacity()
    {
        var (sim, s) = ReadyForUpgrade();
        var tp = TradingPost(sim);
        sim.DrainEvents();

        var r = sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id));

        Assert.True(r.Success, r.ToString());
        Assert.Equal(2, s.TradingPostTier);
        Assert.Equal(50, s.Capacity);
        Assert.Equal(5000 - 180, sim.State.Players[1].Treasury);
        Assert.Equal(30 - 7, s.GetAmount("wood"));
        Assert.Equal(30 - 3, s.GetAmount("tools"));
        Assert.Equal(30, s.GetAmount("bricks"));
        Assert.Equal(tp.Id, s.TradingPostBuildingId); // same entity
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.TradingPostUpgraded && e.EntityId == tp.Id && e.Value == 2);

        // Tier III needs 100 Citizens (Settlers do not count), IV 250 Merchants (higher tiers count).
        SetSettlers(sim, 500);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
        SetSettlers(sim, 100, "citizens");
        Assert.True(sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Success);
        Assert.Equal(75, s.Capacity);
        Assert.Equal(30 - 6, s.GetAmount("bricks"));
        SetSettlers(sim, 249, "merchants");
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
        SetSettlers(sim, 250, "aristocrats");
        Assert.True(sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Success);
        Assert.Equal(4, s.TradingPostTier);
        Assert.Equal(100, s.Capacity);
        Assert.Equal(30 - 6 - 10, s.GetAmount("bricks"));

        // Highest tier: nothing left to upgrade.
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
    }

    [Fact]
    public void Upgrade_Rejections_LeaveStateUnchanged()
    {
        var (sim, s) = ReadyForUpgrade(settlers: 29);
        var tp = TradingPost(sim);
        var before = SaveGameSerializer.SerializeStateJson(sim.State);

        // Locked: 29 Settlers; Pioneers and workers do not count.
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
        var res = sim.State.Buildings.Values.First(b => b.OwnerId == 1 && b.Residence is not null);
        res.Residence!.TierId = "pioneers";
        res.Residence.Residents = 500;
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
        res.Residence.TierId = "settlers";
        res.Residence.Residents = 30;

        // Not owner, not a Trading Post, unknown id.
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new UpgradeTradingPostCommand(tp.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new UpgradeTradingPostCommand(res.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new UpgradeTradingPostCommand(99999)).Reason);

        // Unaffordable: coins, then goods.
        sim.State.Players[1].Treasury = 179;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
        sim.State.Players[1].Treasury = 5000;
        s.Inventory["wood"] = 6;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
        s.Inventory["wood"] = 30;
        s.ReservedOut["tools"] = 28; // reserved goods are not available
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new UpgradeTradingPostCommand(tp.Id)).Reason);
        s.ReservedOut.Remove("tools");

        Assert.Equal(1, s.TradingPostTier);
        Assert.Equal(30, s.Capacity);
        res.Residence.Residents = 29;
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
    }

    [Fact]
    public void Upgrade_CommandJsonRoundTrips()
    {
        var json = CommandSerializer.Serialize(new UpgradeTradingPostCommand(17));
        Assert.Contains("upgradeTradingPost", json);
        Assert.Equal(17, Assert.IsType<UpgradeTradingPostCommand>(CommandSerializer.Deserialize(json)).BuildingId);
    }

    [Fact]
    public void SaveLoad_AfterUpgrade_ContinuesIdentically()
    {
        var (sim, s) = ReadyForUpgrade();
        sim.RunTicks(10);
        var bytesBefore = SaveGameSerializer.SerializeState(sim.State);
        Assert.True(sim.ExecuteNow(1, new UpgradeTradingPostCommand(TradingPost(sim).Id)).Success);
        sim.RunTicks(20);

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(2, Sites.Settlement(loaded).TradingPostTier);
        Assert.Equal(50, Sites.Settlement(loaded).Capacity);
        sim.RunTicks(300);
        loaded.RunTicks(300);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));

        // A save taken before the upgrade replays the same result.
        var replay = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(bytesBefore));
        Assert.True(replay.ExecuteNow(1, new UpgradeTradingPostCommand(TradingPost(replay).Id)).Success);
        replay.RunTicks(320);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(replay.State));
    }

    [Fact]
    public void OldState_WithoutTier_LoadsAsTierI()
    {
        var sim = Sites.Founded();
        var json = JsonNode.Parse(SaveGameSerializer.SerializeStateJson(sim.State))!;
        var settlements = json["settlements"]!.AsObject();
        foreach (var (_, settlement) in settlements)
        {
            Assert.NotNull(settlement!["tradingPostTier"]);
            settlement.AsObject().Remove("tradingPostTier");
        }
        var state = System.Text.Json.JsonSerializer.Deserialize<GameState>(json.ToJsonString(), SaveGameSerializer.JsonOptions)!;
        Assert.All(state.Settlements.Values, st => Assert.Equal(1, st.TradingPostTier));
        Assert.True(SaveGameSerializer.CurrentFormatVersion >= 9);
    }
}
