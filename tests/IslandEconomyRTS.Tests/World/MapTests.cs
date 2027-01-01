using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

public class MapTests
{
    private static ContentDatabase Db => TestUtil.Content;
    private static TileMap Map => Db.GetTileMap("archipelago_01");

    [Fact]
    public void Map_HasExpectedSize()
    {
        Assert.Equal(160, Map.Width);
        Assert.Equal(160, Map.Height);
    }

    [Fact]
    public void Map_HasRequiredIslands()
    {
        var settleable = Map.Islands.Where(i => i.Settleable).ToList();
        Assert.True(settleable.Count >= 4);
        var starts = settleable.Where(i => i.Role == IslandRole.Start).ToList();
        Assert.Equal(2, starts.Count);
        foreach (var s in starts)
        {
            Assert.DoesNotContain("sheep", s.Fertilities);
            Assert.DoesNotContain("sugarcane", s.Fertilities);
        }
        var sugar = Map.Islands.Where(i => i.Fertilities.Contains("sugarcane")).ToList();
        Assert.Single(sugar);
        Assert.Equal(IslandRole.Agricultural, sugar[0].Role);
        // DD-039: tobacco on the northern sugar island, spices on the southern timber island (citizens need one).
        // DD-044: grapes in the north (sugar island), cotton and cocoa in the south (timber island).
        Assert.Equal(["grain", "sugarcane", "tobacco", "grapes"], sugar[0].Fertilities);
        Assert.Equal(["grain", "spices", "cotton", "cocoa"], Map.GetIsland("timber_isle")!.Fertilities);
        Assert.Equal("timber_isle", Assert.Single(Map.Islands, i => i.Fertilities.Contains("spices")).Id);
        Assert.True(Map.GetIsland("sugar_isle")!.Anchor.Y < Map.Height / 2 && Map.GetIsland("timber_isle")!.Anchor.Y > Map.Height / 2);
        Assert.Single(Map.Islands, i => i.Role == IslandRole.Resource);
    }

    [Fact]
    public void IslandTiles_AreAssignedFromAnchors()
    {
        for (var i = 0; i < Map.Islands.Count; i++)
        {
            var isl = Map.Islands[i];
            Assert.Equal(i, Map.GetIslandIndex(isl.Anchor));
            Assert.Same(isl, Map.GetIsland(isl.Anchor));
            Assert.Equal(i, Map.GetIslandIndex(isl.Id));
        }
        Assert.Equal(-1, Map.GetIslandIndex(new TilePos(0, 0)));
        Assert.Null(Map.GetIsland(new TilePos(0, 0)));
    }

    [Fact]
    public void StartIslands_HaveGrassForestAndAreFair()
    {
        var counts = Map.Islands.Where(i => i.Role == IslandRole.Start)
            .Select(i => Map.GetIslandTiles(Map.GetIslandIndex(i.Id)))
            .Select(tiles => (Grass: tiles.Count(t => Map.GetTerrain(t) == TerrainType.Grass),
                Forest: tiles.Count(t => Map.GetTerrain(t) == TerrainType.Forest),
                Total: tiles.Count))
            .ToList();
        foreach (var c in counts)
        {
            Assert.True(c.Grass >= 600, $"grass {c.Grass}");
            Assert.True(c.Forest >= 80, $"forest {c.Forest}");
        }
        Assert.Equal(counts[0], counts[1]);
    }

    [Fact]
    public void ResourceIsland_HasMoreForestThanStartIslands()
    {
        int Forest(string id) => Map.GetIslandTiles(Map.GetIslandIndex(id)).Count(t => Map.GetTerrain(t) == TerrainType.Forest);
        var resource = Map.Islands.Single(i => i.Role == IslandRole.Resource).Id;
        Assert.True(Forest(resource) > Forest("west_isle"));
    }

    [Fact]
    public void Map_HasBeachesShallowsAndRockObstacles()
    {
        var terrains = Enumerable.Range(0, Map.TileCount).Select(i => Map.GetTerrain(i)).ToHashSet();
        Assert.Equal(Enum.GetValues<TerrainType>().ToHashSet(), terrains);
        // Some rock reefs sit in open water and belong to no island.
        Assert.Contains(Enumerable.Range(0, Map.TileCount), i => Map.GetTerrain(i) == TerrainType.Rock && Map.GetIslandIndex(i) < 0);
    }

