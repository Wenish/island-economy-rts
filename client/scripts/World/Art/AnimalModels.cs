using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public enum Species { Sheep, Cow }

/// <summary>Sheep and cows as toy animals: round body, big head, short legs. Everything faces +Z with the feet at y = 0.
/// Body, head and leg are separate meshes, head and leg with their joint in the origin, so that <see cref="HerdRenderer"/>
/// can move them. Guide: <c>docs/art-direction/asset-production-guide.md</c>.</summary>
public static class AnimalModels
{
    /// <summary>Where the moving parts sit and how far they reach. <paramref name="Head"/> and <paramref name="Graze"/> are
    /// the neck joint with the head up and with the mouth in the grass, <paramref name="Nod"/> the turn of the head then.</summary>
    public readonly record struct Joints(Vector3 Head, Vector3 Graze, float Nod, float Hip, float HipX, float HipZ, float Length);

    private static readonly Joints SheepJoints = new(new Vector3(0, 0.170f, 0.095f), new Vector3(0, 0.115f, 0.118f), 0.85f, 0.090f, 0.046f, 0.062f, 0.32f);
    private static readonly Joints CowJoints = new(new Vector3(0, 0.255f, 0.150f), new Vector3(0, 0.165f, 0.185f), 1.00f, 0.135f, 0.062f, 0.112f, 0.48f);

    public static Joints Of(Species species) => species == Species.Sheep ? SheepJoints : CowJoints;

    /// <summary>Different meshes per species. White sheep also differ by the tint of the instance.</summary>
    public static int Coats(Species species) => species == Species.Sheep ? SheepCoats.Length : CowCoats.Length;

    public const int BlackSheep = 1;
    /// <summary>Index into the cow coats. <see cref="DraughtOx"/> also pulls at the mill of a farm.</summary>
    public const int BrownCow = 0, LightCow = 1, DraughtOx = 2, BlackCowWhitePatches = 3, WhiteCowBlackPatches = 4;

    private static readonly (Paint Wool, Paint Face)[] SheepCoats = [(S.Fleece, S.SheepFace), (S.BlackFleece, S.BlackSheepFace)];

    /// <summary>Coat and patches.</summary>
    private static readonly (Paint Coat, Paint? Patch)[] CowCoats =
    [
        (S.Cow, S.Bone), (S.Bone.Darkened(0.09f), S.Cow.Darkened(0.12f)), (S.Cow.Darkened(0.12f), null),
        (S.BlackCow, S.Bone), (S.Bone, S.BlackCow),
    ];

    private static readonly Dictionary<(Species, int, int), ArrayMesh> Cache = new();

    public static ArrayMesh Body(Species species, int coat) => Get(species, coat, 0, b => { if (species == Species.Sheep) SheepBody(b, SheepCoats[coat].Wool); else CowBody(b, CowCoats[coat].Coat, CowCoats[coat].Patch); });
    /// <summary>What is left of a sheep under its fleece, which is <see cref="Body"/> (DD-124).</summary>
    public static ArrayMesh ShornBody(int coat) => Get(Species.Sheep, coat, 3, b => SheepShorn(b, SheepCoats[coat].Wool));
    /// <summary>Middle of the fleece, it shrinks towards this point.</summary>
    public static readonly Vector3 FleeceCore = new(0, 0.140f, -0.005f);
    public static ArrayMesh Head(Species species, int coat) => Get(species, coat, 1, b => { if (species == Species.Sheep) SheepHead(b, SheepCoats[coat].Wool, SheepCoats[coat].Face); else CowHead(b, CowCoats[coat].Coat, CowCoats[coat].Patch); });
    public static ArrayMesh Leg(Species species, int coat) => Get(species, coat, 2, b => { if (species == Species.Sheep) SheepLeg(b, SheepCoats[coat].Face); else CowLeg(b, CowCoats[coat].Coat); });

    private static ArrayMesh Get(Species species, int coat, int part, Action<BuildingKit> build)
    {
        if (Cache.TryGetValue((species, coat, part), out var mesh)) return mesh;
        var kit = new BuildingKit(1, 1, 0);
        build(kit);
        return Cache[(species, coat, part)] = kit.M.ToMesh(Materials.Creature);
    }

