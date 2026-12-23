using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Cached building meshes per content visual id; the models are in <see cref="BuildingModels"/>. Meshes are centred on
/// the unrotated footprint (W tiles along X, H tiles along Z), ground at y = 0. Surface 0 = painted colours, surface 1
/// (optional) = player accent (flags, awnings) coloured by a per-player material override.</summary>
public static class BuildingMeshFactory
{
    public const int AccentSurface = 1;
    /// <summary>Visual id of a burned-down building (DD-049); the mesh is built for the footprint size.</summary>
    public const string RuinVisualId = "ruin";
    internal static readonly Color Gold = new(0.95f, 0.78f, 0.22f);

    private static readonly Dictionary<string, ArrayMesh> Cache = new(StringComparer.Ordinal);
    private static readonly Dictionary<ArrayMesh, (Vector3 At, SmokeKind Kind)[]> SmokePoints = new();

    /// <summary>Look of a building at a position: neighbours of the same type differ, reloading does not change it.</summary>
    public static int VariantAt(string visualId, int x, int y) => (int)(TerrainHeights.Hash01(x, y, 61) * BuildingModels.Variants(visualId));

    /// <summary>Chimneys and fires of a building mesh in model space (smoke effect).</summary>
    public static IReadOnlyList<(Vector3 At, SmokeKind Kind)> SmokeOf(ArrayMesh mesh) => SmokePoints.TryGetValue(mesh, out var points) ? points : [];

    public static bool HasAccent(ArrayMesh mesh) => mesh.GetSurfaceCount() > AccentSurface;

    public static ArrayMesh Get(string visualId, int width, int height, int variant = 0)
    {
        var key = $"{visualId}:{width}x{height}:{variant}";
        if (Cache.TryGetValue(key, out var mesh)) return mesh;
        var kit = BuildingModels.Has(visualId) ? BuildingModels.Build(visualId, width, height, variant) : Placeholder(visualId, width, height);
        mesh = new ArrayMesh();
        kit.M.CommitTo(mesh, Materials.Painted);
        if (kit.A.VertexCount > 0) kit.A.CommitTo(mesh, Materials.AccentDefault);
        if (kit.M.Smoke.Count > 0) SmokePoints[mesh] = kit.M.Smoke.ToArray();
        Cache[key] = mesh;
        return mesh;
    }

    /// <summary>Plain house for content without a model yet, so new buildings stay playable.</summary>
    private static BuildingKit Placeholder(string visualId, int width, int height)
    {
        GD.PushWarning($"No building model for '{visualId}'");
        var kit = new BuildingKit(width, height, 0);
        kit.AddHouse(Vector3.Zero, width * 0.7f, height * 0.6f, 0.5f, 0.5f, ArtStyle.PlasterWarm, ArtStyle.RoofTile, true, ArtStyle.PlasterWarm, 0.08f, 0.1f);
        return kit;
    }

    /// <summary>Client visual id of a building definition. Pirate (DD-069) and native buildings (DD-083) borrow player visual
    /// ids in content, the client draws its own models for them.</summary>
    public static string VisualIdFor(Simulation.Content.BuildingDefinition def) => def.FactionOnly switch
    {
        "pirates" => "pirate:" + def.Id,
        "natives" => "native:" + def.Id,
        _ => def.VisualId,
    };
}
