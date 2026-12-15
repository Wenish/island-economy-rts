using Godot;
using P = IslandEconomyRTS.Client.Core.Palette;

namespace IslandEconomyRTS.Client.World;

/// <summary>Small shared meshes for MultiMesh scatter (trees, rocks, road pieces) and ships.</summary>
public static class ScatterMeshes
{
    private static ArrayMesh? _conifer, _broadleaf, _rock, _roadPatch, _ship;

    public static ArrayMesh Conifer => _conifer ??= BuildConifer();
    public static ArrayMesh Broadleaf => _broadleaf ??= BuildBroadleaf();
    public static ArrayMesh Rock => _rock ??= BuildRock();
    /// <summary>Unit road patch 1×1 (scaled per instance), top at y = 0.</summary>
    public static ArrayMesh RoadPatch => _roadPatch ??= BuildRoadPatch();
    /// <summary>Small trading ship facing +X; surface 1 = sails (player colour).</summary>
    public static ArrayMesh Ship => _ship ??= BuildShip();

    private static ArrayMesh BuildConifer()
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 0.06f, 0.25f, P.TimberDark, 5);
        k.Cylinder(new Vector3(0, 0.18f, 0), 0.34f, 0.55f, Colors.White, 7, 0f);
        k.Cylinder(new Vector3(0, 0.48f, 0), 0.25f, 0.48f, Colors.White.Darkened(0.05f), 7, 0f);
        return k.ToMesh(Materials.VertexLit);
    }

    private static ArrayMesh BuildBroadleaf()
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 0.06f, 0.35f, P.TimberDark, 5);
        // Low-poly crown: octahedron-ish blob from two pyramids.
        var c = new Vector3(0, 0.55f, 0);
        k.Pyramid(c, 0.62f, 0.62f, 0.32f, Colors.White);
        k.Pyramid(c, 0.62f, 0.62f, -0.28f, Colors.White.Darkened(0.08f));
        return k.ToMesh(Materials.VertexLit);
    }

    private static ArrayMesh BuildRock()
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 0.42f, 0.32f, P.Rock, 6, 0.22f);
        k.Cylinder(new Vector3(0.15f, 0, 0.12f), 0.22f, 0.45f, P.Rock.Darkened(0.08f), 5, 0.08f);
        return k.ToMesh(Materials.VertexLit);
    }

    private static ArrayMesh BuildRoadPatch()
    {
        var k = new MeshKit();
        k.Box(new Vector3(0, -0.08f, 0), new Vector3(1f, 0.08f, 1f), P.RoadEdge, P.Road);
        return k.ToMesh(Materials.VertexLit);
    }

    private static ArrayMesh BuildShip()
    {
        var hull = new MeshKit();
        var sails = new MeshKit();
        var hc = P.Timber;
        // Hull: box body + tapered bow, raised stern castle.
        hull.Box(new Vector3(-0.15f, -0.18f, 0), new Vector3(1.1f, 0.38f, 0.5f), hc, P.Timber.Lightened(0.15f));
        var interior = new Vector3(0.55f, 0.0f, 0);
        Vector3 b0 = new(0.4f, -0.18f, -0.25f), b1 = new(0.4f, -0.18f, 0.25f), t0 = new(0.4f, 0.2f, -0.25f), t1 = new(0.4f, 0.2f, 0.25f);
        Vector3 tip = new(0.85f, 0.22f, 0), tipLow = new(0.72f, -0.18f, 0);
        hull.Tri(t0, t1, tip, P.Timber.Lightened(0.15f), interior);
        hull.Quad(b0, t0, tip, tipLow, hc, interior);
        hull.Quad(b1, t1, tip, tipLow, hc, interior);
        hull.Tri(b0, b1, tipLow, hc.Darkened(0.3f), interior);
        hull.Box(new Vector3(-0.55f, 0.2f, 0), new Vector3(0.32f, 0.18f, 0.48f), P.TimberDark);
        // Masts and spars
        hull.Cylinder(new Vector3(0.1f, 0.2f, 0), 0.03f, 1.15f, P.TimberDark, 5);
        hull.Cylinder(new Vector3(-0.35f, 0.2f, 0), 0.025f, 0.85f, P.TimberDark, 5);
        hull.Box(new Vector3(0.1f, 1.08f, 0), new Vector3(0.04f, 0.04f, 0.62f), P.TimberDark);
        hull.Box(new Vector3(-0.35f, 0.88f, 0), new Vector3(0.04f, 0.04f, 0.5f), P.TimberDark);
        // Sails (player colour)
        sails.Box(new Vector3(0.12f, 0.5f, 0), new Vector3(0.03f, 0.56f, 0.58f), Colors.White);
        sails.Box(new Vector3(-0.33f, 0.45f, 0), new Vector3(0.03f, 0.42f, 0.46f), Colors.White);
        sails.Tri(new Vector3(0.12f, 1.05f, 0), new Vector3(0.12f, 0.35f, 0), new Vector3(0.75f, 0.25f, 0), Colors.White, new Vector3(0.3f, 0.5f, 0.2f));
        sails.Tri(new Vector3(0.12f, 1.05f, 0), new Vector3(0.12f, 0.35f, 0), new Vector3(0.75f, 0.25f, 0), Colors.White, new Vector3(0.3f, 0.5f, -0.2f));
        var mesh = hull.ToMesh(Materials.VertexLit);
        sails.CommitTo(mesh, new StandardMaterial3D { AlbedoColor = Colors.White });
        return mesh;
    }
}
