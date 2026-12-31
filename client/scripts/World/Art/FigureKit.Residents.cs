using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>What residents hold or have beside them.</summary>
internal enum StreetProp
{
    None, Jug, Mug, Bottle, Glass, Pipe, Cigar, Book, Paper, Watch, Cane, Parasol, Fan, Lantern, Basket, Knife, Stick, Drum, Weaving,
    Bench, Log, Barrel, Fire, Flames, Ball, Hoop, Smoke,
}

/// <summary>Meshes of a resident. Every part has its joint in the origin and faces +Z.</summary>
internal sealed record ResidentParts(ArrayMesh Upper, ArrayMesh Arm, ArrayMesh Leg, ArrayMesh? Skirt, ArrayMesh? Lap);

/// <summary>Residents who pass the time in front of their houses (DD-165). Every people has its own cut and colours: rough linen for the
/// pioneers, green and brown wool for the settlers, blue and wine for the citizens, black with a white ruff for the merchants, bright
/// silk, gold and feathers for the aristocrats.</summary>
public static partial class FigureKit
{
    /// <summary>Size of a child beside its parents.</summary>
    internal const float ChildSize = 0.68f;
    /// <summary>Coats per people and person.</summary>
    internal const int ResidentLooks = 2;

    private static Paint Dyed(Paint paint) => paint.On(Surface.Plain);
    private static readonly Paint Linen = Dyed(S.Canvas);
    private static readonly Paint HairBrown = Dyed(S.Door), HairDark = Dyed(S.Coal), HairFair = Dyed(S.Thatch).Darkened(0.08f), HairGrey = S.Bone.Darkened(0.10f);
    private static readonly Paint Black = Dyed(S.PlagueCloth);

    private static readonly Dictionary<(People, Who, int), ResidentParts> ResidentCache = [];
    private static readonly Dictionary<Paint, ArrayMesh> Sleeves = [], DarkSleeves = [];
    private static readonly Dictionary<StreetProp, ArrayMesh> PropCache = [];

    internal static ResidentParts Resident(People people, Who who, int look)
    {
        look = Mathf.PosMod(look, ResidentLooks);
        if (ResidentCache.TryGetValue((people, who, look), out var parts)) return parts;
        var (coat, second) = Colours(people, who, look);
        var dark = people == People.Natives;
        var upper = Built(b => b.At(new Vector3(0, -Hip, 0), 0f, () => ResidentUpper(b, people, who, look, coat, second)));
        // Natives have bare arms, pirates a shirt under the vest.
        var sleeve = dark ? S.SkinDark : people == People.Pirates || people == People.Pioneers && who != Who.Child ? Linen : coat.Darkened(0.10f);
        var sleeves = dark ? DarkSleeves : Sleeves;
        if (!sleeves.TryGetValue(sleeve, out var arm)) sleeves[sleeve] = arm = Limb(sleeve, dark ? S.SkinDark : S.Skin);
        var gown = who == Who.Woman || who == Who.Child && look == 1;
        return ResidentCache[(people, who, look)] = new ResidentParts(upper, arm, Shared(dark ? WarriorLeg : SoldierLeg),
            gown ? Built(b => Skirt(b, people, coat, second)) : null, gown ? Built(b => Lap(b, coat)) : null);
    }

    /// <summary>Makes all figures and props, once per session.</summary>
    internal static void PrepareResidents()
    {
        foreach (var people in Enum.GetValues<People>())
            foreach (var who in new[] { Who.Man, Who.Woman, Who.Child })
                for (var look = 0; look < ResidentLooks; look++) Resident(people, who, look);
        foreach (var prop in Enum.GetValues<StreetProp>())
            if (prop != StreetProp.None) Prop(prop);
    }

