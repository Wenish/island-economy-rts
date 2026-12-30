using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Which body a land unit has and how it moves (<see cref="UnitMotion"/>).</summary>
internal enum UnitKind { Swordsman, Rider, Musketeer, Gunner, Warrior }

/// <summary>Meshes of a land unit in one colour. Every part has its joint in the origin and faces +Z.</summary>
internal sealed class UnitParts
{
    public required UnitKind Kind;
    /// <summary>Everything above the hips, the hips are the origin.</summary>
    public required ArrayMesh Upper;
    public required ArrayMesh Arm, Weapon;
    /// <summary>Leg of a man, or of the horse.</summary>
    public required ArrayMesh Leg;
    public ArrayMesh? Shield;
    /// <summary>Horse with saddle and the legs of its rider, ground at y = 0.</summary>
    public ArrayMesh? Horse, Neck, Tail;
    /// <summary>Cannon without wheels, ground at y = 0, and one pair of wheels.</summary>
    public ArrayMesh? Carriage, Axle;
}

/// <summary>Land units (DD-071, DD-083, DD-152).</summary>
public static partial class FigureKit
{
    // Joints of the cavalry horse. The seat is where the hips of the rider are.
    internal const float HorseHip = 0.232f;
    internal static readonly Vector3 HorseNeck = new(0, 0.290f, 0.135f), HorseTail = new(0, 0.330f, -0.215f), Seat = new(0, 0.375f, -0.045f);
    internal const float HorseFront = 0.142f, HorseBack = -0.150f, HorseSide = 0.054f;

    // The cannon stands ahead of its gunner.
    internal const float CannonAhead = 0.22f, CannonSize = 0.85f;
    internal const float FrontWheel = 0.095f * CannonSize, BackWheel = 0.070f * CannonSize;
    internal static readonly Vector3 FrontAxle = new(0, FrontWheel, 0.07f * CannonSize), BackAxle = new(0, BackWheel, -0.16f * CannonSize);
    /// <summary>Muzzle of the cannon and of the musket, in the space of their part.</summary>
    internal static readonly Vector3 CannonMuzzle = new(0, 0.205f, 0.30f), MusketMuzzle = new(0, 0.026f, 0.42f);

    internal static UnitKind KindOf(string id) => id switch
    {
        "cavalry" => UnitKind.Rider,
        "musketeer" => UnitKind.Musketeer,
        "cannoneer" => UnitKind.Gunner,
        "native_warrior" => UnitKind.Warrior,
        _ => UnitKind.Swordsman,
    };

    /// <summary>Parts of a unit in the colour of its owner.</summary>
    internal static UnitParts Unit(UnitKind kind, Color owner)
    {
        var coat = new Paint(owner.Lerp(S.Trousers.Color, 0.10f));
        var sleeve = coat.Darkened(0.12f);
        return kind switch
        {
            UnitKind.Rider => new UnitParts
            {
                Kind = kind, Upper = Upper(coat, Hat.Morion, true), Arm = Limb(sleeve, S.Skin), Weapon = Shared(HeldSword), Leg = Shared(HorseLeg),
                Horse = SaddledHorse(coat), Neck = Shared(HorseHead), Tail = Shared(HorseTailMesh),
            },
            UnitKind.Musketeer => new UnitParts
            {
                Kind = kind, Upper = Upper(coat, Hat.Tricorne, false), Arm = Limb(sleeve, S.Skin), Weapon = Shared(HeldMusket), Leg = Shared(SoldierLeg),
            },
            UnitKind.Gunner => new UnitParts
            {
                Kind = kind, Upper = Upper(coat, Hat.Cap, false), Arm = Limb(sleeve, S.Skin), Weapon = Shared(Ramrod), Leg = Shared(SoldierLeg), Carriage = Shared(Carriage), Axle = Shared(CannonAxle),
            },
            UnitKind.Warrior => new UnitParts
            {
                Kind = kind, Upper = WarriorUpper(coat), Arm = Limb(S.SkinDark, S.SkinDark), Weapon = Shared(Spear), Leg = Shared(WarriorLeg), Shield = Shield(coat),
            },
            _ => new UnitParts
            {
                Kind = kind, Upper = Upper(coat, Hat.Morion, true), Arm = Limb(sleeve, S.Skin), Weapon = Shared(HeldSword), Leg = Shared(SoldierLeg),
            },
        };
    }

    private static ArrayMesh Built(Action<BuildingKit> build)
    {
        var b = NewKit();
        build(b);
        // The brush pattern belongs to the body, otherwise it would flicker while walking.
        return b.M.ToMesh(Materials.Creature);
    }