    // ---------------------------------------------------------------- sheep

    private static void SheepBody(BuildingKit b, Paint wool)
    {
        // All locks share one core: the light sees a single ball, the outline stays bumpy.
        var core = new Vector3(0, 0.125f, -0.005f);
        b.M.Lump(new Vector3(0, 0.145f, -0.005f), new Vector3(0.092f, 0.078f, 0.122f), wool, 1, 0.05f, 3, core);
        (float X, float Y, float Z, float R)[] locks =
        [
            (0, 0.196f, 0.062f, 0.052f), (0.030f, 0.208f, -0.008f, 0.054f), (-0.030f, 0.204f, -0.030f, 0.052f), (0, 0.190f, -0.082f, 0.052f),
            (0.072f, 0.158f, 0.052f, 0.050f), (0.078f, 0.150f, -0.040f, 0.054f), (-0.072f, 0.158f, 0.048f, 0.050f), (-0.078f, 0.150f, -0.044f, 0.054f),
            (0.040f, 0.150f, -0.108f, 0.046f), (-0.040f, 0.150f, -0.108f, 0.046f), (0.034f, 0.140f, 0.102f, 0.044f), (-0.034f, 0.140f, 0.102f, 0.044f),
        ];
        for (var i = 0; i < locks.Length; i++)
        {
            var (x, y, z, r) = locks[i];
            b.M.Lump(new Vector3(x, y, z), new Vector3(r, r * 0.92f, r), wool, 0, 0.06f, i + 5, core);
        }
        b.M.Lump(new Vector3(0, 0.158f, -0.150f), new Vector3(0.022f, 0.030f, 0.026f), wool, 0, 0.05f, 2, core); // tail
    }

    private static void SheepShorn(BuildingKit b, Paint wool)
    {
        var skin = wool.On(Surface.Plain).Lerp(S.Muzzle.Color, 0.35f);
        b.M.Lump(new Vector3(0, 0.140f, 0), new Vector3(0.054f, 0.054f, 0.112f), skin, 1, 0f);
        b.M.Lump(new Vector3(0, 0.146f, 0.066f), new Vector3(0.055f, 0.058f, 0.054f), skin, 1, 0f); // shoulders
        b.M.Lump(new Vector3(0, 0.146f, -0.070f), new Vector3(0.056f, 0.056f, 0.052f), skin, 1, 0f); // hips
        b.Strut(new Vector3(0, 0.165f, -0.115f), new Vector3(0, 0.120f, -0.142f), 0.018f, skin.Darkened(0.06f)); // tail
    }

    private static void SheepHead(BuildingKit b, Paint wool, Paint face)
    {
        b.M.Lump(new Vector3(0, 0.022f, 0.058f), new Vector3(0.040f, 0.042f, 0.052f), face, 1, 0f);
        b.M.Lump(new Vector3(0, 0.008f, 0.098f), new Vector3(0.027f, 0.024f, 0.024f), face.Lightened(0.10f), 0, 0f);
        var core = new Vector3(0, 0.030f, 0.030f);
        b.M.Lump(new Vector3(0, 0.058f, 0.036f), new Vector3(0.040f, 0.030f, 0.038f), wool, 0, 0.05f, 4, core); // cap
        b.M.Lump(new Vector3(0, 0.020f, 0.004f), new Vector3(0.046f, 0.046f, 0.034f), wool, 0, 0.05f, 6, core); // collar
        foreach (var s in new[] { -1f, 1f })
        {
            b.Strut(new Vector3(s * 0.030f, 0.036f, 0.046f), new Vector3(s * 0.074f, 0.018f, 0.040f), 0.022f, face.Darkened(0.10f)); // ear
            b.M.Box(new Vector3(s * 0.027f, 0.026f, 0.090f), new Vector3(0.012f, 0.014f, 0.012f), S.Bone); // eye
        }
    }

    private static void SheepLeg(BuildingKit b, Paint face) =>
        b.M.TaperedBox(new Vector3(0, -0.092f, 0), new Vector2(0.026f, 0.030f), new Vector2(0.030f, 0.030f), 0.110f, face.Darkened(0.08f));

    // ---------------------------------------------------------------- cow

