using Godot;
using IslandEconomyRTS.Client.Core;
using P = IslandEconomyRTS.Client.Core.Palette;

namespace IslandEconomyRTS.Client.World;

/// <summary>Procedural low-poly building meshes per content visual id (cached). Meshes are centred on the
/// unrotated footprint (W tiles along X, H tiles along Z), ground at y = 0. Surface 0 = vertex colours,
/// surface 1 (optional) = player accent (flags, awnings) coloured by a per-player material override.</summary>
public static class BuildingMeshFactory
{
    public const int AccentSurface = 1;
    private static readonly Dictionary<string, ArrayMesh> Cache = new(StringComparer.Ordinal);
    // Citizens-tier crops (DD-040): broad green tobacco leaves, cured brown leaves, dark spice shrubs with red pods.
    private static readonly Color TobaccoLeaf = new(0.42f, 0.58f, 0.24f);
    private static readonly Color TobaccoDry = new(0.55f, 0.38f, 0.20f);
    private static readonly Color SpiceShrub = new(0.24f, 0.42f, 0.22f);
    private static readonly Color SpicePod = new(0.78f, 0.25f, 0.16f);
    // DD-044 chains: grape vines, cotton bolls, cocoa trees with pods, gold and forged metal.
    private static readonly Color Vine = new(0.30f, 0.48f, 0.20f);
    private static readonly Color Grape = new(0.42f, 0.20f, 0.45f);
    private static readonly Color CottonBush = new(0.36f, 0.50f, 0.26f);
    private static readonly Color CocoaLeaf = new(0.20f, 0.38f, 0.18f);
    private static readonly Color CocoaPod = new(0.82f, 0.55f, 0.18f);
    internal static readonly Color Gold = new(0.95f, 0.78f, 0.22f);
    private static readonly Color Steel = new(0.62f, 0.65f, 0.70f);
    private static readonly Color Bronze = new(0.55f, 0.40f, 0.22f);

    /// <summary>Look of a building at a position: neighbours of the same type differ, reloading does not change it.</summary>
    public static int VariantAt(string visualId, int x, int y) => (int)(TerrainHeights.Hash01(x, y, 61) * BuildingModels.Variants(visualId));

    /// <summary>Chimneys and fires of a building mesh in model space (smoke effect).</summary>
    public static IReadOnlyList<Vector3> SmokeOf(ArrayMesh mesh) => SmokePoints.TryGetValue(mesh, out var points) ? points : [];
    private static readonly Dictionary<ArrayMesh, Vector3[]> SmokePoints = new();

    public static ArrayMesh Get(string visualId, int width, int height, int variant = 0)
    {
        var key = $"{visualId}:{width}x{height}:{variant}";
        if (Cache.TryGetValue(key, out var mesh)) return mesh;
        MeshKit main, accent;
        if (BuildingModels.Has(visualId))
        {
            var kit = BuildingModels.Build(visualId, width, height, variant);
            (main, accent) = (kit.M, kit.A);
        }
        else
        {
            (main, accent) = (new MeshKit(), new MeshKit());
            Build(visualId, width, height, main, accent);
        }
        mesh = new ArrayMesh();
        main.CommitTo(mesh, Materials.Painted);
        if (accent.VertexCount > 0) accent.CommitTo(mesh, Materials.AccentDefault);
        if (main.Smoke.Count > 0) SmokePoints[mesh] = main.Smoke.ToArray();
        Cache[key] = mesh;
        return mesh;
    }

    /// <summary>Visual id of a burned-down building (DD-049); the mesh is built for the footprint size.</summary>
    public const string RuinVisualId = "ruin";
    internal static readonly Color FireRed = new(0.72f, 0.16f, 0.12f);
    private static readonly Color Char = new(0.13f, 0.11f, 0.10f);
    private static readonly Color Ash = new(0.30f, 0.28f, 0.27f);

    public static bool HasAccent(ArrayMesh mesh) => mesh.GetSurfaceCount() > AccentSurface;

    /// <summary>DD-069: pirate buildings borrow player visual ids in content; the client draws its own models for them.</summary>
    public static string PirateVisualId(string buildingId) => "pirate:" + buildingId;

    // ---------------------------------------------------------------- DD-069 pirate nest

    private static readonly Color Driftwood = new(0.36f, 0.29f, 0.22f);
    private static readonly Color Tarred = new(0.17f, 0.14f, 0.12f);
    private static readonly Color Patch = new(0.62f, 0.55f, 0.42f);
    private static readonly Color Bone = new(0.95f, 0.93f, 0.85f);

    /// <summary>Crew flag (accent surface) with a pale skull on both sides.</summary>
    private static void PirateFlag(MeshKit m, MeshKit a, Vector3 at, float pole, float size = 1f)
    {
        m.Cylinder(at, 0.035f * size, pole, Tarred, 5);
        var cloth = at + new Vector3(0.2f * size, pole - 0.3f * size, 0);
        a.Box(cloth, new Vector3(0.4f * size, 0.26f * size, 0.03f), Colors.White);
        foreach (var z in new[] { -0.02f, 0.02f })
        {
            m.Box(cloth + new Vector3(0, 0.12f * size, z), new Vector3(0.1f * size, 0.08f * size, 0.01f), Bone);
            m.Box(cloth + new Vector3(0, 0.06f * size, z), new Vector3(0.2f * size, 0.025f * size, 0.01f), Bone);
        }
    }

    private static void Shack(MeshKit m, Vector3 c, float sx, float sz, float wall, float roof)
    {
        m.Box(c, new Vector3(sx, wall, sz), Driftwood, Driftwood.Lightened(0.1f));
        m.GableRoof(c + new Vector3(0, wall, 0), sx, sz, roof, Patch.Darkened(0.15f));
        m.Box(c + new Vector3(sx * 0.18f, wall + roof * 0.35f, sz * 0.32f), new Vector3(sx * 0.3f, 0.02f, sz * 0.22f), Patch);
    }

    private static void Palisade(MeshKit m, Vector3 from, Vector3 to, float height)
    {
        var d = to - from;
        var n = Mathf.Max(2, Mathf.CeilToInt(d.Length() / 0.13f));
        for (var i = 0; i <= n; i++)
        {
            var p = from + d * (i / (float)n);
            m.Cylinder(p, 0.06f, height * (0.9f + 0.1f * (i % 2)), i % 3 == 0 ? Tarred : Driftwood, 5, 0.02f);
        }
    }

    /// <summary>3x3 nest Kontor with a pier in the front row; clearly bigger per stage: 0 = camp (tents and a hut),
    /// 1 = hideout (longhouse behind a palisade), 2 = fortress (stone fort with corner towers and a harbour gun).</summary>
    private static void PirateKontor(MeshKit m, MeshKit a, int w, int h, int stage)
    {
        var half = h / 2f;
        var pier = half - 1f;
        var back = (-half + pier) / 2f;
        m.Box(new Vector3(0, -0.45f, (-half + 0.03f + pier) / 2f), new Vector3(w - 0.06f, 0.49f, pier + half - 0.03f),
            Tarred, stage == 2 ? P.StoneDark : Driftwood.Darkened(0.2f));
        switch (stage)
        {
            case 0:
                // Camp: a patched hut, two tents, crates and a fire pit.
                Shack(m, new Vector3(-0.7f, 0.04f, back - 0.1f), 1.0f, 0.9f, 0.5f, 0.4f);
                foreach (var x in new[] { 0.35f, 1.05f })
                    m.Pyramid(new Vector3(x, 0.04f, back + 0.1f), 0.6f, 0.6f, 0.55f, Patch.Darkened(x > 0.5f ? 0.05f : 0.2f));
                m.Cylinder(new Vector3(0.7f, 0.04f, back - 0.55f), 0.16f, 0.05f, P.StoneDark, 7);
                m.Cylinder(new Vector3(0.7f, 0.09f, back - 0.55f), 0.08f, 0.12f, Colors.Orange, 5, 0.01f);
                Crate(m, new Vector3(-0.1f, 0.04f, back + 0.45f), 0.2f);
                Barrel(m, new Vector3(-1.2f, 0.04f, back + 0.5f));
                PirateFlag(m, a, new Vector3(-0.1f, 0.04f, -half + 0.25f), 1.3f);
                break;
            case 1:
                // Hideout: long timber hall, lookout and a palisade around the back.
                Shack(m, new Vector3(-0.3f, 0.04f, back), 1.9f, 1.1f, 0.75f, 0.55f);
                m.Box(new Vector3(0.9f, 0.04f, back - 0.3f), new Vector3(0.45f, 1.5f, 0.45f), Driftwood);
                m.Box(new Vector3(0.9f, 1.54f, back - 0.3f), new Vector3(0.62f, 0.06f, 0.62f), Tarred);
                m.Pyramid(new Vector3(0.9f, 1.6f, back - 0.3f), 0.62f, 0.62f, 0.32f, Patch.Darkened(0.1f));
                Palisade(m, new Vector3(-1.42f, 0.04f, -half + 0.08f), new Vector3(1.42f, 0.04f, -half + 0.08f), 0.7f);
                Palisade(m, new Vector3(-1.42f, 0.04f, -half + 0.08f), new Vector3(-1.42f, 0.04f, pier - 0.1f), 0.7f);
                Barrel(m, new Vector3(0.4f, 0.04f, back + 0.62f));
                Barrel(m, new Vector3(0.62f, 0.04f, back + 0.66f));
                PirateFlag(m, a, new Vector3(0.9f, 1.92f, back - 0.3f), 0.8f, 1.2f);
                break;
            default:
                // Fortress: stone walls, a keep, corner towers with battlements and a harbour cannon.
                m.Box(new Vector3(0, 0.04f, back), new Vector3(2.9f, 0.7f, 1.9f), P.Stone.Darkened(0.12f), P.StoneDark);
                m.Box(new Vector3(-0.2f, 0.74f, back - 0.1f), new Vector3(1.5f, 0.9f, 1.1f), P.Stone.Darkened(0.05f));
                m.Box(new Vector3(-0.2f, 1.64f, back - 0.1f), new Vector3(1.6f, 0.08f, 1.2f), P.StoneDark);
                for (var i = 0; i < 5; i++)
                    m.Box(new Vector3(-0.85f + i * 0.33f, 1.72f, back + 0.45f), new Vector3(0.16f, 0.16f, 0.12f), P.Stone.Darkened(0.05f));
                foreach (var x in new[] { -1.1f, 1.1f })
                {
                    m.Cylinder(new Vector3(x, 0.04f, back - 0.55f), 0.34f, 1.5f, P.Stone.Darkened(0.08f), 10, 0.3f);
                    m.Cylinder(new Vector3(x, 1.54f, back - 0.55f), 0.36f, 0.1f, P.StoneDark, 10);
                    for (var k = 0; k < 6; k++)
                    {
                        var ang = Mathf.Tau * k / 6f;
                        m.Box(new Vector3(x + Mathf.Cos(ang) * 0.3f, 1.64f, back - 0.55f + Mathf.Sin(ang) * 0.3f), new Vector3(0.12f, 0.14f, 0.12f), P.Stone);
                    }
                }
                m.Box(new Vector3(0.95f, 0.74f, pier - 0.25f), new Vector3(0.16f, 0.16f, 0.5f), Tarred); // harbour cannon
                m.Box(new Vector3(0.95f, 0.74f, pier - 0.45f), new Vector3(0.3f, 0.12f, 0.3f), Driftwood);
                PirateFlag(m, a, new Vector3(-0.2f, 1.72f, back - 0.1f), 1.2f, 1.5f);
                PirateFlag(m, a, new Vector3(1.1f, 1.64f, back - 0.55f), 0.6f, 0.9f);
                break;
        }
        Pier(m, w, h, stage > 0);
    }

    // 2x2: patched driftwood shack with a lean-to and a rum barrel.
    private static void PirateHut(MeshKit m, MeshKit a)
    {
        Shack(m, new Vector3(-0.15f, 0, -0.1f), 1.0f, 0.85f, 0.42f, 0.42f);
        m.Box(new Vector3(0.55f, 0, -0.1f), new Vector3(0.4f, 0.32f, 0.8f), Driftwood.Darkened(0.15f));
        m.Box(new Vector3(0.55f, 0.32f, -0.1f), new Vector3(0.46f, 0.04f, 0.86f), Patch.Darkened(0.25f));
        m.Box(new Vector3(-0.15f, 0, 0.33f), new Vector3(0.18f, 0.28f, 0.02f), Tarred);
        Barrel(m, new Vector3(-0.6f, 0, 0.6f));
        m.Cylinder(new Vector3(0.4f, 0, 0.6f), 0.12f, 0.04f, P.StoneDark, 6);
        PirateFlag(m, a, new Vector3(0.75f, 0, 0.7f), 0.7f, 0.6f);
    }

    // 1x1: tiny shack on stilts, a net rack and a rowing boat.
    private static void PirateFisher(MeshKit m, MeshKit a)
    {
        Shack(m, new Vector3(-0.15f, 0, -0.15f), 0.5f, 0.45f, 0.3f, 0.22f);
        m.Box(new Vector3(0.25f, 0, 0.2f), new Vector3(0.03f, 0.35f, 0.03f), Tarred);
        m.Box(new Vector3(0.25f, 0.1f, 0.2f), new Vector3(0.02f, 0.22f, 0.3f), P.Canvas.Darkened(0.45f));
        m.Box(new Vector3(-0.15f, 0, 0.3f), new Vector3(0.4f, 0.08f, 0.16f), Driftwood);
        PirateFlag(m, a, new Vector3(0.3f, 0, -0.3f), 0.5f, 0.4f);
    }

    // 2x2: canvas tent, a log pile, stumps and an axe block.
    private static void PirateWoodcutter(MeshKit m, MeshKit a)
    {
        m.Pyramid(new Vector3(-0.35f, 0, -0.35f), 0.8f, 0.8f, 0.65f, Patch.Darkened(0.12f));
        for (var i = 0; i < 3; i++) m.LogX(new Vector3(0.3f, 0.08f + i * 0.13f, 0.4f), 0.07f, 0.75f, Driftwood.Lightened(0.15f));
        foreach (var (x, z) in new[] { (0.5f, -0.5f), (0.2f, -0.2f), (-0.6f, 0.45f) })
            m.Cylinder(new Vector3(x, 0, z), 0.09f, 0.1f, Driftwood, 6);
        m.Box(new Vector3(-0.1f, 0, 0.1f), new Vector3(0.14f, 0.14f, 0.14f), Tarred);
        PirateFlag(m, a, new Vector3(-0.75f, 0, -0.75f), 0.8f, 0.6f);
    }

