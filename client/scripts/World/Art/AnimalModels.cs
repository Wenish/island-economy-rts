using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public enum Species { Sheep, Cow, Deer, Boar, Dog, Cat }

/// <summary>Sheep, cows, the game of the woods, the dogs of the towns and the cats of the farms as toy animals: round body, big head, short legs. Everything faces +Z with the feet at y = 0.
/// Body, head and leg are separate meshes, head and leg with their joint in the origin, so that <see cref="AnimalBatch"/>
/// can move them. Guide: <c>docs/art-direction/asset-production-guide.md</c>.</summary>
public static class AnimalModels
{
    /// <summary>Where the moving parts sit and how far they reach. <paramref name="Head"/> and <paramref name="Graze"/> are
    /// the neck joint with the head up and with the mouth in the grass, <paramref name="Nod"/> the turn of the head then.</summary>
    public readonly record struct Joints(Vector3 Head, Vector3 Graze, float Nod, float Hip, float HipX, float HipZ, float Length);

    private static readonly Joints SheepJoints = new(new Vector3(0, 0.170f, 0.095f), new Vector3(0, 0.115f, 0.118f), 0.85f, 0.090f, 0.046f, 0.062f, 0.32f);
    private static readonly Joints CowJoints = new(new Vector3(0, 0.255f, 0.150f), new Vector3(0, 0.165f, 0.185f), 1.00f, 0.135f, 0.062f, 0.112f, 0.48f);

    private static readonly Joints DeerJoints = new(new Vector3(0, 0.270f, 0.125f), new Vector3(0, 0.205f, 0.150f), 1.90f, 0.190f, 0.042f, 0.112f, 0.50f);
    private static readonly Joints BoarJoints = new(new Vector3(0, 0.150f, 0.120f), new Vector3(0, 0.122f, 0.130f), 0.50f, 0.085f, 0.046f, 0.088f, 0.44f);
    private static readonly Joints DogJoints = new(new Vector3(0, 0.140f, 0.092f), new Vector3(0, 0.098f, 0.112f), 0.75f, 0.088f, 0.030f, 0.070f, 0.34f);
    private static readonly Joints CatJoints = new(new Vector3(0, 0.108f, 0.078f), new Vector3(0, 0.070f, 0.092f), 0.55f, 0.068f, 0.024f, 0.054f, 0.27f);

    public static Joints Of(Species species) => species switch
    {
        Species.Sheep => SheepJoints, Species.Cow => CowJoints, Species.Deer => DeerJoints, Species.Dog => DogJoints, Species.Cat => CatJoints, _ => BoarJoints,
    };

    /// <summary>Different meshes per species. White sheep also differ by the tint of the instance.</summary>
    public static int Coats(Species species) => species switch
    {
        Species.Sheep => SheepCoats.Length, Species.Cow => CowCoats.Length, Species.Deer => 3, Species.Dog => DogCoats.Length, Species.Cat => CatCoats.Length, _ => 2,
    };

    /// <summary>Coats of the game (DD-163).</summary>
    public const int Hind = 0, Buck = 1, Fawn = 2, Sow = 0, Piglet = 1;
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

    /// <summary>Coat, and the paint of chest, muzzle and tip of the tail (DD-165).</summary>
    private static readonly (Paint Coat, Paint Light)[] DogCoats = [(S.Horse, S.Bone), (S.BlackCow, S.Deer), (S.Bone, S.Cow.Darkened(0.1f)), (S.Hide.On(Surface.Plain), S.Bone)];

    /// <summary>Coat, the paint of chest, muzzle, paws and tip of the tail, and the stripes (DD-178).</summary>
    private static readonly (Paint Coat, Paint Light, Paint? Stripe)[] CatCoats =
        [(S.CatGinger, S.Bone, S.CatGinger.Darkened(0.24f)), (S.CatGrey, S.Bone, S.CatGrey.Darkened(0.30f)), (S.BlackCow, S.Bone, null), (S.Bone, S.CatGinger, null)];

    private static readonly Dictionary<(Species, int, int), ArrayMesh> Cache = new();

