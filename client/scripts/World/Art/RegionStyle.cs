using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Place of a ground colour in the palette texture. Values are part of the shader contract: the same as <c>R_*</c> in
/// <c>painterly.gdshaderinc</c>.</summary>
public enum RegionColour { GrassSun, Grass, GrassShade, ForestFloor, DryGrass, TilledSoil, Dirt, DirtDark, CliffLight, Cliff, CliffDark, ShoreStone, ShoreWet, MountainLight, MountainRock, MountainDark }

/// <summary>Everything in the landscape that changes from region to region (DD-167).</summary>
/// <param name="Ground">In the order of <see cref="RegionColour"/>.</param>
/// <param name="Crown">Broadleaf trees, <paramref name="Fir"/> firs, <paramref name="Herb"/> bushes, tufts and reeds. Single plants have tints of
/// their own, which move as far as these do.</param>
public sealed record RegionPalette(Color[] Ground, Color Crown, Color Fir, Color Herb, Color WaterDeep, Color WaterMid, Color WaterShallow, Color River, Color Lake);

/// <summary>Regional colours of islands and sea (DD-167): one default palette, four regions and how strongly they show. The single place to tune them. The
/// regions are written at full strength, the game shows only <see cref="Influence"/> of them. Where which region counts: <see cref="RegionField"/>.
/// Buildings, ships, units, crops, ore and paving never change. Guide: <c>docs/art-direction/art-direction.md</c>.</summary>
public static class RegionStyle
{
    /// <summary>Share of a regional palette at its strongest place. 0 = only the default palette.</summary>
    public const float MaxInfluence = 0.22f;

    /// <summary>The same for the sea.</summary>
    public const float SeaInfluence = 0.25f;

    /// <summary>How strongly each kind of material follows its region.</summary>
    public const float GrassShare = 1.00f, FoliageShare = 0.90f, SoilShare = 0.80f, CoastShare = 0.90f, RockShare = 0.70f;

    /// <summary>Single islands are up to this much lighter or darker in their meadows.</summary>
    public const float ToneVariation = 0.015f;

    public static float ShareOf(RegionColour c) => c switch
    {
        <= RegionColour.ForestFloor => GrassShare,
        <= RegionColour.DirtDark => SoilShare,
        <= RegionColour.ShoreWet => CoastShare,
        _ => RockShare,
    };

    public static readonly RegionPalette Default = new(
    [
        ArtStyle.GrassSun, ArtStyle.Grass, ArtStyle.GrassShade, ArtStyle.ForestFloor, ArtStyle.DryGrass, ArtStyle.TilledSoil, ArtStyle.Dirt, ArtStyle.DirtDark,
        ArtStyle.CliffLight, ArtStyle.Cliff, ArtStyle.CliffDark, ArtStyle.ShoreStone, ArtStyle.ShoreWet,
        ArtStyle.MountainLight, ArtStyle.MountainRock, ArtStyle.MountainDark,
    ], ArtStyle.TreeTints[1], ArtStyle.FirTint, ArtStyle.MeadowTuft, ArtStyle.WaterDeep, ArtStyle.WaterMid, ArtStyle.WaterShallow, ArtStyle.River, ArtStyle.LakeDeep);

    /// <summary>Deeper, cooler green, deep blue water. Blue and violet only in the dark tones.</summary>
    public static readonly RegionPalette North = new(
    [
        new(0.360f, 0.610f, 0.270f), new(0.250f, 0.530f, 0.225f), new(0.140f, 0.390f, 0.270f), new(0.120f, 0.310f, 0.200f), new(0.600f, 0.450f, 0.345f), new(0.350f, 0.255f, 0.230f), new(0.640f, 0.510f, 0.410f), new(0.440f, 0.340f, 0.300f),
        new(0.640f, 0.530f, 0.430f), new(0.460f, 0.370f, 0.320f), new(0.260f, 0.225f, 0.310f), new(0.430f, 0.440f, 0.480f), new(0.220f, 0.230f, 0.300f),
        new(0.720f, 0.750f, 0.810f), new(0.490f, 0.510f, 0.580f), new(0.310f, 0.310f, 0.440f),
    ], new(0.160f, 0.400f, 0.200f), new(0.090f, 0.290f, 0.255f), new(0.240f, 0.490f, 0.230f), new(0.005f, 0.190f, 0.500f), new(0.010f, 0.270f, 0.560f), new(0.050f, 0.410f, 0.660f), new(0.030f, 0.330f, 0.590f), new(0.010f, 0.250f, 0.540f));

