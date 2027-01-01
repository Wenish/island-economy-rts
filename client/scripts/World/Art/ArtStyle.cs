using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>What a face is made of. The painted shader (<c>assets/shaders/painted.gdshader</c>) draws the matching
/// brush pattern. Values are part of the shader contract: keep them in sync with the <c>S_*</c> constants there.</summary>
public enum Surface : byte
{
    /// <summary>Quiet paint with a soft mottle.</summary>
    Plain = 0,
    Plaster = 1,
    /// <summary>Clay tiles in rows (v runs up the slope).</summary>
    RoofTile = 2,
    Slate = 3,
    Thatch = 4,
    /// <summary>Boards; the grain follows the longer side of the face, narrow faces read as beams.</summary>
    Wood = 5,
    /// <summary>Squared stone blocks.</summary>
    Masonry = 6,
    /// <summary>Natural rock facets.</summary>
    Rock = 7,
    /// <summary>Leaves with a light top and a dark underside.</summary>
    Foliage = 8,
    Cloth = 9,
    /// <summary>Cloth with light stripes (market awnings, sails with accent stripes).</summary>
    StripedCloth = 10,
    /// <summary>Tilled or trampled earth.</summary>
    Soil = 11,
    Cobble = 12,
    Metal = 13,
    /// <summary>Unlit glow (embers, lanterns).</summary>
    Glow = 14,
    Brick = 15,
    /// <summary>Small still water (basins, wells).</summary>
    Basin = 16,
    /// <summary>Window: the face colour is the frame, glass and bars are painted.</summary>
    Window = 17,
    /// <summary>Half-timbered wall: the face colour is the infill, posts, rails and braces are painted.</summary>
    Timbered = 18,
    /// <summary>Foliage tinted per MultiMesh instance through INSTANCE_CUSTOM.</summary>
    InstanceFoliage = 19,
    /// <summary>Turning sails and wheels: rotates around the local Z axis through UV2.</summary>
    Rotor = 20,
    /// <summary>Short grass (pastures, lawns), same colours as the ground.</summary>
    Lawn = 21,
    /// <summary>Falling water with moving streaks.</summary>
    /// <summary>Curly wool of living sheep: soft locks that shade like a cloud, warm instead of leaf green in the shade.</summary>
    Fleece = 23,
    /// <summary>Plain paint multiplied by INSTANCE_CUSTOM.rgb, leaving unmarked details alone.</summary>
    InstancePlain = 24,
    /// <summary>Large flags of mixed size on flat ground, the same as on Plaza II (<c>paving.gdshaderinc</c>).</summary>
    Flagstones = 25,
    /// <summary><see cref="Rock"/> multiplied by INSTANCE_CUSTOM.rgb: loose stones take the colour of their region (DD-167).</summary>
    InstanceRock = 26,
}

/// <summary>A colour plus the surface it is painted on. Converts from <see cref="Color"/> as plain paint.</summary>
public readonly record struct Paint(Color Color, Surface Surface = Surface.Plain)
{
    public Paint Darkened(float amount) => new(Color.Darkened(amount), Surface);
    public Paint Lightened(float amount) => new(Color.Lightened(amount), Surface);
    public Paint Lerp(Color to, float t) => new(Color.Lerp(to, t), Surface);
    public Paint On(Surface surface) => new(Color, surface);
    public static implicit operator Paint(Color c) => new(c);
}