    // 2x2: lean-to with a copper still, a smoking stack and rum barrels.
    private static void PirateStill(MeshKit m, MeshKit a)
    {
        Shack(m, new Vector3(-0.3f, 0, -0.3f), 0.95f, 0.8f, 0.45f, 0.35f);
        m.Cylinder(new Vector3(0.4f, 0, 0.3f), 0.25f, 0.32f, P.Copper.Darkened(0.15f), 10, 0.2f);
        m.Cylinder(new Vector3(0.4f, 0.32f, 0.3f), 0.06f, 0.45f, P.Copper, 6);
        m.Box(new Vector3(0.15f, 0.6f, 0.3f), new Vector3(0.45f, 0.03f, 0.03f), P.Copper.Darkened(0.25f));
        foreach (var (x, z) in new[] { (-0.6f, 0.45f), (-0.35f, 0.6f), (-0.1f, 0.62f) })
            Barrel(m, new Vector3(x, 0, z));
        Barrel(m, new Vector3(-0.47f, 0.24f, 0.53f));
        PirateFlag(m, a, new Vector3(0.75f, 0, -0.7f), 0.8f, 0.6f);
    }

    // 2x2: open forge under a lean-to, an anvil and freshly cast cannon barrels.
    private static void PirateForge(MeshKit m, MeshKit a)
    {
        foreach (var (x, z) in new[] { (-0.75f, -0.6f), (0.75f, -0.6f), (-0.75f, 0.2f), (0.75f, 0.2f) })
            m.Box(new Vector3(x, 0, z), new Vector3(0.08f, 0.75f, 0.08f), Tarred);
        m.Box(new Vector3(0, 0.75f, -0.2f), new Vector3(1.7f, 0.05f, 1.0f), Patch.Darkened(0.3f));
        m.Box(new Vector3(-0.35f, 0, -0.35f), new Vector3(0.6f, 0.4f, 0.5f), P.StoneDark);
        m.Box(new Vector3(-0.35f, 0.4f, -0.35f), new Vector3(0.35f, 0.05f, 0.25f), Colors.OrangeRed);
        m.Cylinder(new Vector3(-0.55f, 0.4f, -0.5f), 0.1f, 0.8f, P.StoneDark, 6, 0.07f);
        m.Box(new Vector3(0.35f, 0, -0.25f), new Vector3(0.18f, 0.3f, 0.12f), Tarred.Lightened(0.15f));
        m.Box(new Vector3(0.35f, 0.3f, -0.25f), new Vector3(0.32f, 0.08f, 0.14f), Steel.Darkened(0.4f));
        for (var i = 0; i < 2; i++)
            m.LogX(new Vector3(0.2f, 0.07f, 0.5f + i * 0.2f), 0.07f, 0.6f, Tarred.Lightened(0.08f));
        PirateFlag(m, a, new Vector3(0.75f, 0.8f, 0.2f), 0.5f, 0.6f);
    }

    // 2x2: palisade tower of logs with a gun platform; fortified: stone base, larger platform and four guns.
    private static void PirateTower(MeshKit m, MeshKit a, bool fortified)
    {
        var top = fortified ? 1.9f : 1.5f;
        if (fortified)
        {
            m.Cylinder(Vector3.Zero, 0.7f, 0.8f, P.Stone.Darkened(0.1f), 10, 0.6f);
            m.Box(new Vector3(0, 0.8f, 0), new Vector3(0.95f, top - 0.8f, 0.95f), Driftwood);
        }
        else
        {
            foreach (var (x, z) in new[] { (-0.35f, -0.35f), (0.35f, -0.35f), (-0.35f, 0.35f), (0.35f, 0.35f) })
                m.Cylinder(new Vector3(x, 0, z), 0.09f, top, Driftwood, 6);
            m.Box(new Vector3(0, 0.4f, 0), new Vector3(0.75f, 0.06f, 0.06f), Tarred);
            m.Box(new Vector3(0, 0.9f, 0), new Vector3(0.06f, 0.06f, 0.75f), Tarred);
        }
        var deck = fortified ? 1.35f : 1.05f;
        m.Box(new Vector3(0, top, 0), new Vector3(deck, 0.08f, deck), Tarred);
        Palisade(m, new Vector3(-deck / 2, top + 0.08f, -deck / 2), new Vector3(deck / 2, top + 0.08f, -deck / 2), 0.28f);
        Palisade(m, new Vector3(-deck / 2, top + 0.08f, deck / 2), new Vector3(deck / 2, top + 0.08f, deck / 2), 0.28f);
        Palisade(m, new Vector3(-deck / 2, top + 0.08f, -deck / 2), new Vector3(-deck / 2, top + 0.08f, deck / 2), 0.28f);
        var guns = fortified ? new[] { (0f, 1f), (0f, -1f), (1f, 0f), (-1f, 0f) } : new[] { (0f, 1f), (1f, 0f) };
        foreach (var (x, z) in guns)
            m.Box(new Vector3(x * deck * 0.5f, top + 0.14f, z * deck * 0.5f), new Vector3(x != 0 ? 0.3f : 0.1f, 0.1f, z != 0 ? 0.3f : 0.1f), Tarred.Darkened(0.3f));
        PirateFlag(m, a, new Vector3(0, top + 0.08f, 0), fortified ? 0.9f : 0.7f, fortified ? 1f : 0.8f);
    }

    /// <summary>DD-083: native buildings borrow player visual ids in content; the client draws its own models for them.</summary>
    public static string NativeVisualId(string buildingId) => "native:" + buildingId;

    /// <summary>Client visual id of a building definition (own models for pirate and native buildings).</summary>
    public static string VisualIdFor(IslandEconomyRTS.Simulation.Content.BuildingDefinition def) => def.FactionOnly switch
    {
        "pirates" => PirateVisualId(def.Id),
        "natives" => NativeVisualId(def.Id),
        _ => def.VisualId,
    };

    // ---------------------------------------------------------------- DD-083 native village

    private static readonly Color Mud = new(0.58f, 0.44f, 0.30f);
    private static readonly Color Reed = new(0.70f, 0.60f, 0.34f);
    private static readonly Color Hide = new(0.74f, 0.60f, 0.42f);
    private static readonly Color Ochre = new(0.80f, 0.52f, 0.18f);
    private static readonly Color Bast = new(0.76f, 0.72f, 0.42f);

    /// <summary>Feathered tribe banner (accent surface) on a slim pole.</summary>
    private static void NativeBanner(MeshKit m, MeshKit a, Vector3 at, float pole, float size = 1f)
    {
        m.Cylinder(at, 0.03f * size, pole, P.TimberDark, 5);
        a.Box(at + new Vector3(0.12f * size, pole - 0.32f * size, 0), new Vector3(0.22f * size, 0.3f * size, 0.02f), Colors.White);
        m.Box(at + new Vector3(0, pole, 0), new Vector3(0.05f * size, 0.12f * size, 0.02f), Ochre);
    }

    /// <summary>Round mud hut with a conical thatch roof.</summary>
    private static void RoundHut(MeshKit m, Vector3 c, float radius, float wall, float roof)
    {
        m.Cylinder(c, radius, wall, Mud, 10);
        m.Cylinder(c + new Vector3(0, wall, 0), radius + 0.06f, roof, Reed, 10, 0.02f);
        m.Box(c + new Vector3(0, 0, radius - 0.02f), new Vector3(radius * 0.45f, wall * 0.7f, 0.04f), P.TimberDark);
    }

    private static void FirePit(MeshKit m, Vector3 at)
    {
        m.Cylinder(at, 0.13f, 0.04f, P.StoneDark, 7);
        m.Cylinder(at + new Vector3(0, 0.04f, 0), 0.06f, 0.1f, Colors.Orange, 5, 0.01f);
    }

    private static void Totem(MeshKit m, Vector3 at, float height)
    {
        var colors = new[] { Ochre, P.TimberDark, FireRed, Mud };
        var seg = height / colors.Length;
        for (var i = 0; i < colors.Length; i++)
            m.Cylinder(at + new Vector3(0, i * seg, 0), 0.09f, seg, colors[i], 6);
        m.Box(at + new Vector3(0, height - seg * 0.6f, 0), new Vector3(0.42f, 0.06f, 0.08f), Ochre);
    }

    /// <summary>Small planted rows of a crop inside the footprint.</summary>
    private static void CropRows(MeshKit m, Color leaf, Color? pod, float x0, float x1, float z0, float z1)
    {
        for (var z = z0; z <= z1 + 1e-3f; z += 0.3f)
        for (var x = x0; x <= x1 + 1e-3f; x += 0.28f)
        {
            m.Box(new Vector3(x, 0, z), new Vector3(0.16f, 0.22f, 0.16f), leaf, leaf.Lightened(0.12f));
            if (pod is { } p) m.Box(new Vector3(x + 0.04f, 0.22f, z), new Vector3(0.05f, 0.05f, 0.05f), p);
        }
    }

    private static void NativeGround(MeshKit m, int w, int h) =>
        m.Box(new Vector3(0, -0.45f, 0), new Vector3(w - 0.06f, 0.49f, h - 0.06f), P.BrownSoil.Darkened(0.15f), P.BrownSoil);

    /// <summary>True if <paramref name="id"/> is a native model; builds it in footprint space.</summary>
    private static bool BuildNative(string id, int w, int h, MeshKit m, MeshKit a)
    {
        switch (id)
        {
            case "native:native_chief_hut":
                // 3x3: big round chief house, a smaller store hut, totem pole, fire place and the tribe banner.
                RoundHut(m, new Vector3(-0.35f, 0, -0.35f), 0.8f, 0.55f, 0.85f);
                RoundHut(m, new Vector3(0.85f, 0, -0.75f), 0.4f, 0.35f, 0.45f);
                Totem(m, new Vector3(0.95f, 0, 0.9f), 1.4f);
                FirePit(m, new Vector3(0.2f, 0, 0.85f));
                foreach (var (x, z) in new[] { (-1.1f, 0.95f), (-0.75f, 1.1f) }) m.Box(new Vector3(x, 0, z), new Vector3(0.22f, 0.2f, 0.22f), Hide);
                NativeBanner(m, a, new Vector3(-1.2f, 0, -1.2f), 1.5f, 1.3f);
                break;
            case "native:native_hut":
                RoundHut(m, new Vector3(-0.15f, 0, -0.15f), 0.55f, 0.4f, 0.6f);
                FirePit(m, new Vector3(0.55f, 0, 0.55f));
                NativeBanner(m, a, new Vector3(0.7f, 0, -0.7f), 0.8f, 0.6f);
                break;
            case "native:native_fisher":
                RoundHut(m, new Vector3(-0.12f, 0, -0.12f), 0.22f, 0.22f, 0.28f);
                m.Box(new Vector3(0.25f, 0, 0.15f), new Vector3(0.03f, 0.32f, 0.3f), P.TimberDark);
                m.Box(new Vector3(0.25f, 0.18f, 0.15f), new Vector3(0.02f, 0.12f, 0.26f), Bast.Darkened(0.2f));
                m.Box(new Vector3(-0.12f, 0, 0.3f), new Vector3(0.5f, 0.07f, 0.12f), P.Timber);
                break;
            case "native:native_hunting_hut":
                m.Cylinder(new Vector3(-0.1f, 0, -0.1f), 0.28f, 0.7f, Hide, 8, 0.02f);
                m.Box(new Vector3(0.25f, 0, 0.25f), new Vector3(0.03f, 0.35f, 0.3f), P.TimberDark);
                m.Box(new Vector3(0.25f, 0.12f, 0.25f), new Vector3(0.02f, 0.18f, 0.22f), Hide.Darkened(0.2f));
                break;
            case "native:native_wood_gatherer":
                m.Box(new Vector3(-0.15f, 0, -0.2f), new Vector3(0.5f, 0.32f, 0.35f), P.Timber);
                m.Box(new Vector3(-0.15f, 0.32f, -0.2f), new Vector3(0.56f, 0.05f, 0.42f), Reed);
                for (var i = 0; i < 2; i++) m.LogX(new Vector3(0, 0.06f + i * 0.11f, 0.25f), 0.055f, 0.6f, P.Timber.Lightened(0.15f));
                m.Cylinder(new Vector3(0.32f, 0, -0.3f), 0.07f, 0.08f, P.TimberDark, 6);
                break;
            case "native:native_tobacco_field":
            case "native:native_spice_field":
            {
                var tobacco = id.EndsWith("tobacco_field");
                RoundHut(m, new Vector3(-0.55f, 0, -0.55f), 0.32f, 0.28f, 0.35f);
                CropRows(m, tobacco ? TobaccoLeaf : SpiceShrub, tobacco ? null : SpicePod, -0.1f, 0.75f, -0.75f, 0.75f);
                CropRows(m, tobacco ? TobaccoLeaf : SpiceShrub, tobacco ? null : SpicePod, -0.75f, -0.4f, 0.05f, 0.75f);
                break;
            }
            case "native:native_tobacco_roller":
                foreach (var (x, z) in new[] { (-0.7f, -0.6f), (0.7f, -0.6f), (-0.7f, 0.4f), (0.7f, 0.4f) })
                    m.Box(new Vector3(x, 0, z), new Vector3(0.07f, 0.55f, 0.07f), P.TimberDark);
                m.Pyramid(new Vector3(0, 0.55f, -0.1f), 1.65f, 1.25f, 0.35f, Reed);
                for (var i = 0; i < 5; i++)
                    m.Box(new Vector3(-0.5f + i * 0.25f, 0.3f, -0.1f), new Vector3(0.08f, 0.2f, 0.9f), TobaccoDry);
                m.Box(new Vector3(0.2f, 0, 0.7f), new Vector3(0.5f, 0.2f, 0.2f), P.Timber);
                break;
            case "native:native_bast_field":
                RoundHut(m, new Vector3(-0.55f, 0, -0.55f), 0.3f, 0.26f, 0.32f);
                foreach (var (x, z) in new[] { (0.2f, -0.6f), (0.6f, -0.3f), (0.3f, 0.2f), (-0.4f, 0.4f), (0.65f, 0.6f), (-0.05f, 0.7f) })
                    m.Cylinder(new Vector3(x, 0, z), 0.12f, 0.3f, Bast, 6, 0.05f);
                break;
            case "native:native_weaving_hut":
                RoundHut(m, new Vector3(-0.3f, 0, -0.3f), 0.55f, 0.4f, 0.55f);
                foreach (var x in new[] { 0.3f, 0.8f }) m.Box(new Vector3(x, 0, 0.6f), new Vector3(0.05f, 0.5f, 0.05f), P.TimberDark);
                m.Box(new Vector3(0.55f, 0.45f, 0.6f), new Vector3(0.55f, 0.04f, 0.04f), P.TimberDark);
                m.Box(new Vector3(0.55f, 0.12f, 0.6f), new Vector3(0.45f, 0.3f, 0.02f), Ochre.Darkened(0.1f));
                break;
            case "native:native_brew_hut":
                RoundHut(m, new Vector3(-0.3f, 0, -0.3f), 0.55f, 0.4f, 0.55f);
                foreach (var (x, z) in new[] { (0.45f, 0.45f), (0.7f, 0.2f), (0.2f, 0.7f) })
                    m.Cylinder(new Vector3(x, 0, z), 0.1f, 0.22f, Mud.Lightened(0.1f), 7, 0.06f);
                FirePit(m, new Vector3(0.65f, 0, 0.7f));
                break;
            default:
                return false;
        }
        NativeGround(m, w, h);
        return true;
    }

