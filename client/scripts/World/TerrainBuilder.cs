using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Builds the static terrain: chunked flat-shaded height-field meshes (land, beaches, seabed near
/// the coast) plus one deep seabed plane. Built once per match (terrain never changes in 0.0.1).</summary>
public static class TerrainBuilder
{
    public const int ChunkSize = 32;
    private const float DeepFloor = -0.95f;

    public static Node3D Build(TerrainHeights heights)
    {
        var root = new Node3D { Name = "Terrain" };
        var map = heights.Map;
        var kit = new MeshKit();
        for (var cy0 = 0; cy0 < map.Height; cy0 += ChunkSize)
        for (var cx0 = 0; cx0 < map.Width; cx0 += ChunkSize)
        {
            kit.Clear();
            for (var y = cy0; y < Math.Min(cy0 + ChunkSize, map.Height); y++)
            for (var x = cx0; x < Math.Min(cx0 + ChunkSize, map.Width); x++)
            {
                var h00 = heights.Corner(x, y);
                var h10 = heights.Corner(x + 1, y);
                var h01 = heights.Corner(x, y + 1);
                var h11 = heights.Corner(x + 1, y + 1);
                if (h00 <= DeepFloor + 0.01f && h10 <= DeepFloor + 0.01f && h01 <= DeepFloor + 0.01f && h11 <= DeepFloor + 0.01f) continue;
                var color = heights.TileColor(x, y);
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
            if (kit.VertexCount == 0) continue;
            root.AddChild(new MeshInstance3D
            {
                Name = $"Chunk_{cx0}_{cy0}",
                Mesh = kit.ToMesh(Materials.VertexLit),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        // Deep seabed far below the water surface, well beyond the map so the horizon stays water.
        kit.Clear();
        const float margin = 400f;
        kit.QuadFacing(new Vector3(-margin, DeepFloor - 0.01f, -margin), new Vector3(map.Width + margin, DeepFloor - 0.01f, -margin),
            new Vector3(map.Width + margin, DeepFloor - 0.01f, map.Height + margin), new Vector3(-margin, DeepFloor - 0.01f, map.Height + margin),
            Core.Palette.SeabedDeep, Vector3.Up);
        root.AddChild(new MeshInstance3D { Name = "Seabed", Mesh = kit.ToMesh(Materials.VertexLit), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return root;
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