/// <summary>Single source of truth for the look of the 3D world: palette, light and shader values. Guide:
/// <c>docs/art-direction/art-direction.md</c>. Never write colours into asset code, add them here. UI and minimap
/// colours live in <see cref="Core.Palette"/>.</summary>
public static class ArtStyle
{
    // ---------------------------------------------------------------- ground
    public static readonly Color GrassSun = new(0.715f, 0.775f, 0.165f);
    public static readonly Color Grass = new(0.545f, 0.715f, 0.122f);
    public static readonly Color GrassShade = new(0.405f, 0.615f, 0.105f);
    public static readonly Color ForestFloor = new(0.235f, 0.400f, 0.090f);
    /// <summary>Poor soil (DD-057): dry ochre grass, clearly different from the green ground.</summary>
    public static readonly Color DryGrass = new(0.800f, 0.635f, 0.250f);
    public static readonly Color Dirt = new(0.810f, 0.620f, 0.360f);
    public static readonly Color DirtDark = new(0.630f, 0.440f, 0.235f);
    public static readonly Color TilledSoil = new(0.480f, 0.330f, 0.205f);
    /// <summary>Coast (DD-089): sunlit earth, face and cracks of the steep bank, wet stones at its foot.</summary>
    public static readonly Color CliffLight = new(0.850f, 0.630f, 0.370f);
    public static readonly Color Cliff = new(0.675f, 0.440f, 0.235f);
    public static readonly Color CliffDark = new(0.420f, 0.265f, 0.165f);
    public static readonly Color ShoreStone = new(0.545f, 0.480f, 0.400f);
    public static readonly Color ShoreWet = new(0.330f, 0.285f, 0.240f);
    public static readonly Color RockColor = new(0.585f, 0.555f, 0.520f);
    /// <summary>Faces of the mountains (DD-097): sunlit tops and ridges, calm middle, shaded gullies. Warm grey, never blue.</summary>
    public static readonly Color MountainLight = new(0.810f, 0.770f, 0.710f);
    public static readonly Color MountainRock = new(0.615f, 0.573f, 0.530f);
    public static readonly Color MountainDark = new(0.460f, 0.425f, 0.425f);
    public static readonly Color Snow = new(0.890f, 0.890f, 0.875f);
    /// <summary>Rocks in the sea (DD-174): weed at the water line, white of the birds on top.</summary>
    public static readonly Color Seaweed = new(0.245f, 0.300f, 0.190f), BirdLime = new(0.850f, 0.835f, 0.790f);
    /// <summary>Paving: grey cobbles, light border stones and flags, ochre and dark setts, brick. Muted, so houses and goods stand out.</summary>
    public static readonly Color PavedStone = new(0.660f, 0.630f, 0.580f);
    public static readonly Color PavingLight = new(0.800f, 0.750f, 0.660f);
    public static readonly Color PavingWarm = new(0.700f, 0.600f, 0.460f);
    public static readonly Color PavingDark = new(0.500f, 0.460f, 0.420f);
    public static readonly Color PavingBrick = new(0.680f, 0.420f, 0.290f);

    // ---------------------------------------------------------------- water
    public static readonly Color WaterDeep = new(0.010f, 0.318f, 0.490f);
    public static readonly Color WaterMid = new(0.012f, 0.425f, 0.545f);
    public static readonly Color WaterShallow = new(0.040f, 0.690f, 0.665f);
    public static readonly Color WaterStroke = new(0.500f, 0.800f, 0.850f);
    public static readonly Color Foam = new(0.955f, 0.985f, 0.975f);
    /// <summary>Underside of the mist at waterfalls.</summary>
    public static readonly Color MistShade = new(0.740f, 0.880f, 0.920f);
    public static readonly Color River = new(0.060f, 0.500f, 0.600f);
    /// <summary>Middle of a lake.</summary>
    public static readonly Color LakeDeep = new(0.025f, 0.400f, 0.540f);
    public static readonly Color SeaFloor = new(0.190f, 0.480f, 0.460f);

