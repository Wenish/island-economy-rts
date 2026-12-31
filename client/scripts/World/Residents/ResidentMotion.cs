using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Pose of a resident. <paramref name="Body"/> without its grip: props stand upright in the hand, turned by <paramref name="Tilt"/>
/// in the space of the figure, whatever the arm does. <paramref name="Turn"/> and <paramref name="Hop"/> move the whole figure.
/// <paramref name="Smokes"/>: puffs rise from the mouth.</summary>
internal readonly record struct ResidentPose(UnitPose Body, Vector3 Tilt = default, float Turn = 0f, float Hop = 0f, bool Smokes = false);

/// <summary>Motions of the residents (DD-165). A pose follows only from <see cref="StreetMoment"/> and the seed of the actor, never from a
/// timer of its own: right at every speed, while paused, after loading and the same on every screen.</summary>
internal static class ResidentMotion
{
    private static Vector3 V(float x, float y = 0f, float z = 0f) => new(x, y, z);
    private static Vector3 Mirror(Vector3 arm) => new(arm.X, -arm.Y, -arm.Z);

    // Arms, given for the right one. They are one piece: the hand reaches the mouth when the arm points up and in.
    private static readonly Vector3 Hangs = V(-0.05f, 0f, -0.10f), Mouth = V(-1.95f, 0.72f), Chest = V(-1.05f, 0.45f), Knee = V(-0.70f, 0.10f), Out = V(-1.15f, -0.25f), Behind = V(0.45f, 0.35f);

    /// <summary>Height of the hips over the ground and how far ahead the feet stand.</summary>
    private static (float Hips, float Feet, float Lift) SeatOf(Seat seat) => seat switch
    {
        Seat.Ground => (0.072f, 0.186f, 0f),
        Seat.Log => (0.112f, 0.166f, 0f),
        Seat.Bench => (0.142f, 0.142f, 0f),
        Seat.Barrel => (0.210f, 0.085f, 0.030f),
        _ => (FigureKit.Hip - 0.004f, 0f, 0f),
    };

    /// <summary>Furniture of a seat.</summary>
    public static StreetProp Furniture(Seat seat) => seat switch { Seat.Bench => StreetProp.Bench, Seat.Log => StreetProp.Log, Seat.Barrel => StreetProp.Barrel, _ => StreetProp.None };

    /// <summary>What the right hand holds.</summary>
    public static StreetProp Held(Pastime does, Seat seat) => does switch
    {
        Pastime.Whittle => StreetProp.Knife,
        Pastime.Drink => seat == Seat.Bench ? StreetProp.Mug : StreetProp.Jug,
        Pastime.Rum or Pastime.Sleep => StreetProp.Bottle,
        Pastime.Pipe => StreetProp.Pipe,
        Pastime.Cigar => StreetProp.Cigar,
        Pastime.Watch => StreetProp.Watch,
        Pastime.Wine => StreetProp.Glass,
        Pastime.Fan => StreetProp.Fan,
        Pastime.Cane => StreetProp.Cane,
        Pastime.Parasol => StreetProp.Parasol,
        Pastime.Lantern => StreetProp.Lantern,
        Pastime.Hoop => StreetProp.Stick,
        _ => StreetProp.None,
    };

    /// <summary>What the left hand holds.</summary>
    public static StreetProp HeldLeft(Pastime does) => does switch { Pastime.Basket => StreetProp.Basket, Pastime.Whittle => StreetProp.Stick, _ => StreetProp.None };

    /// <summary>What is in front of the figure: between the hands, or on the ground (height 0).</summary>
    public static (StreetProp Prop, Vector3 At, float Tilt) Before(Pastime does) => does switch
    {
        Pastime.Read => (StreetProp.Book, V(0f, 0.115f, 0.165f), 0.70f),
        Pastime.News => (StreetProp.Paper, V(0f, 0.160f, 0.180f), 1.10f),
        Pastime.Drum => (StreetProp.Drum, V(0f, 0f, 0.150f), 0f),
        Pastime.Weave => (StreetProp.Weaving, V(0f, 0.040f, 0.150f), 0f),
        _ => (StreetProp.None, default, 0f),
    };

    /// <summary>Now and then, for a while: 0 to 1 and back. Every actor has its own rhythm.</summary>
    private static float Gesture(float t, ulong seed, int question, float every, float lasts)
    {
        var period = every * (0.8f + 0.4f * (float)StreetLife.Unit(seed, question));
        var at = (t + period * (float)StreetLife.Unit(seed, question + 1)) % period;
        return Mathf.SmoothStep(0f, 0.35f, at) * (1f - Mathf.SmoothStep(lasts - 0.35f, lasts, at));
    }