    private static readonly Dictionary<Func<ArrayMesh>, ArrayMesh> SharedParts = [];

    /// <summary>Parts without the owner's colour exist once.</summary>
    private static ArrayMesh Shared(Func<ArrayMesh> build)
    {
        if (!SharedParts.TryGetValue(build, out var mesh)) SharedParts[build] = mesh = build();
        return mesh;
    }

    private static ArrayMesh HeldMusket() => Tool(ToolKind.Musket, Materials.Creature);

    private static ArrayMesh Limb(Paint sleeve, Paint skin) => Built(b => Arm(b, Vector3.Zero, Hand, sleeve, skin));

    private static ArrayMesh SoldierLeg() => Built(b => Leg(b, Vector3.Zero));

    private static ArrayMesh WarriorLeg() => Built(b =>
        b.M.TaperedBox(new Vector3(0, -Hip, 0), new Vector2(0.060f, 0.080f), new Vector2(0.078f, 0.080f), 0.21f, S.SkinDark));

    /// <summary>Coat, shoulder belt, head and hat; with a sheath at the left hip.</summary>
    private static ArrayMesh Upper(Paint coat, Hat hat, bool sheath) => Built(b => b.At(new Vector3(0, -Hip, 0), 0f, () =>
    {
        Torso(b, coat);
        // Shoulder belt, so that the figure is more than a cone in the player's colour.
        b.Strut(new Vector3(-0.080f, 0.400f, 0.070f), new Vector3(0.075f, 0.275f, 0.098f), 0.026f, S.Canvas.On(Surface.Plain));
        Head(b, hat, coat, S.Skin);
        if (!sheath) return;
        b.Strut(new Vector3(0.112f, 0.285f, 0.045f), new Vector3(0.140f, 0.130f, -0.150f), 0.032f, S.WoodDark.On(Surface.Plain));
        b.M.Box(new Vector3(0.112f, 0.272f, 0.045f), new Vector3(0.036f, 0.030f, 0.036f), S.Gold);
    }));

    private static ArrayMesh WarriorUpper(Paint coat) => Built(b => b.At(new Vector3(0, -Hip, 0), 0f, () =>
    {
        b.M.Cylinder(new Vector3(0, 0.135f, 0), 0.112f, 0.115f, coat, 8, 0.090f);
        b.M.Cylinder(new Vector3(0, 0.250f, 0), 0.084f, 0.135f, S.SkinDark, 8, 0.098f);
        b.M.Cylinder(new Vector3(0, 0.385f, 0), 0.098f, 0.040f, S.SkinDark, 8, 0.045f);
        b.M.Cylinder(new Vector3(0, 0.395f, 0), 0.080f, 0.022f, S.Ochre, 8, 0.062f); // necklace
        Head(b, Hat.Feathers, coat, S.SkinDark);
    }));

    /// <summary>The sword of the smith (<see cref="BuildingKit.Sword"/>), grip in the origin, blade along +Z, edge down.</summary>
    private static ArrayMesh HeldSword() => Built(b =>
    {
        const float length = 0.46f;
        b.M.Placed(new Transform3D(new Basis(Vector3.Up, Vector3.Forward, Vector3.Left), new Vector3(0, 0, 0.84f * length)), () => b.Sword(Vector3.Zero, length));
    });

