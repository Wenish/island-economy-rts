using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Builds terrain meshes: chunked flat-shaded height-field meshes (land, beaches, seabed near the coast)
/// plus one deep seabed plane. <see cref="TerrainRenderer"/> owns the chunks and recolours them when forest is
/// cleared or replanted.</summary>
public static class TerrainBuilder
{
    public const int ChunkSize = 32;
    private const float DeepFloor = -0.95f;

    /// <summary>Builds the mesh of one terrain chunk (origin cx0/cy0), or null when it is entirely deep sea.
    /// Tiles for which <paramref name="clearedForest"/> returns true are coloured as grass (DD-014).</summary>
    public static ArrayMesh? BuildChunk(TerrainHeights heights, int cx0, int cy0, MeshKit kit, Func<int, bool>? clearedForest = null)
    {
        var map = heights.Map;
        kit.Clear();
        for (var y = cy0; y < Math.Min(cy0 + ChunkSize, map.Height); y++)
        for (var x = cx0; x < Math.Min(cx0 + ChunkSize, map.Width); x++)
        {
            var h00 = heights.Corner(x, y);
            var h10 = heights.Corner(x + 1, y);
            var h01 = heights.Corner(x, y + 1);
            var h11 = heights.Corner(x + 1, y + 1);
            if (h00 <= DeepFloor + 0.01f && h10 <= DeepFloor + 0.01f && h01 <= DeepFloor + 0.01f && h11 <= DeepFloor + 0.01f) continue;
            var color = heights.TileColor(x, y, clearedForest?.Invoke(map.Index(x, y)) ?? false);
            if (map.GetTerrain(x, y) is TerrainType.River or TerrainType.Lake)
            {
                RiverTile(heights, x, y, kit, color);
                continue;
            }
            Vector3 a = new(x, h00, y), b = new(x + 1, h10, y), c = new(x + 1, h11, y + 1), d = new(x, h01, y + 1);
            // Alternate the diagonal so slopes look less regular.
            if (((x + y) & 1) == 0)
            {
                kit.TriFacing(a, b, c, color, Vector3.Up);
                kit.TriFacing(a, c, d, color.Darkened(0.02f), Vector3.Up);
            }
            else
            {
                kit.TriFacing(a, b, d, color, Vector3.Up);
                kit.TriFacing(b, c, d, color.Darkened(0.02f), Vector3.Up);
            }
        }
        return kit.VertexCount == 0 ? null : kit.ToMesh(Materials.VertexLit);
    }

    private const float RiverBank = 0.24f;
    private static readonly float[] RiverOffsets = [0f, RiverBank, 1f - RiverBank, 1f];