    private static void Build(string id, int w, int h, MeshKit m, MeshKit a)
    {
        if (BuildNative(id, w, h, m, a)) return;
        // Original model dimensions, independent of the foundation and building rotation.
        var scale = id switch
        {
            "building_marketplace" => new Vector3(w / 3f, 1, h / 3f),
            "building_sugarcane_plantation" or "building_tobacco_plantation" or "building_spice_plantation" or "building_vineyard" or "building_cotton_plantation" or "building_cocoa_plantation" or "building_grain_farm" or "building_sheep_farm" or "building_cattle_farm" => new Vector3(w / 3f, .85f, h / 3f),
            "building_fishermans_hut" => new Vector3(w / 2f, .7f, h / 2f),
            "building_large_shipyard" => new Vector3(w / 3f, 1.15f, h / 3f),
            _ => Vector3.One,
        };
        switch (id)
        {
            case "building_trading_post": TradingPost(m, a, w, h); return;
            // DD-069 pirate nest (client visual ids "pirate:<building id>", see PirateVisualId).
            case "pirate:pirate_trading_post": PirateKontor(m, a, w, h, 0); return;
            case "pirate:pirate_hideout": PirateKontor(m, a, w, h, 1); return;
            case "pirate:pirate_fortress": PirateKontor(m, a, w, h, 2); return;
            case "pirate:pirate_hut": PirateHut(m, a); break;
            case "pirate:pirate_fisher": PirateFisher(m, a); break;
            case "pirate:pirate_woodcutter": PirateWoodcutter(m, a); break;
            case "pirate:pirate_distillery": PirateStill(m, a); break;
            case "pirate:pirate_forge": PirateForge(m, a); break;
            case "pirate:pirate_tower": PirateTower(m, a, false); break;
            case "pirate:pirate_tower_fortified": PirateTower(m, a, true); break;
            case "building_marketplace": Marketplace(m, a); break;
            case "building_pioneer_residence": PioneerHouse(m, a); break;
            case "building_settler_residence": SettlerHouse(m, a); break;
            case "building_forester": Forester(m, a); break;
            case "building_fishermans_hut": FishermansHut(m, a); break;
            case "building_sheep_farm": Pasture(m, false); break;
            case "building_cattle_farm": Pasture(m, true); break;
            case "building_butcher": Workshop(m, P.Plaster, P.RoofTile, false); break;
            case "building_weaver": Weaver(m, a); break;
            case "building_sugarcane_plantation": Plantation(m, P.Cane); break;
            case "building_tobacco_plantation": Plantation(m, TobaccoLeaf); break;
            case "building_spice_plantation": SpicePlantation(m); break;
            case "building_distillery": Distillery(m, a); break;
            case "building_tobacco_workshop": TobaccoWorkshop(m, a); break;
            case "building_tavern": Tavern(m, a); break;
            case "building_school": School(m, a); break;
            case "building_citizen_residence": CitizenHouse(m, a); break;
            case "building_merchant_residence": MerchantHouse(m, a); break;
            case "building_aristocrat_residence": AristocratHouse(m, a); break;
            case "building_church": Church(m, a); break;
            case "building_public_bath": PublicBath(m, a); break;
            case "building_college": College(m, a); break;
            case "building_theatre": Theatre(m, a); break;
            case "building_chapel": Chapel(m, a); break;
            case "building_storage_extension": StorageExtension(m, a); break;
            case "building_small_shipyard" or "building_large_shipyard": Shipyard(m, a); break;
            case "building_harbour_office": Workshop(m, P.Stone, P.RoofTile, false); break;
            case "building_quarry": Quarry(m); return;
            case "building_iron_mine": Portal(m, Colors.Orange); return;
            case "building_gold_mine": Portal(m, Gold); GoldOre(m); return;
            case "building_hunting_lodge": HuntingLodge(m, a); break;
            case "building_vineyard": Vineyard(m); break;
            case "building_cotton_plantation": CottonPlantation(m); break;
            case "building_cocoa_plantation": CocoaPlantation(m); break;
            case "building_tailor": Tailor(m, a); break;
            case "building_swordsmith": Smithy(m, a, false); break;
            case "building_gunsmith": Smithy(m, a, true); break;
            case "building_cannon_foundry": CannonFoundry(m, a); break;
            case "building_goldsmith": Goldsmith(m, a); break;
            case "building_stonemason": Workshop(m, P.Stone, P.RoofTile, false); break;
            case "building_tool_smith": Workshop(m, P.Timber, P.StoneDark, true); break;
            case "building_iron_smelter": Workshop(m, P.StoneDark, P.Copper, true); break;
            case "building_bakery": Workshop(m, P.Plaster, P.Thatch, false); break;
            case "building_grain_farm": Plantation(m, P.Thatch); break;
            case "building_windmill": Windmill(m, a); break;
            case "building_water_mill": WaterMill(m); break;
            case "building_fire_station": FireStation(m, a); break;
            case "building_watchtower": Watchtower(m, a); break;
            case "building_doctor": Doctor(m, a); break;
            case "building_ornamental_tree": OrnamentalTree(m); return;
            case "building_monument": Monument(m); break;
            case "building_palace": Palace(m, a); break;
            case "building_cathedral": Cathedral(m, a); break;
            case "building_triumphal_arch": TriumphalArch(m); break;
            case RuinVisualId: Ruin(m, w, h); break;
            default:
                m.Box(Vector3.Zero, new Vector3(w * 0.7f, 0.6f, h * 0.7f), P.Plaster);
                m.Pyramid(new Vector3(0, 0.6f, 0), w * 0.8f, h * 0.8f, 0.4f, P.RoofTile);
                break;
        }
        if (scale != Vector3.One)
        {
            m.Scale(scale);
            a.Scale(scale);
        }
        Plinth(m, w, h, id == "building_marketplace" ? P.Stone : P.StoneDark);
    }

    // DD-058 decorative tree: stone planter, slim trunk and a trimmed round crown.
    private static void OrnamentalTree(MeshKit m)
    {
        m.Box(Vector3.Zero, new Vector3(.5f, .12f, .5f), P.StoneDark, P.Stone);
        m.Box(new Vector3(0, .12f, 0), new Vector3(.4f, .02f, .4f), P.TimberDark);
        m.Cylinder(new Vector3(0, .12f, 0), .045f, .32f, P.TimberDark, 6);
        m.Cylinder(new Vector3(0, .36f, 0), .14f, .1f, P.Leaf, 8, .26f);
        m.Cylinder(new Vector3(0, .46f, 0), .26f, .14f, P.Leaf.Lightened(.06f), 8, .24f);
        m.Cylinder(new Vector3(0, .6f, 0), .24f, .12f, P.Leaf.Lightened(.1f), 8, .1f);
    }

    // 2x2 (DD-063): stepped stone pedestal with a bronze figure raising a golden torch.
    private static void Monument(MeshKit m)
    {
        m.Box(Vector3.Zero, new Vector3(1.7f, .14f, 1.7f), P.Stone, P.Stone.Lightened(.1f));
        m.Box(new Vector3(0, .14f, 0), new Vector3(1.2f, .14f, 1.2f), P.Stone.Lightened(.05f));
        m.Box(new Vector3(0, .28f, 0), new Vector3(.62f, .72f, .62f), P.Stone.Lightened(.12f), P.Stone.Lightened(.2f));
        m.Box(new Vector3(0, .5f, .315f), new Vector3(.36f, .2f, .02f), Gold.Darkened(.2f)); // plaque
        m.Box(new Vector3(0, 1f, 0), new Vector3(.7f, .06f, .7f), P.StoneDark.Lightened(.1f));
        m.Cylinder(new Vector3(0, 1.06f, 0), .12f, .55f, Bronze, 8, .1f);           // body
        m.Cylinder(new Vector3(0, 1.61f, 0), .09f, .16f, Bronze.Lightened(.08f), 8);  // head
        m.Box(new Vector3(.17f, 1.38f, 0), new Vector3(.06f, .42f, .06f), Bronze);    // raised arm
        m.Cylinder(new Vector3(.17f, 1.8f, 0), .05f, .1f, Gold, 6, .02f);             // torch
        foreach (var (x, z) in new[] { (-.7f, -.7f), (.7f, -.7f), (-.7f, .7f), (.7f, .7f) })
            m.Cylinder(new Vector3(x, .14f, z), .1f, .2f, P.Leaf, 6, .05f);
    }

    // 1x3 (DD-077): two stone pillars spanning the long side, an attic beam with a golden band on top.
    private static void TriumphalArch(MeshKit m)
    {
        var stone = P.Stone.Lightened(.12f);
        foreach (var z in new[] { -.95f, .95f })
        {
            m.Box(new Vector3(0, 0, z), new Vector3(.8f, .16f, .8f), P.Stone);
            m.Box(new Vector3(0, .16f, z), new Vector3(.62f, 1.3f, .62f), stone, stone.Lightened(.08f));
        }
        m.Box(new Vector3(0, 1.46f, 0), new Vector3(.74f, .42f, 2.6f), stone, stone.Lightened(.1f));
        m.Box(new Vector3(0, 1.6f, 0), new Vector3(.76f, .1f, 1.2f), Gold.Darkened(.2f));
        m.Box(new Vector3(0, 1.88f, 0), new Vector3(.6f, .12f, 2.3f), P.StoneDark.Lightened(.1f));
    }

    // 5x7 (DD-063): three-storey main block with a central dome, two wings and corner towers, a front court
    // with a fountain and hedges (+Z = front before placement rotation).
    private static void Palace(MeshKit m, MeshKit a)
    {
        var wall = P.Plaster.Lightened(.08f);
        var trim = P.Stone.Lightened(.18f);
        m.Box(new Vector3(0, 0, -1.2f), new Vector3(4.6f, .1f, 4.2f), P.Stone);
        // Main block along X at the back.
        m.Box(new Vector3(0, .1f, -1.9f), new Vector3(3.2f, 1.7f, 1.8f), wall);
        m.Box(new Vector3(0, 1.8f, -1.9f), new Vector3(3.3f, .08f, 1.9f), trim);
        m.Pyramid(new Vector3(0, 1.88f, -1.9f), 3.3f, 1.9f, .55f, P.RoofSlate);
        m.Cylinder(new Vector3(0, 1.88f, -1.9f), .62f, .55f, wall, 12);
        m.Cylinder(new Vector3(0, 2.43f, -1.9f), .68f, .7f, P.Copper, 12, .08f);  // dome
        m.Box(new Vector3(0, 3.13f, -1.9f), new Vector3(.05f, .3f, .05f), Gold);
        // Wings reaching forward on both sides.
        foreach (var x in new[] { -1.75f, 1.75f })
        {
            m.Box(new Vector3(x, .1f, -.2f), new Vector3(1.0f, 1.3f, 2.0f), wall);
            m.GableRoof(new Vector3(x, 1.4f, -.2f), 1.0f, 2.0f, .45f, P.RoofSlate, false);
            for (var i = 0; i < 3; i++)
                m.Box(new Vector3(x + (x < 0 ? .51f : -.51f), .55f, -.85f + i * .6f), new Vector3(.02f, .4f, .18f), P.RoofBlue);
        }
        // Corner towers at the back with slate spires and player flags.
        foreach (var x in new[] { -1.9f, 1.9f })
        {
            m.Box(new Vector3(x, .1f, -2.9f), new Vector3(.7f, 2.3f, .7f), wall.Darkened(.03f));
            m.Box(new Vector3(x, 2.4f, -2.9f), new Vector3(.78f, .08f, .78f), trim);
            m.Pyramid(new Vector3(x, 2.48f, -2.9f), .78f, .78f, .9f, P.RoofSlate);
            Flag(m, a, new Vector3(x, 3.38f, -2.9f), .5f);
        }
        // Front of the main block: windows in two rows, portico with six columns and a pediment.
        for (var row = 0; row < 2; row++)
        for (var i = 0; i < 6; i++)
            m.Box(new Vector3(-1.25f + i * .5f, .45f + row * .75f, -.99f), new Vector3(.18f, .32f, .02f), P.RoofBlue);
        for (var i = 0; i < 6; i++) m.Cylinder(new Vector3(-.75f + i * .3f, .1f, -.7f), .07f, 1.15f, P.Wool, 8);
        m.Box(new Vector3(0, 1.25f, -.8f), new Vector3(1.9f, .12f, .4f), trim);
        m.GableRoof(new Vector3(0, 1.37f, -.8f), 1.9f, .4f, .35f, trim, true, .02f);
        m.Box(new Vector3(0, .1f, -.99f), new Vector3(.4f, .7f, .02f), P.TimberDark);
        // Front court: gravel path, round fountain, hedges and a low wall with a gate.
        m.Box(new Vector3(0, 0, 1.9f), new Vector3(4.6f, .03f, 3.1f), P.Beach);
        m.Box(new Vector3(0, .03f, 1.9f), new Vector3(.7f, .02f, 3.1f), P.Stone.Lightened(.2f));
        m.Cylinder(new Vector3(0, .03f, 1.6f), .6f, .18f, P.Stone.Lightened(.1f), 12);
        m.Cylinder(new Vector3(0, .21f, 1.6f), .5f, .01f, P.RoofBlue.Lightened(.25f), 12);
        m.Cylinder(new Vector3(0, .21f, 1.6f), .08f, .45f, trim, 6);
        foreach (var x in new[] { -1.4f, 1.4f })
        {
            m.Box(new Vector3(x, .03f, 2.0f), new Vector3(1.2f, .22f, 2.4f), P.Leaf.Darkened(.05f));
            m.Box(new Vector3(x, .25f, 2.0f), new Vector3(.9f, .02f, 2.1f), P.Leaf.Lightened(.08f));
            m.Cylinder(new Vector3(x, .03f, 3.2f), .14f, .55f, P.Leaf, 6, .02f);
        }
        foreach (var x in new[] { -1.4f, 1.4f })
            m.Box(new Vector3(x, 0, 3.42f), new Vector3(1.8f, .3f, .1f), P.Stone);
        foreach (var x in new[] { -.45f, .45f })
            m.Box(new Vector3(x, 0, 3.42f), new Vector3(.14f, .5f, .14f), trim);
    }

