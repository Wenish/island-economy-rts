using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>DD-015: beach tiles are reserved for coastal buildings and Kai (quay) tiles. On archipelago_01 the
/// beach east of the Trading Post is the column x=58 (water from x=59); at y=34 and y=52 the beach is two tiles
/// wide, so x=57 there is inner beach without water contact.</summary>
public class CoastQuayTests
{
    private static readonly TilePos Fisherman = Sites.CoastalSite; // (58,46) beach next to water
    private static readonly TilePos[] QuayToFisherman = [new(58, 43), new(58, 44), new(58, 45)];

    private static GameSimulation FoundedWithBricks(int bricks = 20)
    {
        var sim = Sites.Founded();
        Sites.Settlement(sim).Inventory["bricks"] = bricks;
        return sim;
    }

    private static bool IsBeach(GameSimulation sim, TilePos p) => sim.Map.GetTerrain(sim.Map.Index(p)) == TerrainType.Beach;

    [Fact]
    public void Non_coastal_building_touching_beach_is_rejected()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        // 2×2 at (57,44): x=57 grass, x=58 beach.
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(57, 44), 0, preview));
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[0].Status);
        Assert.Equal(PlacementTileStatus.BeachReserved, preview.Tiles[1].Status);
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[2].Status);
        Assert.Equal(PlacementTileStatus.BeachReserved, preview.Tiles[3].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement, preview.PrimaryReason);
        Assert.Contains("beach", preview.Detail);
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", new TilePos(57, 44))).Reason);
    }

    [Fact]
    public void Fisherman_on_beach_next_to_water_is_valid()
    {
        var sim = Sites.Founded();
        Assert.True(IsBeach(sim, Fisherman));
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "fishermans_hut", Fisherman, 0, preview), preview.Detail);
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[0].Status);
    }

    [Fact]
    public void Shipyard_may_cover_beach_and_grass()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        // 3×3 at (56,46): x=56..57 grass, x=58 beach next to water.
        PlacementCheck.CheckBuilding(sim, 1, "small_shipyard", new TilePos(56, 46), 0, preview);
        Assert.Contains(preview.Tiles, t => IsBeach(sim, t.Pos));
        Assert.Contains(preview.Tiles, t => !IsBeach(sim, t.Pos));
        Assert.All(preview.Tiles, t => Assert.Equal(PlacementTileStatus.Valid, t.Status));
        Assert.NotEqual(CommandRejectReason.InvalidPlacement, preview.Items[0].Reason);
        Assert.NotEqual(CommandRejectReason.NotCoastal, preview.Items[0].Reason);
    }

    [Theory]
    [InlineData(57, 34)]
    [InlineData(57, 52)]
    public void Fisherman_on_inner_beach_without_water_contact_is_not_coastal(int x, int y)
    {
        var sim = Sites.Founded();
        var tile = new TilePos(x, y);
        Assert.True(IsBeach(sim, tile));
        Assert.False(sim.Map.IsCoastal(tile));
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "fishermans_hut", tile, 0, preview));
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[0].Status);
        Assert.Equal(CommandRejectReason.NotCoastal, preview.PrimaryReason);
    }

    [Theory]
    [InlineData(58, 34)]
    [InlineData(58, 52)]
    public void Fisherman_on_beach_corner_without_land_behind_is_rejected(int x, int y)
    {
        // DD-038: only beach and water around the tile, so no normal road could ever reach the hut.
        var sim = Sites.Founded();
        var tile = new TilePos(x, y);
        Assert.True(IsBeach(sim, tile));
        Assert.All(TilePos.Orthogonal, d => Assert.True(IsBeach(sim, tile.Offset(d.X, d.Y)) || sim.Map.IsWater(tile.Offset(d.X, d.Y))));
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "fishermans_hut", tile, 0, preview));
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[0].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement, preview.PrimaryReason);
        Assert.Equal("needs normal land next to it for a road", preview.Detail);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", tile)).Reason);
    }

    [Fact]
    public void Fisherman_next_to_forest_has_land_access()
    {
        // (57,33) is beach with water to the east and forest to the west.
        var sim = Sites.Founded();
        Assert.True(PlacementCheck.HasLandAccess(sim, 1, new TilePos(57, 33), 1, 1));
        Assert.False(PlacementCheck.HasLandAccess(sim, 1, new TilePos(58, 34), 1, 1));
    }

    [Fact]
    public void Fisherman_whose_only_land_neighbour_is_built_over_is_rejected()
    {
        // (58,46): beach above, below and water east; its only land neighbour (57,46) is covered by a residence.
        var sim = Sites.Founded();
        Eco.Force(sim, "pioneer_residence", new TilePos(56, 46));
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "fishermans_hut", Fisherman, 0, preview));
        Assert.Equal("needs normal land next to it for a road", preview.Detail);
    }

    [Fact]
    public void Normal_road_on_beach_is_rejected()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [new TilePos(58, 44)], preview));
        Assert.Equal(PlacementTileStatus.BeachReserved, preview.Tiles[0].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(58, 44)])).Reason);
        Assert.Empty(sim.State.Roads);
    }

    [Fact]
    public void Quay_off_beach_is_rejected()
    {
        var sim = FoundedWithBricks();
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [new TilePos(57, 44)], preview, RoadKind.Quay));
        Assert.Equal(PlacementTileStatus.QuayNeedsBeach, preview.Tiles[0].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(57, 44)], RoadKind.Quay)).Reason);
        Assert.Empty(sim.State.Roads);
    }

    [Fact]
    public void Quay_on_beach_charges_quay_cost_and_connects_a_fisherman()
    {
        var sim = FoundedWithBricks();
        var s = Sites.Settlement(sim);
        var player = sim.State.Players[1];
        var cost = sim.Content.Balance.QuayCost;
        Assert.Equal(15, cost.Coins);
        Assert.Equal(2, cost.Goods.Single(g => g.Resource == "bricks").Amount);
        var treasury = player.Treasury;

        var r = sim.ExecuteNow(1, new PlaceRoadCommand(QuayToFisherman, RoadKind.Quay));
        Assert.True(r.Success, r.ToString());
        Assert.All(QuayToFisherman, p => Assert.Equal(RoadKind.Quay, sim.State.Roads[sim.Map.Index(p)].Kind));
        Assert.Equal(treasury - 3 * cost.Coins, player.Treasury);
        Assert.Equal(20 - 3 * 2, s.GetAmount("bricks"));

        Assert.True(sim.Grid.IsFootprintConnected(Fisherman, 1, 1, 0, 1));
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", Fisherman)).Success);
        Sites.CompleteAll(sim);
        Assert.True(sim.Grid.IsConnected(Sites.LastBuilding(sim)));
    }

    [Fact]
    public void Quay_without_bricks_is_rejected()
    {
        var sim = FoundedWithBricks(0);
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [new TilePos(58, 44)], preview, RoadKind.Quay));
        Assert.Equal(CommandRejectReason.InsufficientResources, preview.PrimaryReason);
    }

    [Fact]
    public void Road_drag_over_own_quay_reports_existing_road()
    {
        var sim = FoundedWithBricks();
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(58, 44)], RoadKind.Quay)).Success);
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckRoads(sim, 1, [new TilePos(56, 44), new TilePos(57, 44), new TilePos(58, 44)], preview));
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[1].Status);
        Assert.Equal(PlacementTileStatus.ExistingRoad, preview.Tiles[2].Status);
        Assert.Equal(2, preview.NewTileCount);
        var treasury = sim.State.Players[1].Treasury;
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(56, 44), new TilePos(57, 44), new TilePos(58, 44)])).Success);
        Assert.Equal(treasury - 2 * sim.Content.Balance.RoadCost.Coins, sim.State.Players[1].Treasury);
        Assert.Equal(RoadKind.Quay, sim.State.Roads[sim.Map.Index(new TilePos(58, 44))].Kind);
        Assert.Equal(RoadKind.Road, sim.State.Roads[sim.Map.Index(new TilePos(57, 44))].Kind);
    }

    [Fact]
    public void Removing_a_quay_refunds_by_quay_cost()
    {
        var sim = FoundedWithBricks();
        var s = Sites.Settlement(sim);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(58, 44)], RoadKind.Quay)).Success);
        var treasury = sim.State.Players[1].Treasury;
        var bricks = s.GetAmount("bricks");
        Assert.True(sim.ExecuteNow(1, new RemoveRoadCommand([new TilePos(58, 44)])).Success);
        Assert.Empty(sim.State.Roads);
        var fraction = sim.Content.Balance.RoadRemoveRefundFraction;
        var cost = sim.Content.Balance.QuayCost;
        Assert.Equal(treasury + (int)Math.Floor(cost.Coins * fraction), sim.State.Players[1].Treasury);
        Assert.Equal(bricks + (int)Math.Floor(2 * fraction), s.GetAmount("bricks"));
    }

    [Fact]
    public void Quay_outside_own_territory_is_rejected()
    {
        var sim = FoundedWithBricks();
        var ship2 = Sites.Ship(sim, 2);
        ship2.X = 45.5; ship2.Y = 66.5;
        Assert.True(sim.ExecuteNow(2, new FoundSettlementCommand(ship2.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation)).Success);
        var p2 = Sites.Settlement(sim, 2);
        TilePos? foreign = null, unclaimed = null;
        for (var y = 0; y < sim.Map.Height; y++)
        for (var x = 0; x < sim.Map.Width; x++)
        {
            var p = new TilePos(x, y);
            if (!IsBeach(sim, p) || sim.Grid.BuildingAt(sim.Map.Index(p)) != 0) continue;
            var owner = sim.Grid.TerritoryAt(p);
            if (owner == p2.Id) foreign ??= p;
            else if (owner == 0) unclaimed ??= p;
        }
        Assert.NotNull(foreign);
        Assert.NotNull(unclaimed);
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [foreign.Value, unclaimed.Value], preview, RoadKind.Quay));
        Assert.Equal(PlacementTileStatus.ForeignTerritory, preview.Tiles[0].Status);
        Assert.Equal(PlacementTileStatus.NotInTerritory, preview.Tiles[1].Status);
        Assert.Equal(CommandRejectReason.NotInTerritory, sim.ExecuteNow(1, new PlaceRoadCommand([foreign.Value], RoadKind.Quay)).Reason);
    }

    [Fact]
    public void Save_round_trip_keeps_quay_kind_and_continues()
    {
        var sim = FoundedWithBricks();
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand(QuayToFisherman, RoadKind.Quay)).Success);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(56, 43), new TilePos(57, 43)])).Success);
        using var stream = new MemoryStream();
        SaveGameSerializer.Write(stream, SaveGameSerializer.CreateHeader(sim.State, "quay", new DateTime(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc)), sim.State);
        stream.Position = 0;
        var (header, state) = SaveGameSerializer.Read(stream, TestUtil.Content);
        Assert.Equal(SaveGameSerializer.CurrentFormatVersion, header.FormatVersion);
        var loaded = GameSimulation.FromState(TestUtil.Content, state);
        Assert.True(SaveGameSerializer.CurrentFormatVersion >= 6);
        Assert.Equal(RoadKind.Quay, loaded.State.Roads[loaded.Map.Index(new TilePos(58, 44))].Kind);
        Assert.Equal(RoadKind.Road, loaded.State.Roads[loaded.Map.Index(new TilePos(57, 43))].Kind);
        Assert.True(loaded.Grid.IsFootprintConnected(Fisherman, 1, 1, 0, 1));

        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", Fisherman)).Success);
        Assert.True(loaded.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", Fisherman)).Success);
        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Place_road_command_json_round_trips_kind_and_defaults_to_road()
    {
        var json = CommandSerializer.Serialize(new PlaceRoadCommand([new TilePos(58, 44)], RoadKind.Quay));
        var back = Assert.IsType<PlaceRoadCommand>(CommandSerializer.Deserialize(json));
        Assert.Equal(RoadKind.Quay, back.Kind);
        Assert.Equal([new TilePos(58, 44)], back.Tiles);

        // Old JSON without kind (protocol 8 payload shape) still means a normal road.
        var legacy = CommandSerializer.Serialize(new PlaceRoadCommand([new TilePos(1, 2)]));
        var stripped = legacy.Replace(",\"kind\":\"road\"", "").Replace("\"kind\":\"road\",", "");
        Assert.DoesNotContain("kind", stripped);
        var old = Assert.IsType<PlaceRoadCommand>(CommandSerializer.Deserialize(stripped));
        Assert.Equal(RoadKind.Road, old.Kind);
        Assert.Equal([new TilePos(1, 2)], old.Tiles);
    }

    [Fact]
    public void Unknown_road_kind_is_rejected()
    {
        var sim = FoundedWithBricks();
        Assert.Equal(CommandRejectReason.InvalidArgument,
            sim.Validate(1, new PlaceRoadCommand([new TilePos(58, 44)], (RoadKind)200)).Reason);
    }
}