    private static ArrayMesh Spear() => Built(b =>
    {
        b.Strut(new Vector3(0, 0, -0.28f), new Vector3(0, 0, 0.42f), 0.024f, S.WoodLight.On(Surface.Plain));
        b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0, 0, 0.41f)), () => b.M.Pyramid(Vector3.Zero, 0.050f, 0.030f, 0.110f, S.StoneDark.On(Surface.Plain)));
    });

    private static ArrayMesh Ramrod() => Built(b =>
    {
        b.Strut(new Vector3(0, 0, -0.24f), new Vector3(0, 0, 0.26f), 0.020f, S.WoodLight);
        b.Strut(new Vector3(0, 0, 0.25f), new Vector3(0, 0, 0.31f), 0.044f, S.Fleece.On(Surface.Plain));
    });

    /// <summary>Round shield facing +Z.</summary>
    private static ArrayMesh Shield(Paint boss) => Built(b => b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), Vector3.Zero), () =>
    {
        b.M.Cylinder(Vector3.Zero, 0.115f, 0.018f, S.WoodDark.On(Surface.Plain), 10);
        b.M.Cylinder(new Vector3(0, 0.018f, 0), 0.096f, 0.010f, S.Hide.On(Surface.Plain), 10, 0.080f);
        b.M.Cylinder(new Vector3(0, 0.028f, 0), 0.034f, 0.018f, boss, 7, 0.016f);
    }));

    private static readonly Paint HorseDark = S.Horse.Darkened(0.35f);

    private static ArrayMesh SaddledHorse(Paint coat) => Built(b =>
    {
        b.M.Lump(new Vector3(0, 0.270f, 0), new Vector3(0.099f, 0.099f, 0.216f), S.Horse, 1, 0.03f);
        b.M.Lump(new Vector3(0, 0.283f, -0.135f), new Vector3(0.097f, 0.097f, 0.099f), S.Horse, 1, 0.02f, 2);
        b.M.Box(new Vector3(0, 0.255f, -0.045f), new Vector3(0.205f, 0.115f, 0.210f), coat.Darkened(0.18f)); // saddle cloth
        b.M.Box(new Vector3(0, 0.250f, -0.045f), new Vector3(0.212f, 0.020f, 0.217f), S.Gold);
        foreach (var s in new[] { -1f, 1f })
        {
            b.Strut(new Vector3(s * 0.080f, 0.378f, -0.040f), new Vector3(s * 0.128f, 0.215f, 0.035f), 0.068f, S.Trousers);
            b.M.Box(new Vector3(s * 0.130f, 0.150f, 0.048f), new Vector3(0.060f, 0.075f, 0.095f), Leather);
        }
    });

    /// <summary>Neck, mane and head from the shoulders of the horse.</summary>
    private static ArrayMesh HorseHead() => Built(b => b.M.Placed(new Transform3D(Basis.Identity, -HorseNeck), () =>
    {
        b.Strut(new Vector3(0, 0.275f, 0.125f), new Vector3(0, 0.464f, 0.243f), 0.097f, S.Horse);
        b.Strut(new Vector3(0, 0.475f, 0.211f), new Vector3(0, 0.405f, 0.373f), 0.080f, S.Horse.Lightened(0.04f));
        b.M.Lump(new Vector3(0, 0.402f, 0.373f), new Vector3(0.041f, 0.039f, 0.039f), HorseDark, 0, 0f);
        foreach (var s in new[] { -1f, 1f }) b.M.Pyramid(new Vector3(s * 0.028f, 0.505f, 0.216f), 0.026f, 0.022f, 0.049f, S.Horse);
        b.Strut(new Vector3(0, 0.324f, 0.092f), new Vector3(0, 0.513f, 0.194f), 0.037f, HorseDark); // mane
        // Reins to the hand of the rider.
        foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(s * 0.042f, 0.415f, 0.340f), new Vector3(s * 0.030f, 0.430f, 0.110f), 0.012f, Leather);
    }));

    private static ArrayMesh HorseLeg() => Built(b =>
    {
        b.Strut(new Vector3(0, 0.010f, 0), new Vector3(0, -HorseHip + 0.030f, 0), 0.051f, S.Horse.Darkened(0.12f));
        b.M.Box(new Vector3(0, -HorseHip, 0.004f), new Vector3(0.060f, 0.045f, 0.066f), HorseDark);
    });

    private static ArrayMesh HorseTailMesh() => Built(b =>
    {
        b.Strut(Vector3.Zero, new Vector3(0, -0.100f, -0.058f), 0.046f, HorseDark);
        b.Strut(new Vector3(0, -0.090f, -0.055f), new Vector3(0, -0.205f, -0.070f), 0.040f, HorseDark);
    });

    private static ArrayMesh Carriage() => Built(b =>
    {
        const float size = CannonSize;
        b.At(Vector3.Zero, -Mathf.Pi / 2f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(-0.04f, 0.075f, s * 0.075f) * size, new Vector3(0.36f, 0.095f, 0.035f) * size, S.Wood);
            b.M.Box(new Vector3(-0.04f, 0.070f, 0) * size, new Vector3(0.34f, 0.035f, 0.13f) * size, S.WoodDark);
            b.CannonBarrel(new Vector3(-0.24f, 0.195f, 0) * size, 0.58f * size, S.Iron);
        });
        // Two bars to push it by.
        foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(s * 0.066f, 0.120f, -0.10f), new Vector3(s * 0.105f, 0.262f, -0.265f), 0.024f, S.WoodLight);
    });

    private static ArrayMesh CannonAxle() => Built(b =>
    {
        b.M.Box(new Vector3(0, -0.012f, 0), new Vector3(0.19f, 0.024f, 0.024f), S.Iron);
        foreach (var s in new[] { -1f, 1f }) b.At(new Vector3(s * 0.115f * CannonSize, 0, 0), Mathf.Pi / 2f, () => b.Wheel(Vector3.Zero, FrontWheel));
    });
}