    public static ArrayMesh Body(Species species, int coat) => Get(species, coat, 0, b =>
    {
        switch (species)
        {
            case Species.Sheep: SheepBody(b, SheepCoats[coat].Wool); break;
            case Species.Cow: CowBody(b, CowCoats[coat].Coat, CowCoats[coat].Patch); break;
            case Species.Deer: DeerBody(b, coat); break;
            case Species.Dog: DogBody(b, DogCoats[coat].Coat, DogCoats[coat].Light); break;
            case Species.Cat: CatBody(b, CatCoats[coat].Coat, CatCoats[coat].Light, CatCoats[coat].Stripe); break;
            default: BoarBody(b, coat); break;
        }
    });
    /// <summary>What is left of a sheep under its fleece, which is <see cref="Body"/> (DD-124).</summary>
    public static ArrayMesh ShornBody(int coat) => Get(Species.Sheep, coat, 3, b => SheepShorn(b, SheepCoats[coat].Wool));
    /// <summary>A cat curled up asleep, all in one piece (DD-178).</summary>
    public static ArrayMesh CurledCat(int coat) => Get(Species.Cat, coat, 4, b => CatCurled(b, CatCoats[coat].Coat, CatCoats[coat].Light, CatCoats[coat].Stripe));
    /// <summary>Middle of the fleece, it shrinks towards this point.</summary>
    public static readonly Vector3 FleeceCore = new(0, 0.140f, -0.005f);
    public static ArrayMesh Head(Species species, int coat) => Get(species, coat, 1, b =>
    {
        switch (species)
        {
            case Species.Sheep: SheepHead(b, SheepCoats[coat].Wool, SheepCoats[coat].Face); break;
            case Species.Cow: CowHead(b, CowCoats[coat].Coat, CowCoats[coat].Patch); break;
            case Species.Deer: DeerHead(b, coat); break;
            case Species.Dog: DogHead(b, DogCoats[coat].Coat, DogCoats[coat].Light); break;
            case Species.Cat: CatHead(b, CatCoats[coat].Coat, CatCoats[coat].Light); break;
            default: BoarHead(b, coat); break;
        }
    });
    public static ArrayMesh Leg(Species species, int coat) => Get(species, coat, 2, b =>
    {
        switch (species)
        {
            case Species.Sheep: SheepLeg(b, SheepCoats[coat].Face); break;
            case Species.Cow: CowLeg(b, CowCoats[coat].Coat); break;
            case Species.Deer: DeerLeg(b, coat); break;
            case Species.Dog: DogLeg(b, DogCoats[coat].Coat); break;
            case Species.Cat: CatLeg(b, CatCoats[coat].Coat, CatCoats[coat].Light); break;
            default: BoarLeg(b, coat); break;
        }
    });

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

    // ---------------------------------------------------------------- deer

    private static Paint DeerCoat(int coat) => coat switch { Buck => S.Deer.Darkened(0.10f), Fawn => S.Deer.Lightened(0.10f), _ => S.Deer };

    private static void DeerBody(BuildingKit b, int coat)
    {
        var (paint, core) = (DeerCoat(coat), new Vector3(0, 0.225f, 0));
        b.M.Lump(new Vector3(0, 0.232f, 0.004f), new Vector3(0.062f, 0.066f, 0.145f), paint, 1, 0f, 1, core);
        b.M.Lump(new Vector3(0, 0.240f, 0.086f), new Vector3(0.064f, 0.074f, 0.070f), paint, 1, 0f, 2, core); // shoulders
        b.M.Lump(new Vector3(0, 0.244f, -0.092f), new Vector3(0.068f, 0.074f, 0.074f), paint, 1, 0f, 3, core); // hips
        b.M.Lump(new Vector3(0, 0.192f, 0.004f), new Vector3(0.044f, 0.036f, 0.108f), S.DeerBelly, 0, 0f);
        // The white rump is what one sees of a deer that runs away.
        b.M.Lump(new Vector3(0, 0.246f, -0.146f), new Vector3(0.044f, 0.046f, 0.026f), S.Bone, 0, 0f);
        b.Strut(new Vector3(0, 0.285f, -0.150f), new Vector3(0, 0.250f, -0.186f), 0.022f, paint.Darkened(0.12f)); // tail
        if (coat != Fawn) return;
        foreach (var (x, y, z) in new[] { (0.050f, 0.276f, 0.040f), (0.054f, 0.272f, -0.020f), (0.052f, 0.284f, -0.080f), (0.030f, 0.298f, 0.010f), (0.030f, 0.302f, -0.055f) })
            foreach (var s in new[] { -1f, 1f })
                b.M.Box(new Vector3(s * x, y, z), new Vector3(0.016f, 0.012f, 0.018f), S.Bone); // spots
    }