    // 4x6 (DD-063): long nave along Z with two west towers at the front (+Z), a crossing tower, transept and apse.
    private static void Cathedral(MeshKit m, MeshKit a)
    {
        var stone = P.Stone.Lightened(.1f);
        m.Box(Vector3.Zero, new Vector3(3.8f, .08f, 5.8f), P.StoneDark);
        // Nave and aisles.
        m.Box(new Vector3(0, .08f, -.1f), new Vector3(1.6f, 1.9f, 3.6f), stone);
        m.GableRoof(new Vector3(0, 1.98f, -.1f), 1.6f, 3.6f, .9f, P.RoofSlate, false);
        foreach (var x in new[] { -1.15f, 1.15f })
        {
            m.Box(new Vector3(x, .08f, -.1f), new Vector3(.7f, 1.0f, 3.4f), stone.Darkened(.04f));
            m.Box(new Vector3(x, 1.08f, -.1f), new Vector3(.74f, .06f, 3.44f), P.RoofSlate);
            for (var i = 0; i < 5; i++)
                m.Box(new Vector3(x * 1.3f, .08f, -1.5f + i * .7f), new Vector3(.12f, .9f, .16f), P.StoneDark); // buttresses
            for (var i = 0; i < 5; i++)
                m.Box(new Vector3(x * .7f + (x < 0 ? -.01f : .01f), 1.25f, -1.5f + i * .7f), new Vector3(.02f, .5f, .16f), P.RoofBlue);
        }
        // Transept and crossing tower.
        m.Box(new Vector3(0, .08f, -1.0f), new Vector3(3.4f, 1.6f, .9f), stone);
        m.GableRoof(new Vector3(0, 1.68f, -1.0f), 3.4f, .9f, .7f, P.RoofSlate, true);
        m.Box(new Vector3(0, 1.98f, -1.0f), new Vector3(.8f, .9f, .8f), stone.Lightened(.04f));
        m.Pyramid(new Vector3(0, 2.88f, -1.0f), .86f, .86f, 1.1f, P.Copper);
        // Apse at the back.
        m.Cylinder(new Vector3(0, .08f, -2.1f), .78f, 1.5f, stone, 12);
        m.Cylinder(new Vector3(0, 1.58f, -2.1f), .84f, .6f, P.RoofSlate, 12, .05f);
        // Two west towers with tall spires flanking the portal.
        foreach (var x in new[] { -.95f, .95f })
        {
            m.Box(new Vector3(x, .08f, 2.2f), new Vector3(.9f, 3.0f, .9f), stone);
            m.Box(new Vector3(x, 3.08f, 2.2f), new Vector3(.98f, .1f, .98f), P.StoneDark);
            m.Pyramid(new Vector3(x, 3.18f, 2.2f), .8f, .8f, 1.6f, P.RoofSlate);
            m.Box(new Vector3(x, 4.78f, 2.2f), new Vector3(.04f, .25f, .04f), Gold);
            m.Box(new Vector3(x, 2.2f, 2.66f), new Vector3(.26f, .5f, .02f), P.StoneDark.Darkened(.3f)); // belfry
        }
        m.Box(new Vector3(0, .08f, 2.2f), new Vector3(1.0f, 2.3f, .7f), stone.Lightened(.03f));
        m.GableRoof(new Vector3(0, 2.38f, 2.2f), 1.0f, .7f, .5f, P.RoofSlate, true);
        m.Cylinder(new Vector3(0, 1.55f, 2.56f), .28f, .02f, P.RoofBlue, 12);                 // rose window
        m.Box(new Vector3(0, .08f, 2.56f), new Vector3(.46f, .95f, .02f), P.TimberDark);      // portal
        m.Box(new Vector3(0, 0, 2.8f), new Vector3(1.4f, .08f, .3f), P.Stone.Lightened(.2f)); // steps
        Flag(m, a, new Vector3(1.6f, .08f, 2.85f), 1.2f);
    }

    // Two tiles along the mountain face (width 2, depth 1). The open side faces +Z before placement rotation.
    private static void Portal(MeshKit m, Color lamp)
    {
        m.Box(new Vector3(0, -.15f, -.22f), new Vector3(1.94f, 1.15f, .51f), P.StoneDark);
        m.Box(new Vector3(0, 0, .044f), new Vector3(1.1f, .84f, .04f), new Color(.035f, .027f, .022f));
        foreach (var side in new[] { -.6f, .6f })
            m.Box(new Vector3(side, -.07f, .09f), new Vector3(.14f, .95f, .2f), P.Timber);
        m.Box(new Vector3(0, .83f, .09f), new Vector3(1.38f, .13f, .24f), P.Timber);
        m.Box(new Vector3(0, .91f, .23f), new Vector3(.22f, .13f, .08f), lamp);
    }

    // Gold mine extras: glinting gold veins on the rock face and a small ore cart at the mouth.
    private static void GoldOre(MeshKit m)
    {
        m.Box(new Vector3(-.45f, .55f, .03f), new Vector3(.18f, .07f, .05f), Gold);
        m.Box(new Vector3(.48f, .3f, .03f), new Vector3(.08f, .12f, .05f), Gold);
        m.Box(new Vector3(.32f, .68f, .03f), new Vector3(.12f, .05f, .05f), Gold.Lightened(.2f));
        m.Box(new Vector3(.52f, -.05f, .34f), new Vector3(.22f, .12f, .16f), P.TimberDark);
        m.Box(new Vector3(.52f, .07f, .34f), new Vector3(.18f, .05f, .12f), Gold);
    }

    private static void Quarry(MeshKit m)
    {
        // Two-tile stepped rock face along the mountain, with a timber hoist on the open work face (+Z).
        for (var i = 0; i < 3; i++)
        {
            var depth = .94f - i * .25f;
            m.Box(new Vector3(0, -.36f + i * .3f, -.47f + depth / 2),
                new Vector3(1.9f, .34f, depth), P.StoneDark, P.Stone.Lightened(i * .07f));
        }
        m.Box(new Vector3(-.55f, -.05f, .15f), new Vector3(.1f, .96f, .1f), P.TimberDark);
        m.Box(new Vector3(-.15f, .84f, .15f), new Vector3(.95f, .08f, .1f), P.Timber);
        m.Box(new Vector3(.22f, .46f, .15f), new Vector3(.025f, .38f, .025f), P.TimberDark);
        m.Box(new Vector3(.22f, .38f, .15f), new Vector3(.26f, .14f, .24f), P.Stone);
    }

    private static void Workshop(MeshKit m, Color wall, Color stock, bool forge)
    {
        House(m, new Vector3(-.18f, 0, -.27f), 1.25f, .93f, .55f, wall, .46f, forge ? P.RoofSlate : P.RoofTile);
        m.Box(new Vector3(-.35f, 0, .21f), new Vector3(.26f, .43f, .05f), P.TimberDark);
        m.Cylinder(new Vector3(.57f, 0, -.27f), .3f, .67f, P.StoneDark, 8, .21f);
        m.Cylinder(new Vector3(.57f, .67f, -.27f), .17f, forge ? .88f : .4f, wall, 8, .12f);
        if (forge) m.Box(new Vector3(.57f, .14f, .02f), new Vector3(.22f, .2f, .04f), Colors.Orange);
        for (var i = 0; i < 5; i++)
            m.Box(new Vector3(.16f + .21f * (i % 3), i / 3 * .13f, .6f), new Vector3(.19f, .12f, .34f), stock);
        Barrel(m, new Vector3(-.67f, 0, .56f));
    }

    private static void Windmill(MeshKit m, MeshKit a)
    {
        m.Cylinder(new Vector3(0, 0, -.15f), .56f, 1.3f, P.Plaster, 8, .34f);
        m.Cylinder(new Vector3(0, 1.3f, -.15f), .5f, .58f, P.RoofTile, 8, 0);
        for (var i = 0; i < 4; i++)
        {
            var angle = Mathf.Pi * (.25f + .5f * i);
            var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            var edge = new Vector3(-radial.Y, radial.X, 0) * .2f;
            var hub = new Vector3(0, 1.1f, .54f);
            var root = hub + radial * .12f;
            var tip = hub + radial * .97f;
            m.QuadFacing(root, tip, tip + edge, root + edge, P.Canvas, Vector3.Back);
            m.QuadFacing(root, tip, tip + edge, root + edge, P.Canvas, Vector3.Forward);
            a.QuadFacing(tip, tip + radial * .1f, tip + radial * .1f + edge, tip + edge, Colors.White, Vector3.Back);
        }
        m.Box(new Vector3(0, 1.02f, .4f), new Vector3(.15f, .16f, .42f), P.TimberDark);
    }

    // Mill house on the -Z (land) half with a paddle wheel over the +Z (river / front) half.
    private static void WaterMill(MeshKit m)
    {
        House(m, new Vector3(0, 0, -.35f), 1.4f, 1.0f, .7f, P.Plaster, .5f, P.RoofTile);
        var hub = new Vector3(0, .42f, .48f);
        m.Box(new Vector3(0, .42f, .32f), new Vector3(.08f, .08f, .32f), P.TimberDark);
        m.Box(hub, new Vector3(.06f, .94f, .08f), P.Timber);
        m.Box(hub, new Vector3(.94f, .06f, .08f), P.Timber);
        for (var i = 0; i < 8; i++)
        {
            var angle = Mathf.Pi * i / 4f;
            var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            m.Box(hub + radial * .45f, new Vector3(.1f, .1f, .3f), P.TimberDark);
        }
    }

    private static void Plinth(MeshKit m, int w, int h, Color c)
    {
        // Foundation slab reaching below ground hides gaps on sloped coast tiles.
        m.Box(new Vector3(0, -0.45f, 0), new Vector3(w - 0.06f, 0.49f, h - 0.06f), c.Darkened(0.1f), c);
    }

    private static void Flag(MeshKit m, MeshKit a, Vector3 at, float pole)
    {
        m.Cylinder(at, 0.035f, pole, P.TimberDark, 5);
        a.Box(at + new Vector3(0.2f, pole - 0.28f, 0), new Vector3(0.38f, 0.24f, 0.03f), Colors.White);
    }

    private static void House(MeshKit m, Vector3 c, float sx, float sz, float wall, Color wallColor, float roofH, Color roof, bool ridgeX = true)
    {
        m.Box(c, new Vector3(sx, wall, sz), wallColor);
        m.GableRoof(c + new Vector3(0, wall, 0), sx, sz, roofH, roof, ridgeX);
    }

    private static void Crate(MeshKit m, Vector3 at, float s = 0.22f) => m.Box(at, new Vector3(s, s, s), P.Timber, P.Timber.Lightened(0.15f));

    private static void Barrel(MeshKit m, Vector3 at) => m.Cylinder(at, 0.1f, 0.24f, P.TimberDark.Lightened(0.15f), 6);

    // 3x3 (DD-037): back two rows (-Z) = warehouse and office on a stone plinth, front row (+Z) = pier deck on
    // piles, so the pier reads as a jetty over water and as a wharf on the beach. Built directly in footprint space.
    private static void TradingPost(MeshKit m, MeshKit a, int w, int h)
    {
        var half = h / 2f;
        var pier = half - 1f;                // the front row (pier) spans Z in [pier, half]
        var backDepth = pier + half;         // depth of the building rows
        var back = (-half + pier) / 2f;      // centre of the building rows
        // Stone plinth under the building rows only.
        m.Box(new Vector3(0, -0.45f, (-half + 0.03f + pier) / 2f), new Vector3(w - 0.06f, 0.49f, backDepth - 0.03f),
            P.StoneDark.Darkened(0.1f), P.StoneDark);
        // Warehouse (left) with a wide loading door facing the pier, office (right), flag between them.
        const float storeDepth = 1.3f;
        House(m, new Vector3(-0.4f, 0.04f, back), 1.8f, storeDepth, 0.85f, P.Timber, 0.65f, P.RoofTile);
        m.Box(new Vector3(-0.4f, 0.04f, back + storeDepth / 2f + 0.01f), new Vector3(0.5f, 0.55f, 0.03f), P.TimberDark);
        House(m, new Vector3(1.0f, 0.04f, back + 0.15f), 0.7f, 0.9f, 0.55f, P.Plaster, 0.4f, P.RoofTile, false);
        Crate(m, new Vector3(1.0f, 0.04f, back - 0.5f), 0.2f);
        Flag(m, a, new Vector3(0.58f, 0.04f, -half + 0.2f), 1.7f);
        Pier(m, w, h, true);
    }

    /// <summary>Front-row pier of a 3x3 Kontor (planks, stringers, piles, bollards; optionally a loading crane).</summary>
    private static void Pier(MeshKit m, int w, int h, bool crane)
    {
        var half = h / 2f;
        var pier = half - 1f;
        // Pier deck: planks across the front row, top flush with the plinth (y = 0.04).
        var deckDepth = 1f - 0.03f;
        const int planks = 5;
        var pitch = deckDepth / planks;
        for (var i = 0; i < planks; i++)
        {
            var c = i % 2 == 0 ? P.Timber : P.Timber.Lightened(0.1f);
            m.Box(new Vector3(0, -0.04f, pier + pitch * (i + 0.5f)), new Vector3(w - 0.06f, 0.08f, pitch - 0.015f), c.Darkened(0.2f), c);
        }
        // Stringers and piles reaching ~0.6 below the deck.
        foreach (var x in new[] { -1.25f, 0f, 1.25f })
            m.Box(new Vector3(x * (w / 3f), -0.14f, pier + deckDepth / 2f), new Vector3(0.08f, 0.1f, deckDepth), P.TimberDark);
        foreach (var x in new[] { -1.3f, -0.65f, 0f, 0.65f, 1.3f })
        foreach (var z in new[] { 0.18f, deckDepth - 0.1f })
            m.Cylinder(new Vector3(x * (w / 3f), -0.64f, pier + z), 0.055f, 0.6f, P.TimberDark, 6);
        // Bollards along the front edge.
        foreach (var x in new[] { -0.9f, 0.35f, 1.2f })
            m.Cylinder(new Vector3(x * (w / 3f), 0.04f, pier + deckDepth - 0.08f), 0.045f, 0.12f, P.TimberDark, 6);

        // Loading crane, crates and a barrel on the pier.
        var mid = pier + 0.5f;
        if (!crane)
        {
            Crate(m, new Vector3(0.15f, 0.04f, mid - 0.05f));
            Barrel(m, new Vector3(0.85f, 0.04f, mid - 0.1f));
            return;
        }
        m.Box(new Vector3(-1.2f, 0.04f, mid), new Vector3(0.12f, 1.35f, 0.12f), P.TimberDark);
        m.Box(new Vector3(-0.9f, 1.3f, mid), new Vector3(0.72f, 0.09f, 0.09f), P.TimberDark);
        m.Box(new Vector3(-0.6f, 0.75f, mid), new Vector3(0.02f, 0.56f, 0.02f), P.Canvas.Darkened(0.4f));
        Crate(m, new Vector3(-0.6f, 0.53f, mid), 0.2f);
        Crate(m, new Vector3(0.15f, 0.04f, mid - 0.05f));
        Crate(m, new Vector3(0.42f, 0.04f, mid + 0.1f));
        Crate(m, new Vector3(0.27f, 0.26f, mid + 0.02f), 0.18f);
        Barrel(m, new Vector3(0.85f, 0.04f, mid - 0.1f));
    }