    private static float Wave(float t, float rate, float phase = 0f) => Mathf.Sin(t * rate + phase);

    public static ResidentPose Pose(in StreetActor actor, in StreetMoment now)
    {
        var (t, seed) = ((float)now.Seconds, actor.Seed);
        var own = (float)StreetLife.Unit(seed, 1) * Mathf.Tau;
        var walks = Mathf.SmoothStep(0.02f, 0.30f, (float)now.Speed);
        var (hips, feet, lift) = SeatOf(actor.Seat);
        var sits = actor.Seat is not (Seat.None or Seat.Lying);
        var breath = Wave(t, 1.7f, own);
        // Looks round slowly, everybody at other times.
        var look = 0.28f * Wave(t, 0.41f, own) * Wave(t, 0.23f, own * 2f) * (1f - walks);
        // Beside the wide skirt, not in it.
        var hangs = actor.Who == Who.Woman ? V(-0.05f, 0f, -0.34f) : Hangs;
        var rest = sits ? Knee : hangs;
        var body = new UnitPose(rest, Mirror(rest), default, (sits ? -0.04f : 0f) + 0.012f * breath, look, 0f, 0f, FigureKit.Hip - hips, feet + 0.006f, feet - 0.012f, lift, lift * 0.6f);
        if (!sits) body = body with { FootRight = 0.022f, FootLeft = -0.018f };
        ResidentPose pose;
        switch (actor.Does)
        {
            case Pastime.Rest:
            {
                // Stretches, or props up on the hands behind.
                var stretch = Gesture(t, seed, 10, 17f, 2.6f);
                var leans = StreetLife.Unit(seed, 12) < 0.5 && actor.Seat == Seat.Ground ? 1f : 0f;
                var arm = rest.Lerp(Behind, leans).Lerp(V(-2.75f, 0f, -0.35f), stretch);
                pose = new(body with { Right = arm, Left = Mirror(arm), Lean = body.Lean - 0.20f * leans * (1f - stretch) - 0.10f * stretch });
                break;
            }
            case Pastime.Whittle:
            {
                var cut = Mathf.PosMod(t * 1.1f, 1f);
                var stroke = cut < 0.35f ? Mathf.SmoothStep(0f, 0.35f, cut) : 1f - Mathf.SmoothStep(0.35f, 1f, cut);
                stroke *= 1f - Gesture(t, seed, 10, 11f, 3f);
                pose = new(body with { Right = V(-0.95f - 0.28f * stroke, 0.62f - 0.20f * stroke), Left = V(-1.00f, -0.50f), Lean = 0.14f, Twist = 0.3f * look }, V(0.35f, 0.7f - 0.5f * stroke));
                break;
            }
            case Pastime.Drink or Pastime.Rum or Pastime.Wine:
            {
                var sip = Gesture(t, seed, 10, actor.Does == Pastime.Rum ? 6.5f : 8.5f, 2.4f);
                var sway = actor.Does == Pastime.Rum ? 0.075f * Wave(t, 1.05f, own) : 0f;
                var low = sits ? V(-0.90f, 0.25f) : Chest;
                pose = new(body with { Right = low.Lerp(Mouth, sip), Left = sits ? Mirror(Knee) : Mirror(hangs), Lean = body.Lean - 0.13f * sip, Roll = sway }, V(-1.15f * Mathf.Max(0f, sip * 1.3f - 0.3f)));
                break;
            }
            case Pastime.Pipe or Pastime.Cigar:
            {
                var draw = Gesture(t, seed, 10, 5.5f, 2.2f);
                var low = actor.Does == Pastime.Pipe ? V(-1.45f, 0.60f) : sits ? V(-0.95f, 0.05f) : V(-1.25f, -0.10f, -0.10f);
                pose = new(body with { Right = low.Lerp(Mouth, draw), Left = sits ? Mirror(Knee) : Mirror(Behind), Lean = body.Lean - 0.05f }, V(-0.10f), Smokes: true);
                break;
            }
            case Pastime.Read or Pastime.News:
            {
                var turn = Gesture(t, seed, 10, 12f, 1.1f);
                var (up, inward) = actor.Does == Pastime.Read ? (-1.10f, 0.30f) : (-1.35f, 0.02f);
                pose = new(body with { Right = V(up, inward), Left = V(up - 0.15f * turn, -inward - 0.45f * turn), Lean = 0.05f, Twist = 0.10f * Wave(t, 0.8f, own) });
                break;
            }
            case Pastime.Watch:
            {
                var looks = Gesture(t, seed, 10, 9f, 3.4f);
                pose = new(body with { Right = hangs.Lerp(V(-1.35f, 0.62f), looks), Left = Mirror(Behind), Lean = 0.02f + 0.10f * looks, Twist = look * (1f - looks) }, V(0.55f));
                break;
            }
            case Pastime.Talk or Pastime.Basket or Pastime.Fan:
            {
                // One speaks with the hands, the other nods, in turns.
                var beat = Mathf.PosMod(t / 4.2f + ((seed & 1) == 0 ? 0f : 0.5f), 1f);
                var speaks = Mathf.SmoothStep(0f, 0.08f, beat) * (1f - Mathf.SmoothStep(0.46f, 0.54f, beat));
                var hand = hangs.Lerp(V(-1.10f + 0.22f * Wave(t, 5.2f, own), -0.05f + 0.25f * Wave(t, 3.1f, own)), speaks);
                var other = hangs.Lerp(V(-0.85f + 0.18f * Wave(t, 4.3f, own + 1f), 0.05f), speaks * 0.8f);
                pose = new(body with { Right = hand, Left = Mirror(other), Lean = 0.05f * (1f - speaks) * Mathf.Max(0f, Wave(t, 4.4f)) + 0.03f * speaks, Twist = 0.4f * look + 0.10f * speaks * Wave(t, 1.9f, own) });
                if (actor.Does == Pastime.Basket) pose = pose with { Body = pose.Body with { Left = V(-1.00f, 0.10f, 0.10f) } };
                if (actor.Does == Pastime.Fan) pose = pose with { Body = pose.Body with { Right = V(-1.75f, 0.42f), Left = sits ? Mirror(Knee) : Mirror(hangs) }, Tilt = V(-0.20f + 0.45f * Wave(t, 7f, own)) };
                break;
            }
            case Pastime.Dance:
            {
                const float Beat = 5.0f;
                var step = Wave(t, Beat, own);
                var hop = Mathf.Abs(Wave(t, Beat, own));
                pose = new(body with
                {
                    Right = V(-2.45f, 0f, -0.55f - 0.25f * step), Left = V(-2.45f, 0f, 0.55f - 0.25f * step), Roll = 0.10f * step, Twist = 0.25f * step,
                    FootRight = 0.05f * Mathf.Max(0f, step), FootLeft = 0.05f * Mathf.Max(0f, -step), LiftRight = 0.055f * Mathf.Max(0f, step), LiftLeft = 0.055f * Mathf.Max(0f, -step),
                }, Turn: 0.55f * t + 0.4f * Wave(t, Beat / 4f), Hop: 0.028f * hop);
                break;
            }
            case Pastime.Clap:
            {
                var open = 0.5f + 0.5f * Wave(t, 5.0f * 2f, own);
                var arm = V(-1.45f, 0.60f - 0.50f * open);
                pose = new(body with { Right = arm, Left = Mirror(arm), Lean = 0.04f * Wave(t, 5f), Roll = 0.05f * Wave(t, 5f, own) });
                break;
            }
            case Pastime.Drum:
            {
                var (r, l) = (Mathf.Max(0f, Wave(t, 9.5f)), Mathf.Max(0f, -Wave(t, 9.5f)));
                pose = new(body with { Right = V(-1.05f - 0.55f * r, 0.45f), Left = V(-1.05f - 0.55f * l, -0.45f), Lean = 0.10f + 0.03f * Wave(t, 4.75f), Twist = 0.06f * Wave(t, 9.5f), FootRight = 0.186f, FootLeft = 0.180f });
                break;
            }
            case Pastime.Weave:
                pose = new(body with { Right = V(-1.00f + 0.16f * Wave(t, 3.6f), 0.35f + 0.22f * Wave(t, 1.8f)), Left = V(-0.95f, -0.40f), Lean = 0.12f, Twist = 0.3f * look });
                break;
            case Pastime.Sleep:
                pose = new(body with { Right = V(-0.90f, 0.40f), Left = V(-0.45f, 0.10f, 0.25f), Lean = 0.12f + 0.03f * Wave(t, 1.3f), Twist = 0f, FootRight = 0.090f, FootLeft = 0.015f });
                break;
            case Pastime.Ball:
            {
                var (_, throws, waits) = BallAt(t, actor.Look == 0);
                var arm = V(-1.15f, 0.22f).Lerp(V(-1.95f, 0.10f), throws);
                pose = new(body with { Right = arm, Left = Mirror(arm), Lean = 0.10f - 0.12f * throws, Twist = 0f }, Hop: 0.03f * waits * Mathf.Abs(Wave(t, 6f)));
                break;
            }
            default:
                pose = Walk(actor, now, body, walks, own);
                break;
        }
        return pose;
    }

