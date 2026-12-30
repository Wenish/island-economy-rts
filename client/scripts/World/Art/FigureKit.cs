using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public enum ToolKind { Pick, Axe, Spade, Scythe, Machete, Knife, Pole, Hammer, Chisel, Bowl, Shears, Musket, Bow, Arrow, Rod }

public enum Hat { None, Straw, Felt, Cap, FireHelmet, Morion, Tricorne, Feathers }

/// <summary>People, horses and carts like painted wooden game pieces: big head, bell-shaped coat, one strong colour.
/// Everything faces +Z with the feet at y = 0. Parts that move (limbs, loads) are separate meshes with their joint in the
/// origin. Guide: <c>docs/art-direction/asset-production-guide.md</c>.</summary>
public static class FigureKit
{
    /// <summary>Hip and shoulder joints of a standing figure; limb meshes hang down from them.</summary>
    public const float Hip = 0.20f, Shoulder = 0.405f;
    /// <summary>Hand of an arm that hangs down, relative to its shoulder. Tools have their grip there.</summary>
    public static readonly Vector3 Hand = new(0, -0.19f, 0);
    private static readonly Paint Leather = S.WoodDark.On(Surface.Plain);

    private static BuildingKit NewKit() => new(1, 1, 0);

    // ---------------------------------------------------------------- people