    /// <summary>DD-016 river tile. Tile corners are shared with the neighbouring land (TerrainHeights), so a
    /// 1-wide river cannot sink by corner averaging. Instead the tile is split into a 3×3 grid: the outer corners
    /// keep the shared heights, the inner ring drops to <see cref="TerrainHeights.RiverBed"/> and so does every
    /// edge vertex towards an open side (river, sea). The result is a channel with sloped banks; the global water
    /// plane fills it, and at the mouth the channel opens into the already lowered coastal corners.</summary>
    /// DD-017: lake tiles use the same mesh (open towards lake, river and sea), so a lake and its outflow form one
    /// water body. A river head at a mountain (<see cref="TerrainHeights.SpringSide"/>) opens towards the rock too;
    /// the gap to the rock tile's straight edge is closed by a wet rock face with a small waterfall.
    private static void RiverTile(TerrainHeights heights, int x, int y, MeshKit kit, Color bank)
    {
        var bed = Core.Palette.RiverBed;
        var spring = heights.SpringSide(x, y);
        var openN = spring == 0 || heights.RiverOpen(x, y - 1);
        var openE = spring == 1 || heights.RiverOpen(x + 1, y);
        var openS = spring == 2 || heights.RiverOpen(x, y + 1);
        var openW = spring == 3 || heights.RiverOpen(x - 1, y);
        if (spring >= 0) bank = bank.Lerp(Core.Palette.SpringRock, 0.5f);
        float c00 = heights.Corner(x, y), c10 = heights.Corner(x + 1, y), c01 = heights.Corner(x, y + 1), c11 = heights.Corner(x + 1, y + 1);
        Span<Vector3> v = stackalloc Vector3[16];
        for (var j = 0; j < 4; j++)
        for (var i = 0; i < 4; i++)
        {
            float u = RiverOffsets[i], w = RiverOffsets[j];
            var outerI = i is 0 or 3;
            var outerJ = j is 0 or 3;
            float h;
            if (outerI && outerJ) h = j == 0 ? (i == 0 ? c00 : c10) : (i == 0 ? c01 : c11);
            else if (!outerI && !outerJ) h = TerrainHeights.RiverBed;
            else if (j == 0) h = openN ? TerrainHeights.RiverBed : Mathf.Lerp(c00, c10, u);
            else if (j == 3) h = openS ? TerrainHeights.RiverBed : Mathf.Lerp(c01, c11, u);
            else if (i == 0) h = openW ? TerrainHeights.RiverBed : Mathf.Lerp(c00, c01, w);
            else h = openE ? TerrainHeights.RiverBed : Mathf.Lerp(c10, c11, w);
            v[j * 4 + i] = new Vector3(x + u, h, y + w);
        }
        for (var j = 0; j < 3; j++)
        for (var i = 0; i < 3; i++)
        {
            Vector3 a = v[j * 4 + i], b = v[j * 4 + i + 1], c = v[(j + 1) * 4 + i + 1], d = v[(j + 1) * 4 + i];
            // Split along the diagonal with the smaller height difference so banks round off at corners.
            if (Mathf.Abs(a.Y - c.Y) <= Mathf.Abs(b.Y - d.Y))
            {
                kit.TriFacing(a, b, c, Shade(a, b, c), Vector3.Up);
                kit.TriFacing(a, c, d, Shade(a, c, d), Vector3.Up);
            }
            else
            {
                kit.TriFacing(a, b, d, Shade(a, b, d), Vector3.Up);
                kit.TriFacing(b, c, d, Shade(b, c, d), Vector3.Up);
            }
        }

        if (spring >= 0) SpringFace(v, spring, kit);

        Color Shade(Vector3 p, Vector3 q, Vector3 r)
        {
            var low = Mathf.Max(p.Y, Mathf.Max(q.Y, r.Y)) <= TerrainHeights.RiverBed + 0.01f;
            return low ? bed : bank.Darkened(0.05f);
        }
    }

    /// <summary>Closes the spring edge: the rock tile ends in a straight edge between the two shared corners, the
    /// river tile's edge dips to the bed in between. The quad between them becomes a wet rock face, with a thin
    /// foam strip in front of it as the spring's waterfall.</summary>
    private static void SpringFace(Span<Vector3> v, int side, MeshKit kit)
    {
        // Edge vertices from one corner to the other, and the direction from the rock into the river tile.
        Span<int> idx = stackalloc int[4];
        Vector3 inward;
        switch (side)
        {
            case 0: idx[0] = 0; idx[1] = 1; idx[2] = 2; idx[3] = 3; inward = Vector3.Back; break;
            case 1: idx[0] = 3; idx[1] = 7; idx[2] = 11; idx[3] = 15; inward = Vector3.Left; break;
            case 2: idx[0] = 12; idx[1] = 13; idx[2] = 14; idx[3] = 15; inward = Vector3.Forward; break;
            default: idx[0] = 0; idx[1] = 4; idx[2] = 8; idx[3] = 12; inward = Vector3.Right; break;
        }
        Vector3 a = v[idx[0]], b = v[idx[1]], c = v[idx[2]], d = v[idx[3]];
        var rock = Core.Palette.SpringRock;
        kit.TriFacing(a, b, c, rock, inward);
        kit.TriFacing(a, c, d, rock.Darkened(0.06f), inward);

        // Waterfall: a narrow sheet from just below the rim down to the water surface.
        var rim = Mathf.Min(a.Y, d.Y) - 0.02f;
        if (rim <= TerrainHeights.WaterLevel + 0.04f) return;
        var off = inward * 0.02f;
        var l = a.Lerp(d, 0.36f) + off;
        var r = a.Lerp(d, 0.64f) + off;
        var foam = Core.Palette.SpringFoam;
        const float surface = TerrainHeights.WaterLevel + 0.012f;
        kit.QuadFacing(new Vector3(l.X, rim, l.Z), new Vector3(r.X, rim, r.Z),
            new Vector3(r.X, surface, r.Z) + off * 3f, new Vector3(l.X, surface, l.Z) + off * 3f, foam, inward);
        // Foam pool where the fall meets the water.
        var l2 = l + off * 3f;
        var r2 = r + off * 3f;
        var far = inward * 0.22f;
        kit.QuadFacing(new Vector3(l2.X, surface, l2.Z) - far * 0.3f, new Vector3(r2.X, surface, r2.Z) - far * 0.3f,
            new Vector3(r2.X, surface, r2.Z) + far, new Vector3(l2.X, surface, l2.Z) + far, foam.Darkened(0.08f), Vector3.Up);
    }

