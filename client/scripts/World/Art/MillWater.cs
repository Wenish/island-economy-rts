using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Water at the wheel of a water mill (DD-175), one mesh for all mills: sheets that run off the paddles, drops, splashes and a little mist
/// (<c>mill_spray.gdshader</c>), and the foam on the river (<c>mill_wake.gdshader</c>). The shaders do all the moving, in step with the
/// wheel (<see cref="MillWheel"/>).</summary>
public static class MillWater
{
    // Must equal the kinds in mill_spray.gdshader.
    private const int TipSheet = 0, InnerSheet = 1, Drip = 2, Entry = 3, Exit = 4, Mist = 5;
    private const int SheetSteps = 9;

    private static ArrayMesh? _mesh;
    public static ArrayMesh Mesh => _mesh ??= Build();

    internal static ShaderMaterial NewMaterial(string shader, int priority)
    {
        var m = S.NewMaterial(shader);
        m.SetShaderParameter("hub", BuildingModels.MillHub);
        m.SetShaderParameter("radius", BuildingModels.MillRadius);
        m.SetShaderParameter("width", BuildingModels.MillWidth);
        m.SetShaderParameter("paddles", (float)BuildingModels.MillPaddles);
        m.SetShaderParameter("c_mist", S.Foam);
        m.SetShaderParameter("c_shade", S.MistShade);
        m.SetShaderParameter("c_water", S.WaterStroke);
        m.SetShaderParameter("c_foam", S.Foam);
        m.RenderPriority = priority;
        return m;
    }

    private static ArrayMesh Build()
    {
        List<Vector3> at = [], normals = [];
        List<Vector2> uv = [], uv2 = [];
        void Add(Vector3 v, Vector3 n, Vector2 a, Vector2 b)
        {
            at.Add(v);
            normals.Add(n);
            uv.Add(a);
            uv2.Add(b);
        }

        // Sheets: UV = across the paddle and along the way of the water, UV2 = kind and number of the paddle.
        for (var i = 0; i < BuildingModels.MillPaddles; i++)
            foreach (var kind in new[] { TipSheet, InnerSheet })
                for (var k = 0; k < SheetSteps; k++)
                    foreach (var (x, y) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
                        Add(Vector3.Zero, Vector3.Back, new Vector2(x, (k + y) / (float)SheetSteps), new Vector2(kind, i));

        // Lumps: UV = phase and seed, UV2 = kind and rank.
        foreach (var (kind, count, detail, size) in new[]
        {
            (Drip, 72, 0, new Vector3(1f, 1f, 1f)), (Entry, 54, 0, new Vector3(1f, 1f, 1f)), (Exit, 30, 0, new Vector3(1f, 1f, 1f)), (Mist, 9, 1, new Vector3(1f, 0.8f, 1f)),
        })
        {
            var kit = new MeshKit();
            kit.Lump(Vector3.Zero, size, Colors.White, detail, 0.08f, 4);
            var arrays = kit.ToMesh(null).SurfaceGetArrays(0);
            var (v, n) = (arrays[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array(), arrays[(int)Godot.Mesh.ArrayType.Normal].AsVector3Array());
            var index = arrays[(int)Godot.Mesh.ArrayType.Index].AsInt32Array();
            for (var p = 0; p < count; p++)
            {
                // Uneven gaps: no regular beat.
                var data = new Vector2((p + 0.7f * TerrainHeights.Hash01(p, kind, 72)) / count, TerrainHeights.Hash01(p, kind, 73));
                var rank = new Vector2(kind, TerrainHeights.Hash01(p, kind, 74));
                if (index.Length > 0) foreach (var j in index) Add(v[j], n[j], data, rank);
                else for (var j = 0; j < v.Length; j++) Add(v[j], n[j], data, rank);
            }
        }
        var mesh = new ArrayMesh();
        Commit(mesh, Materials.MillSpray);

        // The river in front of the mill, one tile wide and two long. Its height comes from the shader.
        foreach (var (x, z) in new[] { (-1f, 0f), (1f, 0f), (1f, 1f), (-1f, 0f), (1f, 1f), (-1f, 1f) }) Add(new Vector3(x, 0, z), Vector3.Up, Vector2.Zero, Vector2.Zero);
        Commit(mesh, Materials.MillWake);
        mesh.CustomAabb = new Aabb(new Vector3(-1.2f, -0.8f, -0.1f), new Vector3(2.4f, 1.9f, 1.3f));
        return mesh;

        void Commit(ArrayMesh mesh, Material material)
        {
            var data = new Godot.Collections.Array();
            data.Resize((int)Godot.Mesh.ArrayType.Max);
            data[(int)Godot.Mesh.ArrayType.Vertex] = at.ToArray();
            data[(int)Godot.Mesh.ArrayType.Normal] = normals.ToArray();
            data[(int)Godot.Mesh.ArrayType.TexUV] = uv.ToArray();
            data[(int)Godot.Mesh.ArrayType.TexUV2] = uv2.ToArray();
            mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, data);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            at.Clear();
            normals.Clear();
            uv.Clear();
            uv2.Clear();
        }
    }
}
