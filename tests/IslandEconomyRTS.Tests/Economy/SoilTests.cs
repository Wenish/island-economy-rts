using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.World;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-057: green and brown soil (fields grow 1.5× slower on brown soil) and the water mill at a river.</summary>
public class SoilTests
{
    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static MapDefinition Generated(IslesMapSpec spec)
    {
        var id = ProceduralMaps.IslesMapId(spec);
        return ProceduralMaps.TryCreate(id) ?? throw new InvalidOperationException($"{id}: {ProceduralMaps.IslesFailure(id)}");
    }

    private static bool[] Soil(TileMap map)
    {
        var soil = SoilMap.For(map);
        return Enumerable.Range(0, map.TileCount).Select(soil.IsBrown).ToArray();
    }

    /// <summary>A free grass tile in player 1's territory where grain can be planted, brown or green.</summary>
    private static TilePos GrainTile(GameSimulation sim, bool brown)
    {
        var soil = SoilMap.For(sim.Map);
        var preview = new PlacementPreview();
        var s = Sites.Settlement(sim);
        using var unlocks = Eco.Unlocks(sim);
        for (var i = 0; i < sim.Map.TileCount; i++)
        {
            if (sim.State.TerritorySettlement[i] != s.Id || soil.IsBrown(i) != brown) continue;
            var p = sim.Map.PosOf(i);
            if (PlacementCheck.CheckPlanting(sim, 1, [p], "grain", preview)) return p;
        }
        throw new InvalidOperationException($"no {(brown ? "brown" : "green")} grain tile");
    }

    [Fact]
    public void Content_BrownSoilFactorAndWaterMill()
    {
        var db = TestUtil.Content;
        Assert.Equal(1.5, db.Balance.BrownSoilGrowthFactor);
        var mill = db.GetBuilding("water_mill");
        var wind = db.GetBuilding("windmill");
        Assert.True(mill.RequiresRiver);
        Assert.False(wind.RequiresRiver);
        Assert.Equal(wind.Recipe!.CycleSeconds, mill.Recipe!.CycleSeconds);
        Assert.Equal(wind.Recipe.Inputs, mill.Recipe.Inputs);
        Assert.Equal(wind.Recipe.Outputs, mill.Recipe.Outputs);
        Assert.Equal(wind.Unlock, mill.Unlock);
        Assert.Equal(wind.BuildCost.Coins, mill.BuildCost.Coins);
        Assert.Equal(wind.Footprint, mill.Footprint);
        // The AI keeps building windmills for flour (content order).
        Assert.Equal("windmill", AiEconomyModel.For(db).UpstreamOf("flour")!.Id);
    }

    [Fact]
    public void SoilMap_IsDeterministic_AndNotInSave()
    {
        var quick = TestUtil.Content.GetTileMap("archipelago_01").Definition;
        var generated = Generated(new IslesMapSpec(IslesMode.Random, 2, 4242));
        foreach (var def in new[] { quick, generated })
        {
            var a = Soil(TileMap.FromDefinition(def));
            var b = Soil(TileMap.FromDefinition(def));
            Assert.Equal(a, b);
            Assert.Contains(true, a);
        }
        var sim = Sites.Founded();
        Assert.DoesNotContain("soil", System.Text.Encoding.UTF8.GetString(SaveGameSerializer.SerializeStateJson(sim.State)), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Soil(sim.Map), Soil(Reload(sim).Map));
    }