    /// <summary>Coat or gown, and the second colour: apron, sash, trim.</summary>
    private static (Paint Coat, Paint Second) Colours(People people, Who who, int look) => (people, who) switch
    {
        (People.Pioneers, Who.Woman) => look == 0 ? (Dyed(S.TobaccoDry), Linen) : (Dyed(S.Wood), Linen),
        (People.Pioneers, _) => look == 0 ? (Dyed(S.PatchCanvas), Leather) : (Dyed(S.RoofShingle), Leather),
        (People.Settlers, Who.Woman) => look == 0 ? (Dyed(S.ShutterRed), Linen) : (Dyed(S.ShutterGreen), Linen),
        (People.Settlers, _) => look == 0 ? (Dyed(S.ShutterGreen), Leather) : (Dyed(S.RoofBrown), Leather),
        (People.Citizens, Who.Woman) => look == 0 ? (Dyed(S.ShutterBlue).Lightened(0.12f), Linen) : (Dyed(S.RoofTile), Linen),
        (People.Citizens, _) => look == 0 ? (Dyed(S.ShutterBlue), Linen) : (Dyed(S.RoofWine), Linen),
        (People.Merchants, Who.Woman) => look == 0 ? (Dyed(S.RoofWine), S.Gold) : (Dyed(S.Grape).Darkened(0.15f), S.Gold),
        (People.Merchants, _) => look == 0 ? (Black.Lightened(0.06f), S.Gold) : (Dyed(S.RoofSlate).Darkened(0.25f), S.Gold),
        (People.Aristocrats, Who.Woman) => look == 0 ? (S.FlowerBlue.Lightened(0.15f), S.Gold) : (S.Flower.Lightened(0.25f), S.Gold),
        (People.Aristocrats, _) => look == 0 ? (new Paint(S.WaterDeep).Lightened(0.08f), S.Gold) : (S.SignalRed.Darkened(0.12f), S.Gold),
        (People.Pirates, _) => look == 0 ? (Dyed(S.PirateRed), Leather) : (Dyed(S.TarredSail), Dyed(S.PirateRed)),
        _ => look == 0 ? (Dyed(S.Hide), S.SignalRed) : (Dyed(S.Hide).Darkened(0.18f), S.Ochre),
    };

