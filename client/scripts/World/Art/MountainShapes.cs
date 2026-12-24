using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Members of the mountain family (DD-097).</summary>
public enum MountainKind { Reef, Small, Tall, Double, Ridge, Forest, Snowy }

/// <summary>Hand-written peaks (DD-097). A peak is a summit with lines that run down from it, turn and turn about a ridge and a gully.
/// Every line has three bends and a foot, flat faces span between neighbouring lines. Distances are shares of the length of the line, heights
/// shares of the height of the peak. Nothing here is random: <see cref="MountainModel"/> only turns, mirrors and stretches the peaks so that
/// they fit the rock tiles.</summary>
public static class MountainShapes
{
    /// <summary>Bend of a line: distance from the summit, height, degrees beside the direction of the line (crooked ridges).</summary>
    public readonly record struct Bend(float R, float H, float Aside);

    /// <param name="Turn">Direction in degrees, increasing around the peak.</param>
    /// <param name="Foot">Length of the line compared with the other lines.</param>
    /// <param name="Crest">Ridge: gets the light edge. Otherwise a gully.</param>
    public readonly record struct Line(float Turn, bool Crest, float Foot, Bend Upper, Bend Middle, Bend Lower);

    /// <param name="Spread">Length of the lines on open ground compared with the height of the peak: below 0.8 looks like a needle.</param>
    /// <param name="Grass">How readily grass grows on ledges, 0 to 1.</param>
    public sealed record Peak(string Name, float Spread, float Grass, Line[] Lines);

    private static Line Ridge(float turn, float foot, (float, float, float) a, (float, float, float) b, (float, float, float) c) => New(turn, true, foot, a, b, c);
    private static Line Gully(float turn, float foot, (float, float, float) a, (float, float, float) b, (float, float, float) c) => New(turn, false, foot, a, b, c);
    private static Line New(float turn, bool crest, float foot, (float R, float H, float A) a, (float R, float H, float A) b, (float R, float H, float A) c) =>
        new(turn, crest, foot, new(a.R, a.H, a.A), new(b.R, b.H, b.A), new(c.R, c.H, c.A));

    /// <summary>The classic summit: five crooked ridges, broad shoulders. Heavy, never a needle.</summary>
    public static readonly Peak Horn = new("horn", 0.88f, 0.25f,
    [
        Ridge(0, 1.00f, (0.22f, 0.83f, 4), (0.44f, 0.58f, -7), (0.73f, 0.34f, 5)), Gully(34, 0.84f, (0.16f, 0.81f, 0), (0.34f, 0.46f, 4), (0.63f, 0.14f, -3)),
        Ridge(66, 0.92f, (0.25f, 0.74f, -4), (0.51f, 0.45f, 6), (0.77f, 0.24f, -4)), Gully(98, 0.86f, (0.18f, 0.76f, 0), (0.39f, 0.38f, -4), (0.65f, 0.13f, 4)),
        Ridge(138, 1.00f, (0.21f, 0.85f, 5), (0.40f, 0.65f, -5), (0.69f, 0.38f, 6)), Gully(176, 0.82f, (0.17f, 0.78f, 0), (0.37f, 0.41f, 3), (0.61f, 0.16f, 0)),
        Ridge(208, 0.94f, (0.26f, 0.72f, -5), (0.48f, 0.46f, 5), (0.75f, 0.28f, -5)), Gully(238, 0.84f, (0.17f, 0.78f, 0), (0.34f, 0.43f, -3), (0.63f, 0.13f, 3)),
        Ridge(276, 1.00f, (0.23f, 0.81f, 5), (0.46f, 0.55f, -6), (0.73f, 0.32f, 4)), Gully(316, 0.82f, (0.16f, 0.78f, 0), (0.37f, 0.41f, 4), (0.61f, 0.14f, -4)),
    ]);

    /// <summary>Broad pyramid: three strong ridges, large calm faces broken low down.</summary>
    public static readonly Peak Pyramid = new("pyramid", 0.95f, 0.35f,
    [
        Ridge(8, 1.00f, (0.26f, 0.81f, -4), (0.51f, 0.53f, 6), (0.77f, 0.30f, -6)), Gully(48, 0.88f, (0.22f, 0.78f, 0), (0.41f, 0.46f, -4), (0.69f, 0.16f, 4)),
        Ridge(82, 0.92f, (0.21f, 0.76f, 0), (0.46f, 0.43f, 4), (0.73f, 0.26f, -4)), Gully(108, 0.84f, (0.20f, 0.78f, 0), (0.39f, 0.43f, 3), (0.63f, 0.14f, 0)),
        Ridge(142, 1.00f, (0.27f, 0.78f, 4), (0.48f, 0.56f, -6), (0.75f, 0.32f, 6)), Gully(188, 0.86f, (0.21f, 0.76f, 0), (0.44f, 0.38f, 4), (0.67f, 0.13f, -4)),
        Ridge(224, 0.90f, (0.22f, 0.74f, 0), (0.48f, 0.40f, -5), (0.75f, 0.22f, 4)), Ridge(258, 1.00f, (0.29f, 0.78f, -4), (0.53f, 0.50f, 6), (0.79f, 0.28f, -5)),
        Gully(310, 0.86f, (0.21f, 0.76f, 0), (0.41f, 0.41f, -4), (0.67f, 0.14f, 4)),
    ]);

