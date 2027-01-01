using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Mist and flying drops at the foot of all waterfalls (<see cref="WaterfallMeshes"/>). One MultiMesh per part of the map, filled once: the shader
/// does all the moving, so they cost no script time. They shrink away with the smoke while zooming out (<see cref="ViewDetail.Smoke"/>).</summary>
public sealed partial class WaterfallMist : Node3D
{
    private const int Chunk = 32, Lumps = 17, Drops = 34;

    public void Initialize(TerrainHeights heights, List<WaterfallMeshes.Fall> falls)
    {
        var k = new MeshKit();
        k.Lump(Vector3.Zero, new Vector3(0.155f, 0.125f, 0.155f), Colors.White, 1, 0.08f, 4);
        var chunks = new InstanceChunks(this, "Mist", k.ToMesh(Materials.WaterfallMist), heights.Width, Chunk, node =>
        {
            node.Multimesh.UseColors = true;
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            // The shader moves the lumps away from their instance position.
            node.ExtraCullMargin = 2f;
        });
        foreach (var group in falls.GroupBy(f => chunks.ChunkOf(Mathf.FloorToInt(f.Foot.X), Mathf.FloorToInt(f.Foot.Z))))
        {
            var list = group.ToList();
            if (chunks.Resize(group.Key, list.Count * (Lumps + Drops)) is not { } mm) continue;
            var n = 0;
            foreach (var fall in list)
            {
                var at = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(fall.Out.X, fall.Out.Z)), fall.Foot);
                for (var i = 0; i < Lumps + Drops; i++)
                {
                    var drop = i >= Lumps;
                    var (number, count) = drop ? (i - Lumps, Drops) : (i, Lumps);
                    // Uneven gaps: no regular beat.
                    var phase = (number + 0.7f * TerrainHeights.Hash01((int)(fall.Seed * 99f), i, 62)) / count;
                    mm.SetInstanceTransform(n, at);
                    mm.SetInstanceColor(n, new Color(fall.Drop, fall.Sea ? 1f : 0f, 0f));
                    mm.SetInstanceCustomData(n++, new Color(phase, drop ? 1f : 0f, TerrainHeights.Hash01((int)(fall.Seed * 99f), i, 63), fall.Half));
                }
            }
        }
    }

    public override void _Process(double delta) => Visible = !ViewDetail.Smoke.Gone;
}