    /// <summary>The ball between two children: way from the first to the second (0 to 1), and for one of them how it throws and how it waits.</summary>
    public static (float Way, float Throws, float Waits) BallAt(float t, bool first)
    {
        const float Turn = 1.5f, Flight = 0.62f;
        var at = Mathf.PosMod(t, 2f * Turn);
        var back = at >= Turn;
        var since = back ? at - Turn : at;
        var fly = Mathf.Clamp(since / Flight, 0f, 1f);
        var way = back ? 1f - fly : fly;
        var own = first ? at : Mathf.PosMod(at - Turn, 2f * Turn);
        // Swings back before the throw, follows it and lowers the hands again.
        var throws = Mathf.SmoothStep(-0.30f, 0f, own - 2f * Turn) + (1f - Mathf.SmoothStep(0.10f, 0.50f, own));
        return (way, Mathf.Clamp(throws, 0f, 1f), own > Flight && own < Turn ? 1f : 0f);
    }

    /// <summary>Tiles of one pair of steps, in the size of an adult.</summary>
    private static float StrideOf(Pastime does) => does is Pastime.Run or Pastime.Hoop ? 0.80f : 0.40f;

    private static ResidentPose Walk(in StreetActor actor, in StreetMoment now, UnitPose body, float walks, float own)
    {
        var t = (float)now.Seconds;
        var runs = actor.Does is Pastime.Run or Pastime.Hoop;
        var size = actor.Who == Who.Child ? FigureKit.ChildSize : 1f;
        var stride = StrideOf(actor.Does);
        var phase = Mathf.PosMod((float)now.Walked / size / stride + own, 1f);
        var ((right, liftRight), (left, liftLeft)) = (Foot(phase), Foot(Mathf.PosMod(phase + 0.5f, 1f)));
        var swing = (right - left) / (stride * 0.5f) * walks;
        var free = runs ? 0.95f : 0.45f;
        body = body with
        {
            FootRight = Mathf.Lerp(0.020f, right, walks), FootLeft = Mathf.Lerp(-0.018f, left, walks), LiftRight = liftRight * walks, LiftLeft = liftLeft * walks,
            Sink = body.Sink + walks * (runs ? 0.022f : 0.012f), Lean = body.Lean + walks * (runs ? 0.18f : 0.03f),
            Right = body.Right + V(free * swing), Left = body.Left + V(-free * swing), Twist = body.Twist - 0.10f * swing,
        };
        // While they stand they look at each other or round.
        var hop = runs ? 0.022f * walks * Mathf.Abs(Mathf.Sin(phase * Mathf.Tau)) + (1f - walks) * 0.02f * Mathf.Abs(Wave(t, 5f, own)) : 0f;
        switch (actor.Does)
        {
            case Pastime.Cane:
                // The cane goes with the opposite foot.
                return new(body with { Right = V(-0.42f + 0.34f * swing, 0f, -0.12f) }, V(-0.25f * swing));
            case Pastime.Parasol:
                return new(body with { Right = V(-1.25f, 0.18f) }, V(-0.10f, 0f, 0.10f + 0.04f * Wave(t, 1.6f)));
            case Pastime.Lantern:
                return new(body with { Right = V(-1.10f, -0.10f, -0.08f) }, V(0.16f * swing, 0f, 0.05f * Wave(t, 1.9f)));
            case Pastime.Basket:
                return new(body with { Left = V(-0.85f, 0.10f, 0.10f) });
            case Pastime.Hoop:
                return new(body with { Right = V(-0.95f + 0.22f * Wave((float)now.Walked, 9f) * walks, 0.10f) }, V(0f, 1.4f), Hop: hop);
            default:
                return new(body, Hop: hop);
        }

        (float Ahead, float Lift) Foot(float p) => p < 0.5f
            ? (stride * (0.25f - p), 0f)
            : (stride * (-0.25f + 0.5f * Mathf.SmoothStep(0f, 1f, 2f * p - 1f)), (runs ? 0.060f : 0.035f) * Mathf.Sin((2f * p - 1f) * Mathf.Pi));
    }
}