    // ---------------------------------------------------------------- building materials
    public static readonly Paint Plaster = new(new Color(0.945f, 0.890f, 0.770f), Surface.Plaster);
    public static readonly Paint PlasterWarm = new(new Color(0.930f, 0.830f, 0.650f), Surface.Plaster);
    public static readonly Paint PlasterWhite = new(new Color(0.970f, 0.945f, 0.880f), Surface.Plaster);
    public static readonly Paint PlasterRose = new(new Color(0.890f, 0.720f, 0.580f), Surface.Plaster);
    public static readonly Paint Timbered = new(new Color(0.945f, 0.885f, 0.755f), Surface.Timbered);
    public static readonly Paint TimberFrame = new(new Color(0.360f, 0.235f, 0.150f), Surface.Wood);
    public static readonly Paint Wood = new(new Color(0.575f, 0.385f, 0.220f), Surface.Wood);
    public static readonly Paint WoodLight = new(new Color(0.745f, 0.540f, 0.325f), Surface.Wood);
    public static readonly Paint WoodDark = new(new Color(0.375f, 0.250f, 0.165f), Surface.Wood);
    public static readonly Paint Stone = new(new Color(0.715f, 0.675f, 0.610f), Surface.Masonry);
    public static readonly Paint StoneLight = new(new Color(0.835f, 0.795f, 0.720f), Surface.Masonry);
    public static readonly Paint StoneDark = new(new Color(0.540f, 0.510f, 0.475f), Surface.Masonry);
    public static readonly Paint Brick = new(new Color(0.680f, 0.375f, 0.265f), Surface.Brick);
    public static readonly Paint RoofTile = new(new Color(0.820f, 0.370f, 0.200f), Surface.RoofTile);
    public static readonly Paint RoofOrange = new(new Color(0.850f, 0.455f, 0.225f), Surface.RoofTile);
    public static readonly Paint RoofBrown = new(new Color(0.620f, 0.365f, 0.230f), Surface.RoofTile);
    /// <summary>Dark wine red of the merchants, clearly apart from the orange red of the citizens.</summary>
    public static readonly Paint RoofWine = new(new Color(0.590f, 0.225f, 0.185f), Surface.RoofTile);
    public static readonly Paint RoofSlate = new(new Color(0.350f, 0.400f, 0.475f), Surface.Slate);
    public static readonly Paint RoofShingle = new(new Color(0.520f, 0.390f, 0.280f), Surface.Slate);
    public static readonly Paint Thatch = new(new Color(0.860f, 0.650f, 0.300f), Surface.Thatch);
    public static readonly Paint WindowFrame = new(new Color(0.930f, 0.870f, 0.745f), Surface.Window);
    public static readonly Paint WindowFrameDark = new(new Color(0.400f, 0.270f, 0.175f), Surface.Window);
    public static readonly Paint Door = new(new Color(0.465f, 0.285f, 0.175f), Surface.Wood);
    public static readonly Paint ShutterGreen = new(new Color(0.310f, 0.440f, 0.330f), Surface.Wood);
    public static readonly Paint ShutterBlue = new(new Color(0.290f, 0.415f, 0.535f), Surface.Wood);
    public static readonly Paint ShutterRed = new(new Color(0.600f, 0.260f, 0.200f), Surface.Wood);

    // ---------------------------------------------------------------- props
    public static readonly Paint Canvas = new(new Color(0.940f, 0.880f, 0.755f), Surface.Cloth);
    public static readonly Paint Cloth = new(Colors.White, Surface.Cloth);
    public static readonly Paint Awning = new(Colors.White, Surface.StripedCloth);
    public static readonly Paint Wool = new(new Color(0.955f, 0.930f, 0.870f), Surface.Foliage);
    public static readonly Paint Iron = new(new Color(0.270f, 0.280f, 0.310f), Surface.Metal);
    public static readonly Paint Steel = new(new Color(0.640f, 0.670f, 0.710f), Surface.Metal);
    public static readonly Paint Bronze = new(new Color(0.660f, 0.480f, 0.260f), Surface.Metal);
    public static readonly Paint Copper = new(new Color(0.790f, 0.465f, 0.285f), Surface.Metal);
    public static readonly Paint CopperGreen = new(new Color(0.410f, 0.620f, 0.560f), Surface.Slate);
    public static readonly Paint Gold = new(new Color(0.960f, 0.775f, 0.260f), Surface.Metal);
    public static readonly Paint Ember = new(new Color(1.000f, 0.550f, 0.160f), Surface.Glow);
    public static readonly Paint Lantern = new(new Color(1.000f, 0.830f, 0.450f), Surface.Glow);
    public static readonly Paint Pool = new(new Color(0.310f, 0.660f, 0.740f), Surface.Basin);
    public static readonly Paint SoilPatch = new(new Color(0.500f, 0.350f, 0.215f), Surface.Soil);
    public static readonly Paint DirtPatch = new(new Color(0.760f, 0.620f, 0.420f), Surface.Soil);
    public static readonly Paint Lawn = new(Colors.White, Surface.Lawn);
    public static readonly Paint Cobble = new(new Color(0.720f, 0.670f, 0.590f), Surface.Cobble);
    public static readonly Paint Boulder = new(new Color(0.640f, 0.605f, 0.565f), Surface.Rock);
    /// <summary>Loose stones of the landscape, tinted per instance.</summary>
    public static readonly Paint LooseStone = Boulder.On(Surface.InstanceRock);
    public static readonly Paint OreIron = new(new Color(0.690f, 0.405f, 0.270f), Surface.Rock);
    public static readonly Paint Coal = new(new Color(0.170f, 0.160f, 0.165f), Surface.Rock);
    public static readonly Paint Char = new(new Color(0.165f, 0.140f, 0.130f), Surface.Wood);
    public static readonly Paint Ash = new(new Color(0.420f, 0.390f, 0.365f), Surface.Soil);

