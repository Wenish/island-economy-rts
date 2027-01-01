using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Things that lie around and mean nothing for the rules: boulders on coasts, small ore outcrops on
/// mountains (visible on explored islands), tufts, flowers, pebbles and bushes, reeds, gravel and flat stones in rivers and lakes (DD-166). All positions follow from the map, placed once
/// at start in MultiMeshes per <see cref="Chunk"/>² tiles. An item disappears while its tile is used by a building,
/// road or plant. Meadow details shrink away while zooming out (<see cref="ViewDetail.Meadow"/>).</summary>
public sealed partial class ScatterRenderer : Node3D
{
    private const int Chunk = 32;

    private enum Kind { Boulders0, Boulders1, Boulders2, IronOre, GoldOre, RiverStone, Bush, Tuft, FlowersRed, FlowersBlue, Pebbles, Gravel, Reeds }

    private sealed class Item
    {
        public required MultiMesh Mesh;
        public required int Index;
        public required Transform3D At;
        public required int Tile;
        /// <summary>Colour without the region (DD-167).</summary>
        public required Color Tint;
        public required Kind Kind;
        public bool Hidden;
        /// <summary>On a mountain: its number, the shape the item was put on, the height above the rock. -1 elsewhere.</summary>
        public int Mountain = -1, Shape;
        public float Lift;
        /// <summary>Grows only on ledges. <c>Bare</c>: the rock got too steep here.</summary>
        public bool Plant, Bare;
    }