    /// <summary>One long ridge with a shoulder on its way down.</summary>
    public static readonly Peak Shoulder = new("shoulder", 0.92f, 0.55f,
    [
        Ridge(0, 1.12f, (0.29f, 0.74f, 6), (0.48f, 0.60f, -6), (0.75f, 0.48f, 6)), Gully(40, 0.86f, (0.18f, 0.74f, 0), (0.41f, 0.37f, -3), (0.67f, 0.13f, 4)),
        Ridge(80, 0.92f, (0.23f, 0.78f, -4), (0.46f, 0.48f, 6), (0.73f, 0.24f, -5)), Gully(116, 0.82f, (0.17f, 0.78f, 0), (0.37f, 0.43f, 4), (0.61f, 0.16f, 0)),
        Ridge(156, 1.00f, (0.22f, 0.83f, 5), (0.44f, 0.56f, -5), (0.69f, 0.36f, 5)), Gully(196, 0.84f, (0.17f, 0.76f, 0), (0.37f, 0.41f, 3), (0.63f, 0.13f, -3)),
        Ridge(232, 0.94f, (0.26f, 0.74f, -5), (0.51f, 0.43f, 5), (0.77f, 0.26f, -4)), Gully(268, 0.84f, (0.18f, 0.76f, 0), (0.39f, 0.38f, -4), (0.63f, 0.13f, 3)),
        Ridge(300, 0.96f, (0.23f, 0.78f, 4), (0.44f, 0.53f, -5), (0.73f, 0.28f, 4)), Gully(330, 0.86f, (0.20f, 0.76f, 0), (0.41f, 0.46f, 3), (0.65f, 0.20f, 0)),
    ]);

    /// <summary>Broad mountain in steps with ledges for grass: the core of the forest mountain.</summary>
    public static readonly Peak Terraces = new("terraces", 1.05f, 1f,
    [
        Ridge(0, 1.00f, (0.22f, 0.74f, 5), (0.40f, 0.68f, -6), (0.62f, 0.36f, 6)), Gully(38, 0.88f, (0.18f, 0.66f, 0), (0.40f, 0.36f, -4), (0.62f, 0.28f, 3)),
        Ridge(78, 0.94f, (0.20f, 0.72f, -4), (0.46f, 0.44f, 5), (0.68f, 0.38f, -5)), Gully(116, 0.88f, (0.16f, 0.68f, 0), (0.34f, 0.40f, 4), (0.60f, 0.16f, 0)),
        Ridge(158, 1.00f, (0.21f, 0.76f, 4), (0.42f, 0.56f, -5), (0.60f, 0.50f, 6)), Gully(200, 0.86f, (0.18f, 0.64f, 0), (0.42f, 0.32f, 4), (0.64f, 0.24f, -3)),
        Ridge(238, 0.96f, (0.19f, 0.74f, -4), (0.36f, 0.64f, 5), (0.62f, 0.32f, -5)), Gully(274, 0.88f, (0.16f, 0.66f, 0), (0.36f, 0.38f, -4), (0.62f, 0.16f, 3)),
        Ridge(316, 0.96f, (0.22f, 0.70f, 4), (0.46f, 0.50f, -5), (0.68f, 0.44f, 4)),
    ]);

    /// <summary>Angular block that leans against a mountain, highest beside its middle.</summary>
    public static readonly Peak Crag = new("crag", 0.95f, 0.4f,
    [
        Ridge(0, 1.00f, (0.30f, 1.03f, 0), (0.52f, 0.84f, 4), (0.78f, 0.44f, -4)), Ridge(62, 0.94f, (0.32f, 0.86f, 0), (0.58f, 0.62f, -4), (0.80f, 0.36f, 4)),
        Gully(122, 0.90f, (0.30f, 0.78f, 0), (0.50f, 0.50f, 0), (0.74f, 0.24f, 0)), Ridge(178, 1.00f, (0.34f, 0.80f, 0), (0.60f, 0.60f, 4), (0.82f, 0.32f, -4)),
        Ridge(244, 0.94f, (0.32f, 0.92f, 0), (0.54f, 0.72f, -4), (0.78f, 0.40f, 4)), Gully(304, 0.90f, (0.30f, 0.92f, 0), (0.50f, 0.60f, 0), (0.74f, 0.28f, 0)),
    ]);

    /// <summary>Smaller summit beside a main one.</summary>
    public static readonly Peak Tooth = new("tooth", 0.90f, 0.3f,
    [
        Ridge(0, 1.00f, (0.26f, 0.83f, 4), (0.48f, 0.56f, -6), (0.75f, 0.30f, 5)), Gully(50, 0.86f, (0.20f, 0.78f, 0), (0.41f, 0.43f, 3), (0.67f, 0.16f, 0)),
        Ridge(104, 0.94f, (0.29f, 0.81f, -4), (0.53f, 0.55f, 6), (0.79f, 0.26f, -4)), Gully(152, 0.86f, (0.21f, 0.76f, 0), (0.41f, 0.41f, -3), (0.65f, 0.14f, 0)),
        Ridge(204, 1.00f, (0.26f, 0.76f, 5), (0.48f, 0.48f, -5), (0.75f, 0.28f, 4)), Ridge(258, 0.92f, (0.27f, 0.78f, -4), (0.51f, 0.45f, 5), (0.75f, 0.22f, -4)),
        Gully(312, 0.86f, (0.20f, 0.78f, 0), (0.39f, 0.43f, 3), (0.65f, 0.16f, 0)),
    ]);

    public static readonly Peak[] Summits = [Horn, Pyramid, Shoulder];
    public static readonly Peak[] SidePeaks = [Tooth, Shoulder, Pyramid, Horn];
}