    // ---------------------------------------------------------------- ships (DD-126)
    /// <summary>Painted gold of trims, lanterns and carvings. Quieter than <see cref="Gold"/>, which is for goods and signs.</summary>
    public static readonly Paint Gilt = new(new Color(0.835f, 0.620f, 0.270f), Surface.Wood);
    /// <summary>Oiled light wood of rails and wales on ships that do not carry gold.</summary>
    public static readonly Paint Trim = new(new Color(0.780f, 0.560f, 0.310f), Surface.Wood);
    /// <summary>Frames of cabin windows.</summary>
    public static readonly Paint CabinWindow = new(new Color(0.860f, 0.650f, 0.300f), Surface.Window);
    public static readonly Paint Rope = new(new Color(0.560f, 0.420f, 0.260f));
    /// <summary>Red of the gun strake on warships.</summary>
    public static readonly Paint GunStrake = new(new Color(0.740f, 0.270f, 0.180f), Surface.Wood);
    /// <summary>Sails of pirates: charcoal, never black. Red cloth of their pennants and foresail.</summary>
    public static readonly Paint TarredSail = new(new Color(0.300f, 0.270f, 0.275f), Surface.Cloth);
    public static readonly Paint PirateRed = new(new Color(0.800f, 0.230f, 0.165f), Surface.Cloth);

    // ---------------------------------------------------------------- plants
    public static readonly Paint Leaf = new(new Color(0.300f, 0.545f, 0.115f), Surface.Foliage);
    public static readonly Paint LeafSun = new(new Color(0.470f, 0.650f, 0.130f), Surface.Foliage);
    public static readonly Paint LeafDark = new(new Color(0.170f, 0.400f, 0.130f), Surface.Foliage);
    public static readonly Paint Conifer = new(new Color(0.140f, 0.375f, 0.170f), Surface.Foliage);
    public static readonly Paint Wheat = new(new Color(0.945f, 0.745f, 0.275f), Surface.Foliage);
    public static readonly Paint Straw = new(new Color(0.880f, 0.710f, 0.360f), Surface.Thatch);
    public static readonly Paint Cane = new(new Color(0.600f, 0.735f, 0.310f), Surface.Foliage);
    public static readonly Paint TobaccoLeaf = new(new Color(0.460f, 0.605f, 0.240f), Surface.Foliage);
    public static readonly Paint TobaccoDry = new(new Color(0.620f, 0.415f, 0.215f), Surface.Cloth);
    public static readonly Paint SpiceShrub = new(new Color(0.265f, 0.450f, 0.225f), Surface.Foliage);
    public static readonly Paint SpicePod = new(new Color(0.850f, 0.285f, 0.165f));
    public static readonly Paint Vine = new(new Color(0.370f, 0.530f, 0.215f), Surface.Foliage);
    public static readonly Paint Grape = new(new Color(0.480f, 0.230f, 0.490f));
    public static readonly Paint CottonBush = new(new Color(0.405f, 0.545f, 0.275f), Surface.Foliage);
    public static readonly Paint CocoaLeaf = new(new Color(0.235f, 0.420f, 0.190f), Surface.Foliage);
    public static readonly Paint CocoaPod = new(new Color(0.880f, 0.560f, 0.190f));
    public static readonly Paint Flower = new(new Color(0.900f, 0.420f, 0.330f));
    public static readonly Paint FlowerBlue = new(new Color(0.560f, 0.480f, 0.780f));

