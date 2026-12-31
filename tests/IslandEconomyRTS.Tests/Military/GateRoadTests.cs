using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-161: gates stand over own roads, the people of the town go through them, and a closed gate cuts the road.</summary>
public class GateRoadTests
{
    /// <summary>On the main road between the Trading Post's spur (y 41) and the forester (y 35).</summary>
    private static readonly TilePos OnRoad = new(55, 38);

    private static GameSimulation Rich()
    {
        var sim = Eco.WithRoads();
        sim.State.Players[1].Treasury = 5000;
        foreach (var good in new[] { "wood", "bricks", "tools" }) Sites.Settlement(sim).Inventory[good] = 40;
        return sim;
    }

    private static TilePos OriginOver(string id, TilePos road) => id == "city_gate" ? road.Offset(-1, 0) : road;

    private static void RunUntil(GameSimulation sim, Func<bool> done, int maxTicks = 3000)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            if (done()) return;
            sim.Tick();
        }
        Assert.Fail("condition not reached");
    }

    /// <summary>Closed ring of 12 wall pieces right around a 2×2 building, one of them a gate.</summary>
    private static BuildingState Ring(GameSimulation sim, TilePos inner, TilePos gate)
    {
        BuildingState? result = null;
        for (var dy = -1; dy <= 2; dy++)
        for (var dx = -1; dx <= 2; dx++)
        {
            if (dx is 0 or 1 && dy is 0 or 1) continue;
            var at = inner.Offset(dx, dy);
            var piece = Eco.Force(sim, at == gate ? "gate" : "wall", at);
            if (at == gate) result = piece;
        }
        return result!;
    }

    private static void SetOpen(GameSimulation sim, BuildingState gate, bool open) => Eco.Ok(sim, new SetGateOpenCommand(gate.Id, open));

    // ---- placement ----

    [Theory]
    [InlineData("gate", RoadKind.Road)]
    [InlineData("gate", RoadKind.Paved)]
    [InlineData("wooden_gate", RoadKind.Plaza1)]
    [InlineData("city_gate", RoadKind.Road)]
    public void A_gate_stands_over_an_own_road_and_leaves_it_there(string id, RoadKind kind)
    {
        var sim = Rich();
        foreach (var y in new[] { 38, 39 }) sim.Grid.AddRoad(new TilePos(55, y), 1, Sites.Settlement(sim).Id, kind);
        var roads = sim.State.Roads.Count;
        using (Eco.Unlocks(sim)) Eco.Ok(sim, new PlaceBuildingCommand(id, OriginOver(id, OnRoad)));
        var gate = sim.State.Buildings[sim.Grid.BuildingAt(OnRoad)];
        Assert.Equal(id, gate.DefId);
        Assert.Equal(roads, sim.State.Roads.Count);
        Assert.Equal(kind, sim.State.Roads[sim.Map.Index(OnRoad)].Kind);

        FireRules.MakeRuin(sim, gate);
        Assert.True(sim.Grid.HasRoad(OnRoad));
        Eco.Ok(sim, new DemolishBuildingCommand(gate.Id));
        Assert.Equal(0, sim.Grid.BuildingAt(OnRoad));
        Assert.True(sim.Grid.HasRoad(OnRoad));
    }

    [Fact]
    public void Walls_foreign_roads_and_the_flanks_of_a_city_gate_stay_off_roads()
    {
        var sim = Rich();
        using var _ = Eco.Unlocks(sim);
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "wall", OnRoad, 0, preview));
        Assert.Equal(PlacementTileStatus.OccupiedByRoad, preview.Tiles[0].Status);
        // The road below the left flank instead of the middle, and across the gate.
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "city_gate", OnRoad, 0, preview));
        Assert.Equal(PlacementTileStatus.OccupiedByRoad, preview.Tiles[0].Status);
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "city_gate", OnRoad, 1, preview));

        sim.State.Roads[sim.Map.Index(OnRoad)].OwnerId = 2;
        sim.Grid.Rebuild();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "gate", OnRoad, 0, preview));
        Assert.Equal(PlacementTileStatus.OccupiedByRoad, preview.Tiles[0].Status);
    }

    [Fact]
    public void A_road_runs_through_the_middle_of_an_existing_gate_and_can_be_removed_there()
    {
        var sim = Rich();
        Eco.Force(sim, "city_gate", new TilePos(50, 44)); // x 50..52, y 44..45, passage x 51
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [new TilePos(50, 44)], preview));
        Assert.Equal(PlacementTileStatus.OccupiedByBuilding, preview.Tiles[0].Status);
        var way = Enumerable.Range(43, 4).Select(y => new TilePos(51, y)).ToList();
        Eco.Ok(sim, new PlaceRoadCommand(way));
        Assert.All(way, t => Assert.True(sim.Grid.HasRoad(t)));
        Assert.Single(way.Select(sim.Grid.NetworkAt).Distinct());
        Eco.Ok(sim, new RemoveRoadCommand([new TilePos(51, 44)]));
        Assert.False(sim.Grid.HasRoad(new TilePos(51, 44)));

        Eco.Force(sim, "wall", new TilePos(48, 44));
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [new TilePos(48, 44)], preview));
    }

    // ---- the middle of the city gate ----

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Only_the_middle_of_a_city_gate_is_a_way_through(int rotation)
    {
        var sim = Rich();
        var origin = new TilePos(49, 44);
        Eco.Force(sim, "city_gate", origin, rotation: rotation);
        var nav = LandNavigation.For(sim);
        var tiles = Footprint.Tiles(origin, 3, 2, rotation);
        var middle = tiles.Where(t => rotation % 2 == 0 ? t.X == 50 : t.Y == 45).ToList();
        Assert.Equal(6, tiles.Count);
        Assert.Equal(2, middle.Count);
        foreach (var t in tiles)
        {
            Assert.Equal(middle.Contains(t), nav.IsPassable(t, 1));
            Assert.Equal(!middle.Contains(t), sim.Grid.BlocksWalker(t, 1));
            Assert.False(nav.IsPassable(t, 2));
        }
    }

    [Fact]
    public void Validation_rejects_a_gate_of_even_width()
    {
        const string file = "Content/Data/buildings.json";
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        var at = files[file].IndexOf("\"id\": \"city_gate\"", StringComparison.Ordinal);
        var width = files[file].IndexOf("\"width\": 3", at, StringComparison.Ordinal);
        files[file] = files[file].Remove(width, 10).Insert(width, "\"width\": 2");
        Assert.Contains("odd width", Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files)).Message);
    }

    // ---- carts ----

    [Theory]
    [InlineData("gate")]
    [InlineData("city_gate")]
    public void Carts_collect_through_the_gate_until_it_is_closed(string id)
    {
        var sim = Rich();
        var forester = Eco.Force(sim, "forester", Eco.Forester);
        var gate = Eco.Force(sim, id, OriginOver(id, OnRoad));
        Assert.True(forester.IsRoadConnected);
        forester.OutputStorage["wood"] = 4;
        RunUntil(sim, () => sim.State.Carts.Values.Any(c => c.CargoAmount > 0));

        // Closed behind the loaded cart: nothing is lost, the forester loses its warehouse.
        var before = Eco.Total(sim, "wood");
        SetOpen(sim, gate, false);
        sim.Tick();
        Assert.False(forester.IsRoadConnected);
        Assert.Equal(before, Eco.Total(sim, "wood"));
        Assert.All(sim.State.Carts.Values, c => Assert.DoesNotContain(OnRoad, c.Path.Skip(c.PathIndex + 1)));

        SetOpen(sim, gate, true);
        sim.Tick();
        Assert.True(forester.IsRoadConnected);

        SetOpen(sim, gate, false);
        sim.Tick();
        Assert.False(forester.IsRoadConnected);
        FireRules.MakeRuin(sim, gate); // a breach opens the road again
        sim.Tick();
        Assert.True(forester.IsRoadConnected);
    }

    [Fact]
    public void Saved_while_a_cart_is_under_way_through_the_gate_the_match_continues_the_same()
    {
        var sim = Rich();
        var forester = Eco.Force(sim, "forester", Eco.Forester);
        Eco.Force(sim, "gate", OnRoad);
        var closed = Eco.Force(sim, "gate", new TilePos(55, 50));
        SetOpen(sim, closed, false);
        forester.OutputStorage["wood"] = 4;
        RunUntil(sim, () => sim.State.Carts.Values.Any(c => c.Path.Contains(OnRoad)));
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        foreach (var game in new[] { sim, loaded }) game.RunTicks(600);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    // ---- people on foot ----

    [Fact]
    public void A_carrier_fetches_through_the_gate()
    {
        var sim = Rich();
        Sites.Settlement(sim).Inventory.Remove("wool");
        var weaver = Eco.Force(sim, "weaver", Sites.InlandGrass);
        var gate = Ring(sim, Sites.InlandGrass, new TilePos(49, 48));
        var sheep = Eco.Force(sim, "sheep_farm", new TilePos(46, 48));
        sheep.OutputStorage["wool"] = 4;
        var def = sim.Content.GetBuilding("weaver");
        SetOpen(sim, gate, false);
        Assert.Null(CarrierRules.FindSource(sim, 1, def, weaver.Origin, 0, "wool"));
        SetOpen(sim, gate, true);
        Assert.Equal(sheep.Id, CarrierRules.FindSource(sim, 1, def, weaver.Origin, 0, "wool")?.Id);
        RunUntil(sim, () => weaver.CarrierPath is not null, 100);
        Assert.Equal(gate.Origin, weaver.CarrierPath![0]);
        RunUntil(sim, () => weaver.InputStorage.GetOrDefault("wool") > 0 || weaver.Status == ProductionStatus.Producing);
    }

    [Fact]
    public void A_forester_walks_through_the_gate()
    {
        var sim = Rich();
        var forester = Eco.Force(sim, "forester", Sites.InlandGrass);
        var gate = Ring(sim, Sites.InlandGrass, new TilePos(49, 48));
        Eco.PlantRipe(sim, forester, 5);
        SetOpen(sim, gate, false);
        Assert.Null(HarvestRules.FindPath(sim, forester));
        SetOpen(sim, gate, true);
        Assert.Equal(gate.Origin, HarvestRules.FindPath(sim, forester)![0]);
        FireRules.MakeRuin(sim, sim.State.Buildings[sim.Grid.BuildingAt(new TilePos(52, 48))]);
        SetOpen(sim, gate, false);
        Assert.Equal(new TilePos(52, 48), HarvestRules.FindPath(sim, forester)![0]); // through the breach
    }

    [Fact]
    public void A_mason_walks_through_the_gate()
    {
        var sim = Rich();
        Eco.Force(sim, "quarry", new TilePos(45, 36), rotation: 3); // entrances (46,36) and (46,37)
        var mason = Eco.Force(sim, "stonemason", new TilePos(49, 37));
        var gate = Ring(sim, mason.Origin, new TilePos(48, 37));
        SetOpen(sim, gate, false);
        Assert.Null(QuarryRules.Way(sim, mason));
        SetOpen(sim, gate, true);
        Assert.Equal(gate.Origin, QuarryRules.Way(sim, mason)![0]);
    }

    // ---- units ----

    [Fact]
    public void Own_and_allied_units_pass_a_gate_on_a_road_others_do_not()
    {
        var sim = Rich();
        Eco.Force(sim, "gate", OnRoad);
        var nav = LandNavigation.For(sim);
        Assert.True(nav.IsPassable(OnRoad, 1));
        Assert.False(nav.IsPassable(OnRoad, 2));
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.Alliance, 1);
        Assert.True(nav.IsPassable(OnRoad, 2));
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.War, 1);
        Assert.False(nav.IsPassable(OnRoad, 2));
    }

    // ---- older saves ----

    [Fact]
    public void A_2x2_city_gate_of_an_older_save_becomes_four_gates()
    {
        var sim = Rich();
        var origin = new TilePos(50, 44);
        var old = Eco.Force(sim, "gate", origin); // stands for the old city gate, whose size no longer exists
        old.DefId = "city_gate";
        old.Rotation = 1;
        old.Damage = 200;
        old.GateClosed = true;
        var wall = Eco.Force(sim, "wall", new TilePos(52, 44));

        var state = ReadBack(22);
        var gates = state.Buildings.Values.Where(b => b.DefId == "gate").ToList();
        Assert.DoesNotContain(state.Buildings.Values, b => b.DefId == "city_gate");
        Assert.Equal([origin, origin.Offset(1, 0), origin.Offset(0, 1), origin.Offset(1, 1)], gates.Select(g => g.Origin));
        Assert.Equal(old.Id, gates[0].Id);
        Assert.All(gates, g => Assert.Equal((125, true, 1, old.SettlementId), (g.Damage, g.GateClosed, g.OwnerId, g.SettlementId)));
        Assert.True(state.NextEntityId > gates.Max(g => g.Id));
        var loaded = GameSimulation.FromState(TestUtil.Content, state);
        Assert.Equal(wall.Id, loaded.Grid.BuildingAt(wall.Origin));
        loaded.RunTicks(40);

        Assert.Single(ReadBack(SaveGameSerializer.CurrentFormatVersion).Buildings.Values, b => b.DefId == "city_gate");

        GameState ReadBack(int format)
        {
            var header = SaveGameSerializer.CreateHeader(sim.State, "gates", new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
            header.FormatVersion = format;
            using var ms = new MemoryStream();
            SaveGameSerializer.Write(ms, header, sim.State);
            ms.Position = 0;
            return SaveGameSerializer.Read(ms, TestUtil.Content).State;
        }
    }
}