    private SimDriver _driver = null!;
    private GameSimulation Sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private readonly List<Item> _items = new();
    private readonly List<(MultiMeshInstance3D Node, int X, int Y, int Count)> _details = new();
    private float _progress = -1f, _density = 1f;
    private readonly List<(string Island, MultiMeshInstance3D Veins)> _veins = new();
    private readonly Dictionary<(Kind Kind, int Chunk, string Island), List<(Transform3D At, Color Tint, int Tile)>> _place = new();
    private readonly List<Item> _onRock = new();
    private long _version = -1;
    private int _shape, _regions;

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
                case TerrainType.Rock: if (!_heights.Field.IsReef(map.Index(x, y))) Mountain(map, x, y); break;
                case TerrainType.Beach or TerrainType.ShallowWater: Coast(map, x, y); break;
                case TerrainType.Grass: Meadow(map, x, y); break;
                case TerrainType.River or TerrainType.Lake: Bank(map, x, y); break;
            }
        }
        foreach (var ((kind, chunk, island), list) in _place)
        {
            var node = NatureRenderer.NewMultiMesh($"{kind}_{chunk}{island}", MeshOf(kind));
            // Details are sorted by the moment they shrink away (highest rank last), so the ones that are gone can be left out.
            if (kind >= Kind.Tuft) list.Sort((a, b) => Rank(b.Tile, b.At).CompareTo(Rank(a.Tile, a.At)));
            NatureRenderer.Fill(node.Multimesh, list.ConvertAll(i => (i.At, Tinted(kind, i.Tint, i.Tile, i.At))));
            for (var i = 0; i < list.Count; i++)
            {
                var item = new Item { Mesh = node.Multimesh, Index = i, At = list[i].At, Tile = list[i].Tile, Tint = list[i].Tint, Kind = kind };
                _items.Add(item);
                if (map.GetTerrain(item.Tile) != TerrainType.Rock) continue;
                item.Mountain = _heights.Mountains.ModelAt(item.Tile);
                item.Shape = _heights.Mountains.Models[item.Mountain].Version;
                item.Lift = item.At.Origin.Y - _heights.SurfaceAt(item.At.Origin.X, item.At.Origin.Z);
                item.Plant = kind is Kind.Bush or Kind.Tuft;
                _onRock.Add(item);
            }
            if (kind >= Kind.Tuft)
            {
                node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                _details.Add((node, chunk % 1024 * Chunk, chunk / 1024 * Chunk, list.Count));
            }
            if (island.Length > 0) _veins.Add((island, node));
            AddChild(node);
        }
        _place.Clear();
        _regions = RegionLook.Version;
        _shape = _heights.Mountains.Version;
        Refresh();
    }

    /// <summary>When a detail shrinks away: 0 first, 1 last, at random.</summary>
    private static float Rank(int tile, Transform3D at) => TerrainHeights.Hash01(tile, (int)(at.Origin.X * 97f), 57);

    /// <summary>Colour with the region of the island (DD-167), alpha = <see cref="Rank"/>. Ore keeps its colour everywhere.</summary>
    private Color Tinted(Kind kind, Color tint, int tile, Transform3D at)
    {
        var (look, x, y) = (RegionLook.For(Sim.Map), tile % Sim.Map.Width, tile / Sim.Map.Width);
        tint *= kind switch
        {
            Kind.IronOre or Kind.GoldOre => Colors.White,
            Kind.Bush or Kind.Tuft or Kind.FlowersRed or Kind.FlowersBlue or Kind.Reeds => look.Herb(x, y),
            _ => look.Stone(x, y),
        };
        return kind >= Kind.Tuft ? tint with { A = Rank(tile, at) } : tint;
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
        Kind.RiverStone => NatureMeshes.RiverStone,
        Kind.Gravel => NatureMeshes.Gravel,
        Kind.Reeds => NatureMeshes.Reeds,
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
        var ground = Sim.Map.GetTerrain(x, y) == TerrainType.Rock ? _heights.SurfaceAt(px, pz)
            : kind < Kind.Boulders0 + NatureMeshes.BoulderKinds ? _heights.Field.Height(px, pz) : TerrainBuilder.GroundAt(_heights, px, pz);
        // Rocks in the sea stand out of it: a sunken one would only show as a blob of foam.
        if (kind < Kind.Boulders0 + NatureMeshes.BoulderKinds && ground < TerrainHeights.WaterLevel + 0.04f) ground = Mathf.Max(ground, TerrainHeights.WaterLevel + 0.20f - height * kind switch { Kind.Boulders0 => 0.44f, Kind.Boulders1 => 0.62f, _ => 0.25f });
        var key = (kind, y / Chunk * 1024 + x / Chunk, island);
        if (!_place.TryGetValue(key, out var list)) _place.Add(key, list = new());
        list.Add((new Transform3D(basis, new Vector3(px, ground - sink, pz)), tint, Sim.Map.Index(x, y)));
    }

    private void Mountain(TileMap map, int x, int y)
    {
        // Bushes and tufts on the grassy ledges (DD-097).
        for (var k = 0; k < 3; k++)
        {
            var (px, pz) = (x + 0.12f + 0.76f * TerrainHeights.Hash01(x, y, 160 + k), y + 0.12f + 0.76f * TerrainHeights.Hash01(x, y, 165 + k));
            if (!Grows(px, pz)) continue;
            var roll = TerrainHeights.Hash01(x, y, 170 + k);
            var size = 0.7f + 0.7f * TerrainHeights.Hash01(x, y, 175 + k);
            if (roll < 0.42f) Put(Kind.Bush, x, y, px, pz, size, size, 0.02f, ArtStyle.MeadowTuft.Lerp(ArtStyle.TreeTints[3], TerrainHeights.Hash01(x, y, 180 + k)));
            else if (roll < 0.75f) Put(Kind.Tuft, x, y, px, pz, size, size, 0f, ArtStyle.MeadowTuft);
        }
        var tile = new TilePos(x, y);
        // Only a hint: most of the ore shows as veins painted on the rock (terrain shader). Mountains without ore stay bare.
        if (map.DepositAt(tile) is var deposit && deposit != DepositKind.None && map.GetIsland(tile) is { } island && TerrainHeights.Hash01(x, y, 4) < 0.24f)
        {
            var size = 0.75f + 0.45f * TerrainHeights.Hash01(x, y, 5);
            Put(deposit == DepositKind.Gold ? Kind.GoldOre : Kind.IronOre, x, y, x + 0.25f + 0.5f * TerrainHeights.Hash01(x, y, 8), y + 0.25f + 0.5f * TerrainHeights.Hash01(x, y, 9), size, size, 0.02f, Colors.White, island.Id);
        }
    }

    /// <summary>Level ledge of a mountain, neither its foot nor its peaks.</summary>
    private bool Grows(float x, float z)
    {
        if (_heights.InSpring(x, z)) return false;
        float Rise(float dx, float dz) => _heights.Mountains.Rise(x + dx, z + dz);
        return Rise(0, 0) is >= 0.5f and <= 2.4f && Mathf.Max(Mathf.Abs(Rise(0.14f, 0) - Rise(-0.14f, 0)), Mathf.Abs(Rise(0, 0.14f) - Rise(0, -0.14f))) <= 0.20f;
    }

    private void Coast(TileMap map, int x, int y)
    {
        // A few groups per island, long stretches of the coast stay free.
        if (Patch(x, y, 6f, 19) < 0.66f || TerrainHeights.Hash01(x, y, 20) > 0.24f) return;
        var water = map.GetTerrain(x, y) == TerrainType.ShallowWater;
        var land = 0;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            if (map.InBounds(x + dx, y + dy) && TerrainInfo.IsLand(map.GetTerrain(x + dx, y + dy)))
            {
                // Reefs have rocks of their own.
                if (_heights.Field.IsReef(map.Index(x + dx, y + dy))) return;
                land++;
            }
        // Only at the waterline: not in the fairway and not all over the bank.
        if (water ? land < 3 : land > 7) return;
        var size = (water ? 0.80f : 0.55f) + 0.45f * TerrainHeights.Hash01(x, y, 21);
        var kind = (Kind)(int)(TerrainHeights.Hash01(x, y, 22) * NatureMeshes.BoulderKinds);
        Put(kind, x, y, x + 0.3f + 0.4f * TerrainHeights.Hash01(x, y, 23), y + 0.3f + 0.4f * TerrainHeights.Hash01(x, y, 24), size, size * (water ? 1.25f : 0.9f), 0.03f, Colors.White);
    }

    /// <summary>Radius of a clump of reeds at its foot.</summary>
    private const float ReedReach = 0.14f;

    /// <summary>Reeds and gravel in spots along the banks, long stretches stay free. Flat stones where <see cref="RiverFlow"/> has them,
    /// so their foam fits.</summary>
    private void Bank(TileMap map, int x, int y)
    {
        var (flow, tile) = (RiverFlow.For(map), map.Index(x, y));
        if (flow.StoneAt(tile) is var (sx, sz))
        {
            var size = 0.85f + 0.3f * TerrainHeights.Hash01(x, y, 190);
            Lay(Kind.RiverStone, sx, sz, size, 0f, Colors.White);
        }
        var lake = flow.KindAt(tile) == RiverFlow.Kind.Lake;
        // Nothing grows beside the spring and the rapids.
        if (!lake && (flow.ToMouth(tile) < 3 || flow.Distance(tile) < 2)) return;
        var (reeds, gravel) = (Patch(x, y, 3.5f, 191), Patch(x, y, 3f, 192));
        for (var s = 0; s < 4; s++)
        {
            var (dx, dy) = RiverFlow.Sides[s];
            if (!map.InBounds(x + dx, y + dy) || map.GetTerrain(x + dx, y + dy) is not (TerrainType.Grass or TerrainType.Forest)) continue;
            var spot = y * 4 + s;
            if (reeds > (lake ? 0.56f : 0.69f) && TerrainHeights.Hash01(x, spot, 213) > 0.3f)
            {
                var clumps = 1 + (int)(2.2f * TerrainHeights.Hash01(x, spot, 193));
                for (var k = 0; k < clumps; k++)
                {
                    var along = (k + 0.5f) / clumps - 0.5f + 0.22f * (TerrainHeights.Hash01(x, spot, 194 + k) - 0.5f);
                    var size = 0.8f + 0.45f * TerrainHeights.Hash01(x, spot, 198 + k);
                    Beside(Kind.Reeds, along * 0.7f, 0.05f + 0.07f * TerrainHeights.Hash01(x, spot, 202 + k), size, ArtStyle.ReedLeaf.Lerp(ArtStyle.MeadowTuft, TerrainHeights.Hash01(x, spot, 206 + k)));
                }
            }
            else if (gravel > 0.68f && TerrainHeights.Hash01(x, spot, 214) > 0.65f) Gravel(x * 4 + s, y);

            // From the edge of the tile towards the water.
            (float X, float Z) Place(float along, float inwards) => (x + 0.5f + dx * (0.5f - inwards) + dy * along, y + 0.5f + dy * (0.5f - inwards) + dx * along);

            void Beside(Kind kind, float along, float inwards, float size, Color tint)
            {
                var (px, pz) = Place(along, inwards);
                Lay(kind, px, pz, size, Mathf.Tau * TerrainHeights.Hash01((int)(px * 64f), (int)(pz * 64f), 212), tint);
            }

            // Three to seven single stones, one or two of them large, each where the bank meets the water (DD-177).
            void Gravel(int a, int b)
            {
                float Roll(int k, int salt) => TerrainHeights.Hash01(a, b * 8 + k, salt);
                var stones = 3 + (int)(5f * Roll(0, 220));
                var (middle, spread) = (0.3f * (Roll(0, 221) - 0.5f), 0.06f * stones + 0.14f * Roll(0, 222));
                for (var k = 0; k < stones; k++)
                {
                    // Side by side with uneven gaps, the largest anywhere in the row.
                    var along = middle + spread * (2f * ((k + (int)(stones * Roll(0, 230))) % stones + 0.1f + 0.8f * Roll(k, 223)) / stones - 1f);
                    var line = -0.15f;
                    for (; line < 0.45f; line += 0.03f)
                    {
                        var (lx, lz) = Place(along, line);
                        if (TerrainBuilder.GroundAt(_heights, lx, lz) <= _heights.Field.InlandSurface(lx, lz) + 0.01f) break;
                    }
                    if (line >= 0.45f) continue;
                    var (px, pz) = Place(along, line + 0.01f - 0.10f * Roll(k, 224) * Roll(k, 231));
                    var large = k == 0 ? 0.6f + 0.4f * Roll(k, 225) : Roll(k, 225) * Roll(k, 226);
                    Stone(px, pz, 0.75f + 1.15f * large, Mathf.Tau * Roll(k, 227), 0.8f + 0.4f * Roll(k, 228), 0.88f + 0.20f * Roll(k, 229));
                }
            }
        }

        // Lies on the slope of the bank and belongs to the tile below it, which may be built on.
        void Stone(float px, float pz, float size, float turn, float flat, float shade)
        {
            const float d = 0.04f;
            float Ground(float gx, float gz) => TerrainBuilder.GroundAt(_heights, gx, gz);
            var up = new Vector3(Ground(px - d, pz) - Ground(px + d, pz), 2f * d, Ground(px, pz - d) - Ground(px, pz + d)).Normalized();
            // Round stones do not stand on a steep face, they lean against it.
            up = (up + Vector3.Up * 0.6f).Normalized();
            var basis = new Basis(new Quaternion(Vector3.Up, up)) * new Basis(Vector3.Up, turn).ScaledLocal(new Vector3(size, size * flat, size * (1.9f - flat)));
            var ground = Mathf.Max(Ground(px, pz), _heights.Field.InlandSurface(px, pz) + 0.004f);
            Add(Kind.Gravel, new Transform3D(basis, new Vector3(px, ground, pz)), new Color(shade, shade, shade), map.Index(Mathf.FloorToInt(px), Mathf.FloorToInt(pz)));
        }

        void Lay(Kind kind, float px, float pz, float size, float turn, Color tint)
        {
            var ground = TerrainBuilder.GroundAt(_heights, px, pz);
            // A clump is wide and the bank steep: it stands on the lowest ground below it, or the blades towards the water would hang in the air.
            if (kind == Kind.Reeds)
                for (var i = 0; i < 8; i++) ground = Mathf.Min(ground, TerrainBuilder.GroundAt(_heights, px + ReedReach * size * Mathf.Cos(i * Mathf.Pi / 4f), pz + ReedReach * size * Mathf.Sin(i * Mathf.Pi / 4f)));
            // Never deep below the surface: reeds keep their heads above the bank, stones their tops dry.
            ground = Mathf.Max(ground, _heights.Field.InlandSurface(px, pz) + (kind == Kind.Reeds ? -0.02f : 0f));
            Add(kind, new Transform3D(new Basis(Vector3.Up, turn).Scaled(Vector3.One * size), new Vector3(px, ground, pz)), tint, tile);
        }

        void Add(Kind kind, Transform3D at, Color tint, int on)
        {
            var key = (kind, y / Chunk * 1024 + x / Chunk, "");
            if (!_place.TryGetValue(key, out var list)) _place.Add(key, list = new());
            list.Add((at, tint, on));
        }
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
            // The edge of the meadow already falls towards the river: what would stand there moves onto the level ground.
            if (roll is < 0.27f or > 0.935f && TerrainBuilder.GroundAt(_heights, px, pz) < TerrainHeights.LandLevel - 0.005f) (px, pz) = ((px + x + 0.5f) / 2f, (pz + y + 0.5f) / 2f);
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
        if (_shape != _heights.Mountains.Version) Settle();
        if (_version != _driver.LayoutVersion) Refresh();
        if (_regions != RegionLook.Version)
        {
            _regions = RegionLook.Version;
            foreach (var item in _items) item.Mesh.SetInstanceCustomData(item.Index, Tinted(item.Kind, item.Tint, item.Tile, item.At));
        }
        foreach (var (island, veins) in _veins) veins.Visible = _driver.IsExplored(island);
        ViewDetail.Update(this);
        foreach (var (node, x, y, count) in _details)
        {
            if (!ViewDetail.SeesChunk(x, y, Chunk)) continue;
            var shown = Math.Min(ViewDetail.Meadow.Left(count), Mathf.CeilToInt(count * ViewDetail.MeadowDensity));
            if (node.Multimesh.VisibleInstanceCount == shown) continue;
            node.Multimesh.VisibleInstanceCount = shown;
            node.Visible = shown > 0;
        }
        FrameProfile.Add("Scatter", t);
    }

    /// <summary>A mine or quarry changed its mountain: bushes and ore on it move onto the new rock.</summary>
    internal void Settle()
    {
        _shape = _heights.Mountains.Version;
        foreach (var item in _onRock)
        {
            var version = _heights.Mountains.Models[item.Mountain].Version;
            if (item.Shape == version) continue;
            item.Shape = version;
            var at = item.At.Origin;
            at.Y = _heights.SurfaceAt(at.X, at.Z) + item.Lift;
            item.At = item.At with { Origin = at };
            item.Bare = item.Plant && !Grows(at.X, at.Z);
            if (!item.Hidden) item.Mesh.SetInstanceTransform(item.Index, item.At);
        }
        Refresh();
    }

    /// <summary>For tests: visible details that float above the rock or are buried in it.</summary>
    internal int Loose() => _onRock.Count(i => !i.Hidden && Mathf.Abs(i.At.Origin.Y - i.Lift - _heights.SurfaceAt(i.At.Origin.X, i.At.Origin.Z)) > 0.01f);

    /// <summary>For tests: how many details stand on a bank or the meadow, and how many of them above the ground that is drawn there. Water carries
    /// what stands in it.</summary>
    internal (int All, int Floating) Grounded()
    {
        var details = _items.Where(i => i.Mountain < 0 && i.Kind >= Kind.Tuft).ToList();
        return (details.Count, details.Count(i =>
        {
            var at = i.At.Origin;
            var (x, z) = (Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Z));
            var ground = TerrainBuilder.GroundAt(_heights, at.X, at.Z);
            if (i.Kind is Kind.Gravel or Kind.Reeds || Sim.Map.GetTerrain(x, z) is TerrainType.River or TerrainType.Lake) ground = Mathf.Max(ground, _heights.Field.InlandSurface(at.X, at.Z));
            return at.Y > ground + 0.005f;
        }));
    }

    private void Refresh()
    {
        _version = _driver.LayoutVersion;
        var grid = Sim.Grid;
        foreach (var item in _items)
        {
            var hidden = item.Bare || grid.BuildingAt(item.Tile) != 0 || grid.HasRoad(item.Tile) || grid.VegetationAt(item.Tile) is not null;
            if (hidden == item.Hidden) continue;
            item.Hidden = hidden;
            item.Mesh.SetInstanceTransform(item.Index, hidden ? item.At.Translated(Vector3.Down * 10f) : item.At);
        }
    }
}