    [Fact]
    public void StartIslands_AreExactPointMirrorsIncludingRivers()
    {
        var east = Map.GetIslandIndex("east_isle");
        var west = Map.GetIslandTiles(Map.GetIslandIndex("west_isle"));
        Assert.Contains(west, t => Map.GetTerrain(t) == TerrainType.River);
        Assert.Contains(west, t => Map.GetTerrain(t) == TerrainType.Lake); // a lake river
        foreach (var tile in west)
        {
            var mirror = new TilePos(Map.Width - 1 - tile.X, Map.Height - 1 - tile.Y);
            Assert.Equal(Map.GetTerrain(tile), Map.GetTerrain(mirror));
            Assert.Equal(east, Map.GetIslandIndex(mirror));
        }
    }

    /// <summary>DD-166 on Four Isles: a river from a mountain on the start islands, the others flow out of lakes.</summary>
    [Fact]
    public void RiversPerIsland()
    {
        int Rivers(string id) => Components(id, TerrainType.River).Count;
        int Lakes(string id) => Components(id, TerrainType.Lake).Count;
        Assert.Equal((2, 1), (Rivers("west_isle"), Lakes("west_isle")));
        Assert.Equal((2, 1), (Rivers("east_isle"), Lakes("east_isle")));
        Assert.Equal((1, 1), (Rivers("sugar_isle"), Lakes("sugar_isle")));
        Assert.Equal((1, 1), (Rivers("timber_isle"), Lakes("timber_isle")));
        Assert.Equal((0, 0), (Rivers("trader_islet"), Lakes("trader_islet")));
    }

    private static List<HashSet<TilePos>> Components(string island, TerrainType kind)
    {
        var seen = new HashSet<TilePos>();
        var found = new List<HashSet<TilePos>>();
        foreach (var start in Map.GetIslandTiles(Map.GetIslandIndex(island)).Where(t => Map.GetTerrain(t) == kind))
        {
            if (!seen.Add(start)) continue;
            var part = new HashSet<TilePos> { start };
            var stack = new Stack<TilePos>([start]);
            while (stack.TryPop(out var t))
            foreach (var d in TilePos.Orthogonal)
            {
                var n = t.Offset(d.X, d.Y);
                if (!Map.InBounds(n) || Map.GetTerrain(n) != kind || !seen.Add(n)) continue;
                part.Add(n);
                stack.Push(n);
            }
            found.Add(part);
        }
        return found;
    }

    [Theory]
    [InlineData("wide", "river wider than one tile")]
    [InlineData("inland", "does not reach the sea")]
    [InlineData("iron", "touches an iron mountain")]
    [InlineData("border", "on the map border")]
    public void Validator_RejectsBadRivers(string kind, string error)
    {
        TilePos[] tiles = kind switch
        {
            "wide" => [new(55, 39), new(56, 39), new(55, 40), new(56, 40)],
            "inland" => [new(55, 39)],
            "iron" => [new(46, 36)],
            _ => [new(0, 5)],
        };
        var rows = Map.Definition.Rows.Select(r => r.ToCharArray()).ToArray();
        foreach (var t in tiles) rows[t.Y][t.X] = 'w';
        var def = Map.Definition with { Rows = rows.Select(r => new string(r)).ToArray() };
        Assert.Contains(ContentValidator.ValidateMapDefinition(Db, def), e => e.Contains(error));
    }

    [Theory]
    [InlineData("deadEnd", "without sea, mountain or lake")]
    [InlineData("loneLake", "has no river")]
    [InlineData("ironLake", "lake tile (46,36) touches an iron mountain")]
    public void Validator_RejectsRiversFromNothingAndLonelyLakes(string kind, string error)
    {
        var rows = Map.Definition.Rows.Select(r => r.ToCharArray()).ToArray();
        switch (kind)
        {
            case "deadEnd":
                // From the east coast of west_isle five tiles inland, ending in the open field.
                var x0 = Array.FindLastIndex(rows[40], 70, 71, c => c != '~' && c != ':');
                for (var x = x0 - 5; x <= x0; x++) rows[40][x] = 'w';
                break;
            case "loneLake":
                foreach (var t in new TilePos[] { new(55, 39), new(56, 39), new(55, 40) }) rows[t.Y][t.X] = 'l';
                break;
            default:
                rows[36][46] = 'l';
                break;
        }
        var def = Map.Definition with { Rows = rows.Select(r => new string(r)).ToArray() };
        Assert.Contains(ContentValidator.ValidateMapDefinition(Db, def), e => e.Contains(error));
    }

