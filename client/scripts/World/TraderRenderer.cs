using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Neutral trader harbours: a stone quay at the dock tile, a trading house with a slate roof on the closest land tile and
/// the trader's golden flag. Built once (traders never move). Model, click area and selection outline share one
/// <see cref="Site"/>. Presentation only.</summary>
public sealed partial class TraderRenderer : Node3D
{
    /// <summary>Same colour as the sails of the Free Trader (<see cref="ShipRenderer"/>, owner 0).</summary>
    private const string NeutralColor = "#e6c36a";

    /// <summary>Quay head in front of the dock (centre and half depth) and half widths of the head and the mole, in the local
    /// space of the harbour: origin at the dock on height 0, -Z towards the land.</summary>
    private const float HeadZ = -0.95f, HeadHalf = 0.65f, HeadWide = 0.86f, MoleWide = 0.36f;
    /// <summary>Stone footing of the house in the local space of the house.</summary>
    private const float FootX = 0.83f, FootZ = 0.68f, FootMid = -0.02f;

    /// <summary>Where a harbour stands. <paramref name="Reach"/> is the length of the mole from the dock to the land tile.</summary>
    private readonly record struct Site(Transform3D Harbour, Transform3D House, float Reach)
    {
        public bool HasMole => Reach > -HeadZ + HeadHalf;
    }

    private readonly SortedDictionary<int, Site> _sites = new();

    public void Initialize(GameSimulation sim, TerrainHeights heights)
    {
        foreach (var t in sim.State.Traders.Values)
        {
            var site = _sites[t.Id] = Locate(sim, t.Dock);
            AddChild(new MeshInstance3D { Name = $"Trader_{t.Id}", Mesh = Build(site) });
        }
    }

    // ---------------------------------------------------------------- picking and outline

    /// <summary>Harbour the view ray from <paramref name="from"/> to the ground at <paramref name="ground"/> meets first, or 0.
    /// The ray ends at the ground, so footings below the grass do not count.</summary>
    public int Pick(Vector3 from, Vector3 ground, out bool house)
    {
        house = false;
        foreach (var (id, site) in _sites)
        {
            if (HouseBoxes.Any(box => Hits(site.House, box, from, ground)))
            {
                house = true;
                return id;
            }
            if (HarbourBoxes(site).Any(box => Hits(site.Harbour, box, from, ground))) return id;
        }
        return 0;
    }

    private static bool Hits(Transform3D at, Aabb box, Vector3 from, Vector3 to)
    {
        var local = at.AffineInverse();
        return box.IntersectsSegment(local * from, local * to);
    }

    private static Aabb Box(float x0, float x1, float y0, float y1, float z0, float z1) => new(new Vector3(x0, y0, z0), new Vector3(x1 - x0, y1 - y0, z1 - z0));

    /// <summary>Walls with their footing down to the sea, then the roof.</summary>
    private static readonly Aabb[] HouseBoxes =
    [
        Box(-FootX, FootX, ArtStyle.SeaLevel - ArtStyle.HarbourBase, 0.76f, FootMid - FootZ, FootMid + FootZ),
        Box(-0.79f, 0.67f, 0.76f, 1.34f, -0.46f, 0.18f),
    ];

    private static IEnumerable<Aabb> HarbourBoxes(Site site)
    {
        const float deck = ArtStyle.HarbourBase;
        // The head with its goods, then the crane.
        yield return Box(-HeadWide, HeadWide, ArtStyle.SeaLevel, deck + 0.30f, HeadZ - HeadHalf, HeadZ + HeadHalf);
        yield return Box(0.36f, 1.05f, deck, deck + 1.10f, HeadZ + 0.14f, HeadZ + 0.64f);
        if (site.HasMole) yield return Box(-MoleWide, MoleWide, ArtStyle.SeaLevel, deck + 0.04f, -site.Reach, HeadZ - HeadHalf);
    }

    /// <summary>Middle of the trading house on the ground.</summary>
    public Vector3? HousePosition(int traderId) => _sites.TryGetValue(traderId, out var s) ? s.House.Origin : null;