    private static void ResidentUpper(BuildingKit b, People people, Who who, int look, Paint coat, Paint second)
    {
        var (woman, child, native) = (who == Who.Woman, who == Who.Child, people == People.Natives);
        var skin = native ? S.SkinDark : S.Skin;
        // Torso: a belted coat, or a bodice that ends in the skirt.
        if (woman || child && look == 1)
        {
            b.M.Cylinder(new Vector3(0, 0.200f, 0), 0.092f, 0.090f, coat, 8, 0.074f);
            b.M.Cylinder(new Vector3(0, 0.290f, 0), 0.074f, 0.095f, coat.Lightened(0.05f), 8, 0.088f);
            b.M.Cylinder(new Vector3(0, 0.385f, 0), 0.088f, 0.038f, people is People.Pioneers or People.Settlers ? Linen : coat.Lightened(0.05f), 8, 0.042f);
        }
        else
        {
            Torso(b, coat, people is People.Pioneers && look == 1 ? second : null);
            // Shirt front between the open sides of the coat.
            if (people is People.Citizens or People.Pirates) b.M.TaperedBox(new Vector3(0, 0.290f, 0.080f), new Vector2(0.060f, 0.030f), new Vector2(0.075f, 0.030f), 0.105f, Linen);
            if (people is People.Merchants or People.Aristocrats)
                foreach (var y in new[] { 0.305f, 0.340f, 0.375f }) b.M.Box(new Vector3(0, y, 0.092f), new Vector3(0.018f, 0.014f, 0.012f), S.Gold);
        }
        if (people is People.Merchants or People.Aristocrats) b.M.Cylinder(new Vector3(0, 0.408f, 0), 0.092f, 0.022f, S.Bone, 10, 0.078f); // ruff
        if (people == People.Citizens) b.M.Cylinder(new Vector3(0, 0.402f, 0), 0.080f, 0.018f, S.Bone, 8, 0.050f); // flat collar
        if (people == People.Aristocrats && !woman) b.Strut(new Vector3(-0.075f, 0.395f, 0.060f), new Vector3(0.085f, 0.275f, 0.075f), 0.034f, S.Gold); // sash

        if (child) b.M.Placed(new Transform3D(new Basis(Vector3.Up, 0f).Scaled(Vector3.One * 1.24f), new Vector3(0, 0.420f * (1f - 1.24f), 0)), Head);
        else Head();

        void Head()
        {
            b.M.Lump(new Vector3(0, 0.490f, 0), new Vector3(0.078f, 0.082f, 0.078f), skin, 1, 0f);
            b.M.Box(new Vector3(0, 0.470f, 0.074f), new Vector3(0.022f, 0.026f, 0.022f), skin.Darkened(0.06f));
            var hair = native || people == People.Pirates ? HairDark : (((int)people + look * 2 + (woman ? 1 : 0)) % 3) switch { 0 => HairBrown, 1 => HairFair, _ => HairDark };
            if (people == People.Aristocrats && !child) hair = woman ? HairFair : HairGrey;
            b.M.Lump(new Vector3(0, 0.500f, -0.018f), new Vector3(0.084f, 0.076f, 0.078f), hair, 1, 0f);
            if (native && who == Who.Man)
            {
                b.M.Cylinder(new Vector3(0, 0.512f, 0), 0.085f, 0.022f, coat, 8);
                foreach (var (x, h, paint) in new[] { (-0.022f, 0.10f, S.Bone), (0.018f, 0.12f, second) })
                    b.M.TaperedBox(new Vector3(x, 0.520f, -0.080f), new Vector2(0.018f, 0.010f), new Vector2(0.034f, 0.010f), h, paint);
                return;
            }
            if (woman || child && look == 1)
            {
                switch (people)
                {
                    case People.Pioneers or People.Pirates: // kerchief
                        b.M.Lump(new Vector3(0, 0.522f, -0.012f), new Vector3(0.090f, 0.066f, 0.088f), people == People.Pirates ? Dyed(S.PirateRed) : Linen.Darkened(0.05f), 1, 0f);
                        b.M.TaperedBox(new Vector3(0, 0.425f, -0.085f), new Vector2(0.030f, 0.012f), new Vector2(0.070f, 0.030f), 0.085f, people == People.Pirates ? Dyed(S.PirateRed) : Linen.Darkened(0.10f));
                        break;
                    case People.Settlers or People.Citizens when !child: // bonnet
                        b.M.Lump(new Vector3(0, 0.525f, -0.022f), new Vector3(0.092f, 0.070f, 0.086f), S.Bone, 1, 0f);
                        b.M.Cylinder(new Vector3(0, 0.532f, 0.012f), 0.094f, 0.016f, S.Bone.Darkened(0.06f), 9);
                        break;
                    case People.Merchants when !child: // wide hat with a ribbon
                        b.M.Cylinder(new Vector3(0, 0.532f, 0), 0.142f, 0.014f, Black.Lightened(0.05f), 10);
                        b.M.Cylinder(new Vector3(0, 0.546f, 0), 0.078f, 0.050f, Black.Lightened(0.05f), 8, 0.064f);
                        b.M.Cylinder(new Vector3(0, 0.547f, 0), 0.081f, 0.018f, second, 8);
                        break;
                    case People.Aristocrats when !child: // pinned up, with a gold net and a feather
                        b.M.Lump(new Vector3(0, 0.575f, -0.030f), new Vector3(0.058f, 0.050f, 0.056f), hair, 1, 0f);
                        b.M.Cylinder(new Vector3(0, 0.540f, -0.024f), 0.066f, 0.018f, S.Gold, 8);
                        b.Strut(new Vector3(0.040f, 0.560f, -0.030f), new Vector3(0.085f, 0.655f, -0.070f), 0.026f, S.Bone);
                        break;
                    default: // braids
                        foreach (var s in new[] { -1f, 1f })
                        {
                            b.Strut(new Vector3(s * 0.074f, 0.490f, -0.022f), new Vector3(s * 0.088f, 0.400f, 0.002f), 0.030f, hair);
                            b.M.Box(new Vector3(s * 0.088f, 0.388f, 0.002f), new Vector3(0.028f, 0.018f, 0.028f), second);
                        }
                        break;
                }
                return;
            }
            if (child) return;
            switch (people)
            {
                case People.Pioneers when look == 0:
                    b.M.Cylinder(new Vector3(0, 0.530f, 0), 0.146f, 0.018f, Dyed(S.Straw), 10, 0.122f);
                    b.M.Cylinder(new Vector3(0, 0.548f, 0), 0.080f, 0.055f, Dyed(S.Straw), 8, 0.058f);
                    break;
                case People.Pioneers or People.Citizens when look == 1:
                    b.M.Lump(new Vector3(0, 0.548f, -0.004f), new Vector3(0.096f, 0.044f, 0.094f), coat.Darkened(0.25f), 1, 0f); // cap, beret
                    break;
                case People.Settlers:
                    b.M.Cylinder(new Vector3(0, 0.528f, 0), 0.118f, 0.016f, look == 0 ? Leather : S.Trousers, 9);
                    b.M.Cylinder(new Vector3(0, 0.544f, 0), 0.082f, 0.075f, (look == 0 ? Leather : S.Trousers).Lightened(0.05f), 8, 0.050f);
                    break;
                case People.Citizens:
                    b.M.Cylinder(new Vector3(0, 0.530f, 0), 0.128f, 0.014f, coat.Darkened(0.35f), 10);
                    b.M.Cylinder(new Vector3(0, 0.544f, 0), 0.082f, 0.060f, coat.Darkened(0.35f), 8, 0.070f);
                    break;
                case People.Merchants: // tall black hat with a buckle, pointed beard
                    b.M.Cylinder(new Vector3(0, 0.530f, 0), 0.136f, 0.014f, Black, 10);
                    b.M.Cylinder(new Vector3(0, 0.544f, 0), 0.082f, 0.105f, Black, 8, 0.066f);
                    b.M.Cylinder(new Vector3(0, 0.546f, 0), 0.085f, 0.020f, Dyed(S.RoofWine), 8);
                    b.M.Box(new Vector3(0, 0.546f, 0.082f), new Vector3(0.030f, 0.026f, 0.012f), S.Gold);
                    b.M.TaperedBox(new Vector3(0, 0.405f, 0.066f), new Vector2(0.014f, 0.014f), new Vector2(0.056f, 0.026f), 0.048f, hair);
                    break;
                case People.Aristocrats: // cavalier hat with a large feather
                    b.M.Cylinder(new Vector3(0, 0.530f, 0), 0.142f, 0.016f, coat.Darkened(0.30f), 10, 0.156f);
                    b.M.Cylinder(new Vector3(0, 0.544f, 0), 0.080f, 0.058f, coat.Darkened(0.30f), 8, 0.066f);
                    b.M.Cylinder(new Vector3(0, 0.546f, 0), 0.083f, 0.018f, S.Gold, 8);
                    b.Strut(new Vector3(0.075f, 0.565f, 0.030f), new Vector3(0.110f, 0.630f, -0.070f), 0.034f, S.Bone);
                    b.Strut(new Vector3(0.110f, 0.630f, -0.070f), new Vector3(0.105f, 0.590f, -0.165f), 0.028f, S.Bone.Darkened(0.05f));
                    break;
                case People.Pirates:
                    b.M.Lump(new Vector3(0, 0.525f, -0.008f), new Vector3(0.089f, 0.062f, 0.088f), look == 0 ? Dyed(S.TarredSail) : Dyed(S.PirateRed), 1, 0f);
                    b.Strut(new Vector3(0.020f, 0.505f, -0.085f), new Vector3(0.050f, 0.430f, -0.120f), 0.026f, look == 0 ? Dyed(S.TarredSail) : Dyed(S.PirateRed));
                    b.M.TaperedBox(new Vector3(0, 0.400f, 0.055f), new Vector2(0.050f, 0.030f), new Vector2(0.090f, 0.040f), 0.055f, HairDark); // beard
                    break;
            }
        }
    }

