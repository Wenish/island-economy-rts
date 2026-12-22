using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-056: finite iron mountains, large and deep iron mines, gold mine limit per mountain.</summary>
public class MineReserveTests
{
    private static readonly TilePos IronSite = new(45, 36);
    private static readonly TilePos GoldSite = new(45, 51);

    private static readonly Lazy<ContentDatabase> GoldContent = new(() =>
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string map = "Content/Maps/archipelago_01.json";
        var definition = JsonNode.Parse(files[map])!;
        definition["islands"]![0]!["goldDeposits"] = JsonNode.Parse("[ { \"x\": 45, \"y\": 51 } ]");
        files[map] = definition.ToJsonString();
        return ContentLoader.LoadFromFiles(files);
    });

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    /// <summary>Settlement with roads, materials, coins and <paramref name="citizens"/> citizens (0 = settlers only).</summary>
    private static GameSimulation Sim(int citizens = 0)
    {
        var sim = Eco.WithRoads();
        Sites.SetResidents(sim, Eco.Force(sim, citizens > 0 ? "citizen_residence" : "settler_residence", new TilePos(53, 40)), Math.Max(120, citizens));
        var inventory = Sites.Settlement(sim).Inventory;
        inventory["wood"] = 80;
        inventory["bricks"] = 30;
        inventory["tools"] = 40;
        sim.State.Players[1].Treasury = 20000;
        return sim;
    }

    private static Mountain Mountain(GameSimulation sim) => MineRules.MountainAt(sim, IronSite)!;

    private static void SetReserve(GameSimulation sim, int remaining) =>
        sim.State.MineReserves[Mountain(sim).Key] = new MineReserveState { Remaining = remaining };

    /// <summary>A second valid iron mine face on the same mountain.</summary>
    private static (TilePos Origin, int Rotation) SecondFace(GameSimulation sim)
    {
        var preview = new PlacementPreview();
        var mineDef = sim.Content.GetBuilding("iron_mine");
        var used = Footprint.Tiles(IronSite, mineDef.Footprint.Width, mineDef.Footprint.Height, 3).ToHashSet();
        var usedEntrances = MiningRules.Entrances(IronSite, mineDef, 3).ToHashSet();
        foreach (var tile in Mountain(sim).Tiles)
        {
            var p = sim.Map.PosOf(tile);
            for (var rot = 0; rot < 4; rot++)
                if (PlacementCheck.CheckBuilding(sim, 1, "iron_mine", p, rot, preview)
                    && !Footprint.Tiles(p, mineDef.Footprint.Width, mineDef.Footprint.Height, rot).Any(used.Contains)
                    && !MiningRules.Entrances(p, mineDef, rot).Any(usedEntrances.Contains)) return (p, rot);
        }
        throw new InvalidOperationException("no second face");
    }

    private static int Ore(BuildingState b) => b.OutputStorage.GetOrDefault("iron_ore");

    [Fact]
    public void Content_MatchesDd056()
    {
        var db = TestUtil.Content;
        var small = db.GetBuilding("iron_mine");
        var large = db.GetBuilding("large_iron_mine");
        var deep = db.GetBuilding("deep_iron_mine");
        Assert.Equal("large_iron_mine", small.UpgradesTo);
        Assert.Equal("deep_iron_mine", large.UpgradesTo);
        Assert.True(small.Mining!.Finite && large.Mining!.Finite && !deep.Mining!.Finite);
        Assert.False(large.Placeable || deep.Placeable);
        Assert.Equal(0.5, large.Mining.ReserveBonus);
        Assert.True(deep.Mining.RequiresDepleted);
        Assert.Equal(1400, large.BuildCost.Coins);
        Assert.Equal(new UnlockRequirement { TierId = "citizens", MinResidents = 250 }, large.Unlock);
        Assert.Equal(1800, deep.BuildCost.Coins);
        Assert.Equal(new UnlockRequirement { TierId = "citizens", MinResidents = 450 }, deep.Unlock);
        Assert.Equal(1.4, 60 / deep.Recipe!.CycleSeconds, 2);
        Assert.Equal(8, db.GetBuilding("gold_mine").Mining!.MaxPerMountain);
        Assert.Equal(80, db.Balance.SmallMountainReserve);
        Assert.Equal(240, db.Balance.LargeMountainReserve);
    }

    [Fact]
    public void Mountain_StartsWithReserveBySize()
    {
        var sim = Sim();
        var m = Mountain(sim);
        Assert.True(m.Tiles.Count >= sim.Content.Balance.LargeMountainMinTiles);
        Assert.Equal(240, MineRules.Remaining(sim, m));
        Assert.Empty(sim.State.MineReserves);
        var small = m with { Tiles = m.Tiles.Take(10).ToList() };
        Assert.Equal(80, MineRules.OriginalReserve(sim, small));
    }

    [Fact]
    public void Mine_ConsumesReserve_AndIsDepletedAtZero()
    {
        var sim = Sim();
        SetReserve(sim, 2);
        var mine = Eco.Force(sim, "iron_mine", IronSite, rotation: 3);
        Eco.RunSeconds(sim, 200);
        Assert.Equal(2, Ore(mine));
        Assert.Equal(0, MineRules.Remaining(sim, Mountain(sim)));
        Assert.Equal(ProductionStatus.Depleted, mine.Status);
        Eco.RunSeconds(sim, 120);
        Assert.Equal(2, Ore(mine));
        // No new finite mine on an exhausted mountain.
        var (origin, rot) = SecondFace(Sim());
        Assert.Equal(CommandRejectReason.MissingNaturalResource,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", origin, rot)).Reason);
    }

    [Fact]
    public void MinesOnOneMountain_ShareTheReserve()
    {
        var sim = Sim();
        var (origin, rot) = SecondFace(sim);
        var a = Eco.Force(sim, "iron_mine", IronSite, rotation: 3);
        var b = Eco.Force(sim, "iron_mine", origin);
        b.Rotation = rot;
        Eco.RunSeconds(sim, 150);
        Assert.True(Ore(a) >= 2 && Ore(b) >= 2, $"ore {Ore(a)} {Ore(b)}");
        Assert.Equal(240 - Ore(a) - Ore(b), MineRules.Remaining(sim, Mountain(sim)));
    }

    [Fact]
    public void UpgradeToLargeMine_AddsHalfTheOriginalReserveOncePerMountain()
    {
        var sim = Sim(citizens: 250);
        var (origin, rot) = SecondFace(sim);
        var mine = Eco.Force(sim, "iron_mine", IronSite, rotation: 3);
        var other = Eco.Force(sim, "iron_mine", origin);
        other.Rotation = rot;
        mine.OutputStorage["iron_ore"] = 3;
        SetReserve(sim, 0);
        Eco.RunSeconds(sim, 2);
        Assert.Equal(ProductionStatus.Depleted, mine.Status);
        var coins = sim.State.Players[1].Treasury;
        var tools = Eco.Inv(sim, "tools");

        Eco.Ok(sim, new UpgradeMineCommand(mine.Id));
        Assert.Equal("large_iron_mine", mine.DefId);
        Assert.Equal(mine.Id, sim.Grid.BuildingAt(IronSite));
        Assert.Equal(3, Ore(mine));
        Assert.Equal(coins - 1400, sim.State.Players[1].Treasury);
        Assert.Equal(tools - 12, Eco.Inv(sim, "tools"));
        Assert.Equal(120, MineRules.Remaining(sim, Mountain(sim)));

        Eco.Ok(sim, new UpgradeMineCommand(other.Id));
        Assert.Equal(120, MineRules.Remaining(sim, Mountain(sim)));
        Eco.RunSeconds(sim, 2);
        Assert.NotEqual(ProductionStatus.Depleted, mine.Status);
    }

    [Fact]
    public void DeepMine_OnlyOnExhaustedMountain_AndMinesWithoutLimit()
    {
        var sim = Sim(citizens: 450);
        var mine = Eco.Force(sim, "large_iron_mine", IronSite, rotation: 3);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new UpgradeMineCommand(mine.Id)).Reason);
        Assert.Equal("large_iron_mine", mine.DefId);

        SetReserve(sim, 0);
        Eco.Ok(sim, new UpgradeMineCommand(mine.Id));
        Assert.Equal("deep_iron_mine", mine.DefId);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new UpgradeMineCommand(mine.Id)).Reason);
        Eco.RunSeconds(sim, 135);
        Assert.Equal(3, Ore(mine));
        Assert.Equal(0, MineRules.Remaining(sim, Mountain(sim)));
        Assert.NotEqual(ProductionStatus.Depleted, mine.Status);
    }

    [Fact]
    public void UpgradeMine_RejectsForeignLockedAndInvalidTargets()
    {
        var sim = Sim();
        var mine = Eco.Force(sim, "iron_mine", IronSite, rotation: 3);
        var forester = Eco.Force(sim, "forester", Eco.Forester);
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new UpgradeMineCommand(mine.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new UpgradeMineCommand(mine.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new UpgradeMineCommand(forester.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new UpgradeMineCommand(999999)).Reason);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));

        var rich = Sim(citizens: 250);
        var m2 = Eco.Force(rich, "iron_mine", IronSite);
        Sites.Settlement(rich).Inventory["tools"] = 5;
        Assert.Equal(CommandRejectReason.InsufficientResources, rich.ExecuteNow(1, new UpgradeMineCommand(m2.Id)).Reason);
        rich.State.Players[1].Treasury = 100;
        Assert.Equal(CommandRejectReason.InsufficientFunds, rich.ExecuteNow(1, new UpgradeMineCommand(m2.Id)).Reason);
        Assert.Equal("iron_mine", m2.DefId);
    }

    [Fact]
    public void GoldMountain_HoldsAtMostEightMines()
    {
        var sim = GameSimulation.CreateNew(GoldContent.Value, MatchConfigs.QuickPlay("Tester", 42).Calm());
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Eco.Ok(sim, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        Sites.ToLargeStorage(sim, Sites.Settlement(sim), Sites.Ship(sim, 1));
        Eco.Ok(sim, new PlaceRoadCommand(Eco.MainRoad()));
        Eco.Force(sim, "marketplace", new TilePos(48, 48));
        Sites.SetResidents(sim, Eco.Force(sim, "citizen_residence", new TilePos(53, 40)), 150);
        var inventory = Sites.Settlement(sim).Inventory;
        inventory["wood"] = 40;
        inventory["bricks"] = 20;
        inventory["tools"] = 20;
        Assert.True(sim.Validate(1, new PlaceBuildingCommand("gold_mine", GoldSite, 3)).Success);

        var mountain = MineRules.MountainAt(sim, GoldSite)!;
        var others = mountain.Tiles.Select(sim.Map.PosOf).Where(p => p != GoldSite && p != GoldSite.Offset(0, 1)).Take(8).ToList();
        Assert.Equal(8, others.Count);
        foreach (var p in others.Take(7)) Eco.Force(sim, "gold_mine", p, rotation: 3);
        Assert.True(sim.Validate(1, new PlaceBuildingCommand("gold_mine", GoldSite, 3)).Success);
        Eco.Force(sim, "gold_mine", others[7], rotation: 3);
        var result = sim.Validate(1, new PlaceBuildingCommand("gold_mine", GoldSite, 3));
        Assert.Equal(CommandRejectReason.LimitReached, result.Reason);
        Assert.Equal(8, MineRules.CountMines(sim, mountain, DepositKind.Gold));
    }

    [Fact]
    public void Reserves_SurviveSave_AndContinueIdentically()
    {
        var sim = Sim(citizens: 250);
        var mine = Eco.Force(sim, "iron_mine", IronSite, rotation: 3);
        SetReserve(sim, 3);
        Eco.RunSeconds(sim, 200);
        Assert.Equal(ProductionStatus.Depleted, mine.Status);
        Sites.SetResidents(sim, sim.State.Buildings[sim.Grid.BuildingAt(new TilePos(53, 40))], 250);
        Eco.Ok(sim, new UpgradeMineCommand(mine.Id));
        Eco.RunSeconds(sim, 30.4);

        var loaded = Reload(sim);
        var key = Mountain(sim).Key;
        Assert.Equal(120, loaded.State.MineReserves[key].Remaining);
        Assert.True(loaded.State.MineReserves[key].Expanded);
        Assert.Equal("large_iron_mine", loaded.State.Buildings[mine.Id].DefId);
        Eco.RunSeconds(sim, 120);
        Eco.RunSeconds(loaded, 120);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(MineRules.Remaining(sim, Mountain(sim)) < 120);
    }

    [Fact]
    public void OldSaveWithoutReserves_StartsWithFullMountains()
    {
        var sim = Sim();
        Eco.Force(sim, "iron_mine", IronSite, rotation: 3);
        var json = JsonNode.Parse(SaveGameSerializer.SerializeStateJson(sim.State))!.AsObject();
        Assert.True(json.Remove("MineReserves") || json.Remove("mineReserves"));
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            gz.Write(Encoding.UTF8.GetBytes(json.ToJsonString()));
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(ms.ToArray()));
        Assert.Empty(loaded.State.MineReserves);
        Assert.Equal(240, MineRules.Remaining(loaded, Mountain(loaded)));
        Eco.RunSeconds(loaded, 65);
        Assert.Equal(239, MineRules.Remaining(loaded, Mountain(loaded)));
    }
}
