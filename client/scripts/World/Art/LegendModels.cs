using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Bigfoot and the monster in the sea (DD-171). Everything faces +Z. Bigfoot stands at y = 0, the parts of the monster have the
/// surface of the sea at y = 0. Limbs, head and humps are meshes of their own, <see cref="LegendRenderer"/> moves them.
/// Guide: <c>docs/art-direction/asset-production-guide.md</c>.</summary>
public static class LegendModels
{
    /// <summary>Joints of Bigfoot: legs and arms hang down from theirs. Shoulder and neck count from the hip.</summary>
    public const float Hip = 0.42f, HipSide = 0.088f, Shoulder = 0.35f, ShoulderSide = 0.190f, Neck = 0.45f;

    private static ArrayMesh? _torso, _head, _arm, _leg, _neck, _hump, _tail;

    private static ArrayMesh Make(Action<BuildingKit> build)
    {
        var kit = new BuildingKit(1, 1, 0);
        build(kit);
        return kit.M.ToMesh(Materials.Creature);
    }

    // ---------------------------------------------------------------- Bigfoot

    /// <summary>Body above the hip without head and arms: narrow hips, a heavy chest and a hump of hair between the shoulders.</summary>
    public static ArrayMesh Torso => _torso ??= Make(b =>
    {
        var core = new Vector3(0, 0.16f, 0);
        b.M.Lump(new Vector3(0, 0.02f, 0), new Vector3(0.138f, 0.115f, 0.112f), S.Bigfoot, 1, 0.05f, 1, core);
        b.M.Lump(new Vector3(0, 0.14f, 0.012f), new Vector3(0.150f, 0.135f, 0.126f), S.Bigfoot, 1, 0.05f, 2, core);
        b.M.Lump(new Vector3(0, 0.28f, 0.005f), new Vector3(0.212f, 0.145f, 0.138f), S.Bigfoot, 1, 0.05f, 3, core);
        b.M.Lump(new Vector3(0, 0.365f, -0.035f), new Vector3(0.135f, 0.082f, 0.095f), S.Bigfoot.Darkened(0.10f), 1, 0.06f, 4, core);
        b.M.Lump(new Vector3(0, 0.23f, 0.088f), new Vector3(0.092f, 0.090f, 0.062f), S.BigfootLight, 0, 0.05f, 5, core); // worn hair on the chest
    });