    [Fact]
    public void Validator_AcceptsTheCarvedRivers() => Assert.Empty(ContentValidator.ValidateMapDefinition(Db, Map.Definition));

    /// <summary>DD-166: every river has a lake or a mountain as its source. A river from the mountain may end in a lake that
    /// drains to the sea.</summary>
    [Theory]
    [InlineData("coastToCoast", "has no source")]
    [InlineData("inflow", null)]
    [InlineData("inflowWithoutOutflow", "does not reach the sea")]
    public void Validator_ChecksRiverSources(string kind, string? error)
    {
        var rows = Map.Definition.Rows.Select(r => r.ToCharArray()).ToArray();
        if (kind == "coastToCoast")
        {
            for (var x = 0; x < rows[59].Length; x++)
                if (rows[59][x] is not ('~' or ':') && x < 70) rows[59][x] = 'w';
        }
        else
        {
            // From the quarry mountain of Westerholm (34,47) west into the lake.
            for (var x = 30; x <= 33; x++) rows[47][x] = 'w';
            if (kind == "inflowWithoutOutflow") rows[52][28] = rows[52][27] = 'g';
        }
        var errors = ContentValidator.ValidateMapDefinition(Db, Map.Definition with { Rows = rows.Select(r => new string(r)).ToArray() });
        if (error is null) Assert.Empty(errors);
        else Assert.Contains(errors, e => e.Contains(error));
    }

    /// <summary>DD-166: the lakes of Four Isles have natural outlines, those of the start islands (Large class) 18–30 tiles.</summary>
    [Fact]
    public void FourIsles_LakesHaveNaturalShapes()
    {
        foreach (var (id, min, max) in new[] { ("west_isle", 18, 30), ("east_isle", 18, 30), ("sugar_isle", 12, 18), ("timber_isle", 12, 25) })
        {
            var lake = Assert.Single(Components(id, TerrainType.Lake));
            Assert.InRange(lake.Count, min, max);
            Assert.True(LakeOutline.IsNatural(lake.Select(Map.Index).ToHashSet(), Map.Width), id);
        }
    }

    [Fact]
    public void Validator_RejectsLakesBelowTwelveTilesOnEveryMap()
    {
        Assert.Empty(ContentValidator.ValidateMapDefinition(Db, Map.Definition));
        var rows = Map.Definition.Rows.Select(r => r.ToCharArray()).ToArray();
        // Shrink the west lake to 9 tiles: keep the 3×3 block around its head-side tiles, the rest becomes grass.
        var west = Map.GetIslandTiles(Map.GetIslandIndex("west_isle")).Where(t => Map.GetTerrain(t) == TerrainType.Lake).ToList();
        var river = west.First(t => TilePos.Orthogonal.Any(d => Map.GetTerrain(t.Offset(d.X, d.Y)) == TerrainType.River));
        var keep = west.OrderBy(t => t.DistanceSquared(river)).ThenBy(t => t.Y).ThenBy(t => t.X).Take(9).ToHashSet();
        foreach (var t in west.Where(t => !keep.Contains(t))) rows[t.Y][t.X] = 'g';
        var def = Map.Definition with { Rows = rows.Select(r => new string(r)).ToArray() };
        Assert.Contains(ContentValidator.ValidateMapDefinition(Db, def), e => e.Contains("has 9 tiles (minimum 12)"));
    }

    [Fact]
    public void IronExtendsToConnectedMountainFacesOnly()
    {
        Assert.Equal(new TilePos(42, 35), Assert.Single(Map.IronDeposits("west_isle")));
        Assert.Equal(2, Map.IronDeposits("timber_isle").Count);
        Assert.Empty(Map.IronDeposits("sugar_isle"));
        Assert.False(Map.HasIron(new TilePos(-1, 0)));
        Assert.True(Map.HasIron(new TilePos(45, 36)));
        Assert.False(Map.HasIron(new TilePos(46, 36)));
        Assert.Equal(TerrainType.Rock, Map.GetTerrain(45, 51));
        Assert.False(Map.HasIron(new TilePos(45, 51)));
        foreach (var tile in Map.GetIslandTiles(Map.GetIslandIndex("west_isle")))
            Assert.Equal(Map.HasIron(tile), Map.HasIron(new TilePos(Map.Width - 1 - tile.X, Map.Height - 1 - tile.Y)));
    }

