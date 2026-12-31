using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Economy;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>DD-158: walls, gates, palisades and watchtowers may stand on the beach, which DD-015 keeps free of all other
/// buildings. The beach used here is the column x=58 of archipelago_01, with water from x=59 (see <see cref="CoastQuayTests"/>).</summary>
public class ShoreWallTests
{
    private static GameSimulation Rich()
    {
        var sim = Sites.FoundedLargeStorage();
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        sim.State.Players[1].Treasury = 100_000;
        foreach (var good in new[] { "wood", "bricks", "tools", "cannons" }) Sites.Settlement(sim).Inventory[good] = 30;
        return sim;
    }

    [Fact]
    public void Exactly_the_wall_pieces_and_the_watchtower_are_allowed_on_the_beach()
    {
        var allowed = TestUtil.Content.Buildings.Where(b => b.BeachAllowed).Select(b => b.Id).Order(StringComparer.Ordinal);
        Assert.Equal(["city_gate", "gate", "palisade", "wall", "watchtower", "wooden_gate"], allowed);
    }

    [Theory]
    [InlineData("wall", 58)]
    [InlineData("gate", 58)]
    [InlineData("palisade", 58)]
    [InlineData("wooden_gate", 58)]
    [InlineData("city_gate", 56)] // two columns on grass, one on the beach
    [InlineData("watchtower", 57)]
    public void Wall_pieces_and_towers_can_be_built_on_the_beach_next_to_the_water(string id, int x)
    {
        var sim = Rich();
        using var _ = Eco.Unlocks(sim);
        var origin = new TilePos(x, 44);
        Assert.Equal(TerrainType.Beach, sim.Map.GetTerrain(new TilePos(58, 44)));
        Assert.True(sim.Map.IsCoastal(new TilePos(58, 44)));
        var result = sim.ExecuteNow(1, new PlaceBuildingCommand(id, origin));
        Assert.True(result.Success, result.Detail);
        Assert.NotEqual(0, sim.Grid.BuildingAt(new TilePos(58, 44)));
    }

    [Fact]
    public void Tower_fits_on_beach_tiles_alone_but_never_on_water()
    {
        var sim = Rich();
        using var _ = Eco.Unlocks(sim);
        var preview = new PlacementPreview();
        PlacementCheck.CheckBuilding(sim, 1, "watchtower", new TilePos(57, 52), 0, preview);
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[0].Status);
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[1].Status);
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "watchtower", new TilePos(58, 44), 0, preview));
        Assert.Equal(PlacementTileStatus.Water, preview.Tiles[1].Status);
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "wall", new TilePos(59, 44), 0, preview));
    }

    [Theory]
    [InlineData("castle")]
    [InlineData("pioneer_residence")]
    public void Other_buildings_stay_off_the_beach(string id)
    {
        var sim = Rich();
        using var _ = Eco.Unlocks(sim);
        var preview = new PlacementPreview();
        var width = sim.Content.GetBuilding(id).Footprint.Width;
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, id, new TilePos(59 - width, 46), 0, preview));
        Assert.Contains(preview.Tiles, t => t.Status == PlacementTileStatus.BeachReserved);
    }

    [Fact]
    public void Wall_on_the_beach_blocks_the_shore_and_the_gate_opens_it_for_the_owner()
    {
        var sim = Rich();
        var wall = Eco.Force(sim, "wall", new TilePos(58, 44));
        var gate = Eco.Force(sim, "gate", new TilePos(58, 45));
        var nav = LandNavigation.For(sim);
        Assert.False(nav.IsPassable(wall.Origin, 1));
        Assert.False(nav.IsPassable(wall.Origin, 2));
        Assert.True(nav.IsPassable(gate.Origin, 1));
        Assert.False(nav.IsPassable(gate.Origin, 2));
    }

    [Fact]
    public void Save_with_a_wall_under_construction_on_the_beach_continues_the_same()
    {
        var sim = Rich();
        using (Eco.Unlocks(sim))
            Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("wall", new TilePos(58, 44))).Success);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        for (var i = 0; i < 200; i++) { sim.Tick(); loaded.Tick(); }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Validation_rejects_beachAllowed_on_a_coastal_building()
    {
        const string file = "Content/Data/buildings.json";
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        Assert.Contains("\"requiresCoast\": true", files[file]);
        files[file] = files[file].Replace("\"requiresCoast\": true", "\"requiresCoast\": true, \"beachAllowed\": true");
        Assert.Contains("beachAllowed", Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files)).Message);
    }
}