    public static ArrayMesh Head => _head ??= Make(b =>
    {
        var core = new Vector3(0, 0.06f, 0.02f);
        b.M.Lump(new Vector3(0, 0.070f, 0.025f), new Vector3(0.092f, 0.100f, 0.090f), S.Bigfoot, 1, 0.04f, 1, core);
        b.M.Lump(new Vector3(0, 0.160f, -0.002f), new Vector3(0.050f, 0.052f, 0.062f), S.Bigfoot.Darkened(0.08f), 0, 0.05f, 2, core); // pointed crown
        b.M.Lump(new Vector3(0, 0.056f, 0.090f), new Vector3(0.066f, 0.060f, 0.040f), S.BigfootFace, 1, 0f);
        b.M.Lump(new Vector3(0, 0.022f, 0.096f), new Vector3(0.050f, 0.034f, 0.034f), S.BigfootFace.Lightened(0.08f), 0, 0f); // muzzle
        b.M.Box(new Vector3(0, 0.088f, 0.112f), new Vector3(0.104f, 0.022f, 0.026f), S.Bigfoot.Darkened(0.15f)); // brow
        foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.028f, 0.066f, 0.120f), new Vector3(0.017f, 0.017f, 0.012f), S.Coal.On(Surface.Plain));
    });

    /// <summary>Reaches down to the knee.</summary>
    public static ArrayMesh Arm => _arm ??= Make(b =>
    {
        b.M.Lump(new Vector3(0, -0.020f, 0), new Vector3(0.078f, 0.090f, 0.084f), S.Bigfoot, 1, 0.05f, 1);
        b.M.Lump(new Vector3(0, -0.130f, 0), new Vector3(0.062f, 0.130f, 0.066f), S.Bigfoot, 1, 0.05f, 2);
        b.M.Lump(new Vector3(0, -0.300f, 0.015f), new Vector3(0.060f, 0.125f, 0.064f), S.Bigfoot.Lightened(0.05f), 1, 0.07f, 3);
        b.M.Lump(new Vector3(0, -0.435f, 0.025f), new Vector3(0.040f, 0.052f, 0.044f), S.BigfootFace, 0, 0f);
    });

    public static ArrayMesh Leg => _leg ??= Make(b =>
    {
        b.M.Lump(new Vector3(0, -0.090f, 0), new Vector3(0.090f, 0.140f, 0.096f), S.Bigfoot, 1, 0.05f, 1);
        b.M.Lump(new Vector3(0, -0.265f, -0.005f), new Vector3(0.072f, 0.125f, 0.078f), S.Bigfoot.Darkened(0.05f), 1, 0.07f, 2);
        b.M.Lump(new Vector3(0, -0.385f, 0.045f), new Vector3(0.058f, 0.035f, 0.110f), S.BigfootFace, 0, 0f); // the big foot
    });

    // ---------------------------------------------------------------- monster

    /// <summary>A rounded body along a line: one stretched lump per step.</summary>
    private static void Along(BuildingKit b, Vector3[] line, float from, float to, Paint paint, int seed)
    {
        for (var i = 0; i + 1 < line.Length; i++)
        {
            var (a, c) = (line[i], line[i + 1]);
            var way = c - a;
            var radius = Mathf.Lerp(from, to, (i + 0.5f) / (line.Length - 1));
            // Y runs along the step.
            var up = way.Normalized();
            var turn = new Basis(Vector3.Right, up.Cross(Vector3.Right).Normalized() is var z && z.LengthSquared() > 0.5f ? Mathf.Atan2(up.Z, up.Y) : 0f);
            b.M.Placed(new Transform3D(turn, (a + c) / 2f), () => b.M.Lump(Vector3.Zero, new Vector3(radius, way.Length() * 0.5f + radius * 0.75f, radius), paint, 1, 0f, seed + i));
        }
    }

    /// <summary>Neck and small head.</summary>
    public static ArrayMesh SeaNeck => _neck ??= Make(b =>
    {
        Vector3[] line = [new(0, -0.24f, -0.34f), new(0, 0.05f, -0.15f), new(0, 0.33f, -0.03f), new(0, 0.61f, 0.00f), new(0, 0.85f, 0.07f), new(0, 0.99f, 0.17f)];
        Along(b, line, 0.185f, 0.078f, S.SeaMonster, 1);
        Along(b, [.. line.Skip(1).Select(p => p + new Vector3(0, -0.025f, 0.048f))], 0.130f, 0.050f, S.SeaMonsterBelly, 11);
        b.M.Lump(new Vector3(0, 1.025f, 0.235f), new Vector3(0.088f, 0.078f, 0.120f), S.SeaMonster, 1, 0f);
        b.M.Lump(new Vector3(0, 1.000f, 0.335f), new Vector3(0.066f, 0.050f, 0.080f), S.SeaMonster.Lightened(0.08f), 1, 0f); // snout
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Lump(new Vector3(s * 0.066f, 1.060f, 0.265f), new Vector3(0.026f, 0.028f, 0.026f), S.Bone, 0, 0f);
            b.M.Box(new Vector3(s * 0.086f, 1.050f, 0.276f), new Vector3(0.014f, 0.020f, 0.018f), S.Coal.On(Surface.Plain));
            b.Strut(new Vector3(s * 0.040f, 1.080f, 0.190f), new Vector3(s * 0.058f, 1.150f, 0.165f), 0.024f, S.SeaMonster.Darkened(0.15f)); // small horns
            b.M.Box(new Vector3(s * 0.024f, 1.020f, 0.408f), new Vector3(0.012f, 0.010f, 0.010f), S.Coal.On(Surface.Plain));
        }
    });

    /// <summary>One hump with a ridge on its back. The second and third are smaller.</summary>
    public static ArrayMesh SeaHump => _hump ??= Make(b =>
    {
        b.M.Lump(new Vector3(0, -0.04f, 0), new Vector3(0.250f, 0.360f, 0.440f), S.SeaMonster, 1, 0f);
        for (var i = -1; i <= 1; i++)
            b.M.Lump(new Vector3(0, 0.315f - 0.055f * i * i, i * 0.165f), new Vector3(0.026f, 0.062f, 0.076f), S.SeaMonster.Darkened(0.15f), 0, 0f);
    });

    public static ArrayMesh SeaTail => _tail ??= Make(b =>
    {
        Along(b, [new(0, -0.20f, 0.24f), new(0, 0.05f, 0.10f), new(0, 0.24f, -0.04f), new(0, 0.36f, -0.20f)], 0.110f, 0.040f, S.SeaMonster, 1);
        foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(0, 0.36f, -0.21f), new Vector3(s * 0.150f, 0.42f, -0.34f), 0.050f, S.SeaMonster.Darkened(0.15f)); // fluke
    });
}