    /// <summary>Deep seabed far below the water surface, well beyond the map so the horizon stays water.</summary>
    public static MeshInstance3D BuildSeabed(TileMap map, MeshKit kit)
    {
        kit.Clear();
        const float margin = 400f;
        kit.QuadFacing(new Vector3(-margin, DeepFloor - 0.01f, -margin), new Vector3(map.Width + margin, DeepFloor - 0.01f, -margin),
            new Vector3(map.Width + margin, DeepFloor - 0.01f, map.Height + margin), new Vector3(-margin, DeepFloor - 0.01f, map.Height + margin),
            Core.Palette.SeabedDeep, Vector3.Up);
        return new MeshInstance3D { Name = "Seabed", Mesh = kit.ToMesh(Materials.VertexLit), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    public static MeshInstance3D BuildWater(TileMap map)
    {
        var shader = new Shader { Code = WaterShader };
        var material = new ShaderMaterial { Shader = shader };
        const float margin = 400f;
        var plane = new PlaneMesh
        {
            Size = new Vector2(map.Width + margin * 2, map.Height + margin * 2),
            SubdivideWidth = 0,
            SubdivideDepth = 0,
        };
        return new MeshInstance3D
        {
            Name = "Water",
            Mesh = plane,
            MaterialOverride = material,
            Position = new Vector3(map.Width / 2f, TerrainHeights.WaterLevel, map.Height / 2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private const string WaterShader = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_opaque, cull_back, specular_schlick_ggx;

        uniform vec4 water_color : source_color = vec4(0.16, 0.42, 0.52, 1.0);
        uniform vec4 crest_color : source_color = vec4(0.55, 0.78, 0.80, 1.0);
        uniform float alpha = 0.72;

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        float wave(vec2 p, float t) {
            return sin(p.x * 0.85 + t * 0.9) * 0.5
                 + sin(p.y * 1.25 - t * 0.7) * 0.5
                 + sin((p.x + p.y) * 2.3 + t * 1.6) * 0.22
                 + sin((p.x - p.y) * 3.7 - t * 2.1) * 0.12;
        }

        void fragment() {
            vec2 p = world_pos.xz;
            float t = TIME;
            float e = 0.08;
            float h = wave(p, t);
            float hx = wave(p + vec2(e, 0.0), t);
            float hz = wave(p + vec2(0.0, e), t);
            vec3 n = normalize(vec3(-(hx - h) / e * 0.05, 1.0, -(hz - h) / e * 0.05));
            NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
            float crest = smoothstep(0.85, 1.25, h);
            ALBEDO = mix(water_color.rgb, crest_color.rgb, crest * 0.35);
            ROUGHNESS = 0.18;
            SPECULAR = 0.45;
            METALLIC = 0.0;
            ALPHA = alpha;
        }
        """;
}