    /// <summary>Gown of a standing woman from the hips to the ground; the hips are the origin.</summary>
    private static void Skirt(BuildingKit b, People people, Paint coat, Paint second) => b.At(new Vector3(0, -Hip, 0), 0f, () =>
    {
        // The richer, the wider.
        var wide = people switch { People.Aristocrats => 0.172f, People.Merchants => 0.156f, People.Natives => 0.118f, _ => 0.140f };
        var hem = people == People.Natives ? 0.075f : 0.022f;
        b.M.Cylinder(new Vector3(0, hem, 0), wide, 0.225f - hem, coat, 10, 0.092f);
        b.M.Cylinder(new Vector3(0, hem, 0), wide + 0.004f, 0.024f, people is People.Merchants or People.Aristocrats or People.Natives ? second : coat.Darkened(0.18f), 10, wide);
        if (people is People.Pioneers or People.Settlers) b.M.TaperedBox(new Vector3(0, 0.050f, 0.100f), new Vector2(0.120f, 0.060f), new Vector2(0.080f, 0.016f), 0.185f, second); // apron
    });

    /// <summary>The same gown when she sits: over the knees.</summary>
    private static void Lap(BuildingKit b, Paint coat)
    {
        b.M.Lump(new Vector3(0, -0.006f, 0.055f), new Vector3(0.108f, 0.056f, 0.120f), coat, 1, 0f);
        b.M.TaperedBox(new Vector3(0, -0.090f, 0.135f), new Vector2(0.185f, 0.050f), new Vector2(0.160f, 0.070f), 0.100f, coat.Darkened(0.05f));
    }

