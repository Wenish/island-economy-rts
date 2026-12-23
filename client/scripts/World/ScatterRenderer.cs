using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Things that lie around and mean nothing for the rules: boulders on mountains and coasts, ore outcrops
/// (visible on explored islands), tufts, flowers, pebbles and bushes. All positions follow from the map, placed once
/// at start in MultiMeshes per <see cref="Chunk"/>² tiles. An item disappears while its tile is used by a building,
/// road or plant. Meadow details are hidden when zoomed out.</summary>
public sealed partial class ScatterRenderer : Node3D
{
    private const int Chunk = 64;

    private enum Kind { Boulders0, Boulders1, Boulders2, IronOre, GoldOre, Bush, Tuft, FlowersRed, FlowersBlue, Pebbles }

    private sealed class Item
    {
        public required MultiMesh Mesh;
        public required int Index;
        public required Transform3D At;
        public required int Tile;
        public bool Hidden;
    }

    private SimDriver _driver = null!;
    private GameSimulation Sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private readonly List<Item> _items = new();
    private readonly List<MultiMeshInstance3D> _details = new();
    private readonly List<(string Island, MultiMeshInstance3D Veins)> _veins = new();
    private readonly Dictionary<(Kind Kind, int Chunk, string Island), List<(Transform3D At, Color Tint, int Tile)>> _place = new();
    private long _version = -1;
    private bool _detailsVisible = true;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var map = Sim.Map;
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            switch (map.GetTerrain(x, y))
            {
                case TerrainType.Rock: Mountain(map, x, y); break;
                case TerrainType.Beach or TerrainType.ShallowWater: Coast(map, x, y); break;
                case TerrainType.Grass: Meadow(map, x, y); break;
            }
        }
        foreach (var ((kind, chunk, island), list) in _place)
        {
            var node = NatureRenderer.NewMultiMesh($"{kind}_{chunk}{island}", MeshOf(kind));
            NatureRenderer.Fill(node.Multimesh, list.ConvertAll(i => (i.At, i.Tint)));
            for (var i = 0; i < list.Count; i++) _items.Add(new Item { Mesh = node.Multimesh, Index = i, At = list[i].At, Tile = list[i].Tile });
            if (kind >= Kind.Tuft)
            {
                node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                _details.Add(node);
            }
            if (island.Length > 0) _veins.Add((island, node));
            AddChild(node);
        }
        _place.Clear();
        Refresh();
    }

    private static ArrayMesh MeshOf(Kind kind) => kind switch
    {
        Kind.IronOre => NatureMeshes.OreVein(false),
        Kind.GoldOre => NatureMeshes.OreVein(true),
        Kind.Bush => NatureMeshes.Bush,
        Kind.Tuft => NatureMeshes.Tuft,
        Kind.FlowersRed => NatureMeshes.Flowers(false),
        Kind.FlowersBlue => NatureMeshes.Flowers(true),
        Kind.Pebbles => NatureMeshes.Pebbles,
        _ => NatureMeshes.Boulders((int)kind),
    };

    /// <summary>Smooth value noise 0..1 with patches of about <paramref name="size"/> tiles.</summary>
    internal static float Patch(float x, float z, float size, int salt)
    {
        var (fx, fz) = (x / size, z / size);
        var (ix, iz) = (Mathf.FloorToInt(fx), Mathf.FloorToInt(fz));
        var (tx, tz) = (Mathf.SmoothStep(0f, 1f, fx - ix), Mathf.SmoothStep(0f, 1f, fz - iz));
        return Mathf.Lerp(
            Mathf.Lerp(TerrainHeights.Hash01(ix, iz, salt), TerrainHeights.Hash01(ix + 1, iz, salt), tx),
            Mathf.Lerp(TerrainHeights.Hash01(ix, iz + 1, salt), TerrainHeights.Hash01(ix + 1, iz + 1, salt), tx), tz);
    }

    private void Put(Kind kind, int x, int y, float px, float pz, float size, float height, float sink, Color tint, string island = "")
    {
        var basis = new Basis(Vector3.Up, Mathf.Tau * TerrainHeights.Hash01(x, y, 7 + (int)kind)).Scaled(new Vector3(size, height, size));
        var ground = Sim.Map.GetTerrain(x, y) == TerrainType.Rock ? _heights.SurfaceAt(px, pz) : _heights.Field.Height(px, pz);
        // Rocks in the sea stand out of it: a sunken one would only show as a blob of foam.
        if (kind < Kind.Boulders0 + NatureMeshes.BoulderKinds && ground < TerrainHeights.WaterLevel + 0.04f) ground = Mathf.Max(ground, TerrainHeights.WaterLevel + 0.20f - height * kind switch { Kind.Boulders0 => 0.44f, Kind.Boulders1 => 0.62f, _ => 0.25f });
        var key = (kind, y / Chunk * 1024 + x / Chunk, island);
        if (!_place.TryGetValue(key, out var list)) _place.Add(key, list = new());
        list.Add((new Transform3D(basis, new Vector3(px, ground - sink, pz)), tint, Sim.Map.Index(x, y)));
    }

    private void Mountain(TileMap map, int x, int y)
    {
        var tile = new TilePos(x, y);
        var size = 0.75f + 0.75f * TerrainHeights.Hash01(x, y, 5);
        if (map.DepositAt(tile) is var deposit && deposit != DepositKind.None && map.GetIsland(tile) is { } island)
        {
            if (TerrainHeights.Hash01(x, y, 4) < 0.55f) Put(deposit == DepositKind.Gold ? Kind.GoldOre : Kind.IronOre, x, y, x + 0.5f, y + 0.5f, 0.85f, 0.85f, 0.08f, Colors.White, island.Id);
            return;
        }
        // Fallen rocks at the corners, where no mine fits: they break up the outline.
        bool east = _heights.SolidRock(x + 1, y), west = _heights.SolidRock(x - 1, y), north = _heights.SolidRock(x, y - 1), south = _heights.SolidRock(x, y + 1);
        if (east != west && north != south && TerrainHeights.Hash01(x, y, 3) < 0.75f)
        {
            float px = x + 0.5f + (east ? -0.28f : 0.28f), pz = y + 0.5f + (south ? -0.28f : 0.28f);
            Put((Kind)(int)(TerrainHeights.Hash01(x, y, 8) * NatureMeshes.BoulderKinds), x, y, px, pz, size * 0.85f, size * 0.9f, 0.08f, Colors.White);
            return;
        }
        if (TerrainHeights.Hash01(x, y, 6) > 0.12f) return;
        Put((Kind)(int)(TerrainHeights.Hash01(x, y, 8) * NatureMeshes.BoulderKinds), x, y, x + 0.5f, y + 0.5f, size, size * (0.8f + 0.5f * TerrainHeights.Hash01(x, y, 9)), 0.10f, Colors.White);
    }

    private void Coast(TileMap map, int x, int y)
    {
        if (Patch(x, y, 6f, 19) < 0.50f || TerrainHeights.Hash01(x, y, 20) > 0.50f) return;
        var water = map.GetTerrain(x, y) == TerrainType.ShallowWater;
        var land = 0;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            if (map.InBounds(x + dx, y + dy) && TerrainInfo.IsLand(map.GetTerrain(x + dx, y + dy))) land++;
        // Only at the waterline: not in the fairway and not all over the bank.
        if (water ? land < 3 : land > 7) return;
        var size = (water ? 0.80f : 0.55f) + 0.45f * TerrainHeights.Hash01(x, y, 21);
        var kind = (Kind)(int)(TerrainHeights.Hash01(x, y, 22) * NatureMeshes.BoulderKinds);
        Put(kind, x, y, x + 0.3f + 0.4f * TerrainHeights.Hash01(x, y, 23), y + 0.3f + 0.4f * TerrainHeights.Hash01(x, y, 24), size, size * (water ? 1.25f : 0.9f), 0.03f, Colors.White);
    }

    private void Meadow(TileMap map, int x, int y)
    {
        var forest = false;
        for (var i = 0; i < 4; i++)
        {
            var n = new TilePos(x, y).Offset(TilePos.Orthogonal[i].X, TilePos.Orthogonal[i].Y);
            forest |= map.InBounds(n) && map.GetTerrain(n) == TerrainType.Forest;
        }
        var lush = Patch(x, y, 5f, 31);
        for (var k = 0; k < 2; k++)
        {
            var roll = TerrainHeights.Hash01(x, y, 32 + k);
            var px = x + 0.12f + 0.76f * TerrainHeights.Hash01(x, y, 34 + k);
            var pz = y + 0.12f + 0.76f * TerrainHeights.Hash01(x, y, 36 + k);
            var size = 0.8f + 0.5f * TerrainHeights.Hash01(x, y, 38 + k);
            var green = ArtStyle.MeadowTuft.Lerp(ArtStyle.TreeTints[1], TerrainHeights.Hash01(x, y, 40 + k));
            if (forest && roll < 0.16f || roll < 0.010f) Put(Kind.Bush, x, y, px, pz, size, size, 0.01f, green);
            else if (roll < 0.05f + 0.22f * lush * lush) Put(Kind.Tuft, x, y, px, pz, size, size, 0f, ArtStyle.MeadowTuft);
            else if (roll > 0.985f - 0.05f * Mathf.Max(0f, lush - 0.6f)) Put(Patch(x, y, 9f, 33) > 0.5f ? Kind.FlowersRed : Kind.FlowersBlue, x, y, px, pz, size, size, 0f, green);
            else if (roll > 0.968f) Put(Kind.Pebbles, x, y, px, pz, size, size, 0f, Colors.White);
        }
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        var t = FrameProfile.Now();
        if (_version != _driver.LayoutVersion) Refresh();
        foreach (var (island, veins) in _veins) veins.Visible = _driver.IsExplored(island);
        var visible = (GetViewport().GetCamera3D()?.Size ?? 0f) < ArtStyle.MeadowDetailZoom;
        if (visible != _detailsVisible)
        {
            _detailsVisible = visible;
            foreach (var node in _details) node.Visible = visible;
        }
        FrameProfile.Add("Scatter", t);
    }

    private void Refresh()
    {
        _version = _driver.LayoutVersion;
        var grid = Sim.Grid;
        foreach (var item in _items)
        {
            var hidden = grid.BuildingAt(item.Tile) != 0 || grid.HasRoad(item.Tile) || grid.VegetationAt(item.Tile) is not null;
            if (hidden == item.Hidden) continue;
            item.Hidden = hidden;
            item.Mesh.SetInstanceTransform(item.Index, hidden ? item.At.Translated(Vector3.Down * 10f) : item.At);
        }
    }
}
