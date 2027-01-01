using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Per-tile textures for the terrain and water shaders (one texel per tile): coast (land, distance to land,
/// rivers), ground (forest, beach, rock, poor soil) and usage (roads, paving, fields, building yards). The shaders blend
/// them with ragged edges. Ground follows cleared forest (DD-014), usage follows the grid version.</summary>
public sealed class TerrainMaps
{
    public const int MaxCoastDistance = 12;

    private readonly TileMap _map;
    private readonly SimDriver _driver;
    private readonly byte[] _ground, _usage, _laid;
    private readonly HashSet<int> _cleared = new();
    private readonly List<int> _used = new();
    private readonly List<int> _scratch = new();
    private readonly List<int> _laidTiles = new();
    private readonly ImageTexture _groundTexture, _usageTexture, _coastTexture, _laidTexture;
    private readonly byte[] _coast;
    private readonly TerrainField _field;

    public ShaderMaterial Terrain { get; }
    public ShaderMaterial Mountain { get; }
    public ShaderMaterial SeaRock { get; }
    public ShaderMaterial Water { get; }
    public ShaderMaterial InlandWater { get; }
    public ShaderMaterial Waterfall { get; }

    public TerrainMaps(SimDriver driver, TerrainField field)
    {
        _driver = driver;
        RegionLook.For(field.Map).Publish();
        _map = field.Map;
        _field = field;
        _ground = new byte[_map.TileCount * 4];
        _usage = new byte[_map.TileCount * 4];
        _laid = new byte[_map.TileCount * 4];
        var soil = SoilMap.For(_map);
        for (var i = 0; i < _map.TileCount; i++)
        {
            switch (_map.GetTerrain(i))
            {
                case TerrainType.Forest: _ground[i * 4] = 255; break;
                case TerrainType.Beach: _ground[i * 4 + 1] = 255; break;
                case TerrainType.Rock: _ground[i * 4 + 2] = 255; break;
                case TerrainType.Ocean or TerrainType.ShallowWater: _ground[i * 4 + 1] = 255; break;
            }
            if (soil.IsBrown(i)) _ground[i * 4 + 3] = 255;
        }
        _coast = BuildCoast(field);
        _coastTexture = Texture(_coast);
        CollectOre();
        UpdateCleared();
        UpdateUsage();
        Lay();
        _groundTexture = Texture(_ground);
        _usageTexture = Texture(_usage);
        _laidTexture = Texture(_laid);
        var size = new Vector2(_map.Width, _map.Height);
        var flow = Texture(RiverFlow.For(_map).Texels);

        Terrain = ArtStyle.NewMaterial("terrain");
        Terrain.SetShaderParameter("map_size", size);
        Terrain.SetShaderParameter("coast_map", _coastTexture);
        Terrain.SetShaderParameter("land_level", ArtStyle.LandLevel);
        Terrain.SetShaderParameter("ground_map", _groundTexture);
        Terrain.SetShaderParameter("usage_map", _usageTexture);
        Terrain.SetShaderParameter("laid_map", _laidTexture);
        Terrain.SetShaderParameter("c_forest", ArtStyle.ForestFloor);
        Terrain.SetShaderParameter("c_dry", ArtStyle.DryGrass);
        Terrain.SetShaderParameter("c_soil", ArtStyle.TilledSoil);
        Terrain.SetShaderParameter("sea_level", ArtStyle.SeaLevel);
        Terrain.SetShaderParameter("c_cliff_light", ArtStyle.CliffLight);
        Terrain.SetShaderParameter("c_cliff", ArtStyle.Cliff);
        Terrain.SetShaderParameter("c_cliff_dark", ArtStyle.CliffDark);
        Terrain.SetShaderParameter("c_shore", ArtStyle.ShoreStone);
        Terrain.SetShaderParameter("c_shore_wet", ArtStyle.ShoreWet);
        Terrain.SetShaderParameter("c_seafloor", ArtStyle.SeaFloor);

        Mountain = Rock("mountain");
        SeaRock = Rock("sea_rock");
        SeaRock.SetShaderParameter("c_weed", ArtStyle.Seaweed);
        SeaRock.SetShaderParameter("c_lime", ArtStyle.BirdLime);

        // Transparent surfaces are sorted by their centre: without a priority the sea is painted over everything that floats on it.
        Water = ArtStyle.NewMaterial("water");
        Water.RenderPriority = Materials.SeaPriority;
        Water.SetShaderParameter("map_size", size);
        Water.SetShaderParameter("coast_map", _coastTexture);
        Water.SetShaderParameter("flow_map", flow);
        Water.SetShaderParameter("c_deep", ArtStyle.WaterDeep);
        Water.SetShaderParameter("c_mid", ArtStyle.WaterMid);
        Water.SetShaderParameter("c_shallow", ArtStyle.WaterShallow);
        Water.SetShaderParameter("c_deep_regions", Regions(r => r.WaterDeep));
        Water.SetShaderParameter("c_mid_regions", Regions(r => r.WaterMid));
        Water.SetShaderParameter("c_shallow_regions", Regions(r => r.WaterShallow));
        Water.SetShaderParameter("c_stroke", ArtStyle.WaterStroke);
        Water.SetShaderParameter("c_foam", ArtStyle.Foam);
        Water.SetShaderParameter("sea_level", ArtStyle.SeaLevel);

        InlandWater = ArtStyle.NewMaterial("inland_water");
        InlandWater.RenderPriority = Materials.SeaPriority + 1;
        InlandWater.SetShaderParameter("map_size", size);
        InlandWater.SetShaderParameter("coast_map", _coastTexture);
        InlandWater.SetShaderParameter("sea_level", ArtStyle.SeaLevel);
        InlandWater.SetShaderParameter("surface_level", ArtStyle.InlandWaterLevel);
        InlandWater.SetShaderParameter("flow_map", flow);
        InlandWater.SetShaderParameter("usage_map", _usageTexture);
        InlandWater.SetShaderParameter("c_river", ArtStyle.River);
        InlandWater.SetShaderParameter("c_lake", ArtStyle.LakeDeep);
        InlandWater.SetShaderParameter("c_shallow", ArtStyle.WaterShallow);
        InlandWater.SetShaderParameter("c_river_regions", Regions(r => r.River));
        InlandWater.SetShaderParameter("c_lake_regions", Regions(r => r.Lake));
        InlandWater.SetShaderParameter("c_shallow_regions", Regions(r => r.WaterShallow));
        InlandWater.SetShaderParameter("c_stroke", ArtStyle.WaterStroke);
        InlandWater.SetShaderParameter("c_foam", ArtStyle.Foam);

        Waterfall = ArtStyle.NewMaterial("waterfall");
        Waterfall.RenderPriority = Materials.SeaPriority + 2;
        Waterfall.SetShaderParameter("map_size", size);
        Waterfall.SetShaderParameter("c_river", ArtStyle.River);
        Waterfall.SetShaderParameter("c_river_regions", Regions(r => r.River));
        Waterfall.SetShaderParameter("c_stroke", ArtStyle.WaterStroke);
        Waterfall.SetShaderParameter("c_foam", ArtStyle.Foam);

        ShaderMaterial Rock(string shader)
        {
            var rock = ArtStyle.NewMaterial(shader);
            rock.SetShaderParameter("map_size", size);
            rock.SetShaderParameter("coast_map", _coastTexture);
            rock.SetShaderParameter("land_level", ArtStyle.LandLevel);
            rock.SetShaderParameter("sea_level", ArtStyle.SeaLevel);
            rock.SetShaderParameter("c_rock_light", ArtStyle.MountainLight);
            rock.SetShaderParameter("c_rock", ArtStyle.MountainRock);
            rock.SetShaderParameter("c_rock_dark", ArtStyle.MountainDark);
            rock.SetShaderParameter("c_snow", ArtStyle.Snow);
            rock.SetShaderParameter("c_iron", ArtStyle.OreIron.Color);
            rock.SetShaderParameter("c_gold", ArtStyle.Gold.Color);
            return rock;
        }
    }

    private static Color[] Regions(Func<RegionPalette, Color> pick) => Array.ConvertAll(RegionStyle.Regions, r => pick(r));

    private Image ImageOf(byte[] data) => Image.CreateFromData(_map.Width, _map.Height, false, Image.Format.Rgba8, data);

    private ImageTexture Texture(byte[] data)
    {
        using var image = ImageOf(data);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Mountain tiles with ore per island, and whether the player sees them already.</summary>
    private sealed record Ore(string Island, List<(int Tile, byte Kind)> Tiles) { public bool Shown; }
    private readonly List<Ore> _ore = new();

    private void CollectOre()
    {
        var islands = new Dictionary<string, Ore>();
        for (var i = 0; i < _map.TileCount; i++)
        {
            if (_map.GetTerrain(i) != TerrainType.Rock) continue;
            var tile = new TilePos(i % _map.Width, i / _map.Width);
            if (_map.DepositAt(tile) is var kind && kind == DepositKind.None || _map.GetIsland(tile) is not { } island) continue;
            if (!islands.TryGetValue(island.Id, out var ore))
            {
                islands.Add(island.Id, ore = new Ore(island.Id, new()));
                _ore.Add(ore);
            }
            ore.Tiles.Add((i, kind == DepositKind.Gold ? (byte)255 : (byte)128));
        }
    }

    /// <summary>Paints the ore veins of explored islands (A of the coast map: 0.5 iron, 1 gold). Unexplored ones stay secret.</summary>
    public void UpdateOre()
    {
        var changed = false;
        foreach (var ore in _ore)
        {
            var show = _driver.IsExplored(ore.Island);
            if (show == ore.Shown) continue;
            ore.Shown = show;
            changed = true;
            foreach (var (i, kind) in ore.Tiles) _coast[i * 4 + 3] = show ? kind : (byte)0;
        }
        if (!changed) return;
        using var image = ImageOf(_coast);
        _coastTexture.Update(image);
    }

    /// <summary>Takes over docks that changed in the land mask.</summary>
    public void UpdateDocks(IReadOnlyList<int> tiles)
    {
        foreach (var i in tiles)
            if (TerrainInfo.IsLand(_map.GetTerrain(i))) SetLand(_coast, i, _field.Land[i]);
        using var image = ImageOf(_coast);
        _coastTexture.Update(image);
    }

    private static void SetLand(byte[] coast, int i, byte land)
    {
        coast[i * 4] = land;
        // A dock is shallow water: up to one tile away from land.
        coast[i * 4 + 1] = (byte)((255 - land) / MaxCoastDistance);
    }

    /// <summary>R land, G distance to the nearest land tile, B river or lake, A ore (<see cref="UpdateOre"/>).</summary>
    private byte[] BuildCoast(TerrainField field)
    {
        var (w, h) = (_map.Width, _map.Height);
        var distance = new float[w * h];
        for (var i = 0; i < distance.Length; i++) distance[i] = TerrainInfo.IsLand(_map.GetTerrain(i)) ? 0 : MaxCoastDistance + 2;
        // Two-pass chamfer distance: cheap on 1000 x 1000 maps and smooth after the cubic lookup.
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            Relax(x, y, x - 1, y, 1f); Relax(x, y, x, y - 1, 1f); Relax(x, y, x - 1, y - 1, 1.4142f); Relax(x, y, x + 1, y - 1, 1.4142f);
        }
        for (var y = h - 1; y >= 0; y--)
        for (var x = w - 1; x >= 0; x--)
        {
            Relax(x, y, x + 1, y, 1f); Relax(x, y, x, y + 1, 1f); Relax(x, y, x + 1, y + 1, 1.4142f); Relax(x, y, x - 1, y + 1, 1.4142f);
        }
        var data = new byte[w * h * 4];
        for (var i = 0; i < distance.Length; i++)
        {
            data[i * 4 + 1] = (byte)(Mathf.Min(distance[i], MaxCoastDistance) / MaxCoastDistance * 255f);
            if (TerrainInfo.IsLand(_map.GetTerrain(i))) SetLand(data, i, field.Land[i]);
            data[i * 4 + 2] = field.Wet[i];
        }
        return data;

        void Relax(int x, int y, int nx, int ny, float step)
        {
            if (nx < 0 || ny < 0 || nx >= w || ny >= h) return;
            var d = distance[ny * w + nx] + step;
            if (d < distance[y * w + x]) distance[y * w + x] = d;
        }
    }

    /// <summary>Re-reads forest, roads, fields and yards. Returns true when the forest ground changed.</summary>
    public bool Update()
    {
        var ground = UpdateCleared();
        if (ground)
        {
            using var image = ImageOf(_ground);
            _groundTexture.Update(image);
        }
        if (UpdateUsage())
        {
            using var image = ImageOf(_usage);
            _usageTexture.Update(image);
        }
        if (Lay())
        {
            using var image = ImageOf(_laid);
            _laidTexture.Update(image);
        }
        return ground;
    }

    private bool UpdateCleared()
    {
        var now = _driver.Sim.State.ClearedForestTiles;
        if (now.Count == _cleared.Count && now.All(_cleared.Contains)) return false;
        foreach (var i in _cleared)
            if (i >= 0 && i < _map.TileCount && _map.GetTerrain(i) == TerrainType.Forest) _ground[i * 4] = 255;
        _cleared.Clear();
        foreach (var i in now)
        {
            _cleared.Add(i);
            if (i >= 0 && i < _map.TileCount) _ground[i * 4] = 0;
        }
        return true;
    }

    private readonly List<uint> _before = new();
    private const int Market = 5;
    private int _laidVersion = -1;

    /// <summary>The stone floor also stays under a ruin.</summary>
    private static bool IsMarket(BuildingState b) => b.DefId == "marketplace";

    /// <summary>Sides and corners of a tile in the bit order of the terrain shader.</summary>
    private static readonly (int Dx, int Dy)[] Around = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)];

    /// <summary>Writes plazas and marketplaces: finish and sides towards open land (R), where the area ends (G) and the place in the
    /// marketplace (B, A). Between two finishes the higher one gets the border stones. Fields and trees change all the time and do not matter here, so this follows the layout version.
    /// Returns true when something changed.</summary>
    private bool Lay()
    {
        if (_laidVersion == _driver.LayoutVersion) return false;
        _laidVersion = _driver.LayoutVersion;
        _before.Clear();
        foreach (var i in _laidTiles) _before.Add(BitConverter.ToUInt32(_laid, i * 4));
        _scratch.Clear();
        _scratch.AddRange(_laidTiles);
        foreach (var i in _laidTiles) Array.Clear(_laid, i * 4, 4);
        _laidTiles.Clear();
        var (state, grid) = (_driver.Sim.State, _driver.Sim.Grid);
        foreach (var b in state.Buildings.Values)
        {
            if (!IsMarket(b) || _driver.Sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var tile = new TilePos(b.Origin.X + x, b.Origin.Y + y);
                if (!_map.InBounds(tile)) continue;
                var open = 0;
                for (var s = 0; s < 4; s++)
                    if (x + Around[s].Dx < 0 || y + Around[s].Dy < 0 || x + Around[s].Dx >= w || y + Around[s].Dy >= h) open |= 1 << s;
                var i = Write(tile, Market | (h > w ? 8 : 0), open);
                _laid[i * 4 + 2] = (byte)(128 + 2 * x + 1 - w);
                _laid[i * 4 + 3] = (byte)(128 + 2 * y + 1 - h);
            }
        }
        foreach (var r in state.Roads.Values)
        {
            if (!_map.InBounds(r.Tile) || FinishOf(r.Kind) is not (> 0 and var finish)) continue;
            var open = 0;
            for (var s = 0; s < Around.Length; s++)
            {
                // A corner only counts between two sides where the area goes on.
                if (s >= 4 && ((open & (Around[s].Dx < 0 ? 1 : 2)) != 0 || (open & (Around[s].Dy < 0 ? 4 : 8)) != 0)) continue;
                if (!GoesOn(new TilePos(r.Tile.X + Around[s].Dx, r.Tile.Y + Around[s].Dy), finish)) open |= 1 << s;
            }
            var i = Write(r.Tile, finish, open);
            _laid[i * 4 + 2] = _laid[i * 4 + 3] = 128;
        }
        if (_scratch.Count != _laidTiles.Count) return true;
        for (var k = 0; k < _laidTiles.Count; k++)
            if (_scratch[k] != _laidTiles[k] || BitConverter.ToUInt32(_laid, _laidTiles[k] * 4) != _before[k]) return true;
        return false;

        int Write(TilePos tile, int look, int open)
        {
            var i = _map.Index(tile);
            for (var s = 0; s < 4; s++)
            {
                var n = new TilePos(tile.X + Around[s].Dx, tile.Y + Around[s].Dy);
                if ((open & 1 << s) != 0 && _map.InBounds(n) && !grid.HasRoad(n) && grid.BuildingAt(n) == 0) look |= 16 << s;
            }
            _laid[i * 4] = (byte)look;
            _laid[i * 4 + 1] = (byte)open;
            _laidTiles.Add(i);
            return i;
        }

        bool GoesOn(TilePos n, int finish)
        {
            if (!_map.InBounds(n)) return false;
            if (state.Roads.TryGetValue(_map.Index(n), out var road)) return RoadTypes.IsBridge(road.Kind) || road.Kind == RoadKind.Quay || FinishOf(road.Kind) >= finish;
            return state.Buildings.TryGetValue(grid.BuildingAt(n), out var b) && IsMarket(b);
        }

        static int FinishOf(RoadKind kind) => kind switch { RoadKind.Plaza1 => 2, RoadKind.Plaza2 => 3, RoadKind.Plaza3 => 4, _ => 0 };
    }

    private bool UpdateUsage()
    {
        // Only tiles in use are touched, so the cost follows the settlements and not the map size.
        _before.Clear();
        foreach (var i in _used) _before.Add(BitConverter.ToUInt32(_usage, i * 4));
        _scratch.Clear();
        _scratch.AddRange(_used);
        foreach (var i in _used) Array.Clear(_usage, i * 4, 4);
        _used.Clear();
        var state = _driver.Sim.State;
        foreach (var (i, v) in state.Vegetation)
        {
            if (v.Kind != VegetationKind.Field || i < 0 || i >= _map.TileCount) continue;
            Set(i, 2, 255);
        }
        foreach (var b in state.Buildings.Values)
        {
            if (_driver.Sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            for (var y = b.Origin.Y; y < b.Origin.Y + h; y++)
            for (var x = b.Origin.X; x < b.Origin.X + w; x++)
            {
                if (!_map.InBounds(x, y)) continue;
                var i = _map.Index(x, y);
                if (IsMarket(b))
                {
                    // Its floor is paving (Lay), not a trodden yard.
                    Set(i, 0, 255);
                    Set(i, 1, 128);
                    continue;
                }
                Set(i, 3, 255);
                // Paths reach the door: a building tile pulls the road edge towards itself.
                _usage[i * 4] = 90;
            }
        }
        foreach (var r in state.Roads.Values)
        {
            if (!_map.InBounds(r.Tile)) continue;
            var i = _map.Index(r.Tile);
            // Coverage stays continuous across materials. A mesh is neutral so either
            // earth or cobbles can run right up to a plaza, bridge or quay.
            Set(i, 0, 255);
            if (r.Kind != RoadKind.Road) Set(i, 1, r.Kind == RoadKind.Paved ? (byte)255 : (byte)128);
        }
        if (_scratch.Count != _used.Count) return true;
        for (var k = 0; k < _used.Count; k++)
            if (_scratch[k] != _used[k] || BitConverter.ToUInt32(_usage, _used[k] * 4) != _before[k]) return true;
        return false;

        void Set(int i, int channel, byte value)
        {
            if (BitConverter.ToUInt32(_usage, i * 4) == 0) _used.Add(i);
            _usage[i * 4 + channel] = value;
        }
    }
}
