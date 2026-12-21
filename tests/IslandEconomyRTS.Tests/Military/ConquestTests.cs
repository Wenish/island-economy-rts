using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-073: Trading Post capture, blocking, decay, settlement transfer, defeat and score.</summary>
public class ConquestTests
{
    /// <summary>West of player 1's Trading Post (x 57..58, y 40..42), within the capture radius.</summary>
    private const double AttackX = 55.5;
    private const double AttackY = 41.5;

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    /// <summary>Player 1 founded; player 2 at war with player 1 unless <paramref name="war"/> is false.</summary>
    private static GameSimulation Setup(bool war = true, ulong seed = 42)
    {
        var sim = Troops.NewSim(seed);
        if (war) Sea.Ok(sim, 2, new DeclareWarCommand(1));
        return sim;
    }

    private static SettlementState Settlement(GameSimulation sim) => Sites.Settlement(sim);

    private static BuildingState Kontor(GameSimulation sim, SettlementState s) => sim.State.Buildings[s.TradingPostBuildingId];

    private static List<UnitState> Attack(GameSimulation sim, int count, int owner = 2)
    {
        var units = Troops.Spawn(sim, "infantry", count, AttackX, AttackY, owner);
        Sea.Ok(sim, owner, new HoldUnitsCommand(Troops.Ids(units)));
        return units;
    }

    [Fact]
    public void Content_DefinesCaptureTuning()
    {
        var mil = TestUtil.Content.Military;
        Assert.Equal((4.0, 1.0, 0.5, 4.0, 6.0, 12.0, 2.0),
            (mil.CaptureRadius, mil.CaptureBaseRate, mil.CaptureRatePerExtraUnit, mil.CaptureMaxRate, mil.CaptureDefenderRadius,
                mil.CaptureDefenseBuildingRadius, mil.CaptureDecayPerSecond));
        Assert.Equal(1.0, ConquestRules.FillRate(mil, 1));
        Assert.Equal(2.0, ConquestRules.FillRate(mil, 3));
        Assert.Equal(4.0, ConquestRules.FillRate(mil, 12));
    }

