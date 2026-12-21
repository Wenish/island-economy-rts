using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-077: triumphal arch credits per defeated opponent, build limit, score and save continuation.</summary>
public class TriumphalArchTests
{
    private const string Arch = "triumphal_arch";

    private static GameSimulation Rich()
    {
        var sim = Eco.WithRoads();
        sim.State.Players[1].Treasury = 100_000;
        var s = Sites.Settlement(sim);
        foreach (var good in new[] { "bricks", "tools" }) s.Inventory[good] = 100;
        return sim;
    }

    /// <summary>Origins (rotation 0, row by row) in player 1's territory where an arch fits, ignoring the credit limit.</summary>
    private static List<TilePos> Sites3(GameSimulation sim)
    {
        var player = sim.State.Players[1];
        var credits = player.TriumphalArchCredits;
        player.TriumphalArchCredits = 1000;
        var map = sim.Map;
        var settlement = Sites.Settlement(sim).Id;
        var found = new List<TilePos>();
        for (var y = 0; y < map.Height && found.Count < 3; y++)
        for (var x = 0; x < map.Width && found.Count < 3; x++)
        {
            var p = new TilePos(x, y);
            if (sim.State.TerritorySettlement[map.Index(p)] != settlement) continue;
            if (found.Any(f => Math.Abs(f.X - p.X) < 2 && Math.Abs(f.Y - p.Y) < 4)) continue;
            if (PlacementCheck.CheckBuilding(sim, 1, Arch, p, 0, new PlacementPreview())) found.Add(p);
        }
        player.TriumphalArchCredits = credits;
        Assert.Equal(3, found.Count);
        return found;
    }