    private static void CowBody(BuildingKit b, Paint coat, Paint? patch)
    {
        var core = new Vector3(0, 0.200f, 0);
        b.M.Lump(new Vector3(0, 0.205f, 0), new Vector3(0.104f, 0.098f, 0.178f), coat, 1, 0.02f, 1, core);
        b.M.Lump(new Vector3(0, 0.215f, 0.088f), new Vector3(0.098f, 0.098f, 0.090f), coat, 1, 0.02f, 2, core); // shoulders
        b.M.Lump(new Vector3(0, 0.215f, -0.096f), new Vector3(0.100f, 0.096f, 0.088f), coat, 1, 0.02f, 3, core); // hips
        if (patch is { } p)
        {
            b.M.Lump(new Vector3(0.034f, 0.232f, -0.055f), new Vector3(0.078f, 0.084f, 0.078f), p, 1, 0.05f, 4, core);
            b.M.Lump(new Vector3(-0.044f, 0.226f, 0.066f), new Vector3(0.068f, 0.080f, 0.066f), p, 1, 0.05f, 5, core);
        }
        b.M.Lump(new Vector3(0, 0.122f, -0.070f), new Vector3(0.040f, 0.030f, 0.044f), S.Muzzle, 0, 0f); // udder
        b.Strut(new Vector3(0, 0.275f, -0.168f), new Vector3(0, 0.130f, -0.202f), 0.020f, coat.Darkened(0.10f));
        b.M.Lump(new Vector3(0, 0.112f, -0.205f), new Vector3(0.019f, 0.032f, 0.019f), S.Trousers, 0, 0f);
    }

    private static void CowHead(BuildingKit b, Paint coat, Paint? patch)
    {
        b.Strut(new Vector3(0, -0.028f, -0.030f), new Vector3(0, 0.018f, 0.060f), 0.092f, coat); // neck
        b.M.Lump(new Vector3(0, 0.030f, 0.076f), new Vector3(0.062f, 0.060f, 0.066f), coat, 1, 0f);
        b.M.Lump(new Vector3(0, 0.050f, 0.090f), new Vector3(0.026f, 0.044f, 0.057f), patch ?? coat.Lightened(0.12f), 0, 0f); // blaze
        b.M.Lump(new Vector3(0, 0.002f, 0.132f), new Vector3(0.050f, 0.040f, 0.036f), S.Muzzle, 1, 0f);
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.020f, 0.000f, 0.164f), new Vector3(0.011f, 0.011f, 0.008f), S.Trousers); // nostril
            b.M.Box(new Vector3(s * 0.045f, 0.040f, 0.116f), new Vector3(0.018f, 0.022f, 0.014f), S.Coal.On(Surface.Plain)); // eye
            b.Strut(new Vector3(s * 0.045f, 0.060f, 0.050f), new Vector3(s * 0.108f, 0.048f, 0.044f), 0.032f, coat.Darkened(0.12f)); // ear
            b.Strut(new Vector3(s * 0.030f, 0.080f, 0.060f), new Vector3(s * 0.052f, 0.112f, 0.064f), 0.014f, S.Bone.Darkened(0.12f)); // horn
        }
    }

    private static void CowLeg(BuildingKit b, Paint coat)
    {
        b.M.TaperedBox(new Vector3(0, -0.110f, 0), new Vector2(0.040f, 0.042f), new Vector2(0.050f, 0.056f), 0.140f, coat.Darkened(0.06f));
        b.M.Box(new Vector3(0, -0.138f, 0.002f), new Vector3(0.044f, 0.036f, 0.048f), S.Trousers);
    }

    /// <summary>All parts in one mesh, for a cow that belongs to a building.</summary>
    internal static void StandingCow(BuildingKit b, int coat, bool grazing)
    {
        var (paint, patch) = CowCoats[coat];
        CowBody(b, paint, patch);
        foreach (var (x, z) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
            b.At(new Vector3(x * CowJoints.HipX, CowJoints.Hip, z * CowJoints.HipZ), 0f, () => CowLeg(b, paint));
        b.M.Placed(new Transform3D(new Basis(Vector3.Right, grazing ? CowJoints.Nod : 0f), grazing ? CowJoints.Graze : CowJoints.Head), () => CowHead(b, paint, patch));
    }
}