    // 3x3: paved square with stalls (player-coloured awnings) and a well.
    private static void Marketplace(MeshKit m, MeshKit a)
    {
        m.Box(new Vector3(0, 0, 0), new Vector3(2.9f, 0.03f, 2.9f), P.Stone.Lightened(0.08f));
        Vector3[] stalls = [new(-0.85f, 0, -0.85f), new(0.85f, 0, -0.85f), new(-0.85f, 0, 0.85f), new(0.85f, 0, 0.85f)];
        foreach (var s in stalls)
        {
            m.Box(s, new Vector3(0.7f, 0.28f, 0.45f), P.Timber);
            for (var i = 0; i < 4; i++)
            {
                var ox = (i % 2 == 0 ? -0.32f : 0.32f);
                var oz = (i < 2 ? -0.2f : 0.2f);
                m.Box(s + new Vector3(ox, 0, oz), new Vector3(0.04f, 0.6f, 0.04f), P.TimberDark);
            }
            a.GableRoof(s + new Vector3(0, 0.6f, 0), 0.72f, 0.5f, 0.18f, Colors.White);
            m.Box(s + new Vector3(-0.15f, 0.28f, 0), new Vector3(0.14f, 0.1f, 0.14f), P.Cane);
            m.Box(s + new Vector3(0.15f, 0.28f, 0), new Vector3(0.14f, 0.1f, 0.14f), P.RoofTile);
        }
        m.Cylinder(Vector3.Zero, 0.28f, 0.3f, P.Stone, 8);
        m.Cylinder(new Vector3(0, 0.3f, 0), 0.2f, 0.02f, new Color(0.2f, 0.35f, 0.45f), 8);
        m.Box(new Vector3(-0.25f, 0, 0), new Vector3(0.05f, 0.65f, 0.05f), P.TimberDark);
        m.Box(new Vector3(0.25f, 0, 0), new Vector3(0.05f, 0.65f, 0.05f), P.TimberDark);
        m.GableRoof(new Vector3(0, 0.65f, 0), 0.55f, 0.35f, 0.18f, P.Thatch);
    }