    [Fact]
    public void StartingIslandsHaveDistinctMountainsWithBuildableFaces()
    {
        foreach (var map in new[] { Map, TileMap.FromDefinition(ProceduralMaps.TryCreate("proc_perf_2")!) })
        foreach (var start in map.Definition.StartPositions)
        {
            var tiles = map.GetIslandTiles(map.GetIslandIndex(start.HomeIslandId));
            foreach (var iron in new[] { true, false })
            {
                var rock = tiles.Where(p => map.GetTerrain(p) == TerrainType.Rock && map.HasIron(p) == iron).ToList();
                Assert.True(rock.Count >= 20);
                Assert.Contains(rock, p => TilePos.Orthogonal.Any(d =>
                    Footprint.Tiles(p.Offset(d.X, d.Y), 2, 2, 0).All(map.IsBuildable)));
            }
        }
    }

    /// <summary>DD-090: every mountain of the settleable islands holds at least 6 mines or quarries at the same time, and at least one
    /// on every side that is not at a river.</summary>
    [Fact]
    public void FourIslesMountainsOfferSitesOnEverySide()
    {
        var left = Enumerable.Range(0, Map.TileCount).Where(i => Map.GetTerrain(i) == TerrainType.Rock && Map.GetIslandIndex(i) >= 0).Select(Map.PosOf).ToHashSet();
        var mountains = 0;
        while (left.Count > 0)
        {
            var tiles = new List<TilePos> { left.OrderBy(t => t.Y).ThenBy(t => t.X).First() };
            left.Remove(tiles[0]);
            for (var k = 0; k < tiles.Count; k++)
                foreach (var d in TilePos.Orthogonal)
                    if (left.Remove(tiles[k].Offset(d.X, d.Y))) tiles.Add(tiles[k].Offset(d.X, d.Y));
            mountains++;
            var rock = tiles.ToHashSet();
            var (total, sides) = MountainSites.Count(rock, rock.Contains, Map.IsBuildable);
            Assert.True(total >= 6, $"mountain at {tiles[0]}: {total} sites");
            for (var rotation = 0; rotation < 4; rotation++)
            {
                // Front direction of the rotations: +Y, -X, -Y, +X.
                var (dx, dy) = rotation switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
                var river = tiles.Any(t => Map.GetTerrain(t.Offset(dx, dy)) is TerrainType.River or TerrainType.Lake);
                Assert.True(sides[rotation] >= 1 || river, $"mountain at {tiles[0]}: no site on side {rotation}");
            }
        }
        Assert.Equal(10, mountains);
    }

    /// <summary>DD-044: Four Isles has a single gold mountain on Cane Key (the plain north-east ridge), shared
    /// by the two start islands at equal distance; gold never shares a mountain with iron.</summary>
    [Fact]
    public void FourIslesHasOneGoldMountainOnCaneKey()
    {
        Assert.Equal(new TilePos(126, 37), Assert.Single(Map.Islands.SelectMany(i => i.GoldDeposits)));
        Assert.Single(Map.GoldDeposits("sugar_isle"));
        Assert.Equal(Map.GoldDeposits("sugar_isle"), Map.Deposits("sugar_isle", DepositKind.Gold));
        Assert.Empty(Map.Deposits("sugar_isle", DepositKind.None));
        Assert.Equal(DepositKind.Gold, Map.DepositAt(new TilePos(122, 35)));
        Assert.True(Map.HasGold(new TilePos(126, 37)));
        Assert.False(Map.HasIron(new TilePos(126, 37)));
        Assert.Equal(DepositKind.Iron, Map.DepositAt(new TilePos(45, 36)));
        Assert.Equal(DepositKind.None, Map.DepositAt(new TilePos(45, 51)));
        Assert.Equal(DepositKind.None, Map.DepositAt(new TilePos(-1, 0)));
        var faces = Map.GetIslandTiles(Map.GetIslandIndex("sugar_isle")).Count(t => Map.HasGold(t)
            && TilePos.Orthogonal.Any(d => Map.IsBuildable(t.Offset(d.X, d.Y))));
        Assert.True(faces >= 3);
    }

    [Fact]
    public void GoldMarkersOnIronOrOffRockAreRejected()
    {
        var definition = Map.Definition;
        foreach (TilePos[] markers in new TilePos[][] { [new(45, 36)], [new(46, 51)], [new(45, 51), new(40, 50)] })
        {
            var islands = definition.Islands.ToArray();
            islands[0] = islands[0] with { GoldDeposits = markers };
            Assert.Throws<FormatException>(() => TileMap.FromDefinition(definition with { Islands = islands }));
        }
    }