    /// <summary>Body of a walker without limbs: coat, belt, head, hat.</summary>
    public static ArrayMesh Body(Paint coat, Hat hat, Paint? skin = null, Paint? apron = null)
    {
        var b = NewKit();
        Torso(b, coat, apron);
        Head(b, hat, coat, skin ?? S.Skin);
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>Leg with a boot, 0.21 long, joint at the origin.</summary>
    public static ArrayMesh Leg()
    {
        var b = NewKit();
        Leg(b, Vector3.Zero);
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>Arm with a sleeve and a hand, joint at the origin.</summary>
    public static ArrayMesh Arm(Paint sleeve, Paint? skin = null)
    {
        var b = NewKit();
        Arm(b, Vector3.Zero, new Vector3(0, -0.19f, 0), sleeve, skin ?? S.Skin);
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>Tool with the grip in the origin and the handle along +Z, its working edge down (-Y).</summary>
    public static ArrayMesh Tool(ToolKind kind)
    {
        var b = NewKit();
        var wood = S.WoodLight.On(Surface.Plain);
        Vector3 P(float x, float y, float z) => new(x, y, z);
        void Handle(float from, float to, float thickness = 0.026f) => b.Strut(P(0, 0, from), P(0, 0, to), thickness, wood);
        switch (kind)
        {
            case ToolKind.Pick:
                Handle(-0.08f, 0.30f);
                b.Strut(P(0, 0, 0.285f), P(0, -0.15f, 0.245f), 0.036f, S.Iron);
                b.Strut(P(0, 0, 0.285f), P(0, 0.13f, 0.250f), 0.036f, S.Iron);
                break;
            case ToolKind.Axe:
                Handle(-0.10f, 0.31f);
                b.M.Box(P(0, -0.115f, 0.265f), P(0.026f, 0.135f, 0.095f), S.Steel);
                b.M.Box(P(0, -0.125f, 0.265f), P(0.014f, 0.030f, 0.115f), S.Steel.Lightened(0.18f));
                break;
            case ToolKind.Spade:
                Handle(-0.14f, 0.20f);
                b.Strut(P(-0.045f, 0, -0.14f), P(0.045f, 0, -0.14f), 0.026f, wood);
                b.M.Box(P(0, -0.010f, 0.255f), P(0.105f, 0.018f, 0.140f), S.Iron.Lightened(0.12f));
                break;
            case ToolKind.Scythe:
                Handle(-0.16f, 0.30f);
                b.Strut(P(0, 0, 0.02f), P(0, 0.07f, 0.02f), 0.022f, wood);
                // The blade runs ahead of the stroke, which goes from +X to -X.
                b.Strut(P(0.01f, 0, 0.295f), P(-0.17f, 0, 0.330f), 0.036f, S.Steel);
                b.Strut(P(-0.16f, 0, 0.330f), P(-0.31f, 0, 0.290f), 0.026f, S.Steel.Lightened(0.15f));
                break;
            case ToolKind.Machete:
                Handle(-0.04f, 0.06f, 0.030f);
                b.M.Box(P(0, -0.040f, 0.175f), P(0.014f, 0.060f, 0.230f), S.Steel.Lightened(0.10f));
                break;
            case ToolKind.Knife:
                Handle(-0.03f, 0.04f, 0.028f);
                b.Strut(P(0, 0, 0.04f), P(0, 0.010f, 0.105f), 0.022f, S.Steel);
                b.Strut(P(0, 0.010f, 0.105f), P(0, -0.045f, 0.135f), 0.020f, S.Steel.Lightened(0.15f));
                break;
            case ToolKind.Pole:
                Handle(-0.22f, 0.52f, 0.022f);
                b.Strut(P(0, 0, 0.51f), P(0, -0.020f, 0.60f), 0.024f, S.Steel);
                b.Strut(P(0, -0.020f, 0.60f), P(0, -0.085f, 0.575f), 0.022f, S.Steel.Lightened(0.15f));
                break;
            case ToolKind.Hammer:
                Handle(-0.04f, 0.17f);
                b.M.Box(P(0, -0.055f, 0.165f), P(0.052f, 0.110f, 0.056f), S.Iron);
                break;
            case ToolKind.Chisel:
                // Held upright in the other hand, points away from the body.
                b.Strut(P(0, 0.030f, 0), P(0, -0.150f, 0), 0.026f, S.Steel);
                break;
            case ToolKind.Shears:
                foreach (var s in new[] { -1f, 1f })
                {
                    b.Strut(P(0, 0, -0.045f), P(s * 0.026f, 0, 0.040f), 0.018f, S.Iron); // bow
                    b.Strut(P(s * 0.026f, 0, 0.040f), P(s * 0.010f, 0, 0.165f), 0.024f, S.Steel.Lightened(0.15f));
                }
                break;
            case ToolKind.Musket:
                b.Strut(P(0, -0.035f, -0.13f), P(0, 0.005f, 0.02f), 0.044f, S.WoodDark.On(Surface.Plain));
                b.Strut(P(0, 0.005f, 0.02f), P(0, 0.010f, 0.24f), 0.034f, wood);
                b.Strut(P(0, 0.026f, 0.02f), P(0, 0.026f, 0.40f), 0.022f, S.Iron);
                break;
            case ToolKind.Bow:
                // Upright in a hand that is stretched out ahead: the belly points away from the arm, the string is on the near side.
                foreach (var s in new[] { -1f, 1f })
                {
                    b.Strut(P(0, -0.012f, 0), P(0, 0.004f, s * 0.120f), 0.026f, S.WoodDark.On(Surface.Plain));
                    b.Strut(P(0, 0.004f, s * 0.120f), P(0, 0.070f, s * 0.225f), 0.020f, wood);
                    b.Strut(P(0, 0.070f, s * 0.225f), P(0, 0.085f, 0), 0.008f, S.Bone);
                }
                break;
            case ToolKind.Arrow:
                Handle(0f, 0.25f, 0.012f);
                b.Strut(P(0, 0, 0.25f), P(0, 0, 0.29f), 0.022f, S.StoneDark.On(Surface.Plain));
                b.M.Box(P(0, -0.018f, 0.025f), P(0.006f, 0.036f, 0.050f), S.Bone);
                break;
            case ToolKind.Rod:
                Handle(-0.10f, 0.26f, 0.024f);
                b.Strut(P(0, 0, 0.26f), RodTip, 0.014f, wood.Lightened(0.08f));
                break;
            case ToolKind.Bowl:
                // Stands level on a hand that is stretched out ahead.
                b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), P(0, -0.02f, 0.02f)), () =>
                {
                    b.M.Cylinder(Vector3.Zero, 0.048f, 0.050f, S.WoodDark.On(Surface.Plain), 8, 0.085f);
                    b.M.Lump(P(0, 0.052f, 0), P(0.066f, 0.024f, 0.066f), S.SpicePod, 0, 0.1f, 2);
                });
                break;
        }
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>End of the fishing rod, where the line hangs.</summary>
    public static readonly Vector3 RodTip = new(0, 0, 0.60f);

    /// <summary>Fishing line of length 1 from the origin up.</summary>
    public static ArrayMesh Line()
    {
        var b = NewKit();
        b.Strut(Vector3.Zero, Vector3.Up, 0.007f, S.Bone);
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>What hangs at the line, below the origin: the float, or a fish.</summary>
    public static ArrayMesh Catch(bool fish)
    {
        var b = NewKit();
        if (fish)
        {
            b.M.Lump(new Vector3(0, -0.070f, 0), new Vector3(0.024f, 0.075f, 0.040f), S.Steel.On(Surface.Plain), 1, 0f);
            b.M.Lump(new Vector3(0, -0.075f, 0.022f), new Vector3(0.018f, 0.055f, 0.022f), S.Bone, 0, 0f); // belly
            b.M.TaperedBox(new Vector3(0, -0.185f, 0), new Vector2(0.012f, 0.085f), new Vector2(0.012f, 0.020f), 0.055f, S.Steel.On(Surface.Plain).Darkened(0.15f));
        }
        else
        {
            b.M.Lump(Vector3.Zero, new Vector3(0.026f, 0.026f, 0.026f), S.SignalRed, 1, 0f);
            b.M.Lump(new Vector3(0, -0.012f, 0), new Vector3(0.024f, 0.020f, 0.024f), S.Bone, 0, 0f);
        }
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>A young deer over the shoulders of the hunter, in the place of the pack.</summary>
    public static ArrayMesh Prey()
    {
        var b = NewKit();
        var coat = S.Cow.Lerp(S.Ochre.Color, 0.35f);
        b.M.Lump(new Vector3(0, 0.120f, 0.040f), new Vector3(0.150f, 0.050f, 0.055f), coat, 1, 0.02f);
        b.Strut(new Vector3(0.130f, 0.120f, 0.045f), new Vector3(0.180f, 0.070f, 0.095f), 0.042f, coat);
        b.M.Lump(new Vector3(0.190f, 0.055f, 0.110f), new Vector3(0.032f, 0.036f, 0.044f), coat.Darkened(0.08f), 1, 0f);
        foreach (var x in new[] { -0.125f, 0.095f })
            b.Strut(new Vector3(x, 0.105f, 0.050f), new Vector3(x * 1.05f, -0.010f, 0.115f), 0.022f, coat.Darkened(0.18f));
        b.M.Lump(new Vector3(-0.155f, 0.125f, 0.030f), new Vector3(0.022f, 0.022f, 0.022f), S.Bone, 0, 0f); // tail
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>Basket on the back with something in it.</summary>
    public static ArrayMesh Pack()
    {
        var b = NewKit();
        b.M.Cylinder(new Vector3(0, -0.03f, 0), 0.075f, 0.17f, S.Straw, 8, 0.10f, S.WoodDark.On(Surface.Plain));
        b.M.Lump(new Vector3(-0.03f, 0.15f, 0.01f), new Vector3(0.055f, 0.045f, 0.055f), S.Canvas.On(Surface.Plain), 0, 0.1f, 2);
        b.M.Lump(new Vector3(0.035f, 0.15f, -0.01f), new Vector3(0.050f, 0.050f, 0.050f), S.WoodLight.On(Surface.Plain), 0, 0.1f, 3);
        return b.M.ToMesh(Materials.Painted);
    }

    /// <summary>Rolled up fleece on the back of the shepherd.</summary>
    public static ArrayMesh FleeceBundle()
    {
        var b = NewKit();
        var core = new Vector3(0, 0.05f, 0);
        foreach (var (x, i) in new[] { (-0.075f, 1), (0f, 2), (0.075f, 3) })
            b.M.Lump(new Vector3(x, 0.05f + (i == 2 ? 0.015f : 0f), 0), new Vector3(0.070f, 0.085f, 0.080f), S.Fleece, 1, 0.08f, i, core);
        b.Strut(new Vector3(-0.040f, 0.135f, 0.02f), new Vector3(-0.040f, -0.02f, -0.070f), 0.016f, Leather);
        b.Strut(new Vector3(0.040f, 0.135f, 0.02f), new Vector3(0.040f, -0.02f, -0.070f), 0.016f, Leather);
        return b.M.ToMesh(Materials.Creature);
    }

    public static void Torso(BuildingKit b, Paint coat, Paint? apron = null)
    {
        b.M.Cylinder(new Vector3(0, 0.155f, 0), 0.118f, 0.11f, coat, 8, 0.090f);
        b.M.Cylinder(new Vector3(0, 0.265f, 0), 0.094f, 0.024f, Leather, 8);
        b.M.Cylinder(new Vector3(0, 0.289f, 0), 0.090f, 0.095f, coat.Lightened(0.05f), 8, 0.096f);
        b.M.Cylinder(new Vector3(0, 0.384f, 0), 0.096f, 0.040f, coat.Lightened(0.05f), 8, 0.045f);
        if (apron is { } paint) b.M.TaperedBox(new Vector3(0, 0.150f, 0.094f), new Vector2(0.12f, 0.03f), new Vector2(0.09f, 0.02f), 0.21f, paint);
    }

    public static void Head(BuildingKit b, Hat hat, Paint coat, Paint skin)
    {
        b.M.Lump(new Vector3(0, 0.490f, 0), new Vector3(0.078f, 0.082f, 0.078f), skin, 1, 0f);
        b.M.Box(new Vector3(0, 0.470f, 0.074f), new Vector3(0.022f, 0.026f, 0.022f), skin.Darkened(0.06f));
        if (hat != Hat.None && hat != Hat.Feathers) // hair below the hat
            b.M.Lump(new Vector3(0, 0.495f, -0.016f), new Vector3(0.082f, 0.074f, 0.076f), S.Trousers, 1, 0f);
        switch (hat)
        {
            case Hat.Straw:
                b.M.Cylinder(new Vector3(0, 0.530f, 0), 0.150f, 0.018f, S.Straw.On(Surface.Plain), 10, 0.125f);
                b.M.Cylinder(new Vector3(0, 0.548f, 0), 0.080f, 0.055f, S.Straw.On(Surface.Plain), 8, 0.058f);
                b.M.Cylinder(new Vector3(0, 0.546f, 0), 0.083f, 0.016f, coat.Darkened(0.1f), 8);
                break;
            case Hat.Felt:
                b.M.Cylinder(new Vector3(0, 0.528f, 0), 0.118f, 0.016f, S.Trousers, 9);
                b.M.Cylinder(new Vector3(0, 0.544f, 0), 0.082f, 0.075f, S.Trousers.Lightened(0.05f), 8, 0.050f);
                b.M.Box(new Vector3(0.078f, 0.545f, -0.02f), new Vector3(0.012f, 0.10f, 0.035f), S.SignalRed);
                break;
            case Hat.Cap:
                b.M.Lump(new Vector3(0, 0.545f, -0.004f), new Vector3(0.090f, 0.044f, 0.090f), coat.Darkened(0.25f), 1, 0f);
                break;
            case Hat.FireHelmet:
                b.M.Cylinder(new Vector3(0, 0.522f, -0.012f), 0.112f, 0.014f, S.Gold, 9);
                b.M.Cylinder(new Vector3(0, 0.536f, 0), 0.090f, 0.062f, S.Gold, 8, 0.040f);
                b.M.Box(new Vector3(0, 0.560f, 0), new Vector3(0.018f, 0.055f, 0.13f), S.Gold.Darkened(0.12f));
                break;
            case Hat.Morion:
                b.M.Cylinder(new Vector3(0, 0.520f, 0), 0.108f, 0.016f, S.Steel, 9, 0.094f);
                b.M.Cylinder(new Vector3(0, 0.536f, 0), 0.088f, 0.070f, S.Steel, 8, 0.036f);
                b.M.Box(new Vector3(0, 0.575f, 0), new Vector3(0.016f, 0.052f, 0.12f), S.Steel.Lightened(0.1f));
                break;
            case Hat.Tricorne:
                b.M.Cylinder(new Vector3(0, 0.525f, 0), 0.105f, 0.045f, S.Tarred.On(Surface.Plain), 3, 0.160f);
                b.M.Cylinder(new Vector3(0, 0.535f, 0), 0.074f, 0.060f, S.Tarred.On(Surface.Plain).Lightened(0.05f), 7, 0.055f);
                b.M.Box(new Vector3(-0.055f, 0.555f, 0.04f), new Vector3(0.05f, 0.05f, 0.016f), S.Canvas.On(Surface.Plain));
                break;
            case Hat.Feathers:
                b.M.Lump(new Vector3(0, 0.512f, -0.018f), new Vector3(0.083f, 0.068f, 0.078f), S.Coal.On(Surface.Plain), 1, 0f);
                b.M.Cylinder(new Vector3(0, 0.512f, 0), 0.085f, 0.022f, coat, 8);
                foreach (var (x, h, paint) in new[] { (-0.035f, 0.10f, S.Bone), (0f, 0.14f, S.SignalRed), (0.035f, 0.10f, S.Bone) })
                    b.M.TaperedBox(new Vector3(x, 0.520f, -0.080f), new Vector2(0.018f, 0.010f), new Vector2(0.034f, 0.010f), h, paint);
                break;
        }
    }

    public static void Leg(BuildingKit b, Vector3 hip)
    {
        b.M.TaperedBox(hip + new Vector3(0, -0.135f, 0), new Vector2(0.066f, 0.070f), new Vector2(0.080f, 0.085f), 0.145f, S.Trousers);
        b.M.Box(hip + new Vector3(0, -0.205f, 0.012f), new Vector3(0.076f, 0.075f, 0.105f), Leather);
    }

    public static void Arm(BuildingKit b, Vector3 shoulder, Vector3 reach, Paint sleeve, Paint skin)
    {
        b.Strut(shoulder + new Vector3(0, 0.012f, 0), shoulder + reach * 0.85f, 0.062f, sleeve);
        b.M.Lump(shoulder + reach, new Vector3(0.034f, 0.034f, 0.034f), skin, 0, 0f);
    }

    /// <summary>Complete standing figure for units. Arms reach to the given points relative to the shoulders.</summary>
    private static void Soldier(BuildingKit b, Paint coat, Hat hat, Vector3 right, Vector3 left)
    {
        Leg(b, new Vector3(-0.052f, Hip, 0));
        Leg(b, new Vector3(0.052f, Hip, 0));
        Torso(b, coat);
        // Shoulder belt, so that the figure is more than a cone in the player's colour.
        b.Strut(new Vector3(-0.080f, 0.400f, 0.070f), new Vector3(0.075f, 0.275f, 0.098f), 0.026f, S.Canvas.On(Surface.Plain));
        Head(b, hat, coat, S.Skin);
        Arm(b, new Vector3(-0.112f, Shoulder, 0), right, coat.Darkened(0.12f), S.Skin);
        Arm(b, new Vector3(0.112f, Shoulder, 0), left, coat.Darkened(0.12f), S.Skin);
    }

    // ---------------------------------------------------------------- horses and carts

    public static void Horse(BuildingKit b, Paint coat, float size = 1f)
    {
        var dark = coat.Darkened(0.35f);
        Vector3 P(float x, float y, float z) => new Vector3(x, y, z) * size;
        b.M.Lump(P(0, 0.250f, 0), P(0.092f, 0.092f, 0.200f), coat, 1, 0.03f);
        b.M.Lump(P(0, 0.262f, -0.125f), P(0.090f, 0.090f, 0.092f), coat, 1, 0.02f, 2);
        b.Strut(P(0, 0.265f, 0.130f), P(0, 0.430f, 0.225f), 0.090f * size, coat);
        b.Strut(P(0, 0.440f, 0.195f), P(0, 0.375f, 0.345f), 0.074f * size, coat.Lightened(0.04f));
        b.M.Lump(P(0, 0.372f, 0.345f), P(0.038f, 0.036f, 0.036f), dark, 0, 0f);
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Pyramid(P(s * 0.026f, 0.468f, 0.200f), 0.024f * size, 0.020f * size, 0.045f * size, coat);
            b.Strut(P(s * 0.050f, 0.215f, 0.130f), P(s * 0.052f, 0, 0.140f), 0.046f * size, coat.Darkened(0.12f));
            b.Strut(P(s * 0.050f, 0.215f, -0.140f), P(s * 0.052f, 0, -0.150f), 0.048f * size, coat.Darkened(0.12f));
            foreach (var z in new[] { 0.140f, -0.150f }) b.M.Box(P(s * 0.052f, -0.002f, z), P(0.056f, 0.040f, 0.060f), dark);
        }
        b.Strut(P(0, 0.300f, 0.085f), P(0, 0.475f, 0.180f), 0.034f * size, dark); // mane
        b.Strut(P(0, 0.300f, -0.200f), P(0, 0.110f, -0.270f), 0.044f * size, dark); // tail
    }

    // Draught pony in wagon coordinates. The neck, tail and legs have local joint origins.
    public static readonly Vector3 PonyNeck = new(0, 0.215f, 0.390f), PonyTail = new(0, 0.235f, 0.140f);
    public const float PonyHip = 0.170f, WheelRadius = 0.096f;

    public static ArrayMesh Pony()
    {
        var b = NewKit();
        b.M.Lump(new(0, 0.211f, 0.300f), new(0.093f, 0.092f, 0.171f), S.Horse, 1, 0.025f);
        b.M.Lump(new(0, 0.222f, 0.202f), new(0.091f, 0.090f, 0.090f), S.Horse.Lightened(0.05f), 1, 0.02f, 2);
        // Padded collar and the brass fittings where the shafts end.
        b.M.Lump(new(0, 0.218f, 0.356f), new(0.104f, 0.101f, 0.036f), Leather, 1, 0f);
        foreach (var side in new[] { -1, 1 })
            b.M.Box(new(side * 0.099f, 0.192f, 0.355f), new(0.019f, 0.035f, 0.035f), S.Gold);
        return b.M.ToMesh(Materials.Creature);
    }

    public static ArrayMesh PonyHead()
    {
        var b = NewKit();
        var mane = S.Horse.Darkened(0.56f);
        b.Strut(Vector3.Zero, new(0, 0.141f, 0.065f), 0.105f, S.Horse);
        b.Strut(new(0, 0.064f, -0.025f), new(0, 0.191f, 0.043f), 0.053f, mane);
        b.M.Lump(new(0, 0.140f, 0.087f), new(0.073f, 0.077f, 0.084f), S.Horse, 1, 0.02f);
        b.Strut(new(0, 0.148f, 0.103f), new(0, 0.092f, 0.181f), 0.096f, S.Horse.Lightened(0.07f));
        b.M.Lump(new(0, 0.092f, 0.181f), new(0.058f, 0.048f, 0.052f), Leather, 1, 0f);
        b.Strut(new(0, 0.207f, 0.112f), new(0, 0.136f, 0.207f), 0.025f, S.Canvas);
        foreach (var side in new[] { -1, 1 })
        {
            b.M.Pyramid(new(side * 0.037f, 0.190f, 0.062f), 0.035f, 0.039f, 0.065f, S.Horse);
            b.M.Box(new(side * 0.061f, 0.140f, 0.123f), new(0.018f, 0.022f, 0.021f), mane);
        }
        return b.M.ToMesh(Materials.Creature);
    }

    public static ArrayMesh PonyLeg()
    {
        var b = NewKit();
        b.Strut(Vector3.Zero, new(0, -0.120f, 0), 0.046f, S.Horse.Darkened(0.1f));
        b.M.Box(new(0, -0.146f, 0), new(0.043f, 0.043f, 0.044f), S.Canvas);
        b.M.Box(new(0, -PonyHip, 0.006f), new(0.053f, 0.032f, 0.061f), Leather);
        return b.M.ToMesh(Materials.Creature);
    }

    public static ArrayMesh PonyTailMesh()
    {
        var b = NewKit();
        b.Strut(Vector3.Zero, new(0, -0.068f, -0.046f), 0.042f, S.Horse.Darkened(0.52f));
        b.M.Lump(new(0, -0.092f, -0.052f), new(0.035f, 0.068f, 0.032f), S.Horse.Darkened(0.56f), 0, 0f);
        return b.M.ToMesh(Materials.Creature);
    }

    public static ArrayMesh WagonAxle()
    {
        var b = NewKit();
        b.M.Box(new(0, -0.0155f, 0), new(0.367f, 0.031f, 0.031f), S.Iron);
        foreach (var side in new[] { -1, 1 })
        {
            b.At(new(side * 0.158f, 0, 0), Mathf.Pi / 2f, () => b.Wheel(Vector3.Zero, WheelRadius));
            b.M.Box(new(side * 0.177f, -0.021f, 0), new(0.022f, 0.042f, 0.042f), S.Bronze);
        }
        return b.M.ToMesh(Materials.Creature);
    }

    public static ArrayMesh Wagon()
    {
        var b = NewKit();
        foreach (var s in new[] { -1f, 1f })
            b.Strut(new(s * 0.103f, 0.148f, -0.02f), new(s * 0.099f, 0.209f, 0.355f), 0.022f, S.WoodDark);
        b.M.Box(new Vector3(0, 0.115f, -0.205f), new Vector3(0.235f, 0.030f, 0.42f), S.Wood);
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new(s * 0.116f, 0.125f, -0.205f), new(0.018f, 0.065f, 0.42f), S.Wood);
            b.M.Box(new(s * 0.117f, 0.193f, -0.205f), new(0.022f, 0.032f, 0.43f), S.WoodLight);
            foreach (var z in new[] { -0.40f, -0.205f, -0.01f })
                b.M.Box(new(s * 0.129f, 0.115f, z), new(0.020f, 0.110f, 0.024f), S.WoodDark);
        }
        foreach (var z in new[] { -0.41f, 0.0f }) b.M.Box(new Vector3(0, 0.140f, z), new Vector3(0.235f, 0.065f, 0.018f), S.WoodLight);
        return b.M.ToMesh(Materials.Creature);
    }

    /// <summary>Load of the wagon in white, tinted per good: sacks and a chest.</summary>
    public static ArrayMesh WagonLoad()
    {
        var b = NewKit();
        var cloth = new Paint(Colors.White, Surface.Cloth);
        b.M.Lump(new Vector3(-0.045f, 0.205f, -0.325f), new Vector3(0.080f, 0.075f, 0.080f), cloth, 1, 0.08f, 1);
        b.M.Lump(new Vector3(0.055f, 0.200f, -0.300f), new Vector3(0.065f, 0.070f, 0.075f), cloth.Darkened(0.08f), 1, 0.08f, 2);
        b.M.Lump(new Vector3(0.005f, 0.270f, -0.300f), new Vector3(0.070f, 0.060f, 0.070f), cloth, 1, 0.08f, 3);
        b.M.Box(new Vector3(0, 0.145f, -0.105f), new Vector3(0.185f, 0.120f, 0.150f), new Paint(Colors.White.Darkened(0.12f), Surface.Wood), new Paint(Colors.White, Surface.Wood));
        foreach (var z in new[] { -0.155f, -0.055f }) b.M.Box(new Vector3(0, 0.143f, z), new Vector3(0.195f, 0.130f, 0.018f), Colors.White.Darkened(0.45f));
        return b.M.ToMesh(Materials.Creature);
    }

    /// <summary>Round canvas tilt over the wagon, for the owner's colour (accent material).</summary>
    public static ArrayMesh WagonTilt(Material accent)
    {
        var b = NewKit();
        const int n = 7;
        for (var i = 0; i < n; i++)
        {
            Vector3 P(int k, float z)
            {
                var a = Mathf.Pi * k / n;
                return new Vector3(Mathf.Cos(a) * 0.130f, 0.195f + Mathf.Sin(a) * 0.175f, z);
            }
            b.M.Quad(P(i, -0.435f), P(i, 0.005f), P(i + 1, 0.005f), P(i + 1, -0.435f), S.Cloth.Darkened(i % 2 * 0.05f), new Vector3(0, 0.2f, -0.2f));
            b.M.Tri(P(i, -0.430f), P(i + 1, -0.430f), new Vector3(0, 0.195f, -0.430f), S.Cloth.Darkened(0.18f), new Vector3(0, 0.2f, -0.2f));
            b.M.Tri(P(i, 0f), P(i + 1, 0f), new Vector3(0, 0.195f, 0f), S.Cloth.Darkened(0.12f), new Vector3(0, 0.2f, -0.2f));
        }
        return b.M.ToMesh(accent);
    }

    /// <summary>Ribs, trims and lantern of the market cart.</summary>
    public static ArrayMesh WagonTiltTrim()
    {
        var b = NewKit();
        foreach (var z in new[] { -0.430f, -0.215f, 0f })
        for (var i = 0; i < 7; i++)
        {
            float a = Mathf.Pi * i / 7f, c = Mathf.Pi * (i + 1) / 7f;
            b.Strut(new Vector3(Mathf.Cos(a) * 0.136f, 0.195f + Mathf.Sin(a) * 0.181f, z), new Vector3(Mathf.Cos(c) * 0.136f, 0.195f + Mathf.Sin(c) * 0.181f, z), 0.020f, S.Canvas.On(Surface.Plain));
        }
        b.M.Box(new Vector3(0.100f, 0.235f, 0.030f), new Vector3(0.036f, 0.046f, 0.036f), S.Lantern);
        return b.M.ToMesh(Materials.Creature);
    }

    /// <summary>Tip of the nozzle of <see cref="FireEngine"/>, where the jet starts.</summary>
    public static readonly Vector3 FireNozzle = new(0, 0.455f, 0.275f);

    /// <summary>Red fire engine: water barrel, copper pump and nozzle, lever, pushed by the bar at the back.</summary>
    public static ArrayMesh FireEngine()
    {
        var b = NewKit();
        b.M.Box(new Vector3(0, 0.115f, 0), new Vector3(0.24f, 0.040f, 0.46f), S.WoodDark);
        b.M.Cylinder(new Vector3(0, 0.155f, 0.045f), 0.130f, 0.190f, S.SignalRed, 10, 0.118f, S.Pool.On(Surface.Plain));
        foreach (var y in new[] { 0.180f, 0.300f }) b.M.Cylinder(new Vector3(0, y, 0.045f), 0.136f, 0.022f, S.Gold, 10);
        b.M.Cylinder(new Vector3(0, 0.155f, -0.145f), 0.045f, 0.220f, S.Copper, 7);
        b.M.Lump(new Vector3(0, 0.385f, -0.145f), new Vector3(0.050f, 0.045f, 0.050f), S.Copper, 1, 0f);
        b.Strut(new Vector3(0, 0.400f, -0.145f), new Vector3(0, 0.470f, 0.150f), 0.022f, S.Iron);
        b.M.Box(new Vector3(0, 0.460f, 0.145f), new Vector3(0.200f, 0.022f, 0.022f), S.WoodLight);
        b.Strut(new Vector3(0, 0.310f, 0.160f), FireNozzle, 0.030f, S.Copper);
        foreach (var s in new[] { -1f, 1f })
        {
            b.Strut(new Vector3(s * 0.085f, 0.140f, -0.20f), new Vector3(s * 0.085f, 0.270f, -0.36f), 0.022f, S.Wood);
            foreach (var z in new[] { -0.130f, 0.135f }) b.At(new Vector3(s * 0.148f, 0.090f, z), Mathf.Pi / 2f, () => b.Wheel(Vector3.Zero, 0.090f));
        }
        b.M.Box(new Vector3(0, 0.260f, -0.36f), new Vector3(0.200f, 0.024f, 0.024f), S.Wood);
        return b.M.ToMesh(Materials.Painted);
    }

    // ---------------------------------------------------------------- units (DD-071, DD-083)

    /// <summary>Soldier in the owner's colour, facing +Z. Unknown ids get the pikeman.</summary>
    public static ArrayMesh Unit(string id, Color owner)
    {
        var b = NewKit();
        var coat = new Paint(owner.Lerp(S.Trousers.Color, 0.10f));
        switch (id)
        {
            case "cavalry": Rider(b, coat); break;
            case "musketeer":
                Soldier(b, coat, Hat.Tricorne, new Vector3(0.05f, -0.085f, 0.12f), new Vector3(-0.06f, -0.055f, 0.20f));
                b.Strut(new Vector3(-0.085f, 0.300f, 0.02f), new Vector3(-0.055f, 0.325f, 0.20f), 0.042f, S.Wood);
                b.Strut(new Vector3(-0.055f, 0.330f, 0.16f), new Vector3(0.010f, 0.380f, 0.52f), 0.024f, S.Iron);
                break;
            case "cannoneer":
                b.At(new Vector3(0.10f, 0, -0.17f), 0f, () => Soldier(b, coat, Hat.Cap, new Vector3(0, -0.10f, 0.14f), new Vector3(0.02f, -0.15f, 0.08f)));
                b.Strut(new Vector3(-0.03f, 0.310f, -0.03f), new Vector3(-0.03f, 0.245f, 0.28f), 0.020f, S.WoodLight); // ramrod
                b.At(new Vector3(-0.03f, 0, 0.22f), -Mathf.Pi / 2f, () => b.Cannon(0, 0, 0f, 0.85f, S.Iron));
                break;
            case "native_warrior":
                Leg(b, new Vector3(-0.052f, Hip, 0), S.SkinDark);
                Leg(b, new Vector3(0.052f, Hip, 0), S.SkinDark);
                b.M.Cylinder(new Vector3(0, 0.135f, 0), 0.112f, 0.115f, coat, 8, 0.090f);
                b.M.Cylinder(new Vector3(0, 0.250f, 0), 0.084f, 0.135f, S.SkinDark, 8, 0.098f);
                b.M.Cylinder(new Vector3(0, 0.385f, 0), 0.098f, 0.040f, S.SkinDark, 8, 0.045f);
                b.M.Cylinder(new Vector3(0, 0.395f, 0), 0.080f, 0.022f, S.Ochre, 8, 0.062f); // necklace
                Head(b, Hat.Feathers, coat, S.SkinDark);
                Arm(b, new Vector3(-0.112f, Shoulder, 0), new Vector3(-0.03f, -0.10f, 0.11f), S.SkinDark, S.SkinDark);
                Arm(b, new Vector3(0.112f, Shoulder, 0), new Vector3(0.02f, -0.13f, 0.08f), S.SkinDark, S.SkinDark);
                b.M.Box(new Vector3(-0.145f, 0.02f, 0.115f), new Vector3(0.024f, 0.72f, 0.024f), S.WoodLight.On(Surface.Plain));
                b.M.Pyramid(new Vector3(-0.145f, 0.74f, 0.115f), 0.050f, 0.030f, 0.110f, S.StoneDark.On(Surface.Plain));
                b.At(new Vector3(0.135f, 0.27f, 0.125f), 0.35f, () => RoundShield(b, S.Hide.On(Surface.Plain), coat));
                break;
            default:
                Soldier(b, coat, Hat.Morion, new Vector3(-0.02f, -0.10f, 0.11f), new Vector3(0.02f, -0.13f, 0.08f));
                b.M.Box(new Vector3(-0.135f, 0.02f, 0.115f), new Vector3(0.024f, 0.80f, 0.024f), S.WoodDark.On(Surface.Plain));
                b.M.Pyramid(new Vector3(-0.135f, 0.82f, 0.115f), 0.052f, 0.030f, 0.120f, S.Steel);
                b.At(new Vector3(0.135f, 0.27f, 0.125f), 0.35f, () => RoundShield(b, coat, S.Gold));
                break;
        }
        return b.M.ToMesh(Materials.Painted);
    }

    private static void Leg(BuildingKit b, Vector3 hip, Paint skin) =>
        b.M.TaperedBox(hip + new Vector3(0, -0.20f, 0), new Vector2(0.060f, 0.080f), new Vector2(0.078f, 0.080f), 0.21f, skin);

    /// <summary>Shield facing +Z.</summary>
    private static void RoundShield(BuildingKit b, Paint field, Paint boss) => b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), Vector3.Zero), () =>
    {
        b.M.Cylinder(Vector3.Zero, 0.115f, 0.018f, S.WoodDark.On(Surface.Plain), 10);
        b.M.Cylinder(new Vector3(0, 0.018f, 0), 0.096f, 0.010f, field, 10, 0.080f);
        b.M.Cylinder(new Vector3(0, 0.028f, 0), 0.034f, 0.018f, boss, 7, 0.016f);
    });

    private static void Rider(BuildingKit b, Paint coat)
    {
        Horse(b, S.Horse, 1.08f);
        b.M.Box(new Vector3(0, 0.255f, -0.045f), new Vector3(0.205f, 0.115f, 0.210f), coat.Darkened(0.18f)); // saddle cloth
        b.M.Box(new Vector3(0, 0.250f, -0.045f), new Vector3(0.212f, 0.020f, 0.217f), S.Gold);
        foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(s * 0.085f, 0.375f, -0.03f), new Vector3(s * 0.125f, 0.180f, 0.04f), 0.066f, S.Trousers);
        b.At(new Vector3(0, 0.175f, -0.045f), 0f, () =>
        {
            Torso(b, coat);
            Head(b, Hat.Morion, coat, S.Skin);
            Arm(b, new Vector3(-0.112f, Shoulder, 0), new Vector3(-0.02f, -0.11f, 0.10f), coat.Darkened(0.12f), S.Skin);
            Arm(b, new Vector3(0.112f, Shoulder, 0), new Vector3(-0.06f, -0.10f, 0.13f), coat.Darkened(0.12f), S.Skin);
        });
        b.Strut(new Vector3(-0.135f, 0.440f, -0.24f), new Vector3(-0.135f, 0.520f, 0.52f), 0.026f, S.WoodLight.On(Surface.Plain));
        b.Strut(new Vector3(-0.135f, 0.520f, 0.52f), new Vector3(-0.135f, 0.530f, 0.61f), 0.034f, S.Steel);
        b.M.TriFacing(new Vector3(-0.150f, 0.505f, 0.47f), new Vector3(-0.150f, 0.490f, 0.31f), new Vector3(-0.150f, 0.390f, 0.39f), coat, Vector3.Left);
        b.M.TriFacing(new Vector3(-0.148f, 0.505f, 0.47f), new Vector3(-0.148f, 0.490f, 0.31f), new Vector3(-0.148f, 0.390f, 0.39f), coat, Vector3.Right);
    }
}