    // 2x2: modest thatched cottage.
    private static void PioneerHouse(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.1f, 0, -0.05f), 1.05f, 0.85f, 0.42f, P.Timber.Lightened(0.15f), 0.48f, P.Thatch);
        m.Box(new Vector3(-0.1f, 0, 0.38f), new Vector3(0.18f, 0.28f, 0.02f), P.TimberDark);
        m.Box(new Vector3(0.6f, 0, 0.55f), new Vector3(0.5f, 0.14f, 0.04f), P.TimberDark); // fence
        m.Box(new Vector3(0.6f, 0.02f, 0.25f), new Vector3(0.35f, 0.03f, 0.4f), P.Cane.Darkened(0.2f)); // garden patch
        m.Box(new Vector3(-0.45f, 0.42f, -0.2f), new Vector3(0.1f, 0.35f, 0.1f), P.StoneDark); // chimney
    }

    // 2x2: two-storey half-timbered house with tile roof (bigger than the pioneer house).
    private static void SettlerHouse(MeshKit m, MeshKit a)
    {
        m.Box(new Vector3(0, 0, -0.05f), new Vector3(1.4f, 0.5f, 1.1f), P.Stone);
        m.Box(new Vector3(0, 0.5f, -0.05f), new Vector3(1.5f, 0.45f, 1.2f), P.Plaster);
        for (var i = -2; i <= 2; i++) m.Box(new Vector3(i * 0.36f, 0.5f, 0.56f), new Vector3(0.05f, 0.45f, 0.02f), P.TimberDark);
        m.Box(new Vector3(0, 0.72f, 0.56f), new Vector3(1.5f, 0.04f, 0.02f), P.TimberDark);
        m.GableRoof(new Vector3(0, 0.95f, -0.05f), 1.5f, 1.2f, 0.62f, P.RoofTile);
        m.Box(new Vector3(0.45f, 1.0f, -0.3f), new Vector3(0.14f, 0.55f, 0.14f), P.StoneDark);
        m.Box(new Vector3(0, 0, 0.53f), new Vector3(0.22f, 0.34f, 0.02f), P.TimberDark);
        m.Box(new Vector3(-0.5f, 0, 0.75f), new Vector3(0.12f, 0.2f, 0.12f), P.Leaf); // shrub
    }

    // 2x2: log cabin, log pile, saplings.
    private static void Forester(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.35f, 0, -0.35f), 0.85f, 0.75f, 0.42f, P.Timber.Darkened(0.1f), 0.38f, P.Thatch.Darkened(0.15f));
        for (var i = 0; i < 3; i++) m.LogX(new Vector3(0.35f, 0.08f + i * 0.13f, 0.45f - i * 0.02f), 0.07f, 0.7f, P.Timber.Lightened(0.1f));
        m.LogX(new Vector3(0.35f, 0.08f, 0.6f), 0.07f, 0.7f, P.Timber.Lightened(0.1f));
        Tree(m, new Vector3(0.55f, 0, -0.5f), 0.7f);
        Tree(m, new Vector3(-0.6f, 0, 0.55f), 0.55f);
        m.Box(new Vector3(0.0f, 0, 0.1f), new Vector3(0.12f, 0.12f, 0.12f), P.TimberDark); // chopping block
    }

    // 2x2: fisher hut, drying racks with nets, small boat.
    private static void FishermansHut(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.35f, 0, -0.3f), 0.8f, 0.75f, 0.4f, P.Timber.Lightened(0.05f), 0.4f, P.Thatch);
        for (var i = 0; i < 3; i++)
            m.Box(new Vector3(0.15f + i * 0.3f, 0, 0.45f), new Vector3(0.04f, 0.45f, 0.04f), P.TimberDark);
        m.Box(new Vector3(0.45f, 0.42f, 0.45f), new Vector3(0.7f, 0.03f, 0.03f), P.TimberDark);
        m.Box(new Vector3(0.45f, 0.15f, 0.46f), new Vector3(0.62f, 0.26f, 0.01f), P.Canvas.Darkened(0.35f));
        // Small rowing boat
        m.Box(new Vector3(0.5f, 0, -0.45f), new Vector3(0.6f, 0.12f, 0.24f), P.Timber);
        m.Box(new Vector3(0.5f, 0.06f, -0.45f), new Vector3(0.48f, 0.07f, 0.16f), P.TimberDark);
        Barrel(m, new Vector3(-0.7f, 0, 0.6f));
    }

    // Barn and livestock in a fenced pasture.
    private static void Pasture(MeshKit m, bool cattle)
    {
        m.Box(new Vector3(0, 0, 0), new Vector3(2.9f, 0.025f, 2.9f), P.Grass.Lightened(0.08f));
        House(m, new Vector3(-0.85f, 0, -0.85f), 1.0f, 0.9f, 0.5f, P.Timber, 0.5f, P.Thatch);
        // Fence around the pasture
        for (var i = 0; i <= 6; i++)
        {
            var t = -1.35f + i * 0.45f;
            m.Box(new Vector3(t, 0, 1.35f), new Vector3(0.05f, 0.24f, 0.05f), P.TimberDark);
            m.Box(new Vector3(1.35f, 0, t), new Vector3(0.05f, 0.24f, 0.05f), P.TimberDark);
        }
        m.Box(new Vector3(0, 0.16f, 1.35f), new Vector3(2.7f, 0.03f, 0.03f), P.Timber);
        m.Box(new Vector3(1.35f, 0.16f, 0), new Vector3(0.03f, 0.03f, 2.7f), P.Timber);
        m.Box(new Vector3(-0.1f, 0, -0.2f), new Vector3(0.4f, 0.1f, 0.2f), P.Timber);
        if (cattle)
        {
            foreach (var cow in new Vector3[] { new(0.5f, 0, -0.5f), new(-0.45f, 0, 0.7f), new(0.65f, 0, 0.65f) })
            {
                foreach (var x in new[] { -0.17f, 0.17f })
                foreach (var z in new[] { -0.09f, 0.09f })
                    m.Box(cow + new Vector3(x, 0, z), new Vector3(0.055f, 0.16f, 0.055f), P.TimberDark);
                m.Box(cow + Vector3.Up * 0.14f, new Vector3(0.5f, 0.26f, 0.26f), P.Timber);
                m.Box(cow + new Vector3(0.28f, 0.24f, 0), new Vector3(0.16f, 0.18f, 0.18f), P.Wool);
            }
            return;
        }
        Vector3[] sheep = [new(0.3f, 0, 0.4f), new(0.8f, 0, -0.2f), new(-0.2f, 0, 0.9f), new(0.9f, 0, 0.85f), new(0.2f, 0, -0.5f)];
        foreach (var s in sheep)
        {
            m.Box(s, new Vector3(0.26f, 0.16f, 0.16f), P.Wool);
            m.Box(s + new Vector3(0.16f, 0.06f, 0), new Vector3(0.08f, 0.09f, 0.08f), P.TimberDark);
        }
    }

    // 2x2: workshop with blue slate roof, wool bales, loom frame.
    private static void Weaver(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.15f, 0, -0.2f), 1.3f, 0.85f, 0.55f, P.Plaster, 0.5f, P.RoofBlue);
        m.Box(new Vector3(-0.15f, 0, 0.23f), new Vector3(0.2f, 0.32f, 0.02f), P.TimberDark);
        // Loom frame
        m.Box(new Vector3(0.45f, 0, 0.55f), new Vector3(0.04f, 0.38f, 0.04f), P.TimberDark);
        m.Box(new Vector3(0.05f, 0, 0.55f), new Vector3(0.04f, 0.38f, 0.04f), P.TimberDark);
        m.Box(new Vector3(0.25f, 0.34f, 0.55f), new Vector3(0.44f, 0.04f, 0.04f), P.TimberDark);
        a.Box(new Vector3(0.25f, 0.08f, 0.55f), new Vector3(0.34f, 0.24f, 0.015f), Colors.White);
        m.Box(new Vector3(-0.6f, 0, 0.6f), new Vector3(0.22f, 0.18f, 0.22f), P.Wool.Darkened(0.05f));
        m.Box(new Vector3(-0.35f, 0, 0.65f), new Vector3(0.2f, 0.16f, 0.2f), P.Wool);
    }

    // 3x3: cane field rows with a small shed.
    private static void Plantation(MeshKit m, Color crop)
    {
        m.Box(new Vector3(0, 0, 0), new Vector3(2.9f, 0.03f, 2.9f), new Color(0.45f, 0.35f, 0.22f));
        for (var row = 0; row < 5; row++)
        {
            var z = -1.15f + row * 0.48f;
            for (var col = 0; col < 6; col++)
            {
                var x = -0.35f + col * 0.3f;
                if (row < 2 && col < 1) continue;
                var hgt = 0.35f + 0.12f * ((row * 7 + col * 3) % 4) / 3f;
                m.Box(new Vector3(x, 0.03f, z), new Vector3(0.12f, hgt, 0.12f), crop.Darkened(((row + col) % 3) * 0.06f), crop.Lightened(0.15f));
            }
        }
        House(m, new Vector3(-1.0f, 0, -0.85f), 0.75f, 0.85f, 0.4f, P.Timber, 0.38f, P.Thatch, false);
        m.Box(new Vector3(-1.0f, 0, 0.6f), new Vector3(0.4f, 0.22f, 0.3f), crop.Darkened(0.3f)); // harvest
    }

    // 3x3 model: spice shrubs (round bushes with red pods) in rows and a drying shed.
    private static void SpicePlantation(MeshKit m)
    {
        m.Box(new Vector3(0, 0, 0), new Vector3(2.9f, 0.03f, 2.9f), new Color(0.42f, 0.32f, 0.20f));
        for (var row = 0; row < 4; row++)
        {
            var z = -1.1f + row * 0.62f;
            for (var col = 0; col < 4; col++)
            {
                if (row < 2 && col < 1) continue;
                var x = -0.35f + col * 0.45f;
                var s = 0.26f + 0.06f * ((row * 5 + col * 3) % 3) / 2f;
                m.Cylinder(new Vector3(x, 0.03f, z), s * 0.6f, s * 1.3f, SpiceShrub.Darkened(((row + col) % 3) * 0.06f), 6, s * 0.25f);
                m.Box(new Vector3(x + 0.08f, 0.03f + s * 0.9f, z + 0.08f), new Vector3(0.06f, 0.06f, 0.06f), SpicePod);
            }
        }
        House(m, new Vector3(-1.0f, 0, -0.85f), 0.75f, 0.85f, 0.4f, P.Timber, 0.38f, P.Thatch, false);
        // Drying racks with spread-out pods.
        m.Box(new Vector3(-1.0f, 0, 0.6f), new Vector3(0.6f, 0.18f, 0.35f), P.TimberDark);
        m.Box(new Vector3(-1.0f, 0.18f, 0.6f), new Vector3(0.56f, 0.03f, 0.31f), SpicePod.Darkened(0.2f));
    }

    // 2x2: workshop with drying tobacco leaves hanging under an open roof and stacked bales.
    private static void TobaccoWorkshop(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.2f, 0, -0.3f), 1.2f, 0.8f, 0.55f, P.Timber.Lightened(0.1f), 0.42f, P.RoofTile);
        m.Box(new Vector3(-0.2f, 0, 0.11f), new Vector3(0.22f, 0.34f, 0.02f), P.TimberDark);
        // Open drying shed in front.
        foreach (var x in new[] { 0.1f, 0.7f })
            m.Box(new Vector3(x, 0, 0.55f), new Vector3(0.05f, 0.5f, 0.05f), P.TimberDark);
        m.GableRoof(new Vector3(0.4f, 0.5f, 0.55f), 0.8f, 0.45f, 0.18f, P.Thatch.Darkened(0.1f));
        for (var i = 0; i < 4; i++)
            m.Box(new Vector3(0.18f + i * 0.15f, 0.26f, 0.55f), new Vector3(0.07f, 0.22f, 0.03f), TobaccoDry);
        m.Box(new Vector3(-0.65f, 0, 0.6f), new Vector3(0.24f, 0.16f, 0.22f), TobaccoDry.Darkened(0.15f));
        m.Box(new Vector3(-0.65f, 0.16f, 0.6f), new Vector3(0.2f, 0.12f, 0.18f), TobaccoDry);
        a.Box(new Vector3(0.45f, 0.42f, -0.71f), new Vector3(0.24f, 0.16f, 0.02f), Colors.White);
    }

    // 3x2: long two-storey inn with a sign, barrels and a bench out front.
    private static void Tavern(MeshKit m, MeshKit a)
    {
        m.Box(new Vector3(-0.2f, 0, -0.2f), new Vector3(2.1f, 0.5f, 1.1f), P.Stone);
        m.Box(new Vector3(-0.2f, 0.5f, -0.2f), new Vector3(2.2f, 0.42f, 1.2f), P.Plaster);
        for (var i = -3; i <= 3; i++) m.Box(new Vector3(-0.2f + i * 0.36f, 0.5f, 0.41f), new Vector3(0.05f, 0.42f, 0.02f), P.TimberDark);
        m.GableRoof(new Vector3(-0.2f, 0.92f, -0.2f), 2.2f, 1.2f, 0.55f, P.RoofTile);
        m.Box(new Vector3(-0.85f, 0.95f, -0.45f), new Vector3(0.16f, 0.6f, 0.16f), P.StoneDark);
        m.Box(new Vector3(-0.2f, 0, 0.36f), new Vector3(0.26f, 0.38f, 0.02f), P.TimberDark);
        // Hanging sign on a bracket (player accent).
        m.Box(new Vector3(0.35f, 0.7f, 0.55f), new Vector3(0.03f, 0.03f, 0.3f), P.TimberDark);
        a.Box(new Vector3(0.35f, 0.55f, 0.66f), new Vector3(0.03f, 0.2f, 0.22f), Colors.White);
        // Bench and table, barrels.
        m.Box(new Vector3(-0.8f, 0, 0.7f), new Vector3(0.55f, 0.22f, 0.22f), P.Timber);
        m.Box(new Vector3(-0.8f, 0, 0.92f), new Vector3(0.55f, 0.1f, 0.08f), P.TimberDark);
        Barrel(m, new Vector3(1.15f, 0, 0.3f));
        Barrel(m, new Vector3(1.15f, 0, 0.6f));
        Barrel(m, new Vector3(1.15f, 0.24f, 0.45f));
    }

    // 2x2: stone schoolhouse with a small bell turret and a fenced yard.
    private static void School(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(0, 0, -0.2f), 1.45f, 0.9f, 0.62f, P.Stone.Lightened(0.08f), 0.45f, P.RoofSlate);
        m.Box(new Vector3(0, 1.0f, -0.2f), new Vector3(0.22f, 0.25f, 0.22f), P.Timber);
        m.Pyramid(new Vector3(0, 1.25f, -0.2f), 0.3f, 0.3f, 0.3f, P.RoofSlate);
        m.Box(new Vector3(0, 0, 0.26f), new Vector3(0.22f, 0.38f, 0.02f), P.TimberDark);
        for (var i = 0; i < 2; i++) m.Box(new Vector3(-0.45f + i * 0.9f, 0.25f, 0.26f), new Vector3(0.2f, 0.2f, 0.02f), P.RoofBlue);
        for (var i = 0; i <= 5; i++) m.Box(new Vector3(-0.7f + i * 0.28f, 0, 0.7f), new Vector3(0.04f, 0.18f, 0.04f), P.TimberDark);
        m.Box(new Vector3(0, 0.12f, 0.7f), new Vector3(1.42f, 0.03f, 0.03f), P.Timber);
        Flag(m, a, new Vector3(0.6f, 0, 0.45f), 0.95f);
    }

    // 2x2: tall three-storey town house with a stone ground floor, timber framing and a dormer.
    private static void CitizenHouse(MeshKit m, MeshKit a)
    {
        m.Box(new Vector3(0, 0, -0.05f), new Vector3(1.5f, 0.5f, 1.2f), P.Stone.Lightened(0.05f));
        m.Box(new Vector3(0, 0.5f, -0.05f), new Vector3(1.58f, 0.42f, 1.28f), P.Plaster);
        m.Box(new Vector3(0, 0.92f, -0.05f), new Vector3(1.58f, 0.38f, 1.28f), P.Plaster.Darkened(0.04f));
        for (var i = -2; i <= 2; i++) m.Box(new Vector3(i * 0.38f, 0.5f, 0.6f), new Vector3(0.05f, 0.8f, 0.02f), P.TimberDark);
        m.Box(new Vector3(0, 0.92f, 0.6f), new Vector3(1.58f, 0.04f, 0.02f), P.TimberDark);
        for (var i = 0; i < 3; i++) m.Box(new Vector3(-0.5f + i * 0.5f, 1.05f, 0.6f), new Vector3(0.16f, 0.16f, 0.02f), P.RoofBlue);
        m.GableRoof(new Vector3(0, 1.3f, -0.05f), 1.58f, 1.28f, 0.66f, P.RoofSlate);
        House(m, new Vector3(0.3f, 1.35f, 0.4f), 0.3f, 0.3f, 0.2f, P.Plaster, 0.15f, P.RoofSlate, false); // dormer
        m.Box(new Vector3(-0.5f, 1.4f, -0.35f), new Vector3(0.15f, 0.6f, 0.15f), P.StoneDark);
        m.Box(new Vector3(0, 0, 0.56f), new Vector3(0.24f, 0.38f, 0.02f), P.TimberDark);
        a.Box(new Vector3(0.45f, 0.55f, 0.64f), new Vector3(0.3f, 0.05f, 0.1f), Colors.White); // window box awning
    }

    // 2x2 (DD-046): stone merchant house, three storeys, stepped gable front, shop awning on the ground floor.
    private static void MerchantHouse(MeshKit m, MeshKit a)
    {
        m.Box(new Vector3(0, 0, -0.05f), new Vector3(1.6f, 0.52f, 1.3f), P.Stone.Lightened(0.1f));
        m.Box(new Vector3(0, 0.52f, -0.05f), new Vector3(1.6f, 0.45f, 1.3f), P.Plaster.Lightened(0.03f));
        m.Box(new Vector3(0, 0.97f, -0.05f), new Vector3(1.6f, 0.4f, 1.3f), P.Plaster.Darkened(0.03f));
        m.Box(new Vector3(0, 0.97f, 0.61f), new Vector3(1.62f, 0.05f, 0.03f), P.Stone);
        for (var row = 0; row < 2; row++)
            for (var i = 0; i < 4; i++)
                m.Box(new Vector3(-0.57f + i * 0.38f, 0.66f + row * 0.44f, 0.61f), new Vector3(0.16f, 0.2f, 0.02f), P.RoofBlue);
        m.GableRoof(new Vector3(0, 1.37f, -0.05f), 1.6f, 1.3f, 0.6f, P.RoofTile, false);
        // Stepped gable on the street side.
        for (var i = 0; i < 3; i++)
            m.Box(new Vector3(0, 1.37f + i * 0.18f, 0.6f), new Vector3(1.4f - i * 0.45f, 0.18f, 0.06f), P.Plaster.Darkened(0.03f));
        m.Box(new Vector3(-0.55f, 1.5f, -0.4f), new Vector3(0.15f, 0.6f, 0.15f), P.StoneDark);
        m.Box(new Vector3(-0.35f, 0, 0.61f), new Vector3(0.26f, 0.4f, 0.02f), P.TimberDark);
        a.Box(new Vector3(0.35f, 0.42f, 0.75f), new Vector3(0.7f, 0.04f, 0.28f), Colors.White); // shop awning
        Crate(m, new Vector3(0.6f, 0, 0.82f), 0.16f);
        Barrel(m, new Vector3(0.2f, 0, 0.85f));
    }

    // 2x2 (DD-046): aristocrat mansion with a columned portico, hipped slate roof and corner towers.
    private static void AristocratHouse(MeshKit m, MeshKit a)
    {
        m.Box(new Vector3(0, 0, -0.15f), new Vector3(1.6f, 0.08f, 1.3f), P.Stone);
        m.Box(new Vector3(0, 0.08f, -0.2f), new Vector3(1.5f, 0.6f, 1.0f), P.Plaster.Lightened(0.05f));
        m.Box(new Vector3(0, 0.68f, -0.2f), new Vector3(1.54f, 0.06f, 1.04f), P.Stone.Lightened(0.15f));
        m.Box(new Vector3(0, 0.74f, -0.2f), new Vector3(1.5f, 0.5f, 1.0f), P.Plaster.Lightened(0.05f));
        m.Pyramid(new Vector3(0, 1.24f, -0.2f), 1.62f, 1.12f, 0.5f, P.RoofSlate);
        foreach (var x in new[] { -0.72f, 0.72f })
        {
            m.Box(new Vector3(x, 0.08f, -0.2f), new Vector3(0.36f, 1.45f, 0.36f), P.Plaster);
            m.Pyramid(new Vector3(x, 1.53f, -0.2f), 0.42f, 0.42f, 0.4f, P.RoofSlate);
        }
        // Portico: four columns, entablature and pediment.
        for (var i = 0; i < 4; i++) m.Cylinder(new Vector3(-0.36f + i * 0.24f, 0.08f, 0.45f), 0.045f, 0.62f, P.Wool, 6);
        m.Box(new Vector3(0, 0.7f, 0.42f), new Vector3(0.9f, 0.08f, 0.24f), P.Stone.Lightened(0.15f));
        m.GableRoof(new Vector3(0, 0.78f, 0.42f), 0.9f, 0.24f, 0.2f, P.Stone.Lightened(0.1f), true, 0.02f);
        m.Box(new Vector3(0, 0.08f, 0.31f), new Vector3(0.24f, 0.42f, 0.02f), P.TimberDark);
        for (var row = 0; row < 2; row++)
            foreach (var x in new[] { -0.45f, 0.45f })
                m.Box(new Vector3(x, 0.3f + row * 0.62f, 0.31f), new Vector3(0.14f, 0.24f, 0.02f), P.RoofBlue);
        m.Box(new Vector3(0, 0, 0.75f), new Vector3(1.5f, 0.12f, 0.08f), P.Leaf); // hedge
        Flag(m, a, new Vector3(-0.72f, 1.6f, -0.2f), 0.5f);
    }

    // 4x3 (DD-046): stone church, long nave with a tall west tower and spire, side aisle windows.
    private static void Church(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(0.2f, 0, -0.1f), 2.2f, 1.5f, 1.0f, P.Stone.Lightened(0.08f), 0.85f, P.RoofSlate);
        m.Box(new Vector3(-1.35f, 0, -0.1f), new Vector3(0.9f, 2.1f, 0.95f), P.Stone);
        m.Box(new Vector3(-1.35f, 2.1f, -0.1f), new Vector3(0.98f, 0.1f, 1.03f), P.StoneDark);
        m.Pyramid(new Vector3(-1.35f, 2.2f, -0.1f), 0.9f, 0.95f, 1.2f, P.RoofSlate);
        m.Box(new Vector3(-1.35f, 3.4f, -0.1f), new Vector3(0.04f, 0.3f, 0.04f), P.Copper);
        m.Box(new Vector3(-1.35f, 3.58f, -0.1f), new Vector3(0.2f, 0.04f, 0.04f), P.Copper);
        m.Box(new Vector3(-1.35f, 1.4f, 0.38f), new Vector3(0.22f, 0.36f, 0.02f), P.StoneDark.Darkened(0.3f)); // belfry
        m.Box(new Vector3(-1.35f, 0, 0.38f), new Vector3(0.32f, 0.6f, 0.02f), P.TimberDark);
        for (var i = 0; i < 5; i++)
            m.Box(new Vector3(-0.6f + i * 0.45f, 0.35f, 0.66f), new Vector3(0.14f, 0.45f, 0.02f), P.RoofBlue);
        m.Cylinder(new Vector3(1.35f, 0, -0.1f), 0.5f, 1.0f, P.Stone.Lightened(0.08f), 10); // apse
        m.Cylinder(new Vector3(1.35f, 1.0f, -0.1f), 0.55f, 0.45f, P.RoofSlate, 10, 0.05f);
        for (var i = 0; i < 6; i++) m.Box(new Vector3(-1.6f + i * 0.65f, 0, 1.25f), new Vector3(0.05f, 0.2f, 0.05f), P.StoneDark); // wall posts
        m.Box(new Vector3(0, 0.15f, 1.25f), new Vector3(3.4f, 0.04f, 0.04f), P.StoneDark);
        Flag(m, a, new Vector3(1.6f, 0, 0.95f), 1.1f);
    }

    // 4x3 (DD-046): bath house, domed central hall with two wings and a pool in the front court.
    private static void PublicBath(MeshKit m, MeshKit a)
    {
        var wall = P.Plaster.Lightened(0.04f);
        m.Box(new Vector3(0, 0, -0.45f), new Vector3(1.3f, 1.0f, 1.3f), wall);
        m.Cylinder(new Vector3(0, 1.0f, -0.45f), 0.6f, 0.55f, P.Copper.Darkened(0.1f), 12, 0.15f);
        m.Box(new Vector3(0, 1.55f, -0.45f), new Vector3(0.12f, 0.12f, 0.12f), P.Copper);
        foreach (var x in new[] { -1.3f, 1.3f })
        {
            House(m, new Vector3(x, 0, -0.45f), 1.2f, 1.1f, 0.7f, wall, 0.4f, P.RoofTile, false);
            for (var i = 0; i < 2; i++) m.Box(new Vector3(x - 0.25f + i * 0.5f, 0.25f, 0.11f), new Vector3(0.16f, 0.3f, 0.02f), P.RoofBlue);
        }
        for (var i = 0; i < 4; i++) m.Cylinder(new Vector3(-0.45f + i * 0.3f, 0, 0.24f), 0.05f, 0.85f, P.Wool, 6);
        m.Box(new Vector3(0, 0.85f, 0.22f), new Vector3(1.2f, 0.1f, 0.12f), P.Stone.Lightened(0.15f));
        // Pool with stone rim in the front court.
        m.Box(new Vector3(0, 0, 0.95f), new Vector3(2.4f, 0.12f, 0.8f), P.Stone.Lightened(0.1f));
        m.Box(new Vector3(0, 0, 0.95f), new Vector3(2.2f, 0.13f, 0.6f), P.SpringFoam.Darkened(0.35f), new Color(0.35f, 0.62f, 0.72f));
        a.Box(new Vector3(0, 1.1f, 0.2f), new Vector3(0.5f, 0.15f, 0.02f), Colors.White); // banner
    }

    // 3x3 (DD-046): college, U-shaped stone hall around a courtyard with a central clock tower.
    private static void College(MeshKit m, MeshKit a)
    {
        var wall = P.Stone.Lightened(0.12f);
        House(m, new Vector3(0, 0, -0.95f), 2.6f, 0.8f, 0.95f, wall, 0.5f, P.RoofSlate);
        foreach (var x in new[] { -0.95f, 0.95f })
        {
            House(m, new Vector3(x, 0, 0.3f), 0.7f, 1.7f, 0.8f, wall, 0.45f, P.RoofSlate, false);
            for (var i = 0; i < 3; i++) m.Box(new Vector3(x + (x < 0 ? 0.36f : -0.36f), 0.35f, -0.25f + i * 0.5f), new Vector3(0.02f, 0.3f, 0.14f), P.RoofBlue);
        }
        for (var i = 0; i < 4; i++) m.Box(new Vector3(-0.6f + i * 0.4f, 0.4f, -0.54f), new Vector3(0.16f, 0.32f, 0.02f), P.RoofBlue);
        m.Box(new Vector3(0, 0, -0.95f), new Vector3(0.5f, 1.9f, 0.5f), wall.Darkened(0.05f));
        m.Box(new Vector3(0, 1.45f, -0.69f), new Vector3(0.26f, 0.26f, 0.02f), P.Wool); // clock face
        m.Pyramid(new Vector3(0, 1.9f, -0.95f), 0.6f, 0.6f, 0.5f, P.RoofSlate);
        m.Box(new Vector3(0, 0, -0.69f), new Vector3(0.24f, 0.42f, 0.02f), P.TimberDark);
        m.Box(new Vector3(0, 0.01f, 0.4f), new Vector3(1.1f, 0.03f, 1.2f), P.GrassDark); // courtyard lawn
        m.Cylinder(new Vector3(0, 0, 0.45f), 0.14f, 0.35f, P.TimberDark, 6);
        m.Cylinder(new Vector3(0, 0.35f, 0.45f), 0.3f, 0.45f, P.Leaf, 8, 0.05f);
        Flag(m, a, new Vector3(0, 2.4f, -0.95f), 0.4f);
    }

    // 3x3 (DD-046): theatre, round auditorium with a conical roof, columned front and a stage house behind.
    private static void Theatre(MeshKit m, MeshKit a)
    {
        var wall = P.Plaster.Lightened(0.05f);
        House(m, new Vector3(0, 0, -0.85f), 1.8f, 0.9f, 1.3f, wall.Darkened(0.05f), 0.4f, P.RoofTile);
        m.Cylinder(new Vector3(0, 0, 0.1f), 1.1f, 1.0f, wall, 14);
        m.Cylinder(new Vector3(0, 1.0f, 0.1f), 1.18f, 0.55f, P.RoofTile, 14, 0.12f);
        for (var i = 0; i < 6; i++)
        {
            var ang = Mathf.Pi * (0.15f + i * 0.14f);
            m.Box(new Vector3(Mathf.Cos(ang) * 1.12f, 0.45f, Mathf.Sin(ang) * 1.12f + 0.1f), new Vector3(0.14f, 0.3f, 0.14f), P.RoofBlue);
        }
        for (var i = 0; i < 4; i++) m.Cylinder(new Vector3(-0.45f + i * 0.3f, 0, 1.25f), 0.05f, 0.75f, P.Wool, 6);
        m.Box(new Vector3(0, 0.75f, 1.2f), new Vector3(1.1f, 0.1f, 0.25f), P.Stone.Lightened(0.15f));
        m.GableRoof(new Vector3(0, 0.85f, 1.2f), 1.1f, 0.25f, 0.25f, P.Stone.Lightened(0.1f), true, 0.02f);
        foreach (var x in new[] { -0.4f, 0.4f })
            a.Box(new Vector3(x, 1.65f, -0.85f), new Vector3(0.03f, 0.3f, 0.2f), Colors.White); // pennants on the stage house
        m.Box(new Vector3(0, 1.55f, 0.1f), new Vector3(0.04f, 0.4f, 0.04f), P.TimberDark);
        a.Box(new Vector3(0.14f, 1.8f, 0.1f), new Vector3(0.26f, 0.16f, 0.02f), Colors.White);
    }

    // 2x2: stone still house with copper kettle and tall chimney.
    private static void Distillery(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.2f, 0, -0.25f), 1.15f, 0.85f, 0.55f, P.Stone, 0.45f, P.RoofSlate);
        m.Box(new Vector3(-0.6f, 0.5f, -0.35f), new Vector3(0.18f, 0.85f, 0.18f), P.StoneDark);
        m.Cylinder(new Vector3(0.45f, 0, 0.45f), 0.24f, 0.35f, P.Copper, 10, 0.2f);
        m.Cylinder(new Vector3(0.45f, 0.35f, 0.45f), 0.2f, 0.2f, P.Copper.Lightened(0.1f), 10, 0.05f);
        m.Box(new Vector3(0.2f, 0.42f, 0.45f), new Vector3(0.35f, 0.03f, 0.03f), P.Copper.Darkened(0.2f));
        Barrel(m, new Vector3(-0.55f, 0, 0.55f));
        Barrel(m, new Vector3(-0.3f, 0, 0.6f));
        Barrel(m, new Vector3(-0.42f, 0.24f, 0.58f));
    }

    // 2x2 (DD-049): red-roofed engine house with a wide door, a watch tower with alarm bell, water barrels and a ladder.
    // 2x2 (DD-069): round stone tower with battlements, two cannon muzzles and a flag.
    private static void Watchtower(MeshKit m, MeshKit a)
    {
        m.Cylinder(Vector3.Zero, .62f, .3f, P.StoneDark, 10, .58f);
        m.Cylinder(new Vector3(0, .3f, 0), .52f, 1.3f, P.Stone, 10, .46f);
        m.Cylinder(new Vector3(0, 1.6f, 0), .56f, .08f, P.StoneDark, 10);
        for (var i = 0; i < 8; i++)
        {
            var angle = Mathf.Tau * i / 8f;
            m.Box(new Vector3(Mathf.Cos(angle) * .48f, 1.68f, Mathf.Sin(angle) * .48f), new Vector3(.16f, .18f, .16f), P.Stone);
        }
        foreach (var x in new[] { -.22f, .22f })
            m.Box(new Vector3(x, 1.0f, .44f), new Vector3(.09f, .09f, .22f), P.StoneDark.Darkened(.4f));
        m.Box(new Vector3(0, .3f, .48f), new Vector3(.26f, .42f, .04f), P.TimberDark);
        Flag(m, a, new Vector3(0, 1.68f, 0), .6f);
    }

    private static void FireStation(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(.18f, 0, -.12f), 1.3f, 1.2f, .62f, P.Plaster, .5f, FireRed);
        m.Box(new Vector3(.18f, 0, .49f), new Vector3(.62f, .5f, .03f), P.TimberDark);
        m.Box(new Vector3(.18f, .5f, .5f), new Vector3(.7f, .06f, .03f), FireRed);
        // Watch tower on the west side, open bell storey.
        m.Box(new Vector3(-.66f, 0, -.32f), new Vector3(.46f, 1.25f, .46f), P.Stone);
        foreach (var x in new[] { -.85f, -.47f })
            foreach (var z in new[] { -.51f, -.13f })
                m.Box(new Vector3(x, 1.25f, z), new Vector3(.06f, .34f, .06f), P.TimberDark);
        m.Box(new Vector3(-.66f, 1.28f, -.32f), new Vector3(.12f, .16f, .12f), Gold);
        m.Pyramid(new Vector3(-.66f, 1.59f, -.32f), .58f, .58f, .38f, FireRed);
        Flag(m, a, new Vector3(-.66f, 1.95f, -.32f), .45f);
        // Water barrels and a leaning ladder at the front.
        Barrel(m, new Vector3(-.7f, 0, .45f));
        Barrel(m, new Vector3(-.46f, 0, .58f));
        Barrel(m, new Vector3(-.58f, .24f, .5f));
        m.Box(new Vector3(.82f, 0, .38f), new Vector3(.05f, .9f, .05f), P.Timber);
        m.Box(new Vector3(.82f, 0, .22f), new Vector3(.05f, .9f, .05f), P.Timber);
        for (var i = 0; i < 4; i++) m.Box(new Vector3(.82f, .15f + i * .2f, .3f), new Vector3(.04f, .03f, .16f), P.Timber);
    }

    // 2x2 (DD-049): whitewashed practice with a blue roof, a green cross sign and a small herb garden.
    private static void Doctor(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-.1f, 0, -.2f), 1.45f, 1.05f, .78f, P.Wool, .52f, P.RoofBlue);
        m.Box(new Vector3(-.1f, 0, .33f), new Vector3(.26f, .46f, .03f), P.TimberDark);
        foreach (var x in new[] { -.6f, .4f }) m.Box(new Vector3(x, .32f, .33f), new Vector3(.2f, .22f, .02f), P.RoofBlue.Lightened(.3f));
        // Cross sign above the door.
        var cross = new Color(.18f, .55f, .3f);
        m.Box(new Vector3(-.1f, .52f, .34f), new Vector3(.22f, .07f, .03f), cross);
        m.Box(new Vector3(-.1f, .45f, .34f), new Vector3(.07f, .21f, .03f), cross);
        m.Cylinder(new Vector3(.68f, .78f, -.45f), .08f, .3f, P.StoneDark, 6);
        // Herb garden with a low fence.
        m.Box(new Vector3(.45f, 0, .7f), new Vector3(.9f, .04f, .44f), new Color(.36f, .26f, .16f));
        for (var i = 0; i < 6; i++)
            m.Cylinder(new Vector3(.1f + (i % 3) * .3f, .04f, .6f + i / 3 * .2f), .07f, .12f, i % 2 == 0 ? P.Leaf : new Color(.55f, .45f, .7f), 5, .02f);
        m.Box(new Vector3(.45f, 0, .94f), new Vector3(.94f, .14f, .03f), P.Timber);
        Flag(m, a, new Vector3(-.82f, 0, .7f), .9f);
    }

    // DD-049 ruin: charred wall stubs, fallen beams and ash heaps covering the footprint.
    private static void Ruin(MeshKit m, int w, int h)
    {
        var sx = w * .42f;
        var sz = h * .42f;
        m.Box(new Vector3(0, 0, 0), new Vector3(w * .86f, .05f, h * .86f), Ash);
        m.Box(new Vector3(-sx * .1f, 0, -sz), new Vector3(sx * 1.6f, .38f, .1f), Char);
        m.Box(new Vector3(-sx, 0, -sz * .2f), new Vector3(.1f, .55f, sz * 1.5f), Char.Lightened(.05f));
        m.Box(new Vector3(sx, 0, sz * .3f), new Vector3(.1f, .24f, sz * 1.2f), Char);
        m.Box(new Vector3(sx * .3f, 0, sz), new Vector3(sx * .9f, .17f, .1f), Char.Lightened(.08f));
        m.Box(new Vector3(-sx, 0, -sz), new Vector3(.14f, .8f, .14f), Char);
        m.LogX(new Vector3(-sx * .2f, .08f, sz * .1f), .05f, sx * 1.4f, Char.Lightened(.1f));
        m.LogX(new Vector3(sx * .15f, .07f, -sz * .4f), .045f, sx * 1.1f, Char);
        m.Cylinder(new Vector3(sx * .35f, .04f, -sz * .1f), .26f, .16f, Ash.Darkened(.2f), 7, .05f);
        m.Cylinder(new Vector3(-sx * .45f, .04f, sz * .5f), .2f, .12f, Ash, 7, .04f);
    }

    // 2x1: nave with a bell tower on the west side.
    private static void Chapel(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(.26f, 0, 0), 1.24f, .74f, .56f, P.Plaster, .48f, P.RoofSlate);
        m.Box(new Vector3(-.62f, 0, 0), new Vector3(.56f, 1.16f, .62f), P.Stone);
        m.Pyramid(new Vector3(-.62f, 1.16f, 0), .68f, .74f, .67f, P.RoofSlate);
        m.Box(new Vector3(-.62f, 1.8f, 0), new Vector3(.03f, .23f, .03f), P.Copper);
        m.Box(new Vector3(-.62f, 1.92f, 0), new Vector3(.14f, .03f, .03f), P.Copper);
        m.Box(new Vector3(-.62f, 0, .32f), new Vector3(.24f, .4f, .02f), P.TimberDark);
        for (var i = 0; i < 3; i++) m.Box(new Vector3(-.1f + i * .36f, .19f, .38f), new Vector3(.12f, .26f, .02f), P.RoofBlue);
    }

    // 2x2: open-sided storage shed with barrels and crates.
    private static void StorageExtension(MeshKit m, MeshKit a)
    {
        for (var i = 0; i < 4; i++)
            m.Box(new Vector3(i % 2 == 0 ? -0.7f : 0.7f, 0, i < 2 ? -0.6f : 0.6f), new Vector3(0.08f, 0.6f, 0.08f), P.TimberDark);
        m.GableRoof(new Vector3(0, 0.6f, 0), 1.5f, 1.3f, 0.4f, P.Thatch.Darkened(0.05f));
        Crate(m, new Vector3(-0.4f, 0, -0.3f));
        Crate(m, new Vector3(-0.15f, 0, -0.3f));
        Crate(m, new Vector3(-0.27f, 0.22f, -0.3f));
        Barrel(m, new Vector3(0.3f, 0, 0.2f));
        Barrel(m, new Vector3(0.5f, 0, 0.3f));
        Barrel(m, new Vector3(0.35f, 0, -0.3f));
        m.Box(new Vector3(-0.35f, 0, 0.3f), new Vector3(0.4f, 0.15f, 0.3f), P.Canvas.Darkened(0.2f));
        a.Box(new Vector3(0, 0.95f, 0.71f), new Vector3(0.3f, 0.18f, 0.02f), Colors.White);
    }

    // 3x3: slipway with a ship frame under construction, workshop and crane.
    private static void Shipyard(MeshKit m, MeshKit a)
    {
        m.Box(new Vector3(0.3f, 0, 0), new Vector3(2.4f, 0.05f, 1.2f), P.Timber.Darkened(0.2f)); // slipway
        // Keel + ribs
        m.Box(new Vector3(0.3f, 0.05f, 0), new Vector3(1.9f, 0.08f, 0.08f), P.Timber);
        for (var i = 0; i < 6; i++)
        {
            var x = -0.5f + i * 0.32f;
            var hgt = 0.45f - Math.Abs(i - 2.5f) * 0.05f;
            m.Box(new Vector3(x, 0.05f, -0.28f), new Vector3(0.05f, hgt, 0.05f), P.Timber.Lightened(0.1f));
            m.Box(new Vector3(x, 0.05f, 0.28f), new Vector3(0.05f, hgt, 0.05f), P.Timber.Lightened(0.1f));
        }
        House(m, new Vector3(-0.85f, 0, -1.0f), 1.1f, 0.7f, 0.5f, P.Timber, 0.4f, P.RoofTile);
        m.Box(new Vector3(1.1f, 0, -1.05f), new Vector3(0.14f, 1.5f, 0.14f), P.TimberDark);
        m.Box(new Vector3(1.1f, 1.4f, -0.6f), new Vector3(0.1f, 0.1f, 0.9f), P.TimberDark);
        for (var i = 0; i < 3; i++) m.LogX(new Vector3(-0.6f, 0.08f + i * 0.12f, 1.1f), 0.06f, 0.9f, P.Timber.Lightened(0.1f));
        Flag(m, a, new Vector3(-1.25f, 0, 1.25f), 1.3f);
    }

    // 1x1 (DD-044): small log hut with a hide on a drying frame, a trophy and a pile of logs.
    private static void HuntingLodge(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-.1f, 0, -.12f), .55f, .48f, .26f, P.Timber.Darkened(.15f), .26f, P.Thatch.Darkened(.25f));
        m.Box(new Vector3(-.1f, 0, .12f), new Vector3(.12f, .18f, .02f), P.TimberDark);
        m.Box(new Vector3(-.1f, .4f, .13f), new Vector3(.16f, .03f, .02f), P.Canvas.Darkened(.2f)); // antlers
        // Drying frame with a stretched hide.
        foreach (var x in new[] { .18f, .42f })
            m.Box(new Vector3(x, 0, .3f), new Vector3(.03f, .32f, .03f), P.TimberDark);
        m.Box(new Vector3(.3f, .3f, .3f), new Vector3(.3f, .025f, .025f), P.TimberDark);
        m.Box(new Vector3(.3f, .1f, .3f), new Vector3(.2f, .18f, .015f), P.Timber.Lightened(.25f));
        m.LogX(new Vector3(-.25f, .04f, .36f), .035f, .32f, P.Timber.Lightened(.1f));
        m.LogX(new Vector3(-.25f, .11f, .36f), .035f, .32f, P.Timber.Lightened(.1f));
        a.Box(new Vector3(.3f, .24f, -.32f), new Vector3(.14f, .08f, .015f), Colors.White);
        m.Box(new Vector3(.3f, 0, -.32f), new Vector3(.02f, .3f, .02f), P.TimberDark);
    }

    private static void FieldBase(MeshKit m, Color soil)
    {
        m.Box(new Vector3(0, 0, 0), new Vector3(2.9f, 0.03f, 2.9f), soil);
        House(m, new Vector3(-1.0f, 0, -0.85f), 0.75f, 0.85f, 0.4f, P.Timber, 0.38f, P.Thatch, false);
    }

    // 3x3 model: trellised vine rows with grape clusters, a wine press shed and barrels.
    private static void Vineyard(MeshKit m)
    {
        FieldBase(m, new Color(0.48f, 0.38f, 0.26f));
        for (var row = 0; row < 5; row++)
        {
            var z = -1.15f + row * 0.5f;
            var x0 = row < 2 ? -0.45f : -1.3f;
            var len = 1.3f - x0;
            for (var p = 0; p <= 3; p++)
                m.Box(new Vector3(x0 + p * len / 3f, 0.03f, z), new Vector3(0.04f, 0.42f, 0.04f), P.TimberDark);
            m.Box(new Vector3((x0 + 1.3f) / 2f, 0.4f, z), new Vector3(len, 0.02f, 0.02f), P.TimberDark);
            m.Box(new Vector3((x0 + 1.3f) / 2f, 0.12f, z), new Vector3(len - 0.05f, 0.28f, 0.14f), Vine.Darkened((row % 2) * 0.06f), Vine.Lightened(0.1f));
            for (var g = 0; g < 4; g++)
                m.Box(new Vector3(x0 + 0.2f + g * (len - 0.4f) / 3f, 0.14f, z + 0.08f), new Vector3(0.07f, 0.1f, 0.04f), Grape);
        }
        Barrel(m, new Vector3(-0.6f, 0, -0.5f));
        Barrel(m, new Vector3(-0.6f, 0, -0.25f));
    }

    // 3x3 model: low bushes covered with white bolls, a shed and a heap of picked cotton.
    private static void CottonPlantation(MeshKit m)
    {
        FieldBase(m, new Color(0.50f, 0.40f, 0.26f));
        for (var row = 0; row < 5; row++)
        {
            var z = -1.15f + row * 0.48f;
            for (var col = 0; col < 6; col++)
            {
                if (row < 2 && col < 1) continue;
                var x = -0.35f + col * 0.3f;
                m.Cylinder(new Vector3(x, 0.03f, z), 0.1f, 0.26f, CottonBush.Darkened(((row + col) % 3) * 0.05f), 6, 0.06f);
                m.Box(new Vector3(x + 0.03f, 0.22f, z), new Vector3(0.07f, 0.07f, 0.07f), P.Wool);
                m.Box(new Vector3(x - 0.05f, 0.15f, z + 0.05f), new Vector3(0.06f, 0.06f, 0.06f), P.Wool);
            }
        }
        m.Box(new Vector3(-1.0f, 0, 0.6f), new Vector3(0.45f, 0.24f, 0.35f), P.Wool.Darkened(0.05f));
        m.Box(new Vector3(-1.0f, 0.24f, 0.6f), new Vector3(0.3f, 0.12f, 0.22f), P.Wool);
    }

    // 3x3 model: shady cocoa trees with orange pods on the trunks and a drying rack of beans.
    private static void CocoaPlantation(MeshKit m)
    {
        FieldBase(m, new Color(0.38f, 0.28f, 0.18f));
        for (var row = 0; row < 3; row++)
        {
            var z = -1.0f + row * 0.85f;
            for (var col = 0; col < 3; col++)
            {
                if (row < 1 && col < 1) continue;
                var x = -0.3f + col * 0.65f;
                var s = 1f + 0.12f * ((row * 5 + col * 3) % 3) / 2f;
                m.Cylinder(new Vector3(x, 0.03f, z), 0.05f * s, 0.45f * s, P.TimberDark, 5);
                m.Cylinder(new Vector3(x, 0.38f * s, z), 0.3f * s, 0.42f * s, CocoaLeaf.Darkened(((row + col) % 3) * 0.05f), 7, 0.12f * s);
                m.Box(new Vector3(x + 0.07f, 0.2f, z), new Vector3(0.06f, 0.11f, 0.06f), CocoaPod);
                m.Box(new Vector3(x - 0.06f, 0.28f, z + 0.05f), new Vector3(0.06f, 0.1f, 0.06f), CocoaPod.Darkened(0.15f));
            }
        }
        m.Box(new Vector3(-1.0f, 0, 0.6f), new Vector3(0.6f, 0.18f, 0.35f), P.TimberDark);
        m.Box(new Vector3(-1.0f, 0.18f, 0.6f), new Vector3(0.56f, 0.03f, 0.31f), new Color(0.40f, 0.24f, 0.14f));
    }

    // 2x2: plastered tailor shop with a clothes line and a bolt rack under a player-coloured awning.
    private static void Tailor(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.15f, 0, -0.25f), 1.3f, 0.85f, 0.6f, P.Plaster.Darkened(0.03f), 0.45f, P.RoofTile);
        m.Box(new Vector3(-0.15f, 0, 0.18f), new Vector3(0.22f, 0.36f, 0.02f), P.TimberDark);
        a.Box(new Vector3(0.35f, 0.42f, 0.28f), new Vector3(0.5f, 0.03f, 0.22f), Colors.White);
        // Clothes line with garments.
        foreach (var x in new[] { -0.7f, 0.0f })
            m.Box(new Vector3(x, 0, 0.62f), new Vector3(0.04f, 0.45f, 0.04f), P.TimberDark);
        m.Box(new Vector3(-0.35f, 0.42f, 0.62f), new Vector3(0.7f, 0.015f, 0.015f), P.Canvas.Darkened(0.3f));
        Color[] garments = [new(0.55f, 0.35f, 0.65f), new(0.35f, 0.45f, 0.70f), new(0.75f, 0.30f, 0.25f)];
        for (var i = 0; i < 3; i++)
            m.Box(new Vector3(-0.58f + i * 0.22f, 0.2f, 0.62f), new Vector3(0.14f, 0.22f, 0.015f), garments[i]);
        // Cloth bolts.
        m.LogX(new Vector3(0.5f, 0.06f, 0.6f), 0.06f, 0.4f, garments[0]);
        m.LogX(new Vector3(0.5f, 0.06f, 0.75f), 0.06f, 0.4f, garments[1]);
        m.LogX(new Vector3(0.5f, 0.17f, 0.67f), 0.06f, 0.4f, P.Canvas);
    }

    // 2x2: stone forge with an open anvil shed; swordsmith shows a blade rack, gunsmith a musket rack and powder kegs.
    private static void Smithy(MeshKit m, MeshKit a, bool guns)
    {
        House(m, new Vector3(-0.2f, 0, -0.3f), 1.2f, 0.8f, 0.55f, guns ? P.Timber : P.StoneDark, 0.42f, P.RoofSlate);
        m.Box(new Vector3(-0.65f, 0.5f, -0.45f), new Vector3(0.18f, 0.8f, 0.18f), P.StoneDark);
        m.Box(new Vector3(-0.2f, 0.1f, 0.11f), new Vector3(0.24f, 0.2f, 0.03f), Colors.Orange);
        // Anvil
        m.Box(new Vector3(0.55f, 0, 0.1f), new Vector3(0.12f, 0.16f, 0.12f), P.TimberDark);
        m.Box(new Vector3(0.55f, 0.16f, 0.1f), new Vector3(0.22f, 0.07f, 0.1f), P.RoofSlate.Darkened(0.3f));
        // Weapon rack
        m.Box(new Vector3(0.1f, 0.4f, 0.6f), new Vector3(0.7f, 0.04f, 0.04f), P.TimberDark);
        foreach (var x in new[] { -0.22f, 0.42f })
            m.Box(new Vector3(x, 0, 0.6f), new Vector3(0.04f, 0.44f, 0.04f), P.TimberDark);
        for (var i = 0; i < 4; i++)
        {
            var x = -0.1f + i * 0.13f;
            if (guns)
            {
                m.Box(new Vector3(x, 0.02f, 0.63f), new Vector3(0.04f, 0.1f, 0.03f), P.Timber);
                m.Box(new Vector3(x, 0.12f, 0.63f), new Vector3(0.02f, 0.3f, 0.02f), P.RoofSlate.Darkened(0.2f));
            }
            else
            {
                m.Box(new Vector3(x, 0.02f, 0.63f), new Vector3(0.03f, 0.08f, 0.03f), Bronze);
                m.Box(new Vector3(x - 0.04f, 0.1f, 0.63f), new Vector3(0.1f, 0.02f, 0.02f), Bronze);
                m.Box(new Vector3(x, 0.12f, 0.63f), new Vector3(0.035f, 0.28f, 0.01f), Steel);
            }
        }
        if (guns)
        {
            Barrel(m, new Vector3(-0.65f, 0, 0.55f));
            Barrel(m, new Vector3(-0.65f, 0, 0.3f));
        }
        else
            m.Box(new Vector3(-0.6f, 0, 0.55f), new Vector3(0.22f, 0.12f, 0.3f), P.StoneDark); // iron bars
        a.Box(new Vector3(0.35f, 0.42f, -0.71f), new Vector3(0.24f, 0.16f, 0.02f), Colors.White);
    }

    // 3x3: large brick foundry hall with a blast furnace stack, a casting yard and finished cannons on carriages.
    private static void CannonFoundry(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.35f, 0, -0.6f), 2.0f, 1.3f, 0.85f, P.RoofTile.Darkened(0.2f), 0.55f, P.RoofSlate);
        m.Cylinder(new Vector3(0.95f, 0, -0.75f), 0.38f, 1.0f, P.StoneDark, 8, 0.28f);
        m.Cylinder(new Vector3(0.95f, 1.0f, -0.75f), 0.2f, 0.9f, P.StoneDark.Darkened(0.1f), 8, 0.16f);
        m.Box(new Vector3(0.95f, 0.15f, -0.4f), new Vector3(0.26f, 0.24f, 0.05f), Colors.Orange);
        m.Box(new Vector3(-0.35f, 0, 0.07f), new Vector3(0.45f, 0.55f, 0.03f), P.TimberDark);
        // Casting pit and moulds.
        m.Box(new Vector3(0.9f, 0, 0.2f), new Vector3(0.6f, 0.06f, 0.5f), P.StoneDark.Darkened(0.2f));
        m.Cylinder(new Vector3(0.8f, 0.06f, 0.2f), 0.09f, 0.3f, P.Stone, 6);
        m.Cylinder(new Vector3(1.05f, 0.06f, 0.2f), 0.09f, 0.3f, P.Stone, 6);
        // Cannons on carriages in the yard.
        foreach (var z in new[] { 0.7f, 1.1f })
        {
            m.Box(new Vector3(-0.4f, 0.06f, z), new Vector3(0.45f, 0.1f, 0.2f), P.Timber);
            foreach (var x in new[] { -0.55f, -0.25f })
            foreach (var side in new[] { -0.12f, 0.12f })
                m.Box(new Vector3(x, 0, z + side), new Vector3(0.14f, 0.14f, 0.03f), P.TimberDark);
            m.LogX(new Vector3(-0.35f, 0.2f, z), 0.06f, 0.6f, Bronze);
        }
        // Stacked cannon balls and iron bars.
        m.Box(new Vector3(0.5f, 0, 0.9f), new Vector3(0.3f, 0.1f, 0.3f), P.RoofSlate.Darkened(0.3f));
        m.Box(new Vector3(0.5f, 0.1f, 0.9f), new Vector3(0.18f, 0.08f, 0.18f), P.RoofSlate.Darkened(0.3f));
        m.Box(new Vector3(1.0f, 0, 1.0f), new Vector3(0.3f, 0.12f, 0.4f), P.StoneDark);
        Flag(m, a, new Vector3(-1.3f, 0, 1.25f), 1.3f);
    }

    // 2x2: fine plastered shop with a gold-trimmed blue roof, a display window and a small strongbox.
    private static void Goldsmith(MeshKit m, MeshKit a)
    {
        House(m, new Vector3(-0.1f, 0, -0.2f), 1.35f, 0.9f, 0.65f, P.Plaster.Lightened(0.05f), 0.5f, P.RoofBlue);
        m.Box(new Vector3(-0.1f, 0.65f, -0.2f), new Vector3(1.37f, 0.04f, 0.92f), Gold);
        m.Box(new Vector3(-0.45f, 0, 0.26f), new Vector3(0.22f, 0.38f, 0.02f), P.TimberDark);
        m.Box(new Vector3(0.2f, 0.2f, 0.26f), new Vector3(0.45f, 0.25f, 0.02f), P.RoofBlue.Lightened(0.25f));
        m.Box(new Vector3(0.2f, 0.2f, 0.28f), new Vector3(0.08f, 0.06f, 0.02f), Gold);
        a.Box(new Vector3(0.2f, 0.47f, 0.4f), new Vector3(0.55f, 0.03f, 0.25f), Colors.White);
        m.Box(new Vector3(0.6f, 0, 0.65f), new Vector3(0.26f, 0.18f, 0.18f), Bronze);
        m.Box(new Vector3(0.6f, 0.18f, 0.65f), new Vector3(0.22f, 0.03f, 0.14f), Gold);
        m.Cylinder(new Vector3(-0.6f, 0, 0.6f), 0.08f, 0.5f, P.TimberDark, 5); // lantern post
        m.Box(new Vector3(-0.6f, 0.5f, 0.6f), new Vector3(0.1f, 0.1f, 0.1f), Gold.Lightened(0.2f));
    }

    /// <summary>Small conifer used by decorations.</summary>
    public static void Tree(MeshKit m, Vector3 at, float scale)
    {
        m.Cylinder(at, 0.05f * scale, 0.22f * scale, P.TimberDark, 5);
        m.Cylinder(at + new Vector3(0, 0.15f * scale, 0), 0.3f * scale, 0.5f * scale, P.Leaf, 7, 0f);
        m.Cylinder(at + new Vector3(0, 0.42f * scale, 0), 0.22f * scale, 0.42f * scale, P.Leaf.Lightened(0.08f), 7, 0f);
    }
}