    /// <summary>World points (tests, camera): roof and front of the house, the deck of the mole and the quay head.</summary>
    public IEnumerable<(string Name, Vector3 At)> Landmarks(int traderId)
    {
        if (!_sites.TryGetValue(traderId, out var s)) yield break;
        yield return ("roof", s.House * new Vector3(-0.06f, 1.2f, -0.14f));
        yield return ("house", s.House * new Vector3(0, 0.4f, 0));
        if (s.HasMole) yield return ("mole", s.Harbour * new Vector3(0, ArtStyle.HarbourBase, (HeadZ - HeadHalf - s.Reach + FootZ) / 2f));
        yield return ("quay", s.Harbour * new Vector3(0, ArtStyle.HarbourBase, HeadZ));
    }

    /// <summary>Ground area of house, mole and quay head in one piece, <paramref name="margin"/> larger on every side (X and Z).</summary>
    public Vector2[] Outline(int traderId, float margin)
    {
        if (!_sites.TryGetValue(traderId, out var s)) return [];
        var area = Area(s.Harbour, -HeadWide, HeadWide, HeadZ - HeadHalf, HeadZ + HeadHalf);
        if (s.HasMole) area = Join(area, Area(s.Harbour, -MoleWide, MoleWide, -s.Reach, HeadZ - HeadHalf + 0.03f));
        area = Join(area, Area(s.House, -FootX, FootX, FootMid - FootZ, FootMid + FootZ));
        return Largest(Geometry2D.OffsetPolygon(area, margin, Geometry2D.PolyJoinType.Miter));
    }

    private static Vector2[] Area(Transform3D at, float x0, float x1, float z0, float z1)
    {
        Vector2 Flat(float x, float z)
        {
            var p = at * new Vector3(x, 0, z);
            return new Vector2(p.X, p.Z);
        }
        return [Flat(x0, z0), Flat(x1, z0), Flat(x1, z1), Flat(x0, z1)];
    }

    private static Vector2[] Join(Vector2[] a, Vector2[] b) => Largest(Geometry2D.MergePolygons(a, b));

    private static Vector2[] Largest(IEnumerable<Vector2[]> parts) => parts.MaxBy(p => Mathf.Abs(SignedArea(p))) ?? [];

    public static float SignedArea(Vector2[] p)
    {
        var sum = 0f;
        for (var i = 0; i < p.Length; i++) sum += p[i].Cross(p[(i + 1) % p.Length]);
        return sum / 2f;
    }

    // ---------------------------------------------------------------- model

    private static Site Locate(GameSimulation sim, TilePos dock)
    {
        var dockPos = new Vector3(dock.X + 0.5f, 0, dock.Y + 0.5f);
        var land = NearestLand(sim, dock, 6);
        var to = land is { } l ? new Vector3(l.X + 0.5f, 0, l.Y + 0.5f) : dockPos + new Vector3(0, 0, -1.5f);
        var dir = (to - dockPos).Normalized();
        // Local -Z points to the land, so the front of everything looks at the ships.
        var yaw = Mathf.Atan2(-dir.X, -dir.Z);
        // Trading house, turned to the dock in quarter turns like every building.
        var house = (land is null ? dockPos + new Vector3(0, 0, -1.6f) : to) - dir * 0.2f + Vector3.Up * ArtStyle.HarbourBase;
        return new Site(new Transform3D(new Basis(Vector3.Up, yaw), dockPos),
            new Transform3D(new Basis(Vector3.Up, Mathf.Round(yaw / (Mathf.Pi / 2f)) * Mathf.Pi / 2f), house), dockPos.DistanceTo(to));
    }

