using System.Collections.Concurrent;
using Godot;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>Cached building meshes per content visual id; the models are in <see cref="BuildingModels"/>. Meshes are centred on
/// the unrotated footprint (W tiles along X, H tiles along Z), ground at y = 0. Surface 0 = painted colours, surface 1
/// (optional) = player accent (flags, awnings) coloured by a per-player material override.</summary>
public static class BuildingMeshFactory
{
    public const int AccentSurface = 1;
    /// <summary>Visual id of a burned-down building (DD-049); the mesh is built for the footprint size.</summary>
    public const string RuinVisualId = "ruin";
    /// <summary>DD-159: ruins of wall pieces are a breach units walk through, so they are low rubble or broken stakes.</summary>
    public static string RuinIdFor(BuildingDefinition def) => !def.RuinPassable ? RuinVisualId : ShoreDocks.OnTimber(def) ? "ruin_palisade" : "ruin_wall";
    internal static readonly Color Gold = new(0.95f, 0.78f, 0.22f);

    private static readonly Dictionary<Key, ArrayMesh> Cache = new();
    private static readonly Dictionary<ArrayMesh, (Vector3 At, SmokeKind Kind)[]> SmokePoints = new();

    /// <summary>Look of a building (DD-120): random for each one built, but the same for every player and after loading, because the id
    /// comes from the simulation. A residence keeps its id when it moves up or down, every tier draws its own look.</summary>
    public static int VariantOf(string visualId, BuildingState b)
    {
        if (LabVariants.TryGetValue(b.Id, out var forced)) return forced;
        if (visualId == BuildingModels.WaterMillId) return Rivers?.RunsLeft(b.Origin, 2, 2, b.Rotation) == true ? 1 : 0;
        var count = BuildingModels.Variants(visualId);
        return count == 1 ? 0 : (int)(TerrainHeights.Hash01(b.Id, b.Origin.X * 4099 + b.Origin.Y, Salt(visualId)) * count);
    }

    /// <summary>Rivers of the current map, for the wheels of water mills (<see cref="BuildingRenderer.Initialize"/>).</summary>
    public static RiverFlow? Rivers { get; set; }

    /// <summary>Art lab only: chosen looks by building id.</summary>
    internal static Dictionary<int, int> LabVariants { get; } = new();

    /// <summary>Stable number of a visual id (string hash codes differ from process to process).</summary>
    private static int Salt(string visualId)
    {
        var salt = 61;
        foreach (var c in visualId) salt = (salt * 31 + c) & 0xFFFF;
        return salt;
    }

    /// <summary>Chimneys and fires of a building mesh in model space (smoke effect).</summary>
    public static IReadOnlyList<(Vector3 At, SmokeKind Kind)> SmokeOf(ArrayMesh mesh) => SmokePoints.TryGetValue(mesh, out var points) ? points : [];

    public static bool HasAccent(ArrayMesh mesh) => mesh.GetSurfaceCount() > AccentSurface;

    public static ArrayMesh Get(string visualId, int width, int height, int variant = 0)
    {
        var key = new Key(visualId, width, height, variant);
        if (Cache.TryGetValue(key, out var mesh)) return mesh;
        var model = Built(key);
        Prepared.TryRemove(key, out _);
        mesh = new ArrayMesh();
        model.Main?.CommitTo(mesh, visualId == BuildingModels.WaterMillId ? Materials.Mill : Materials.Painted);
        model.Accent?.CommitTo(mesh, Materials.AccentDefault);
        if (model.Smoke.Length > 0) SmokePoints[mesh] = model.Smoke;
        Cache[key] = mesh;
        return mesh;
    }

    private readonly record struct Key(string VisualId, int Width, int Height, int Variant);
    private sealed record Model(MeshKit.Baked? Main, MeshKit.Baked? Accent, (Vector3 At, SmokeKind Kind)[] Smoke);
    private static readonly ConcurrentDictionary<Key, Lazy<Model>> Prepared = new();

    /// <summary>The model of a building without its mesh, from any thread. Whoever asks for one that is just being built waits for it.</summary>
    private static Model Built(Key key) => Prepared.GetOrAdd(key, k => new Lazy<Model>(() =>
    {
        var kit = BuildingModels.Has(k.VisualId) ? BuildingModels.Build(k.VisualId, k.Width, k.Height, k.Variant) : Placeholder(k.VisualId, k.Width, k.Height);
        return new Model(kit.M.Bake(), kit.A.Bake(), kit.M.Smoke.ToArray());
    })).Value;

    /// <summary>Builds the models of a match on all cores before its buildings are shown, then those of everything else that may be
    /// built later in the background. A model takes up to 20 ms, which would be a visible hitch in the match.</summary>
    public static void Prepare(ContentDatabase content, IEnumerable<BuildingState> buildings)
    {
        var now = new HashSet<Key>();
        foreach (var b in buildings)
            if (content.FindBuilding(b.DefId) is { } def)
            {
                var visual = b.IsRuin ? RuinIdFor(def) : VisualIdFor(def);
                now.Add(new Key(visual, def.Footprint.Width, def.Footprint.Height, VariantOf(visual, b)));
            }
        now.RemoveWhere(Cache.ContainsKey);
        Parallel.ForEach(now, key => Built(key));
        var later = new List<Key>();
        foreach (var def in content.Buildings)
        {
            var visual = VisualIdFor(def);
            for (var v = 0; v < BuildingModels.Variants(visual); v++) later.Add(new Key(visual, def.Footprint.Width, def.Footprint.Height, v));
            for (var v = 0; v < BuildingModels.Variants(RuinIdFor(def)); v++) later.Add(new Key(RuinIdFor(def), def.Footprint.Width, def.Footprint.Height, v));
        }
        later.RemoveAll(key => now.Contains(key) || Cache.ContainsKey(key));
        Task.Run(() =>
        {
            foreach (var key in later) Built(key);
        });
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
    public static string VisualIdFor(BuildingDefinition def) => def.FactionOnly switch
    {
        "pirates" => "pirate:" + def.Id,
        "natives" => "native:" + def.Id,
        _ => def.VisualId,
    };
}