    /// <summary>Crown colours of natural forest, picked per tree. The last one is the rare autumn tree.</summary>
    public static readonly Color[] TreeTints = [new(0.385f, 0.610f, 0.095f), new(0.270f, 0.535f, 0.100f), new(0.500f, 0.660f, 0.100f), new(0.195f, 0.450f, 0.115f), new(0.930f, 0.520f, 0.090f)];
    public static readonly Color FirTint = new(0.130f, 0.380f, 0.170f);
    public static readonly Color FirTintLight = new(0.225f, 0.470f, 0.160f);
    /// <summary>Fresh green of saplings and young crops.</summary>
    public static readonly Color YoungLeaf = new(0.570f, 0.780f, 0.160f);
    public static readonly Color MeadowTuft = new(0.485f, 0.685f, 0.115f);
    /// <summary>Reeds on the banks: leaves and the brown heads.</summary>
    public static readonly Color ReedLeaf = new(0.460f, 0.600f, 0.150f);
    public static readonly Paint Cattail = new(new Color(0.430f, 0.270f, 0.160f), Surface.Plain);

    // ---------------------------------------------------------------- people and animals
    public static readonly Paint Skin = new(new Color(0.930f, 0.745f, 0.575f));
    public static readonly Paint SkinDark = new(new Color(0.660f, 0.445f, 0.300f));
    public static readonly Paint Trousers = new(new Color(0.370f, 0.300f, 0.240f));
    public static readonly Paint Horse = new(new Color(0.540f, 0.350f, 0.215f));
    public static readonly Paint PonyCoat = new(Colors.White, Surface.InstancePlain);
    // Bay, soft black, chestnut, silver grey, golden dun and warm white.
    private static readonly Color[] PonyCoats =
    [
        Horse.Color, new(0.245f, 0.225f, 0.225f), new(0.695f, 0.325f, 0.185f),
        new(0.595f, 0.615f, 0.630f), new(0.815f, 0.605f, 0.350f), new(0.900f, 0.865f, 0.795f),
    ];

    /// <summary>Fibonacci hashing spreads consecutive replicated cart IDs across the palette.
    /// Integer arithmetic keeps the choice independent of client, draw order and game time.</summary>
    public static Color PonyCoatFor(int cartId)
    {
        var hash = unchecked((uint)cartId * 0x9E3779B9u);
        return PonyCoats[(int)(((ulong)hash * (uint)PonyCoats.Length) >> 32)];
    }