    /// <summary>Removes everything that keeps the player alive and runs the defeat check.</summary>
    private static void Defeat(GameSimulation sim, int playerId)
    {
        foreach (var id in sim.State.Settlements.Values.Where(s => s.OwnerId == playerId).Select(s => s.Id).ToList()) sim.State.Settlements.Remove(id);
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId == playerId).Select(s => s.Id).ToList()) sim.State.Ships.Remove(id);
        foreach (var id in sim.State.Units.Values.Where(u => u.OwnerId == playerId).Select(u => u.Id).ToList()) sim.State.Units.Remove(id);
        DefeatRules.Check(sim);
    }

    [Fact]
    public void Content_DefinesTheArch()
    {
        var def = TestUtil.Content.GetBuilding(Arch);
        Assert.Equal((1, 3), (def.Footprint.Width, def.Footprint.Height));
        Assert.Equal(1000, def.BuildCost.Coins);
        Assert.Contains(def.BuildCost.Goods, g => g.Resource == "bricks" && g.Amount == 20);
        Assert.Contains(def.BuildCost.Goods, g => g.Resource == "tools" && g.Amount == 5);
        Assert.Equal((0.0, 0), (def.UpkeepPerMinute, def.Workers));
        Assert.True(def.RequiresTriumphCredit);
        Assert.Equal(100, def.SiegePoints);
    }

    [Fact]
    public void Defeat_GrantsOneCredit_OnlyToPlayersWhoConqueredFromTheLoser()
    {
        var sim = Sites.Founded();
        sim.State.Players[1].ConqueredFrom = new SortedDictionary<int, int> { [2] = 2 };
        sim.State.Players[2].ConqueredFrom = new SortedDictionary<int, int> { [1] = 1 };
        sim.DrainEvents();

        Defeat(sim, 2);
        Assert.True(sim.State.Players[2].IsDefeated);
        Assert.Equal(1, sim.State.Players[1].TriumphalArchCredits);
        Assert.Equal(0, sim.State.Players[2].TriumphalArchCredits);
        var unlocked = Assert.Single(sim.DrainEvents(), e => e.Type == SimEventType.TriumphalArchUnlocked);
        Assert.Equal((1, 2, 1L), (unlocked.PlayerId, unlocked.EntityId, unlocked.Value));

        // An already defeated player does not grant again.
        DefeatRules.Check(sim);
        Assert.Equal(1, sim.State.Players[1].TriumphalArchCredits);
    }

    [Fact]
    public void Defeat_WithoutConquest_GrantsNothing()
    {
        var sim = Sites.Founded();
        sim.DrainEvents();
        Defeat(sim, 2);
        Assert.True(sim.State.Players[2].IsDefeated);
        Assert.Equal(0, sim.State.Players[1].TriumphalArchCredits);
        Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.TriumphalArchUnlocked);
    }

    [Fact]
    public void Placement_NeedsAFreeCredit_PerArch()
    {
        var sim = Rich();
        var sites = Sites3(sim);
        var player = sim.State.Players[1];

        var locked = sim.ExecuteNow(1, new PlaceBuildingCommand(Arch, sites[0]));
        Assert.Equal(CommandRejectReason.NotUnlocked, locked.Reason);

        player.TriumphalArchCredits = 1;
        Assert.Equal(1, MonumentRules.FreeTriumphCredits(sim, 1, sim.Content.GetBuilding(Arch)));
        Eco.Ok(sim, new PlaceBuildingCommand(Arch, sites[0]));
        Assert.Equal(0, MonumentRules.FreeTriumphCredits(sim, 1, sim.Content.GetBuilding(Arch)));
        // The unfinished arch already uses the credit.
        var second = sim.ExecuteNow(1, new PlaceBuildingCommand(Arch, sites[1]));
        Assert.Equal(CommandRejectReason.LimitReached, second.Reason);

        player.TriumphalArchCredits = 2;
        Eco.Ok(sim, new PlaceBuildingCommand(Arch, sites[1]));
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new PlaceBuildingCommand(Arch, sites[2])).Reason);
    }

    [Fact]
    public void PlacingTwoArchesInOneBatch_WithOneCredit_RejectsTheSecond()
    {
        var sim = Rich();
        var sites = Sites3(sim);
        sim.State.Players[1].TriumphalArchCredits = 1;
        var preview = new PlacementPreview();
        PlacementCheck.CheckBuildings(sim, 1, Arch, [sites[0], sites[1]], 0, preview);
        Assert.Equal(1, preview.ValidCount);
        Assert.Equal(CommandRejectReason.LimitReached, preview.Items[1].Reason);
    }

    [Fact]
    public void DemolishedArch_MayBeRebuilt()
    {
        var sim = Rich();
        var sites = Sites3(sim);
        sim.State.Players[1].TriumphalArchCredits = 1;
        Eco.Ok(sim, new PlaceBuildingCommand(Arch, sites[0]));
        var arch = Sites.LastBuilding(sim);
        Eco.Ok(sim, new DemolishBuildingCommand(arch.Id));
        Assert.Equal(0, MonumentRules.CountForPlayer(sim, 1, Arch));
        Eco.Ok(sim, new PlaceBuildingCommand(Arch, sites[1]));
    }

    [Fact]
    public void CompletedArch_Adds100SiegePoints()
    {
        var sim = Rich();
        var sites = Sites3(sim);
        var before = ScoreRules.ComputeAll(sim)[1].Siege;
        var arch = Eco.Force(sim, Arch, sites[0]);
        Assert.Equal(ConstructionState.Completed, arch.Construction);
        Assert.Equal(before + 100, ScoreRules.ComputeAll(sim)[1].Siege);
        arch.Construction = ConstructionState.UnderConstruction;
        Assert.Equal(before, ScoreRules.ComputeAll(sim)[1].Siege);
    }

    [Fact]
    public void Save_KeepsCreditsAndConquests()
    {
        var sim = Sites.Founded();
        var fresh = System.Text.Encoding.UTF8.GetString(SaveGameSerializer.SerializeState(sim.State));
        Assert.DoesNotContain("ConqueredFrom", fresh, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TriumphalArchCredits", fresh, StringComparison.OrdinalIgnoreCase);

        sim.State.Players[1].ConqueredFrom = new SortedDictionary<int, int> { [2] = 3 };
        sim.State.Players[1].TriumphalArchCredits = 2;
        var loaded = Troops.Reload(sim);
        Assert.Equal(2, loaded.State.Players[1].TriumphalArchCredits);
        Assert.Equal(3, loaded.State.Players[1].ConqueredFrom![2]);
        Assert.Null(loaded.State.Players[2].ConqueredFrom);
        Assert.Equal(SaveGameSerializer.SerializeState(sim.State), SaveGameSerializer.SerializeState(loaded.State));
    }
}