    /// <summary>Fresh, lively summer green, clear blue water.</summary>
    public static readonly RegionPalette East = new(
    [
        new(0.470f, 0.790f, 0.110f), new(0.320f, 0.710f, 0.090f), new(0.190f, 0.600f, 0.100f), new(0.240f, 0.490f, 0.100f), new(0.770f, 0.610f, 0.240f), new(0.500f, 0.340f, 0.180f), new(0.810f, 0.650f, 0.390f), new(0.620f, 0.460f, 0.250f),
        new(0.850f, 0.670f, 0.390f), new(0.680f, 0.490f, 0.250f), new(0.430f, 0.310f, 0.160f), new(0.570f, 0.510f, 0.400f), new(0.350f, 0.310f, 0.230f),
        new(0.840f, 0.800f, 0.700f), new(0.650f, 0.610f, 0.530f), new(0.480f, 0.450f, 0.410f),
    ], new(0.270f, 0.610f, 0.110f), new(0.160f, 0.460f, 0.190f), new(0.320f, 0.690f, 0.100f), new(0.010f, 0.400f, 0.760f), new(0.010f, 0.490f, 0.810f), new(0.050f, 0.620f, 0.880f), new(0.050f, 0.530f, 0.800f), new(0.015f, 0.430f, 0.770f));

    /// <summary>Golden and olive meadows, warm earth and rock. Poor soil turns brown instead of golden, so that it stays apart from the meadow (DD-057).</summary>
    public static readonly RegionPalette South = new(
    [
        new(0.910f, 0.745f, 0.200f), new(0.800f, 0.675f, 0.165f), new(0.600f, 0.580f, 0.150f), new(0.420f, 0.410f, 0.130f), new(0.790f, 0.440f, 0.220f), new(0.580f, 0.340f, 0.160f), new(0.890f, 0.620f, 0.310f), new(0.690f, 0.430f, 0.200f),
        new(0.930f, 0.640f, 0.320f), new(0.770f, 0.440f, 0.190f), new(0.500f, 0.270f, 0.140f), new(0.650f, 0.490f, 0.320f), new(0.390f, 0.280f, 0.180f),
        new(0.920f, 0.780f, 0.590f), new(0.730f, 0.570f, 0.410f), new(0.560f, 0.420f, 0.330f),
    ], new(0.520f, 0.510f, 0.140f), new(0.310f, 0.400f, 0.190f), new(0.740f, 0.650f, 0.200f), new(0.110f, 0.350f, 0.730f), new(0.140f, 0.430f, 0.770f), new(0.270f, 0.580f, 0.790f), new(0.200f, 0.490f, 0.730f), new(0.120f, 0.380f, 0.720f));

    /// <summary>Lush green, sandy coast, the strongest turquoise.</summary>
    public static readonly RegionPalette West = new(
    [
        new(0.450f, 0.770f, 0.330f), new(0.290f, 0.680f, 0.270f), new(0.160f, 0.540f, 0.250f), new(0.160f, 0.430f, 0.190f), new(0.840f, 0.680f, 0.420f), new(0.530f, 0.380f, 0.250f), new(0.880f, 0.740f, 0.530f), new(0.700f, 0.550f, 0.380f),
        new(0.930f, 0.780f, 0.570f), new(0.760f, 0.590f, 0.410f), new(0.470f, 0.360f, 0.270f), new(0.690f, 0.620f, 0.510f), new(0.410f, 0.370f, 0.310f),
        new(0.850f, 0.810f, 0.730f), new(0.660f, 0.620f, 0.560f), new(0.490f, 0.460f, 0.440f),
    ], new(0.180f, 0.520f, 0.200f), new(0.110f, 0.410f, 0.240f), new(0.280f, 0.650f, 0.250f), new(0.010f, 0.420f, 0.420f), new(0.010f, 0.550f, 0.510f), new(0.090f, 0.830f, 0.640f), new(0.040f, 0.590f, 0.550f), new(0.010f, 0.460f, 0.460f));

    /// <summary>In the order of the weights in the shaders.</summary>
    public static readonly RegionPalette[] Regions = [North, East, South, West];

    /// <summary>Colour of a place: the default palette and its regions mixed as light, not as paint.</summary>
    public static Color Mix(Func<RegionPalette, Color> pick, in RegionWeights w, float influence)
    {
        var own = pick(Default).SrgbToLinear();
        var c = own * (1f - w.Total * influence);
        c += pick(North).SrgbToLinear() * (w.North * influence) + pick(East).SrgbToLinear() * (w.East * influence)
            + pick(South).SrgbToLinear() * (w.South * influence) + pick(West).SrgbToLinear() * (w.West * influence);
        return (c with { A = 1f }).LinearToSrgb();
    }
}