    /// <summary>Hand props have the grip in the origin and stand upright (+Y), furniture stands on the ground.</summary>
    internal static ArrayMesh Prop(StreetProp prop)
    {
        if (PropCache.TryGetValue(prop, out var mesh)) return mesh;
        if (prop == StreetProp.Flames)
            return PropCache[prop] = EffectMeshes.Tongues([(new Vector3(0, 0.015f, 0), 0.20f, 0.2f), (new Vector3(0.030f, 0.010f, 0.020f), 0.14f, 0.5f), (new Vector3(-0.028f, 0.010f, -0.012f), 0.15f, 0.8f)]);
        return PropCache[prop] = Built(b =>
        {
            Vector3 P(float x, float y, float z) => new(x, y, z);
            var wood = Dyed(S.WoodLight);
            switch (prop)
            {
                case StreetProp.Jug:
                    b.M.Lump(P(0, -0.012f, 0.026f), P(0.034f, 0.040f, 0.034f), S.Copper.On(Surface.Plain), 0, 0f);
                    b.M.Cylinder(P(0, 0.018f, 0.026f), 0.016f, 0.030f, S.Copper.On(Surface.Plain).Darkened(0.1f), 6);
                    break;
                case StreetProp.Mug:
                    b.M.Cylinder(P(0, -0.034f, 0.028f), 0.028f, 0.064f, wood, 7, 0.030f, S.Bone);
                    b.M.Cylinder(P(0, -0.022f, 0.028f), 0.031f, 0.010f, S.Iron, 7);
                    break;
                case StreetProp.Bottle:
                    b.M.Cylinder(P(0, -0.050f, 0.018f), 0.026f, 0.070f, Dyed(S.LeafDark), 7);
                    b.M.Cylinder(P(0, 0.020f, 0.018f), 0.022f, 0.050f, Dyed(S.LeafDark).Lightened(0.08f), 6, 0.010f);
                    break;
                case StreetProp.Glass:
                    b.M.Cylinder(P(0, 0.018f, 0.018f), 0.012f, 0.040f, Dyed(S.RoofWine), 7, 0.026f);
                    b.Strut(P(0, -0.030f, 0.018f), P(0, 0.018f, 0.018f), 0.008f, S.Bone);
                    b.M.Cylinder(P(0, -0.036f, 0.018f), 0.020f, 0.006f, S.Bone, 7);
                    break;
                case StreetProp.Pipe:
                    // The mouthpiece points back to the face.
                    b.Strut(P(0, 0.002f, -0.030f), P(0, -0.012f, 0.050f), 0.011f, S.Bone);
                    b.M.Cylinder(P(0, -0.020f, 0.056f), 0.014f, 0.036f, S.Bone, 6, 0.018f, S.Ember);
                    break;
                case StreetProp.Cigar:
                    b.Strut(P(0, 0.004f, -0.026f), P(0, 0.012f, 0.056f), 0.020f, Dyed(S.TobaccoDry).Darkened(0.25f));
                    b.Strut(P(0, 0.012f, 0.056f), P(0, 0.013f, 0.068f), 0.021f, S.Ember);
                    break;
                case StreetProp.Book:
                    foreach (var s in new[] { -1f, 1f })
                    {
                        b.M.Placed(new Transform3D(new Basis(Vector3.Back, s * 0.28f), Vector3.Zero), () =>
                        {
                            b.M.Box(P(s * 0.045f, -0.008f, 0), P(0.090f, 0.010f, 0.110f), Dyed(S.RoofWine));
                            b.M.Box(P(s * 0.042f, 0.002f, 0), P(0.078f, 0.012f, 0.098f), S.Bone);
                        });
                    }
                    break;
                case StreetProp.Paper:
                    foreach (var s in new[] { -1f, 1f })
                        b.M.Placed(new Transform3D(new Basis(Vector3.Back, s * 0.16f), Vector3.Zero), () =>
                        {
                            b.M.Box(P(s * 0.068f, 0, 0), P(0.136f, 0.006f, 0.170f), S.Bone);
                            foreach (var z in new[] { -0.050f, -0.015f, 0.020f, 0.055f }) b.M.Box(P(s * 0.068f, 0.005f, z), P(0.100f, 0.003f, 0.012f), S.Trousers.Lightened(0.25f));
                        });
                    break;
                case StreetProp.Watch:
                    b.M.Cylinder(P(0, 0.010f, 0.020f), 0.026f, 0.012f, S.Gold, 8, -1f, S.Bone);
                    b.Strut(P(0, 0.012f, 0), P(0.030f, -0.050f, -0.060f), 0.007f, S.Gold);
                    break;
                case StreetProp.Cane:
                    b.Strut(P(0, 0.020f, 0), P(0, -0.215f, 0), 0.015f, Dyed(S.WoodDark));
                    b.M.Lump(P(0, 0.028f, 0), P(0.018f, 0.018f, 0.018f), S.Gold, 0, 0f);
                    break;
                case StreetProp.Parasol:
                    b.Strut(P(0, -0.060f, 0), P(0, 0.400f, 0), 0.012f, Dyed(S.WoodDark));
                    b.M.Cylinder(P(0, 0.330f, 0), 0.215f, 0.075f, S.Bone, 10, 0.012f);
                    b.M.Cylinder(P(0, 0.324f, 0), 0.219f, 0.014f, S.Flower.Lightened(0.15f), 10);
                    break;
                case StreetProp.Fan:
                    for (var i = 0; i < 5; i++)
                    {
                        var a = (i - 2) * 0.42f;
                        b.Strut(Vector3.Zero, P(Mathf.Sin(a) * 0.105f, Mathf.Cos(a) * 0.105f, 0), 0.034f, i % 2 == 0 ? S.Flower : S.Gold);
                    }
                    break;
                case StreetProp.Lantern:
                    b.Strut(P(0, 0.006f, 0), P(0, -0.045f, 0), 0.008f, S.Iron);
                    b.M.Box(P(0, -0.112f, 0), P(0.046f, 0.058f, 0.046f), S.Lantern);
                    b.M.Pyramid(P(0, -0.054f, 0), 0.062f, 0.062f, 0.026f, S.Iron);
                    b.M.Box(P(0, -0.122f, 0), P(0.058f, 0.012f, 0.058f), S.Iron);
                    break;
                case StreetProp.Basket:
                    b.M.Cylinder(P(0, -0.095f, 0.020f), 0.050f, 0.070f, S.Straw, 8, 0.068f);
                    b.Strut(P(-0.060f, -0.028f, 0.020f), P(0, 0.008f, 0.010f), 0.012f, S.Straw.Darkened(0.2f));
                    b.Strut(P(0.060f, -0.028f, 0.020f), P(0, 0.008f, 0.010f), 0.012f, S.Straw.Darkened(0.2f));
                    b.M.Lump(P(-0.020f, -0.022f, 0.020f), P(0.028f, 0.024f, 0.028f), S.SignalRed, 0, 0f);
                    b.M.Lump(P(0.024f, -0.022f, 0.026f), P(0.026f, 0.024f, 0.026f), Dyed(S.LeafSun), 0, 0f);
                    break;
                case StreetProp.Knife:
                    b.Strut(P(0, 0, -0.020f), P(0, 0, 0.030f), 0.018f, Leather);
                    b.Strut(P(0, 0, 0.030f), P(0, 0.004f, 0.090f), 0.016f, S.Steel.Lightened(0.15f));
                    break;
                case StreetProp.Stick:
                    b.Strut(P(-0.10f, 0, 0.012f), P(0.08f, 0.010f, 0.012f), 0.018f, wood);
                    break;
                case StreetProp.Drum:
                    b.M.Cylinder(P(0, 0, 0), 0.056f, 0.135f, Dyed(S.Wood), 9, 0.078f, S.Hide.On(Surface.Plain).Lightened(0.2f));
                    b.M.Cylinder(P(0, 0.100f, 0), 0.080f, 0.016f, S.SignalRed, 9);
                    break;
                case StreetProp.Weaving:
                    b.M.Cylinder(P(0, 0, 0), 0.050f, 0.055f, S.Reed, 9, 0.072f);
                    foreach (var a in new[] { 0.4f, 1.5f, 2.6f, 3.7f, 4.8f, 5.9f }) b.Strut(P(Mathf.Cos(a) * 0.070f, 0.050f, Mathf.Sin(a) * 0.070f), P(Mathf.Cos(a) * 0.100f, 0.120f, Mathf.Sin(a) * 0.100f), 0.009f, S.Reed.Lightened(0.1f));
                    break;
                case StreetProp.Bench:
                    b.M.Box(P(0, 0.100f, -0.010f), P(0.340f, 0.026f, 0.130f), S.Wood);
                    foreach (var s in new[] { -1f, 1f }) b.M.Box(P(s * 0.135f, 0, -0.010f), P(0.030f, 0.100f, 0.105f), S.WoodDark);
                    break;
                case StreetProp.Log:
                    b.M.LogX(P(0, 0.050f, -0.010f), 0.050f, 0.320f, S.Wood, 7);
                    break;
                case StreetProp.Barrel:
                    b.M.Cylinder(P(0, 0, -0.015f), 0.072f, 0.090f, S.Wood, 9, 0.088f);
                    b.M.Cylinder(P(0, 0.090f, -0.015f), 0.088f, 0.090f, S.Wood, 9, 0.072f, S.WoodDark);
                    foreach (var y in new[] { 0.030f, 0.138f }) b.M.Cylinder(P(0, y, -0.015f), 0.086f, 0.014f, S.Iron, 9);
                    break;
                case StreetProp.Fire:
                    for (var i = 0; i < 7; i++)
                    {
                        var a = i * Mathf.Tau / 7f;
                        b.M.Lump(P(Mathf.Cos(a) * 0.105f, 0.012f, Mathf.Sin(a) * 0.105f), P(0.030f, 0.024f, 0.030f), Dyed(S.StoneDark), 0, 0.1f, i + 1);
                    }
                    for (var i = 0; i < 3; i++)
                    {
                        var a = 0.5f + i * Mathf.Tau / 3f;
                        b.Strut(P(Mathf.Cos(a) * 0.080f, 0.010f, Mathf.Sin(a) * 0.080f), P(-Mathf.Cos(a) * 0.020f, 0.075f, -Mathf.Sin(a) * 0.020f), 0.028f, S.Char);
                    }
                    b.M.Lump(P(0, 0.014f, 0), P(0.055f, 0.016f, 0.055f), S.Ember, 0, 0.1f);
                    break;
                case StreetProp.Ball:
                    b.M.Lump(Vector3.Zero, P(0.040f, 0.040f, 0.040f), S.SignalRed, 1, 0f);
                    break;
                case StreetProp.Hoop:
                    // Stands across X, the middle is the origin.
                    for (var i = 0; i < 12; i++)
                    {
                        var (a, c) = (i * Mathf.Tau / 12f, (i + 1) * Mathf.Tau / 12f);
                        b.Strut(P(0, Mathf.Sin(a) * HoopRadius, Mathf.Cos(a) * HoopRadius), P(0, Mathf.Sin(c) * HoopRadius, Mathf.Cos(c) * HoopRadius), 0.014f, i % 3 == 0 ? wood.Darkened(0.25f) : wood);
                    }
                    break;
                case StreetProp.Smoke:
                    b.M.Lump(Vector3.Zero, P(0.030f, 0.026f, 0.030f), new Paint(S.SmokeHearth), 0, 0.05f);
                    break;
            }
        });
    }

    internal const float HoopRadius = 0.105f;
}