    private static ArrayMesh Build(Site site)
    {
        var b = new BuildingKit(0, 0, 0);
        const float deck = ArtStyle.HarbourBase;
        b.At(site.Harbour, () =>
        {
            // Stone mole from the house to a quay head beside the dock, level with the island (DD-095). The dock tile itself
            // stays open water: ships berth there.
            b.At(new Vector3(0, deck, 0), 0, () =>
            {
                if (site.HasMole) BuildingModels.StoneQuay(b, -MoleWide, MoleWide, -site.Reach, HeadZ - HeadHalf + 0.03f, false, true, true);
                BuildingModels.StoneQuay(b, -HeadWide, HeadWide, HeadZ - HeadHalf, HeadZ + HeadHalf, true, true, true, true);
            });
            b.At(new Vector3(0, 0, HeadZ), 0, () =>
            {
                BuildingModels.Crane(b, 0.46f, 0.26f, -0.5f, deck, 0.95f);
                b.Crate(-0.52f, 0.30f, 0.24f, 0.2f, deck);
                b.Crate(-0.26f, 0.42f, 0.20f, -0.3f, deck);
                b.Crate(-0.44f, 0.34f, 0.17f, 0.6f, deck + 0.21f);
                b.Barrel(-0.62f, -0.10f, 1.1f, deck);
                b.Barrel(-0.62f, -0.32f, 1.1f, deck);
                b.Sack(-0.42f, -0.22f, 1.1f, null, deck);
                b.RopeCoil(0.10f, 0.46f, 1.1f, deck);
                b.At(new Vector3(0, deck, 0), 0, () => b.LampPost(0.70f, -0.50f, 0.62f));
            });
        });

        b.At(site.House, () =>
        {
            // Deep footing: the house stands in the steep bank.
            b.M.Box(new Vector3(0, -ArtStyle.HarbourDepth, FootMid), new Vector3(2f * FootX, ArtStyle.HarbourDepth + 0.04f, 2f * FootZ), ArtStyle.Stone, ArtStyle.Cobble);
            var at = b.AddHouse(new Vector3(-0.06f, 0.04f, -0.14f), 1.28f, 0.94f, 0.62f, 0.66f, ArtStyle.PlasterWhite, ArtStyle.RoofSlate, true, ArtStyle.Timbered);
            b.On(at, Side.Front, () =>
            {
                b.CornerPosts(at.Sx, 0.10f, 0.50f);
                b.Gate(-0.30f, 0.40f, 0.44f, ArtStyle.ShutterBlue);
                b.Door(0.10f, 0.20f, 0.38f);
                b.Window(0.42f, 0.24f, 0.17f, 0.21f, ArtStyle.ShutterBlue);
                b.Awning(-0.30f, 0.62f, 0.60f, 0.24f);
                b.Sign(0.26f, 0.60f, ArtStyle.Gold);
            });
            foreach (var side in new[] { Side.Right, Side.Left })
                b.On(at, side, () => { b.CornerPosts(at.Sz, 0.10f, 0.50f); b.Windows(2, 0.70f, 0.24f, 0.16f, 0.21f, ArtStyle.ShutterBlue); b.Beam(at.Sz, 0.60f); b.Window(0, 0.76f, 0.16f, 0.18f); });
            b.On(at, Side.Back, () => { b.CornerPosts(at.Sx, 0.10f, 0.50f); b.Windows(3, 1.1f, 0.24f, 0.17f, 0.21f, ArtStyle.ShutterBlue); });
            b.Dormer(at, Side.Front, 0.10f, 0.28f, 0.34f, ArtStyle.PlasterWhite);
            b.Chimney(at, 0.44f, -0.16f, 0.14f, ArtStyle.Brick, false);
            b.Barrel(0.66f, 0.42f, 1f, 0.04f);
            b.Sack(0.50f, 0.50f, 1f, null, 0.04f);
            b.Crate(-0.68f, 0.50f, 0.18f, 0.3f, 0.04f);
            b.Flag(new Vector3(0.74f, 0.04f, -0.54f), 1.62f, 0.52f);
        });
        var mesh = b.M.ToMesh(Materials.Painted);
        b.A.CommitTo(mesh, Materials.ForPlayerColor(NeutralColor));
        return mesh;
    }

    private static TilePos? NearestLand(GameSimulation sim, TilePos from, int radius)
    {
        TilePos? best = null;
        var bestD = int.MaxValue;
        for (var dy = -radius; dy <= radius; dy++)
        for (var dx = -radius; dx <= radius; dx++)
        {
            var p = new TilePos(from.X + dx, from.Y + dy);
            if (!sim.Map.IsLand(p) || sim.Map.GetTerrain(p) is TerrainType.River or TerrainType.Lake) continue;
            var d = dx * dx + dy * dy;
            if (d < bestD) { bestD = d; best = p; }
        }
        return best;
    }
}