    [Fact]
    public void InvalidOrDuplicateIronMarkersAreRejected()
    {
        var definition = Map.Definition;
        foreach (TilePos[] markers in new TilePos[][]
                 {
                     [new(-1, 0)], [new(46, 36)], [new(117, 124)], [new(42, 35), new(45, 36)],
                 })
        {
            var islands = definition.Islands.ToArray();
            islands[0] = islands[0] with { IronDeposits = markers };
            Assert.Throws<FormatException>(() => TileMap.FromDefinition(definition with { Islands = islands }));
        }
    }

    [Fact]
    public void StartPositions_CanFoundATradingPostNearby()
    {
        var core = Db.SettlementCoreBuilding;
        var maxDist = Db.Balance.FoundSettlementMaxShipDistance;
        Assert.True(Map.Definition.StartPositions.Count >= 2);
        foreach (var start in Map.Definition.StartPositions)
        {
            Assert.True(Map.IsWater(start.ShipSpawn));
            var home = Map.GetIslandIndex(start.HomeIslandId);
            var found = false;
            for (var y = start.ShipSpawn.Y - (int)maxDist; y <= start.ShipSpawn.Y + maxDist && !found; y++)
            for (var x = start.ShipSpawn.X - (int)maxDist; x <= start.ShipSpawn.X + maxDist && !found; x++)
            {
                var tiles = Footprint.Tiles(new TilePos(x, y), core.Footprint.Width, core.Footprint.Height, 0);
                if (tiles.All(t => Map.IsBuildable(t) && Map.GetIslandIndex(t) == home) &&
                    tiles.Any(Map.IsCoastal) &&
                    tiles.Min(t => Math.Sqrt(t.DistanceSquared(start.ShipSpawn))) <= maxDist)
                    found = true;
            }
            Assert.True(found, $"start {start.Index}: no Trading Post site within {maxDist} tiles");
        }
    }

    [Fact]
    public void StartIslands_HaveForesterSites()
    {
        var forester = Db.GetBuilding("forester");
        // DD-011: a forester needs grown trees within its harvest radius; eight natural forest tiles keep it busy.
        var radius = forester.Harvest!.Radius;
        TerrainType[] terrains = [TerrainType.Forest];
        foreach (var isl in Map.Islands.Where(i => i.Role == IslandRole.Start))
        {
            var idx = Map.GetIslandIndex(isl.Id);
            var site = Map.GetIslandTiles(idx).Any(t =>
                Footprint.Tiles(t, 2, 2, 0).All(f => Map.IsBuildable(f) && Map.GetIslandIndex(f) == idx) &&
                Map.CountTerrainInRadius(t.Offset(1, 1), radius, terrains) >= 8);
            Assert.True(site, isl.Id);
        }
    }

    [Fact]
    public void AllIslandsAndTrader_ReachableByWaterFromEveryStart()
    {
        foreach (var start in Map.Definition.StartPositions)
        {
            var reached = WaterFlood(start.ShipSpawn);
            foreach (var t in Map.Definition.Traders) Assert.True(reached[Map.Index(t.Dock)]);
            foreach (var isl in Map.Islands)
            {
                var idx = Map.GetIslandIndex(isl.Id);
                var coastReached = Map.GetIslandTiles(idx).Any(t =>
                    TilePos.Orthogonal.Any(d => Map.InBounds(t.Offset(d.X, d.Y)) && reached[Map.Index(t.Offset(d.X, d.Y))]));
                Assert.True(coastReached, $"{isl.Id} from start {start.Index}");
            }
        }
    }

    [Fact]
    public void MalformedMap_IsRejected()
    {
        var def = Map.Definition with { Rows = Map.Definition.Rows.Take(10).ToList() };
        Assert.Throws<FormatException>(() => TileMap.FromDefinition(def));
    }

    private static bool[] WaterFlood(TilePos from)
    {
        var seen = new bool[Map.TileCount];
        var queue = new Queue<TilePos>();
        queue.Enqueue(from);
        seen[Map.Index(from)] = true;
        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            foreach (var d in TilePos.Orthogonal)
            {
                var n = p.Offset(d.X, d.Y);
                if (!Map.IsWater(n) || seen[Map.Index(n)]) continue;
                seen[Map.Index(n)] = true;
                queue.Enqueue(n);
            }
        }
        return seen;
    }
}