    public static readonly Paint Cow = new(new Color(0.600f, 0.385f, 0.245f));
    /// <summary>Living sheep; <see cref="SheepTints"/> multiply it per animal.</summary>
    public static readonly Paint Fleece = new(new Color(0.930f, 0.905f, 0.850f), Surface.Fleece);
    public static readonly Paint SheepFace = new(new Color(0.330f, 0.265f, 0.235f));
    /// <summary>Black animals are a warm charcoal, so that the light still shapes them.</summary>
    public static readonly Paint BlackFleece = new(new Color(0.285f, 0.260f, 0.260f), Surface.Fleece);
    public static readonly Paint BlackSheepFace = new(new Color(0.150f, 0.135f, 0.135f));
    public static readonly Paint BlackCow = new(new Color(0.225f, 0.205f, 0.205f));
    public static readonly Paint Muzzle = new(new Color(0.900f, 0.700f, 0.610f));
    /// <summary>Mostly cream, a warmer one and rarely a brown one (last).</summary>
    public static readonly Color[] SheepTints = [Colors.White, new(0.985f, 0.950f, 0.890f), new(0.950f, 0.925f, 0.885f), new(0.660f, 0.510f, 0.400f)];
    /// <summary>Game of the woods (DD-163): much lighter than the shade below the trees, so that it reads at the edge.</summary>
    public static readonly Paint Deer = new(new Color(0.690f, 0.430f, 0.240f));
    public static readonly Paint DeerBelly = new(new Color(0.880f, 0.735f, 0.560f));
    public static readonly Paint Antler = new(new Color(0.560f, 0.440f, 0.320f));
    public static readonly Paint Boar = new(new Color(0.335f, 0.262f, 0.215f));
    public static readonly Paint BoarBristle = new(new Color(0.215f, 0.172f, 0.150f));
    public static readonly Paint Piglet = new(new Color(0.660f, 0.460f, 0.290f));
    /// <summary>Cats of the farms (DD-178), besides black and cream ones.</summary>
    public static readonly Paint CatGinger = new(new Color(0.880f, 0.530f, 0.225f));
    public static readonly Paint CatGrey = new(new Color(0.560f, 0.565f, 0.590f));
    /// <summary>Bigfoot and the monster in the sea (DD-171). He is warmer and lighter than the shade of the wood, or nobody would see him.</summary>
    public static readonly Paint Bigfoot = new(new Color(0.415f, 0.285f, 0.190f));
    public static readonly Paint BigfootLight = new(new Color(0.520f, 0.355f, 0.235f));
    public static readonly Paint BigfootFace = new(new Color(0.640f, 0.480f, 0.370f));
    public static readonly Paint SeaMonster = new(new Color(0.245f, 0.385f, 0.330f));
    public static readonly Paint SeaMonsterBelly = new(new Color(0.640f, 0.690f, 0.500f));
    public static readonly Paint FireRed = new(new Color(0.780f, 0.215f, 0.150f), Surface.RoofTile);
    public static readonly Paint SignalRed = new(new Color(0.780f, 0.215f, 0.150f));

    // ---------------------------------------------------------------- factions
    public static readonly Paint Driftwood = new(new Color(0.470f, 0.390f, 0.310f), Surface.Wood);
    public static readonly Paint Tarred = new(new Color(0.245f, 0.200f, 0.170f), Surface.Wood);
    public static readonly Paint PatchCanvas = new(new Color(0.700f, 0.610f, 0.460f), Surface.Cloth);
    public static readonly Paint Bone = new(new Color(0.955f, 0.925f, 0.845f));
    public static readonly Paint Mud = new(new Color(0.735f, 0.545f, 0.365f), Surface.Plaster);
    public static readonly Paint Reed = new(new Color(0.790f, 0.660f, 0.375f), Surface.Thatch);
    public static readonly Paint Hide = new(new Color(0.790f, 0.610f, 0.420f), Surface.Cloth);
    public static readonly Paint Ochre = new(new Color(0.870f, 0.560f, 0.190f));
    public static readonly Paint Bast = new(new Color(0.770f, 0.720f, 0.400f), Surface.Foliage);

    // ---------------------------------------------------------------- effects
    public static readonly Color FlameCore = new(1.000f, 0.900f, 0.480f);
    public static readonly Color FlameBody = new(1.000f, 0.600f, 0.160f);
    public static readonly Color FlameTip = new(0.880f, 0.290f, 0.110f);
    /// <summary>Lit side of the smoke per <see cref="SmokeKind"/>; the shader derives the underside.</summary>
    public static readonly Color SmokeHearth = new(0.955f, 0.948f, 0.935f);
    public static readonly Color SmokeWood = new(0.790f, 0.835f, 0.890f);
    public static readonly Color SmokeSteam = new(0.950f, 0.975f, 0.985f);
    public static readonly Color SmokeBoiler = new(0.965f, 0.930f, 0.850f);
    public static readonly Color SmokeOven = new(0.925f, 0.870f, 0.775f);
    public static readonly Color SmokeMeat = new(0.790f, 0.675f, 0.550f);
    public static readonly Color SmokeTobacco = new(0.840f, 0.760f, 0.585f);
    public static readonly Color SmokeCoal = new(0.750f, 0.765f, 0.790f);
    public static readonly Color SmokeSoot = new(0.665f, 0.605f, 0.565f);
    public static readonly Color SmokeTar = new(0.690f, 0.625f, 0.560f);
    /// <summary>Burning buildings: darker than every chimney, so a fire is not mistaken for work.</summary>
    public static readonly Color SmokeFire = new(0.634f, 0.620f, 0.620f);
    /// <summary>Dust where figures come out of buildings (DD-122).</summary>
    public static readonly Color Dust = new(0.965f, 0.900f, 0.775f);
    /// <summary>Impacts of cannonballs (DD-157): smoke of powder and burning wood, dust of splintered boards and of broken walls.</summary>
    public static readonly Color PowderSmoke = new(0.470f, 0.425f, 0.400f);
    public static readonly Color WoodDust = new(0.830f, 0.690f, 0.500f);
    public static readonly Color StoneDust = new(0.890f, 0.840f, 0.750f);
    public static readonly Paint PlagueCloth = new(new Color(0.215f, 0.205f, 0.215f), Surface.Cloth);
    public static readonly Paint GullWhite = new(new Color(0.965f, 0.960f, 0.935f));
    public static readonly Paint GullWing = new(new Color(0.840f, 0.855f, 0.870f));