    [Fact]
    public void Capture_AtWar_TransfersTheWholeSettlement()
    {
        var sim = Setup();
        var s = Settlement(sim);
        var kontor = Kontor(sim, s);
        var house = Eco.Force(sim, "pioneer_residence", Sites.Residence);
        house.Residence!.Residents = 4;
        var site = ConstructionRules.CreateBuilding(sim, sim.Content.GetBuilding("pioneer_residence"), 1, s.Id, new TilePos(50, 44), 0);
        var roadTile = new TilePos(52, 41);
        sim.Grid.AddRoad(roadTile, 1, s.Id);
        s.TradeOffers.Add(new TradeOfferState { Resource = "wood", Mode = TradeOfferMode.Sell, LimitStock = 5, Price = 10 });
        var inventory = s.Inventory.ToDictionary(kv => kv.Key, kv => kv.Value);
        var player2Buildings = sim.State.Buildings.Values.Count(b => b.OwnerId == 2);

        var units = Attack(sim, 3);
        Assert.Equal(CaptureBlock.None, ConquestRules.Status(sim, kontor.Id)!.Value.Block);
        Assert.Equal(2.0, ConquestRules.Status(sim, kontor.Id)!.Value.RatePerSecond);
        Assert.True(Sea.RunUntil(sim, () => kontor.CaptureProgress > 0, Ticks(2)));
        Assert.Equal(2, kontor.CaptureOwnerId);

        Assert.True(Sea.RunUntil(sim, () => s.OwnerId == 2, Ticks(55)), $"progress {kontor.CaptureProgress}");
        Assert.All(sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id), b => Assert.Equal(2, b.OwnerId));
        Assert.Equal(2, site.OwnerId);
        Assert.Equal(4, house.Residence.Residents);
        Assert.Equal(inventory, s.Inventory.ToDictionary(kv => kv.Key, kv => kv.Value));
        Assert.Empty(s.TradeOffers);
        Assert.Equal(2, sim.Grid.RoadOwner(roadTile));
        Assert.Equal(2, sim.Grid.TerritoryOwnerAt(Sites.Residence));
        Assert.Equal((0.0, 0), (kontor.CaptureProgress, kontor.CaptureOwnerId));
        Assert.True(sim.State.Buildings.Values.Count(b => b.OwnerId == 2) > player2Buildings);
        Assert.True(sim.State.Players[2].ExploredIslands.ContainsKey(s.IslandId));
        Assert.Equal(1, sim.State.Players[2].ConqueredSettlements);
        Assert.Equal(50, ScoreRules.ComputeAll(sim)[2].Siege);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.SettlementConquered && e.PlayerId == 2 && e.EntityId == s.Id && e.Value == 1);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.SettlementLost && e.PlayerId == 1 && e.EntityId == s.Id && e.Value == 2);
        Assert.All(units, u => Assert.Equal(2, u.OwnerId));
        Assert.False(sim.State.Players[1].IsDefeated); // still owns its ship

        // The new owner builds in the territory, the old one no longer can.
        Assert.True(sim.ExecuteNow(2, new PlaceRoadCommand([new TilePos(52, 42)])).Success);
        Assert.False(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(52, 43)])).Success);

        // The economy keeps running for the new owner.
        for (var i = 0; i < Ticks(180); i++) sim.Tick();
        Assert.Equal(2, s.OwnerId);
        Assert.Equal(2, house.OwnerId);
    }

    [Fact]
    public void Capture_IsBlockedByDefendingUnits()
    {
        var sim = Setup();
        var s = Settlement(sim);
        var kontor = Kontor(sim, s);
        Attack(sim, 3);
        var defender = Troops.Spawn(sim, "infantry", 1, 51.5, AttackY, owner: 1);
        Sea.Ok(sim, 1, new HoldUnitsCommand(Troops.Ids(defender)));
        for (var i = 0; i < Ticks(10); i++) sim.Tick();
        var status = ConquestRules.Status(sim, kontor.Id)!.Value;
        Assert.Equal((CaptureBlock.DefendersNearby, 2), (status.Block, status.Capturer));
        Assert.Equal(0, kontor.CaptureProgress);
        Assert.Equal(1, s.OwnerId);
    }

    [Fact]
    public void Capture_IsBlockedByATower()
    {
        var sim = Setup();
        var s = Settlement(sim);
        var kontor = Kontor(sim, s);
        var tower = Eco.Force(sim, "watchtower", new TilePos(50, 48));
        tower.Enabled = false;
        Attack(sim, 3);
        for (var i = 0; i < Ticks(10); i++) sim.Tick();
        Assert.Equal(CaptureBlock.DefenseBuildingNearby, ConquestRules.Status(sim, kontor.Id)!.Value.Block);
        Assert.Equal(0, kontor.CaptureProgress);

        tower.IsRuin = true;
        for (var i = 0; i < Ticks(3); i++) sim.Tick();
        Assert.True(kontor.CaptureProgress > 0);
    }

    [Fact]
    public void Progress_DecaysWithoutAttackers()
    {
        var sim = Setup();
        var kontor = Kontor(sim, Settlement(sim));
        var units = Attack(sim, 3);
        Assert.True(Sea.RunUntil(sim, () => kontor.CaptureProgress >= 20, Ticks(15)));
        var before = kontor.CaptureProgress;
        foreach (var u in units) sim.State.Units.Remove(u.Id);
        Assert.Equal(CaptureBlock.NoAttackers, ConquestRules.Status(sim, kontor.Id)!.Value.Block);
        for (var i = 0; i < Ticks(5); i++) sim.Tick();
        Assert.Equal(before - 10, kontor.CaptureProgress, 6);
        for (var i = 0; i < Ticks(30); i++) sim.Tick();
        Assert.Equal((0.0, 0), (kontor.CaptureProgress, kontor.CaptureOwnerId));
    }

    [Fact]
    public void Capture_NeedsWar_AndNoPeacefulMode()
    {
        var sim = Setup(war: false);
        var kontor = Kontor(sim, Settlement(sim));
        Attack(sim, 3);
        for (var i = 0; i < Ticks(5); i++) sim.Tick();
        Assert.Equal(CaptureBlock.NotAtWar, ConquestRules.Status(sim, kontor.Id)!.Value.Block);
        Assert.Equal(0, kontor.CaptureProgress);

        var peaceful = Setup();
        var kontor2 = Kontor(peaceful, Settlement(peaceful));
        peaceful.State.Match.PeacefulMode = true;
        Attack(peaceful, 3);
        for (var i = 0; i < Ticks(5); i++) peaceful.Tick();
        Assert.Equal(CaptureBlock.PeacefulMode, ConquestRules.Status(peaceful, kontor2.Id)!.Value.Block);
        Assert.Equal(0, kontor2.CaptureProgress);
    }

    [Fact]
    public void Status_RejectsNonTradingPosts()
    {
        var sim = Setup();
        var house = Eco.Force(sim, "pioneer_residence", Sites.Residence);
        Assert.Null(ConquestRules.Status(sim, house.Id));
        Assert.Null(ConquestRules.Status(sim, 999999));
        Assert.Equal(CaptureBlock.NoAttackers, ConquestRules.Status(sim, Kontor(sim, Settlement(sim)).Id)!.Value.Block);
    }

    [Fact]
    public void LosingTheLastSettlement_WithoutShipsOrUnits_DefeatsThePlayer()
    {
        var sim = Setup();
        var s = Settlement(sim);
        foreach (var id in sim.State.Ships.Values.Where(x => x.OwnerId == 1).Select(x => x.Id).ToList()) sim.State.Ships.Remove(id);
        sim.Tick();
        Assert.False(sim.State.Players[1].IsDefeated);
        Attack(sim, 8);
        Assert.True(Sea.RunUntil(sim, () => sim.State.Players[1].IsDefeated, Ticks(40)));
        Assert.Equal(2, s.OwnerId);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PlayerDefeated && e.PlayerId == 1);
        Assert.False(sim.State.Players[2].IsDefeated);
        Assert.Equal(1, sim.State.Players[2].ConqueredFrom![1]);
        Assert.Equal(1, sim.State.Players[2].TriumphalArchCredits);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.TriumphalArchUnlocked && e.PlayerId == 2 && e.EntityId == 1);
        Assert.False(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(52, 43)])).Success);
    }

    [Fact]
    public void SaveMidCapture_ContinuesIdentically()
    {
        var sim = Setup();
        var s = Settlement(sim);
        Attack(sim, 3);
        for (var i = 0; i < Ticks(20); i++) sim.Tick();
        Assert.True(Kontor(sim, s).CaptureProgress > 30);
        var loaded = Troops.Reload(sim);
        Assert.Equal(Kontor(sim, s).CaptureProgress, Kontor(loaded, loaded.State.Settlements[s.Id]).CaptureProgress);
        Assert.Equal(2, Kontor(loaded, loaded.State.Settlements[s.Id]).CaptureOwnerId);
        for (var i = 0; i < Ticks(40); i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.Equal(2, s.OwnerId);
        Assert.Equal(2, loaded.State.Settlements[s.Id].OwnerId);
        Assert.Equal(SaveGameSerializer.SerializeState(sim.State), SaveGameSerializer.SerializeState(loaded.State));
    }
}
