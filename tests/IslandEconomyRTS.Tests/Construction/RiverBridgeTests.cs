using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.World;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>DD-016: rivers are land for islands but not buildable; roads cross them only as bridges, which every road
/// kind builds by itself (DD-093, <see cref="RoadTypes.KindOn"/>); walkers step on river tiles only where a bridge stands. Uses the patched
/// river map of <see cref="Rivers"/> (south river y=47, x=38..58; west river x=47, y=31..42).</summary>
public class RiverBridgeTests
{
    private static readonly TilePos Bridge = new(50, Rivers.SouthRow);
    private static readonly TilePos[] RoadNorth = [new(50, 44), new(50, 45), new(50, 46)];
    private static readonly TilePos[] RoadSouth = [new(50, 48), new(50, 49), new(50, 50)];

    private static void Ok(GameSimulation sim, IGameCommand cmd)
    {
        var r = sim.ExecuteNow(1, cmd);
        Assert.True(r.Success, $"{cmd.GetType().Name}: {r}");
    }

    private static void RunUntil(GameSimulation sim, Func<bool> done, int maxTicks = 3000)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            if (done()) return;
            sim.Tick();
        }
        Assert.Fail("condition not reached");
    }

    [Fact]
    public void River_terrain_is_land_but_not_water_buildable_or_coastal()
    {
        Assert.Equal(6, (int)TerrainType.River);
        Assert.True(TerrainInfo.IsLand(TerrainType.River));
        Assert.True(TerrainInfo.IsRiver(TerrainType.River));
        Assert.False(TerrainInfo.IsWater(TerrainType.River));
        Assert.False(TerrainInfo.IsNavigable(TerrainType.River));
        Assert.False(TerrainInfo.IsBuildable(TerrainType.River));

        var map = Rivers.Content.GetTileMap("archipelago_01");
        var west = map.GetIslandIndex("west_isle");
        Assert.Equal(TerrainType.River, map.GetTerrain(Bridge));
        // The island stays one island: both banks and the river itself belong to west_isle.
        Assert.Equal(west, map.GetIslandIndex(Bridge));
        Assert.Equal(west, map.GetIslandIndex(new TilePos(50, 46)));
        Assert.Equal(west, map.GetIslandIndex(new TilePos(50, 48)));
        // A river is not water: the bank tile is not coastal, the river mouth next to the shallows is land.
        Assert.False(map.IsCoastal(new TilePos(50, 46)));
        Assert.True(map.IsCoastal(new TilePos(Rivers.SouthToX, Rivers.SouthRow)));
        Assert.False(map.IsNavigable(Bridge.X, Bridge.Y));
    }

    [Fact]
    public void Bridge_on_river_charges_bridge_cost_and_stores_kind()
    {
        var sim = Rivers.Founded();
        var s = Sites.Settlement(sim);
        var player = sim.State.Players[1];
        var cost = sim.Content.Balance.BridgeCost;
        Assert.Equal(10, cost.Coins);
        Assert.Equal(2, cost.Goods.Single(g => g.Resource == "wood").Amount);
        var treasury = player.Treasury;
        var wood = s.GetAmount("wood");

        Ok(sim, new PlaceRoadCommand([Bridge, Bridge.Offset(1, 0)], RoadKind.Bridge));
        Assert.Equal(RoadKind.Bridge, sim.State.Roads[sim.Map.Index(Bridge)].Kind);
        Assert.Equal(treasury - 2 * cost.Coins, player.Treasury);
        Assert.Equal(wood - 2 * 2, s.GetAmount("wood"));
    }

    /// <summary>River map with test residents of <paramref name="defId"/> and bricks in stock.</summary>
    private static GameSimulation WithResidents(string defId, int residents, int bricks = 60)
    {
        var sim = Rivers.Founded();
        Sites.SetResidents(sim, Eco.Force(sim, defId, new TilePos(52, 43)), residents);
        Sites.Settlement(sim).Inventory["bricks"] = bricks;
        return sim;
    }

    private static RoadKind KindAt(GameSimulation sim, TilePos p) => sim.State.Roads[sim.Map.Index(p)].Kind;

    private static readonly TilePos[] Crossing = [.. RoadNorth, Bridge, .. RoadSouth];

    [Fact]
    public void Road_drag_across_a_river_builds_the_bridge_and_charges_each_tile_its_own_cost()
    {
        var sim = Rivers.Founded();
        var s = Sites.Settlement(sim);
        var player = sim.State.Players[1];
        var (treasury, wood) = (player.Treasury, s.GetAmount("wood"));
        var bal = sim.Content.Balance;
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckRoads(sim, 1, Crossing, preview));
        Assert.True(preview.AllValid);
        Assert.Equal((7, 1), (preview.NewTileCount, preview.NewBridgeCount));
        Assert.Equal(6 * bal.RoadCost.Coins + bal.BridgeCost.Coins, preview.TotalCoins);

        Ok(sim, new PlaceRoadCommand(Crossing));
        Assert.Equal(RoadKind.Bridge, KindAt(sim, Bridge));
        Assert.All(RoadNorth.Concat(RoadSouth), p => Assert.Equal(RoadKind.Road, KindAt(sim, p)));
        Assert.Equal(treasury - preview.TotalCoins, player.Treasury);
        Assert.Equal(wood - 2, s.GetAmount("wood"));
        Assert.Equal(sim.Grid.NetworkAt(RoadNorth[0]), sim.Grid.NetworkAt(RoadSouth[^1]));
    }

    [Fact]
    public void Quay_on_a_river_mouth_builds_a_wooden_bridge()
    {
        var sim = Rivers.Founded();
        var mouth = new TilePos(Rivers.SouthToX, Rivers.SouthRow);
        Ok(sim, new PlaceRoadCommand([mouth], RoadKind.Quay));
        Assert.Equal(RoadKind.Bridge, KindAt(sim, mouth));
    }

    [Fact]
    public void Road_across_a_river_without_wood_skips_only_the_bridge()
    {
        var sim = Rivers.Founded();
        Sites.Settlement(sim).Inventory.Remove("wood");
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckRoads(sim, 1, Crossing, preview));
        Assert.Equal(CommandRejectReason.InsufficientResources, preview.Items[3].Reason);
        Assert.Equal((6, 0), (preview.NewTileCount, preview.NewBridgeCount));
        Ok(sim, new PlaceRoadCommand(Crossing));
        Assert.False(sim.Grid.HasRoad(Bridge));
        Assert.Equal(6, sim.State.Roads.Count);
    }

    [Theory]
    [InlineData(RoadKind.Paved, RoadKind.PavedBridge, "settler_residence", 20, 150)]
    [InlineData(RoadKind.Plaza1, RoadKind.PlazaBridge, "settler_residence", 200, 200)]
    [InlineData(RoadKind.Plaza2, RoadKind.PlazaBridge, "citizen_residence", 250, 200)]
    [InlineData(RoadKind.Plaza3, RoadKind.PlazaBridge, "citizen_residence", 250, 200)]
    public void Fast_roads_cross_a_river_on_a_stone_bridge_with_their_speed(RoadKind surface, RoadKind bridge, string residence, int residents, int speed)
    {
        var sim = WithResidents(residence, residents);
        var s = Sites.Settlement(sim);
        var cost = sim.Content.Balance.StoneBridgeCost;
        Assert.Equal((15, "bricks", 2), (cost.Coins, cost.Goods.Single().Resource, cost.Goods.Single().Amount));
        var (treasury, bricks, wood) = (sim.State.Players[1].Treasury, s.GetAmount("bricks"), s.GetAmount("wood"));

        Ok(sim, new PlaceRoadCommand([Bridge], surface));
        Assert.Equal(bridge, KindAt(sim, Bridge));
        Assert.Equal(speed, sim.Grid.RoadSpeedPercent(Bridge));
        Assert.Equal(treasury - 15, sim.State.Players[1].Treasury);
        Assert.Equal((bricks - 2, wood), (s.GetAmount("bricks"), s.GetAmount("wood")));
    }

    [Fact]
    public void Locked_surface_builds_no_bridge_either()
    {
        var sim = WithResidents("settler_residence", 10);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlaceRoadCommand([Bridge], RoadKind.Paved)).Reason);
        // Plaza II needs citizens, even though its bridge is the same as the one of Plaza I.
        var settlers = WithResidents("settler_residence", 200);
        Assert.Equal(CommandRejectReason.NotUnlocked, settlers.ExecuteNow(1, new PlaceRoadCommand([Bridge], RoadKind.Plaza2)).Reason);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlaceRoadCommand([Bridge], RoadKind.PavedBridge)).Reason);
        Assert.Empty(sim.State.Roads);
        Assert.Empty(settlers.State.Roads);
    }

    [Fact]
    public void Fast_road_upgrades_an_existing_bridge_at_full_price_and_a_plain_road_keeps_it()
    {
        var sim = WithResidents("settler_residence", 200);
        Ok(sim, new PlaceRoadCommand(Crossing));
        var treasury = sim.State.Players[1].Treasury;
        var bricks = Sites.Settlement(sim).GetAmount("bricks");
        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Paved));
        Assert.Equal(RoadKind.PavedBridge, KindAt(sim, Bridge));
        Assert.Equal(treasury - 15, sim.State.Players[1].Treasury);
        Assert.Equal(bricks - 2, Sites.Settlement(sim).GetAmount("bricks"));

        foreach (var kind in new[] { RoadKind.Road, RoadKind.Quay, RoadKind.Bridge, RoadKind.Paved })
            Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceRoadCommand([Bridge], kind)).Reason);
        Assert.Equal(RoadKind.PavedBridge, KindAt(sim, Bridge));
        Assert.Equal(treasury - 15, sim.State.Players[1].Treasury);

        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Plaza1));
        Assert.Equal(RoadKind.PlazaBridge, KindAt(sim, Bridge));
        // A bridge kind sent for a land road changes nothing there.
        Assert.False(sim.ExecuteNow(1, new PlaceRoadCommand([RoadNorth[0]], RoadKind.PavedBridge)).Success);
        Assert.Equal(RoadKind.Road, KindAt(sim, RoadNorth[0]));
    }

    [Fact]
    public void Stone_bridges_survive_save_and_continue_identically()
    {
        var sim = WithResidents("settler_residence", 200);
        Ok(sim, new PlaceRoadCommand(Crossing, RoadKind.Paved));
        Ok(sim, new PlaceRoadCommand([Bridge.Offset(1, 0)], RoadKind.Plaza1));
        var loaded = GameSimulation.FromState(Rivers.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(RoadKind.PavedBridge, KindAt(loaded, Bridge));
        Assert.Equal(200, loaded.Grid.RoadSpeedPercent(Bridge.Offset(1, 0)));
        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Bridge_off_river_is_rejected()
    {
        var sim = Rivers.Founded();
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [new TilePos(50, 46), new TilePos(Sites.Rock.X, Sites.Rock.Y)], preview, RoadKind.Bridge));
        Assert.Equal(PlacementTileStatus.BridgeNeedsRiver, preview.Tiles[0].Status);
        Assert.Equal(PlacementTileStatus.UnbuildableTerrain, preview.Tiles[1].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(50, 46)], RoadKind.Bridge)).Reason);
        Assert.Empty(sim.State.Roads);
    }

    [Fact]
    public void Buildings_on_river_are_rejected()
    {
        var sim = Rivers.Founded();
        var preview = new PlacementPreview();
        // 2×2 at (50,46): y=46 grass, y=47 river.
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(50, 46), 0, preview));
        Assert.Equal(PlacementTileStatus.UnbuildableTerrain, preview.Tiles[2].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", new TilePos(50, 46))).Reason);
    }

    [Fact]
    public void Bridge_without_wood_is_rejected()
    {
        var sim = Rivers.Founded();
        Sites.Settlement(sim).Inventory.Remove("wood");
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckRoads(sim, 1, [Bridge], preview, RoadKind.Bridge));
        Assert.Equal(CommandRejectReason.InsufficientResources, preview.PrimaryReason);
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new PlaceRoadCommand([Bridge], RoadKind.Bridge)).Reason);
    }

    [Fact]
    public void Bridge_outside_own_territory_is_rejected()
    {
        // Player 2 holds the Trading Post above the river; player 1 settles south of it (territory ends at y=48).
        var sim = GameSimulation.CreateNew(Rivers.Content, MatchConfigs.QuickPlay("Tester", 42).Calm());
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        var ship1 = Sites.Ship(sim, 1);
        var ship2 = Sites.Ship(sim, 2);
        (ship2.X, ship2.Y) = (ship1.X, ship1.Y);
        (ship1.X, ship1.Y) = (45.5, 66.5);
        Assert.True(sim.ExecuteNow(2, new FoundSettlementCommand(ship2.Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        // DD-035: with Anno-sized ranges a second settlement in the south would claim the rest of the river row,
        // so player 1 stays without territory here; tiles outside P2's square remain unclaimed.
        var p2 = Sites.Settlement(sim, 2);
        TilePos? foreign = null, unclaimed = null;
        for (var x = Rivers.SouthFromX; x <= Rivers.SouthToX; x++)
        {
            var p = new TilePos(x, Rivers.SouthRow);
            var owner = sim.Grid.TerritoryAt(p);
            if (owner == p2.Id) foreign ??= p;
            else if (owner == 0) unclaimed ??= p;
        }
        Assert.NotNull(foreign);
        Assert.NotNull(unclaimed);
        var preview = new PlacementPreview();
        foreach (var kind in new[] { RoadKind.Bridge, RoadKind.Road })
        {
            Assert.False(PlacementCheck.CheckRoads(sim, 1, [foreign.Value, unclaimed.Value], preview, kind));
            Assert.Equal(PlacementTileStatus.ForeignTerritory, preview.Tiles[0].Status);
            Assert.Equal(PlacementTileStatus.NotInTerritory, preview.Tiles[1].Status);
        }
        Assert.Equal(CommandRejectReason.NotInTerritory, sim.ExecuteNow(1, new PlaceRoadCommand([foreign.Value], RoadKind.Bridge)).Reason);
    }

    [Fact]
    public void Removing_a_bridge_refunds_by_bridge_cost()
    {
        var sim = Rivers.Founded();
        var s = Sites.Settlement(sim);
        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        var treasury = sim.State.Players[1].Treasury;
        var wood = s.GetAmount("wood");
        Ok(sim, new RemoveRoadCommand([Bridge]));
        Assert.Empty(sim.State.Roads);
        var fraction = sim.Content.Balance.RoadRemoveRefundFraction;
        Assert.Equal(treasury + (int)Math.Floor(sim.Content.Balance.BridgeCost.Coins * fraction), sim.State.Players[1].Treasury);
        Assert.Equal(wood + (int)Math.Floor(2 * fraction), s.GetAmount("wood"));
    }

    [Fact]
    public void Road_drag_over_own_bridge_reports_existing_road()
    {
        var sim = Rivers.Founded();
        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckRoads(sim, 1, [.. RoadNorth, Bridge, .. RoadSouth], preview));
        Assert.Equal(PlacementTileStatus.ExistingRoad, preview.Tiles[3].Status);
        Assert.Equal(6, preview.NewTileCount);
    }

    [Fact]
    public void Carts_connect_both_banks_over_a_bridge()
    {
        var sim = Rivers.Founded();
        Ok(sim, new PlaceRoadCommand(RoadNorth));
        Ok(sim, new PlaceRoadCommand(RoadSouth));
        var paths = new RoadPathfinder();
        Assert.NotEqual(sim.Grid.NetworkAt(RoadNorth[0]), sim.Grid.NetworkAt(RoadSouth[^1]));
        Assert.Null(paths.ToTile(sim, 1, RoadNorth[0], RoadSouth[^1]));

        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        Assert.Equal(sim.Grid.NetworkAt(RoadNorth[0]), sim.Grid.NetworkAt(RoadSouth[^1]));
        var path = paths.ToTile(sim, 1, RoadNorth[0], RoadSouth[^1]);
        Assert.NotNull(path);
        Assert.Contains(Bridge, path);
    }

    [Fact]
    public void Walkable_ground_includes_river_only_with_a_bridge()
    {
        var sim = Rivers.Founded();
        Assert.True(sim.Grid.IsWalkableGround(new TilePos(50, 46)));
        Assert.False(sim.Grid.IsWalkableGround(Bridge));
        Assert.False(sim.Grid.IsWalkableGround(Sites.Rock));
        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        Assert.True(sim.Grid.IsWalkableGround(Bridge));
        Assert.False(sim.Grid.IsWalkableGround(Bridge.Offset(1, 0)));
    }

    [Fact]
    public void Carrier_crosses_the_river_only_over_a_bridge()
    {
        var sim = Rivers.Founded();
        Sites.Settlement(sim).Inventory.Remove("wool");
        var def = sim.Content.GetBuilding("weaver");
        var weaverOrigin = new TilePos(50, 44);
        var sheep = Eco.Force(sim, "sheep_farm", new TilePos(50, 50));
        sheep.OutputStorage["wool"] = 5;
        Assert.True(CarrierRules.InReach(def, weaverOrigin, 0, sheep.Origin));
        Assert.Null(CarrierRules.FindSource(sim, 1, def, weaverOrigin, 0, "wool", requireStock: false));

        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        Assert.Same(sheep, CarrierRules.FindSource(sim, 1, def, weaverOrigin, 0, "wool"));
        var weaver = Eco.Force(sim, "weaver", weaverOrigin);
        RunUntil(sim, () => weaver.CarrierPath is not null, 40);
        Assert.Equal(sheep.Id, weaver.CarrierSourceId);
        Assert.Contains(Bridge, weaver.CarrierPath!);
        Assert.All(weaver.CarrierPath!, t => Assert.True(!Rivers.IsRiverTile(t) || sim.Grid.HasRoad(t), $"river tile {t} without bridge"));
    }

    [Fact]
    public void Harvester_crosses_the_river_only_over_a_bridge()
    {
        var sim = Rivers.Founded();
        var forester = Eco.Force(sim, "forester", new TilePos(52, 44));
        var tree = new TilePos(52, 49);
        sim.Grid.Plant(tree, null, 1, 0);
        sim.Grid.EnsureNetworks();
        Assert.True(HarvestRules.InArea(sim, 1, forester.Origin, 2, 2, 4, tree));
        Assert.False(HarvestRules.InArea(sim, 1, forester.Origin, 2, 2, 4, new TilePos(52, Rivers.SouthRow)));
        Assert.Null(HarvestRules.FindPath(sim, forester));

        Ok(sim, new PlaceRoadCommand([new TilePos(52, Rivers.SouthRow)], RoadKind.Bridge));
        var path = HarvestRules.FindPath(sim, forester);
        Assert.NotNull(path);
        Assert.Equal(tree, path[^1]);
        Assert.Contains(new TilePos(52, Rivers.SouthRow), path);
        Assert.All(path, t => Assert.True(!Rivers.IsRiverTile(t) || sim.Grid.HasRoad(t), $"river tile {t} without bridge"));
    }

    [Fact]
    public void Stonemason_crosses_the_river_only_over_a_bridge()
    {
        var sim = Rivers.Founded();
        var quarry = Eco.Force(sim, "quarry", new TilePos(45, 36));
        var def = sim.Content.GetBuilding("stonemason");
        var mason = new TilePos(48, 37);
        Assert.Null(QuarryRules.FindQuarry(sim, 1, def, mason, 0));

        var bridge = new TilePos(Rivers.WestColumn, 37);
        Ok(sim, new PlaceRoadCommand([bridge], RoadKind.Bridge));
        Assert.Same(quarry, QuarryRules.FindQuarry(sim, 1, def, mason, 0));
        QuarryRules.Search(sim, 1, def, mason, 0, true, new Dictionary<int, int>(), out var path);
        Assert.NotNull(path);
        Assert.Contains(bridge, path);
        Assert.All(path, t => Assert.True(!Rivers.IsRiverTile(t) || sim.Grid.HasRoad(t), $"river tile {t} without bridge"));
    }

    [Fact]
    public void Save_round_trip_keeps_bridge_kind_and_continues()
    {
        var sim = Rivers.Founded();
        Ok(sim, new PlaceRoadCommand(RoadNorth));
        Ok(sim, new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        Ok(sim, new PlaceRoadCommand(RoadSouth));
        using var stream = new MemoryStream();
        SaveGameSerializer.Write(stream, SaveGameSerializer.CreateHeader(sim.State, "bridge", new DateTime(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc)), sim.State);
        stream.Position = 0;
        var (header, state) = SaveGameSerializer.Read(stream, Rivers.Content);
        Assert.Equal(SaveGameSerializer.CurrentFormatVersion, header.FormatVersion);
        Assert.True(SaveGameSerializer.CurrentFormatVersion >= 7);
        var loaded = GameSimulation.FromState(Rivers.Content, state);
        Assert.Equal(RoadKind.Bridge, loaded.State.Roads[loaded.Map.Index(Bridge)].Kind);
        Assert.Equal(RoadKind.Road, loaded.State.Roads[loaded.Map.Index(RoadSouth[0])].Kind);
        Assert.Equal(loaded.Grid.NetworkAt(RoadNorth[0]), loaded.Grid.NetworkAt(RoadSouth[^1]));

        var more = new TilePos(51, Rivers.SouthRow);
        Ok(sim, new PlaceRoadCommand([more], RoadKind.Bridge));
        Ok(loaded, new PlaceRoadCommand([more], RoadKind.Bridge));
        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Place_road_command_json_round_trips_bridge_kind()
    {
        var json = CommandSerializer.Serialize(new PlaceRoadCommand([Bridge], RoadKind.Bridge));
        Assert.Contains("\"bridge\"", json);
        var back = Assert.IsType<PlaceRoadCommand>(CommandSerializer.Deserialize(json));
        Assert.Equal(RoadKind.Bridge, back.Kind);
        Assert.Equal([Bridge], back.Tiles);
    }
}