    private static void DeerHead(BuildingKit b, int coat)
    {
        var paint = DeerCoat(coat);
        b.Strut(new Vector3(0, -0.030f, -0.020f), new Vector3(0, 0.120f, 0.050f), 0.058f, paint); // neck
        b.M.Lump(new Vector3(0, 0.136f, 0.066f), new Vector3(0.038f, 0.038f, 0.048f), paint, 1, 0f);
        b.M.Lump(new Vector3(0, 0.122f, 0.112f), new Vector3(0.024f, 0.022f, 0.034f), S.DeerBelly, 0, 0f);
        b.M.Box(new Vector3(0, 0.122f, 0.138f), new Vector3(0.020f, 0.014f, 0.014f), S.Coal.On(Surface.Plain)); // nose
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.034f, 0.136f, 0.082f), new Vector3(0.010f, 0.016f, 0.014f), S.Coal.On(Surface.Plain)); // eye
            b.Strut(new Vector3(s * 0.024f, 0.158f, 0.044f), new Vector3(s * 0.076f, 0.192f, 0.030f), 0.026f, paint.Darkened(0.12f)); // ear
            if (coat != Buck) continue;
            // Larger than real: from above the antlers are the buck.
            b.Strut(new Vector3(s * 0.014f, 0.166f, 0.056f), new Vector3(s * 0.056f, 0.262f, 0.024f), 0.015f, S.Antler);
            b.Strut(new Vector3(s * 0.056f, 0.262f, 0.024f), new Vector3(s * 0.050f, 0.330f, 0.060f), 0.013f, S.Antler);
            b.Strut(new Vector3(s * 0.034f, 0.212f, 0.040f), new Vector3(s * 0.050f, 0.250f, 0.100f), 0.012f, S.Antler);
            b.Strut(new Vector3(s * 0.056f, 0.262f, 0.024f), new Vector3(s * 0.100f, 0.304f, 0.004f), 0.012f, S.Antler);
        }
    }

    private static void DeerLeg(BuildingKit b, int coat)
    {
        var paint = DeerCoat(coat).Darkened(0.12f);
        b.M.TaperedBox(new Vector3(0, -0.165f, 0), new Vector2(0.018f, 0.020f), new Vector2(0.034f, 0.044f), 0.195f, paint);
        b.M.Box(new Vector3(0, -0.190f, 0.002f), new Vector3(0.022f, 0.026f, 0.026f), S.Trousers.Darkened(0.2f));
    }

    // ---------------------------------------------------------------- wild boar

    private static void BoarBody(BuildingKit b, int coat)
    {
        var (paint, core) = (coat == Piglet ? S.Piglet : S.Boar, new Vector3(0, 0.140f, 0));
        b.M.Lump(new Vector3(0, 0.148f, -0.010f), new Vector3(0.076f, 0.078f, 0.150f), paint, 1, 0.02f, 1, core);
        b.M.Lump(new Vector3(0, 0.164f, 0.070f), new Vector3(0.080f, 0.088f, 0.084f), paint, 1, 0.02f, 2, core); // high shoulders
        b.M.Lump(new Vector3(0, 0.146f, -0.092f), new Vector3(0.072f, 0.072f, 0.070f), paint, 1, 0.02f, 3, core);
        b.Strut(new Vector3(0, 0.170f, -0.155f), new Vector3(0, 0.105f, -0.180f), 0.014f, paint.Darkened(0.2f)); // tail
        if (coat == Piglet)
        {
            foreach (var s in new[] { -1f, 0f, 1f })
                b.Strut(new Vector3(s * 0.044f, 0.238f - 0.018f * s * s, 0.070f), new Vector3(s * 0.040f, 0.212f - 0.014f * s * s, -0.110f), 0.017f, S.DeerBelly);
            return;
        }
        // Bristles along the back.
        for (var i = 0; i < 6; i++)
        {
            var z = 0.110f - i * 0.040f;
            b.Strut(new Vector3(0, 0.215f - 0.008f * i, z), new Vector3(0, 0.276f - 0.012f * i, z - 0.030f), 0.026f, S.BoarBristle);
        }
    }

    private static void BoarHead(BuildingKit b, int coat)
    {
        var paint = coat == Piglet ? S.Piglet : S.Boar;
        b.M.Lump(new Vector3(0, 0.004f, 0.030f), new Vector3(0.062f, 0.064f, 0.068f), paint, 1, 0f);
        b.Strut(new Vector3(0, -0.004f, 0.060f), new Vector3(0, -0.034f, 0.138f), 0.054f, paint.Lightened(0.06f)); // snout
        b.M.Box(new Vector3(0, -0.058f, 0.142f), new Vector3(0.046f, 0.042f, 0.014f), S.Muzzle.Darkened(0.35f));
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.044f, 0.016f, 0.076f), new Vector3(0.012f, 0.014f, 0.012f), S.Coal.On(Surface.Plain)); // eye
            b.Strut(new Vector3(s * 0.036f, 0.046f, 0.016f), new Vector3(s * 0.066f, 0.100f, 0.004f), 0.032f, S.BoarBristle); // ear
            if (coat != Piglet) b.Strut(new Vector3(s * 0.026f, -0.036f, 0.112f), new Vector3(s * 0.044f, 0.004f, 0.124f), 0.012f, S.Bone); // tusk
        }
    }

    private static void BoarLeg(BuildingKit b, int coat) =>
        b.M.TaperedBox(new Vector3(0, -0.085f, 0), new Vector2(0.026f, 0.028f), new Vector2(0.042f, 0.046f), 0.110f, coat == Piglet ? S.Piglet.Darkened(0.15f) : S.BoarBristle);

    // ---------------------------------------------------------------- dog

    private static void DogBody(BuildingKit b, Paint coat, Paint light)
    {
        var core = new Vector3(0, 0.120f, 0);
        b.M.Lump(new Vector3(0, 0.122f, 0), new Vector3(0.044f, 0.046f, 0.110f), coat, 1, 0f, 1, core);
        b.M.Lump(new Vector3(0, 0.122f, 0.062f), new Vector3(0.048f, 0.054f, 0.050f), coat, 1, 0f, 2, core); // chest
        b.M.Lump(new Vector3(0, 0.106f, 0.088f), new Vector3(0.032f, 0.036f, 0.028f), light, 0, 0f);
        // The tail is up: a merry dog, also from above.
        b.Strut(new Vector3(0, 0.140f, -0.100f), new Vector3(0, 0.200f, -0.138f), 0.022f, coat);
        b.Strut(new Vector3(0, 0.200f, -0.138f), new Vector3(0, 0.228f, -0.126f), 0.019f, light);
    }

    private static void DogHead(BuildingKit b, Paint coat, Paint light)
    {
        b.Strut(new Vector3(0, -0.022f, -0.014f), new Vector3(0, 0.028f, 0.018f), 0.052f, coat); // neck
        b.M.Lump(new Vector3(0, 0.042f, 0.034f), new Vector3(0.042f, 0.040f, 0.044f), coat, 1, 0f);
        b.M.Lump(new Vector3(0, 0.028f, 0.076f), new Vector3(0.022f, 0.020f, 0.032f), light, 0, 0f);
        b.M.Box(new Vector3(0, 0.030f, 0.104f), new Vector3(0.016f, 0.013f, 0.012f), S.Coal.On(Surface.Plain));
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.026f, 0.050f, 0.066f), new Vector3(0.010f, 0.012f, 0.010f), S.Coal.On(Surface.Plain));
            b.Strut(new Vector3(s * 0.032f, 0.072f, 0.022f), new Vector3(s * 0.056f, 0.022f, 0.020f), 0.026f, coat.Darkened(0.22f)); // hanging ear
        }
    }

    private static void DogLeg(BuildingKit b, Paint coat) =>
        b.M.TaperedBox(new Vector3(0, -0.088f, 0), new Vector2(0.024f, 0.030f), new Vector2(0.028f, 0.032f), 0.105f, coat.Darkened(0.10f));

    // ---------------------------------------------------------------- cat

    private static void CatBody(BuildingKit b, Paint coat, Paint light, Paint? stripe)
    {
        var core = new Vector3(0, 0.090f, 0);
        b.M.Lump(new Vector3(0, 0.092f, -0.006f), new Vector3(0.036f, 0.037f, 0.086f), coat, 1, 0f, 1, core);
        b.M.Lump(new Vector3(0, 0.090f, 0.066f), new Vector3(0.027f, 0.032f, 0.026f), light, 0, 0f); // chest
        if (stripe is { } dark)
            foreach (var z in new[] { 0.034f, -0.006f, -0.046f })
                b.M.Box(new Vector3(0, 0.112f, z), new Vector3(0.046f, 0.016f, 0.014f), dark);
        // The tail stands up with a bend at the tip: from above it is what makes the cat, and it looks out of the grain.
        b.Strut(new Vector3(0, 0.104f, -0.078f), new Vector3(0, 0.150f, -0.112f), 0.017f, coat);
        b.Strut(new Vector3(0, 0.148f, -0.111f), new Vector3(0, 0.212f, -0.112f), 0.016f, coat);
        b.Strut(new Vector3(0, 0.210f, -0.113f), new Vector3(0, 0.238f, -0.092f), 0.015f, light);
    }

    private static void CatHead(BuildingKit b, Paint coat, Paint light)
    {
        b.M.Lump(new Vector3(0, 0.022f, 0.022f), new Vector3(0.043f, 0.038f, 0.038f), coat, 1, 0f);
        b.M.Lump(new Vector3(0, 0.010f, 0.054f), new Vector3(0.020f, 0.014f, 0.014f), light, 0, 0f);
        b.M.Box(new Vector3(0, 0.014f, 0.066f), new Vector3(0.009f, 0.007f, 0.006f), S.Muzzle); // nose
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.018f, 0.022f, 0.054f), new Vector3(0.009f, 0.012f, 0.008f), S.Coal.On(Surface.Plain)); // eye
            b.M.Pyramid(new Vector3(s * 0.025f, 0.046f, 0.016f), 0.030f, 0.020f, 0.040f, coat.Darkened(0.08f)); // ear
        }
    }

    private static void CatLeg(BuildingKit b, Paint coat, Paint light)
    {
        b.M.TaperedBox(new Vector3(0, -0.056f, 0), new Vector2(0.017f, 0.019f), new Vector2(0.021f, 0.026f), 0.066f, coat.Darkened(0.06f));
        b.M.Box(new Vector3(0, -0.068f, 0.003f), new Vector3(0.019f, 0.014f, 0.025f), light); // paw
    }

    private static void CatCurled(BuildingKit b, Paint coat, Paint light, Paint? stripe)
    {
        var core = new Vector3(0, 0.020f, 0);
        b.M.Lump(new Vector3(0, 0.036f, -0.010f), new Vector3(0.082f, 0.046f, 0.072f), coat, 1, 0f, 1, core);
        b.M.Lump(new Vector3(-0.036f, 0.040f, 0.006f), new Vector3(0.048f, 0.044f, 0.052f), coat, 1, 0f, 2, core); // hip
        if (stripe is { } dark)
            for (var i = 0; i < 3; i++)
                b.Strut(new Vector3(-0.034f + 0.030f * i, 0.079f, -0.008f), new Vector3(-0.040f + 0.036f * i, 0.055f, -0.062f), 0.013f, dark);
        // The head lies on the tail, which goes round the front.
        b.At(new Vector3(0.046f, 0.022f, 0.030f), 0.5f, () =>
        {
            b.M.Lump(new Vector3(0, 0.022f, 0.016f), new Vector3(0.042f, 0.035f, 0.038f), coat, 1, 0f);
            b.M.Lump(new Vector3(0, 0.010f, 0.048f), new Vector3(0.019f, 0.013f, 0.013f), light, 0, 0f);
            foreach (var s in new[] { -1f, 1f })
            {
                b.M.Box(new Vector3(s * 0.018f, 0.022f, 0.049f), new Vector3(0.015f, 0.004f, 0.007f), S.Coal.On(Surface.Plain)); // closed eye
                b.M.Pyramid(new Vector3(s * 0.024f, 0.044f, 0.010f), 0.030f, 0.020f, 0.036f, coat.Darkened(0.08f));
            }
        });
        b.Strut(new Vector3(-0.082f, 0.018f, 0.000f), new Vector3(-0.056f, 0.018f, 0.058f), 0.022f, coat);
        b.Strut(new Vector3(-0.058f, 0.018f, 0.056f), new Vector3(-0.008f, 0.018f, 0.078f), 0.021f, coat);
        b.Strut(new Vector3(-0.012f, 0.018f, 0.077f), new Vector3(0.026f, 0.016f, 0.080f), 0.019f, light);
    }
}