    [Fact]
    public void BrownSoil_ModestPatches_OnlyOnGrassAndForest()
    {
        var maps = new[]
        {
            TestUtil.Content.GetTileMap("archipelago_01"),
            TileMap.FromDefinition(Generated(new IslesMapSpec(IslesMode.Random, 2, 4242))),
            TileMap.FromDefinition(Generated(new IslesMapSpec(IslesMode.Fair, 4, 1234))),
        };
        foreach (var map in maps)
        {
            var soil = SoilMap.For(map);
            int eligible = 0, brown = 0, clustered = 0;
            for (var i = 0; i < map.TileCount; i++)
            {
                var t = map.GetTerrain(i);
                if (!soil.IsBrown(i))
                {
                    if (SoilMap.CanBeBrown(t) && map.GetIslandIndex(i) >= 0) eligible++;
                    continue;
                }
                Assert.True(t is TerrainType.Grass or TerrainType.Forest, $"{map.Id}: brown {t} at {map.PosOf(i)}");
                eligible++;
                brown++;
                var p = map.PosOf(i);
                var neighbours = TilePos.Orthogonal.Count(d => soil.IsBrown(p.Offset(d.X, d.Y), map));
                if (neighbours >= 2) clustered++;
            }
            Assert.Equal(brown, soil.BrownCount);
            var share = (double)brown / eligible;
            Assert.InRange(share, 0.24, 0.36);
            // Patches, not noise: most brown tiles have two or more brown neighbours.
            Assert.True(clustered > 0.75 * brown, $"{map.Id}: {clustered}/{brown} clustered");
        }
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 5)]
    [InlineData(4, 8)]
    public void FairMaps_StartIslandsGetTheSameSoil(int players, int seed)
    {
        var def = Generated(new IslesMapSpec(IslesMode.Fair, players, seed));
        var map = TileMap.FromDefinition(def);
        var soil = SoilMap.For(map);
        var w = map.Width;
        Func<TilePos, TilePos> rot = players == 2
            ? p => new TilePos(w - 1 - p.X, w - 1 - p.Y)
            : p => new TilePos(w - 1 - p.Y, p.X);
        var homes = def.StartPositions.OrderBy(s => s.Index).ToList();
        for (var k = 1; k < homes.Count; k++)
        {
            var tiles = map.GetIslandTiles(map.GetIslandIndex(homes[k - 1].HomeIslandId));
            Assert.Contains(tiles, t => soil.IsBrown(t, map));
            Assert.All(tiles, t => Assert.Equal(soil.IsBrown(t, map), soil.IsBrown(rot(t), map)));
        }
    }

    [Fact]
    public void FairRing_StartIslandsGetTheSameSoil()
    {
        var def = Generated(new IslesMapSpec(IslesMode.Fair, 6, 32, 0, IslandSizeClass.Small, IslandSizeClass.Medium));
        var map = TileMap.FromDefinition(def);
        var soil = SoilMap.For(map);
        string Signature(string islandId)
        {
            var tiles = map.GetIslandTiles(map.GetIslandIndex(islandId));
            string? best = null;
            for (var k = 0; k < 4; k++)
            {
                var pts = tiles.Select(t => (P: Turn(k, t), C: $"{map.GetTerrain(t)}{(soil.IsBrown(t, map) ? "b" : "")}")).ToList();
                var mx = pts.Min(p => p.P.X);
                var my = pts.Min(p => p.P.Y);
                var key = string.Join(";", pts.Select(p => $"{p.P.X - mx},{p.P.Y - my},{p.C}").Order(StringComparer.Ordinal));
                if (best is null || string.CompareOrdinal(key, best) < 0) best = key;
            }
            return best!;
        }
        var starts = def.StartPositions.OrderBy(s => s.Index).Select(s => s.HomeIslandId).ToList();
        var first = Signature(starts[0]);
        Assert.Contains("b", first);
        Assert.All(starts.Skip(1), id => Assert.Equal(first, Signature(id)));
    }

    private static TilePos Turn(int k, TilePos p) => k switch
    {
        0 => p,
        1 => new TilePos(-p.Y, p.X),
        2 => new TilePos(-p.X, -p.Y),
        _ => new TilePos(p.Y, -p.X),
    };

    [Fact]
    public void Fields_GrowSlowerOnBrownSoil_TreesDoNot()
    {
        var sim = Sites.Founded();
        sim.State.Players[1].Treasury = 10000;
        var green = GrainTile(sim, brown: false);
        var brown = GrainTile(sim, brown: true);
        var crop = sim.Content.FindCrop("grain")!;
        var tick = sim.State.Tick;
        Assert.True(Eco.PlantField(sim, [green, brown], "grain").Success);
        Assert.Equal(tick + SimTime.SecondsToTicks(crop.GrowthSeconds), sim.Grid.FieldAt(green)!.ReadyTick);
        Assert.Equal(tick + SimTime.SecondsToTicks(crop.GrowthSeconds * 1.5), sim.Grid.FieldAt(brown)!.ReadyTick);

        // Trees grow the same on any soil.
        Assert.Equal(sim.Content.Balance.TreeGrowthSeconds, SoilRules.GrowthSeconds(sim, sim.Map.Index(brown), null));

        // Harvest regrowth uses the same rule.
        var farm = sim.Content.GetBuilding("grain_farm");
        sim.Grid.ResetGrowth(sim.Map.Index(brown), sim.State.Tick);
        var b = new BuildingState { Id = 999, DefId = farm.Id, OwnerId = 1, HarvestPath = [brown] };
        Assert.True(HarvestRules.Fell(sim, farm, b));
        Assert.Equal(sim.State.Tick - HarvestRules.WorkTicks(farm.Harvest!) + SimTime.SecondsToTicks(crop.GrowthSeconds * 1.5),
            sim.Grid.FieldAt(brown)!.ReadyTick);
    }

    [Fact]
    public void Planner_WantsMoreFieldsOnBrownSoil()
    {
        var sim = Sites.Founded();
        var farm = sim.Content.GetBuilding("grain_farm");
        var crop = sim.Content.FindCrop("grain")!;
        var cycle = farm.Recipe!.CycleSeconds;
        var plain = SettlementPlanner.WantedPlants(sim, farm);
        Assert.Equal((int)Math.Ceiling(crop.GrowthSeconds / cycle) + SettlementPlanner.PlantMargin, plain);
        // A site whose harvest area is mostly brown wants more fields than the green-soil estimate.
        var soil = SoilMap.For(sim.Map);
        var brownSite = Enumerable.Range(0, sim.Map.TileCount).Where(soil.IsBrown).Select(sim.Map.PosOf)
            .First(p => SoilRules.AreaGrowthFactor(sim, farm.Harvest!, p, 2, 2) >= 1.3);
        var factor = SoilRules.AreaGrowthFactor(sim, farm.Harvest!, brownSite, 2, 2);
        Assert.Equal((int)Math.Ceiling(crop.GrowthSeconds * factor / cycle) + SettlementPlanner.PlantMargin,
            SettlementPlanner.WantedPlants(sim, farm, brownSite, 0));
        Assert.True(SettlementPlanner.WantedPlants(sim, farm, brownSite, 0) > plain);
    }

    [Fact]
    public void Save_ContinuesBrownSoilGrowthIdentically()
    {
        var sim = Sites.Founded();
        sim.State.Players[1].Treasury = 10000;
        var brown = GrainTile(sim, brown: true);
        Assert.True(Eco.PlantField(sim, [brown], "grain").Success);
        sim.RunTicks(20);
        var loaded = Reload(sim);
        Assert.Equal(sim.Grid.FieldAt(brown)!.ReadyTick, loaded.Grid.FieldAt(brown)!.ReadyTick);
        foreach (var game in new[] { sim, loaded })
        {
            Assert.True(Eco.PlantField(game, [GrainTile(game, brown: true)], "grain").Success);
            game.RunTicks(200);
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    // ---- water mill ----

    private static GameSimulation RiverTown()
    {
        var sim = Rivers.Founded();
        Sites.SetResidents(sim, Eco.Force(sim, "settler_residence", new TilePos(53, 40)), 80);
        var s = Sites.Settlement(sim);
        Sites.SetTradingPostTier(sim, s, sim.Content.Balance.TradingPostTiers.Count);
        s.Inventory["wood"] = 40;
        s.Inventory["tools"] = 20;
        sim.State.Players[1].Treasury = 5000;
        return sim;
    }

    private static (TilePos Origin, int Rotation) RiverSite(GameSimulation sim)
    {
        var preview = new PlacementPreview();
        for (var y = Rivers.WestFromY; y < Rivers.WestToY - 1; y++)
        {
            var origin = new TilePos(Rivers.WestColumn, y);
            if (PlacementCheck.CheckBuilding(sim, 1, "water_mill", origin, 1, preview)) return (origin, 1);
        }
        throw new InvalidOperationException("no water mill site at the west river");
    }

    [Fact]
    public void WaterMill_NeedsStraightRiverRow()
    {
        var sim = RiverTown();
        var preview = new PlacementPreview();

        // Away from rivers the windmill fits, the water mill does not.
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "windmill", Sites.Residence, 0, preview));
        var r = sim.ExecuteNow(1, new PlaceBuildingCommand("water_mill", Sites.Residence));
        Assert.Equal(CommandRejectReason.InvalidPlacement, r.Reason);
        Assert.Contains("river", r.ToString());

        var (site, rot) = RiverSite(sim);
        // Standing only next to the river (all 4 tiles on land) is rejected.
        var landOnly = new TilePos(site.X + 1, site.Y);
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "water_mill", landOnly, rot, preview));

        // Wrong rotation (front row not on the river) is rejected.
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "water_mill", site, 0, preview));

        // River bend / junction at (WestColumn, SouthRow) is rejected (not a straight river section).
        var bendSite = new TilePos(Rivers.WestColumn - 1, Rivers.SouthRow - 1);
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "water_mill", bendSite, 0, preview));
        Assert.False(PlacementCheck.IsStraightRiverTile(sim.Map, new TilePos(Rivers.WestColumn, Rivers.SouthRow), 0));

        // A bridge on one of the two river tiles blocks the water mill.
        var bridge = sim.ExecuteNow(1, new PlaceRoadCommand([site], RoadKind.Bridge));
        Assert.True(bridge.Success, bridge.ToString());
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "water_mill", site, rot, preview));
        Assert.True(sim.ExecuteNow(1, new RemoveRoadCommand([site])).Success);

        // Half on a straight 2-tile river section + half on land succeeds.
        Assert.True(PlacementCheck.IsStraightRiverTile(sim.Map, site, rot));
        Assert.True(PlacementCheck.IsStraightRiverTile(sim.Map, site.Offset(0, 1), rot));
        var placed = sim.ExecuteNow(1, new PlaceBuildingCommand("water_mill", site, rot));
        Assert.True(placed.Success, placed.ToString());
    }

    [Fact]
    public void WaterMill_MillsFlour_AndSaveContinues()
    {
        var sim = RiverTown();
        var (site, rot) = RiverSite(sim);
        var mill = Eco.Force(sim, "water_mill", site, rot);
        mill.InputStorage["grain"] = 6;
        Eco.RunSeconds(sim, 5);
        var loaded = Reload(sim);
        foreach (var game in new[] { sim, loaded })
            Eco.RunSeconds(game, 60);
        Assert.True(sim.State.Buildings[mill.Id].OutputStorage.GetOrDefault("flour") > 0);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}