    // ---------------------------------------------------------------- light (GameRoot)
    public static readonly Color SunColor = new(1.0f, 0.930f, 0.780f);
    public const float SunEnergy = 1.22f;
    /// <summary>Upper left of the default view, so the two visible facades get different tones.</summary>
    public static readonly Vector3 SunRotation = new(-50f, -8f, 0f);
    public static readonly Color AmbientColor = new(0.690f, 0.745f, 0.920f);
    public const float AmbientEnergy = 0.54f;
    public const float OcclusionRadius = 0.55f;
    public const float OcclusionIntensity = 1.5f;

    // ---------------------------------------------------------------- terrain shape (tile units)
    /// <summary>Building land: a plateau high above the sea (DD-089). The coast tile between them is a steep bank, where only
    /// harbour buildings and quays may stand.</summary>
    public const float LandLevel = 0.62f;
    /// <summary>The sea lies far below the land. Rivers and lakes keep their own level just below the banks and fall to the sea at
    /// the mouth.</summary>
    public const float SeaLevel = -0.68f, InlandWaterLevel = 0f;
    /// <summary>Stony foot of the bank, above the sea: at the water line and right below the face.</summary>
    public const float ShoreLow = 0.03f, ShoreTop = 0.46f;
    /// <summary>Ground of harbour buildings and quays (DD-095): level with the island, and the height their models stand at,
    /// the same as on the plateau.</summary>
    public const float HarbourGround = LandLevel, HarbourBase = LandLevel;
    /// <summary>How far the sea lies below the harbour base: quay walls, steps and landings of harbour models reach it.</summary>
    public const float HarbourWater = HarbourBase - SeaLevel;
    /// <summary>The same for water mills beside a river.</summary>
    public const float MillGround = 0.14f, MillBase = 0.19f;
    /// <summary>How far piles, quay walls and slips of harbour models reach below their base: down to the deep sea floor.</summary>
    public const float HarbourDepth = HarbourBase - TerrainField.SeaFloorDeep;

    /// <summary>Values shared by all world shaders (declared in <c>painterly.gdshaderinc</c>).</summary>
    public static ShaderMaterial NewMaterial(string shader)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>($"res://assets/shaders/{shader}.gdshader") };
        m.SetShaderParameter("c_grass_sun", GrassSun);
        m.SetShaderParameter("c_grass", Grass);
        m.SetShaderParameter("c_grass_shade", GrassShade);
        m.SetShaderParameter("c_dirt", Dirt);
        m.SetShaderParameter("c_dirt_dark", DirtDark);
        m.SetShaderParameter("c_timber", TimberFrame.Color);
        m.SetShaderParameter("c_paved", PavedStone);
        m.SetShaderParameter("c_paving_light", PavingLight);
        m.SetShaderParameter("c_paving_warm", PavingWarm);
        m.SetShaderParameter("c_paving_dark", PavingDark);
        m.SetShaderParameter("c_paving_brick", PavingBrick);
        return m;
    }
}
