using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Pose of a soldier: turns of the joints and where the feet stand. Arms hang down at 0 and point ahead at -90 degrees (X), Y
/// brings the right hand to the left, Z lifts an arm sideways. Tools point ahead of a hanging arm and up from an arm that points ahead.
/// Feet are distances ahead of the figure, they stay where they are while the hips move.</summary>
internal readonly record struct UnitPose(Vector3 Right, Vector3 Left, Vector3 Grip, float Lean = 0f, float Twist = 0f, float Roll = 0f,
    float Ahead = 0f, float Sink = 0f, float FootRight = 0f, float FootLeft = 0f, float LiftRight = 0f, float LiftLeft = 0f)
{
    public static UnitPose Lerp(in UnitPose a, in UnitPose b, float t) => t <= 0f ? a : t >= 1f ? b : new(
        a.Right.Lerp(b.Right, t), a.Left.Lerp(b.Left, t), a.Grip.Lerp(b.Grip, t),
        Mathf.Lerp(a.Lean, b.Lean, t), Mathf.Lerp(a.Twist, b.Twist, t), Mathf.Lerp(a.Roll, b.Roll, t),
        Mathf.Lerp(a.Ahead, b.Ahead, t), Mathf.Lerp(a.Sink, b.Sink, t), Mathf.Lerp(a.FootRight, b.FootRight, t), Mathf.Lerp(a.FootLeft, b.FootLeft, t),
        Mathf.Lerp(a.LiftRight, b.LiftRight, t), Mathf.Lerp(a.LiftLeft, b.LiftLeft, t));
}

/// <summary>Where a foot is during a step.</summary>
internal readonly record struct Foot(float Ahead, float Lift, bool Down);

/// <summary>Steps of a figure, driven by the distance it was really drawn to walk. A foot on the ground moves back exactly as fast as the
/// body moves ahead, so it never slides. The faster the walk, the longer the steps.</summary>
internal struct UnitGait
{
    /// <summary>Progress of the current pair of steps, 0 to 1.</summary>
    public float Phase;
    /// <summary>Speed in tiles per second, and how much it speeds up or slows down.</summary>
    public float Speed, Push;
    /// <summary>How much the figure walks (0 stands, 1 walks), and how much it turns on the spot.</summary>
    public float Walking, Turning;

    /// <summary>Way of one pair of steps at this speed.</summary>
    public static float Stride(UnitKind kind, float speed) => kind == UnitKind.Rider
        ? Mathf.Clamp(0.30f + 0.28f * speed, 0.42f, 1.10f)
        : Mathf.Clamp(0.20f + 0.33f * speed, 0.34f, 0.76f);

    /// <summary>How far a foot reaches ahead and back.</summary>
    private static float Reach(UnitKind kind) => kind == UnitKind.Rider ? 0.155f : 0.145f;

    /// <param name="distance">Way since the last frame, in tiles.</param>
    /// <param name="turned">Turn since the last frame, in radians.</param>
    /// <param name="seconds">Game time since the last frame, 0 while paused.</param>
    public void Advance(UnitKind kind, float distance, float turned, float seconds)
    {
        if (seconds <= 0f) return;
        var now = distance / seconds;
        var before = Speed;
        Speed = Mathf.Lerp(Speed, now, 1f - Mathf.Exp(-12f * seconds));
        Push = Mathf.Lerp(Push, Mathf.Clamp((Speed - before) / seconds / 8f, -1f, 1f), 1f - Mathf.Exp(-10f * seconds));
        Walking = Mathf.MoveToward(Walking, now > 0.12f ? 1f : 0f, seconds * 7f);
        var spin = Mathf.Abs(turned) / seconds;
        Turning = Mathf.MoveToward(Turning, spin > 0.8f && Walking < 0.5f ? 1f : 0f, seconds * 8f);
        // Turning on the spot takes small steps.
        Phase = Mathf.PosMod(Phase + distance / Stride(kind, Speed) + (1f - Walking) * Mathf.Min(Mathf.Abs(turned), 0.4f) * 0.35f, 1f);
    }

    /// <summary>Foot at <paramref name="offset"/> of the pair of steps.</summary>
    public readonly Foot Step(UnitKind kind, float offset)
    {
        var stride = Stride(kind, Speed);
        var down = Mathf.Min(kind == UnitKind.Rider ? 0.55f : 0.5f, 2f * Reach(kind) / stride);
        var reach = down * stride / 2f;
        var p = Mathf.PosMod(Phase + offset, 1f);
        if (p < down) return new Foot(reach * (1f - 2f * p / down) * Walking, 0f, true);
        var air = (p - down) / (1f - down);
        var height = kind == UnitKind.Rider ? 0.060f : 0.042f;
        return new Foot(reach * (2f * Mathf.SmoothStep(0f, 1f, air) - 1f) * Walking, height * Mathf.Sin(air * Mathf.Pi) * Mathf.Max(Walking, 0.6f * Turning), false);
    }
}

/// <summary>Where the hands of a fight are: seconds since the last blow (a little below 0 just before one lands), whether the next one
/// comes, and the number of the blow for changing sides.</summary>
internal readonly record struct UnitStrike(float Since, float Cooldown, bool Comes, long Number);

/// <summary>Everything a gunner does while the cannon cools down.</summary>
internal readonly record struct GunDrill(Vector2 At, float Yaw, float Recoil, UnitPose Pose);

/// <summary>Motions of the land units (DD-152). A pose follows from the distance walked and the attack clock of the simulation, never from a
/// timer of its own: right at every speed, while paused and after loading.</summary>
internal static class UnitMotion
{
    private static Vector3 V(float x, float y = 0f, float z = 0f) => new(x, y, z);

    /// <summary>Turn of everything above the hips: twisted around the spine, then leaning ahead and aside.</summary>
    public static Basis Torso(float lean, float twist, float roll) => new Basis(Vector3.Right, lean) * new Basis(Vector3.Back, roll) * new Basis(Vector3.Up, twist);

    /// <summary>A pose whose tool points ahead of the figure, raised by <paramref name="pitch"/> and turned to the left by
    /// <paramref name="aside"/>, whatever the arm does.</summary>
    private static UnitPose Level(Vector3 right, Vector3 left, float pitch, float aside = 0f, float lean = 0f, float twist = 0f, float ahead = 0f, float sink = 0f,
        float footRight = 0f, float footLeft = 0f)
    {
        var arm = Torso(lean, twist, 0f) * Basis.FromEuler(right);
        return new(right, left, (arm.Inverse() * Basis.FromEuler(new Vector3(-pitch, aside, 0f))).GetEuler(), lean, twist, 0f, ahead, sink, footRight, footLeft);
    }

    // ---------------------------------------------------------------- carried while walking and standing

    private static readonly UnitPose SwordCarried = new(V(-0.72f, 0.05f, -0.10f), V(-0.05f, 0f, 0.10f), V(-0.92f));
    private static readonly UnitPose RiderCarried = new(V(-0.85f, 0.05f, -0.16f), V(-0.95f, -0.38f, 0f), V(-0.75f));
    private static readonly UnitPose MusketCarried = Level(V(-0.80f, 0.55f, 0f), V(-1.15f, -0.55f, 0f), 1.05f, 0.55f);
    private static readonly UnitPose GunnerAtRest = Level(V(-0.75f, 0.05f, -0.10f), V(-0.05f, 0f, 0.10f), 1.50f);
    private static readonly UnitPose GunnerPushing = Level(V(-0.95f), V(-0.95f), 0f, 0f, 0.24f);
    private static readonly UnitPose SpearCarried = Level(V(-0.80f, 0.05f, -0.10f), V(-0.95f, -0.10f, 0.12f), 1.46f);

    // ---------------------------------------------------------------- blows

    // Feet apart, the left one ahead. A blow shifts the hips over the front foot, the feet stay where they are.
    private const float Front = 0.070f, Back = -0.080f;
    private static readonly UnitPose SwordGuard = new(V(-1.05f, 0.20f, -0.10f), V(-0.55f, -0.10f, 0.45f), V(0.15f), 0.10f, -0.20f, 0f, 0f, 0.020f, Back, Front);
    // From above the right shoulder down to the left.
    private static readonly UnitPose ForeUp = new(V(-2.70f, -0.10f, -0.30f), V(-0.95f, -0.10f, 0.35f), V(-0.20f), -0.08f, -0.60f, 0f, -0.025f, 0.015f, Back, Front);
    private static readonly UnitPose ForeHit = new(V(-1.40f, 0.20f, 0f), V(0.10f, 0f, 0.45f), V(1.15f), 0.24f, 0.25f, 0f, 0.045f, 0.035f, Back, Front);
    private static readonly UnitPose ForeDown = new(V(-0.75f, 0.70f, 0f), V(0.45f, 0f, 0.40f), V(1.25f), 0.32f, 0.70f, 0f, 0.055f, 0.045f, Back, Front);
    // From the left shoulder across to the right.
    private static readonly UnitPose BackUp = new(V(-1.75f, 1.10f, 0f), V(-0.60f, -0.10f, 0.55f), V(-0.55f), 0.02f, 0.75f, 0f, -0.015f, 0.020f, Back, Front);
    private static readonly UnitPose BackHit = new(V(-1.45f, 0.05f, 0f), V(-0.10f, 0f, 0.60f), V(1.20f), 0.18f, 0f, 0f, 0.045f, 0.035f, Back, Front);
    private static readonly UnitPose BackDown = new(V(-1.10f, -0.85f, -0.10f), V(0.25f, 0f, 0.65f), V(1.25f), 0.20f, -0.60f, 0f, 0.050f, 0.040f, Back, Front);

    // The rider leans out over the right side of the horse.
    private static readonly UnitPose RiderGuard = new(V(-1.35f, -0.25f, -0.20f), V(-0.95f, -0.38f, 0f), V(0.05f), 0.06f, -0.15f, 0.04f);
    private static readonly UnitPose RiderUp = new(V(-2.75f, -0.30f, -0.25f), V(-0.95f, -0.30f, 0f), V(-0.15f), -0.10f, -0.40f, -0.05f);
    private static readonly UnitPose RiderHit = new(V(-1.25f, -0.35f, -0.10f), V(-0.95f, -0.50f, 0f), V(1.10f), 0.22f, -0.05f, 0.22f);
    private static readonly UnitPose RiderDown = new(V(-0.35f, -0.30f, -0.35f), V(-0.95f, -0.55f, 0f), V(1.20f), 0.30f, 0.20f, 0.26f);

    private static readonly UnitPose SpearReady = Level(V(-1.00f, 0f, -0.20f), V(-1.20f, -0.15f, 0f), 0.32f, 0f, 0.10f, -0.55f, 0f, 0.020f, Back, Front);
    private static readonly UnitPose SpearBack = Level(V(-0.65f, 0f, -0.35f), V(-1.35f, -0.15f, 0f), 0.16f, 0f, 0.02f, -0.85f, -0.030f, 0.020f, Back, Front);
    private static readonly UnitPose SpearHit = Level(V(-1.35f, 0.05f, 0f), V(-0.80f, 0f, 0.35f), 0.02f, 0f, 0.28f, 0.50f, 0.060f, 0.045f, Back, Front);

    private static readonly UnitPose MusketAimed = Level(V(-1.25f, 0.20f, 0f), V(-1.52f, -0.42f, 0f), 0.02f, 0f, 0.06f, -0.15f, 0f, 0.010f, -0.060f, 0.055f);
    private static readonly UnitPose MusketKicked = Level(V(-1.38f, 0.20f, 0f), V(-1.78f, -0.42f, 0f), 0.30f, 0f, -0.12f, -0.30f, -0.030f, 0.015f, -0.060f, 0.055f);
    // The butt stands on the ground, the left hand works the ramrod.
    private static readonly UnitPose MusketRamLow = Level(V(-0.70f, 0.45f, 0f), V(-1.30f, -0.55f, 0f), 1.45f, 0f, 0.12f, 0f, 0f, 0.010f, -0.030f, 0.030f);
    private static readonly UnitPose MusketRamHigh = Level(V(-0.70f, 0.45f, 0f), V(-2.05f, -0.45f, 0f), 1.45f, 0f, 0.02f, 0f, 0f, 0.010f, -0.030f, 0.030f);

    // The gunner beside his cannon: waits for the shot, then works the ramrod in the muzzle.
    private static readonly UnitPose GunnerReady = Level(V(-0.80f, 0f, -0.15f), V(-1.45f, 0.20f, 0.10f), 1.40f, 0f, 0.10f, 0f, 0f, 0.010f, 0.030f, -0.030f);
    private static readonly UnitPose GunnerDucks = Level(V(-0.80f, 0f, -0.15f), V(-2.30f, 0.05f, 0.25f), 1.40f, 0f, -0.18f, 0f, -0.02f, 0.030f, 0.030f, -0.050f);
    private static readonly UnitPose RodOut = Level(V(-0.95f, 0.35f, 0f), V(-1.15f, -0.35f, 0f), -0.16f, 0f, 0.05f, -0.10f, -0.02f, 0.020f, -0.060f, 0.060f);
    private static readonly UnitPose RodIn = Level(V(-1.20f, 0.35f, 0f), V(-1.40f, -0.35f, 0f), -0.10f, 0f, 0.32f, 0.10f, 0.035f, 0.035f, -0.060f, 0.060f);

    /// <summary>Moments around a blow, in seconds: raised from, raised until, through the target, end of the swing, back on guard.</summary>
    private const float RaiseFrom = 0.46f, RaiseTo = 0.14f, Falls = 0.05f, Lands = 0.03f, SwingEnd = 0.13f, Rests = 0.22f, OnGuard = 0.44f;

    private static float Ease(float from, float to, float at) => Mathf.SmoothStep(from, to, at);

    /// <summary>One blow of a hand weapon: guard, up, hit, end of the swing. The blade passes the target in the tick of the damage.</summary>
    private static UnitPose Blow(in UnitStrike strike, in UnitPose guard, in UnitPose upNow, in UnitPose hit, in UnitPose end, in UnitPose upNext)
    {
        var since = strike.Since;
        if (since < Lands) return UnitPose.Lerp(upNow, hit, Mathf.Clamp((since + Falls) / (Lands + Falls), 0f, 1f));
        if (since < SwingEnd) return UnitPose.Lerp(hit, end, (since - Lands) / (SwingEnd - Lands));
        if (since < OnGuard) return UnitPose.Lerp(end, guard, Ease(Rests, OnGuard, since));
        if (!strike.Comes) return guard;
        var left = strike.Cooldown - since;
        return UnitPose.Lerp(guard, upNext, Ease(-RaiseFrom, -RaiseTo, -left));
    }

    /// <summary>Pose of a unit in a fight. Not for the gunner, see <see cref="Drill"/>.</summary>
    public static UnitPose Fight(UnitKind kind, in UnitStrike strike)
    {
        switch (kind)
        {
            case UnitKind.Swordsman:
                var fore = strike.Number % 2 == 0;
                return fore ? Blow(strike, SwordGuard, ForeUp, ForeHit, ForeDown, BackUp) : Blow(strike, SwordGuard, BackUp, BackHit, BackDown, ForeUp);
            case UnitKind.Rider: return Blow(strike, RiderGuard, RiderUp, RiderHit, RiderDown, RiderUp);
            case UnitKind.Warrior: return Blow(strike, SpearReady, SpearBack, SpearHit, SpearHit, SpearBack);
            default:
                // Aims, fires, loads and aims again in time for the next shot.
                var (since, left) = (strike.Since, strike.Cooldown - strike.Since);
                if (since < 0f) return MusketAimed;
                if (since < 0.06f) return UnitPose.Lerp(MusketAimed, MusketKicked, since / 0.06f);
                if (since < 0.34f) return UnitPose.Lerp(MusketKicked, MusketAimed, Ease(0.06f, 0.34f, since));
                var ram = UnitPose.Lerp(MusketRamLow, MusketRamHigh, 0.5f - 0.5f * Mathf.Cos((since - 0.62f) * Mathf.Tau * 2.2f));
                var loading = UnitPose.Lerp(MusketAimed, ram, Ease(0.38f, 0.68f, since));
                return UnitPose.Lerp(loading, MusketAimed, Ease(-0.66f, -0.30f, -left));
        }
    }

    /// <summary>Place of the gunner behind his cannon and at its muzzle, relative to the unit.</summary>
    private static readonly Vector2 AtTrail = new(-0.13f, -0.16f), AtMuzzle = new(-0.05f, 0.92f), PushPlace = new(0f, -0.195f);
    /// <summary>Length of the way around the wheels to the muzzle and of two steps on it.</summary>
    private const float WayToMuzzle = 1.15f, GunnerStride = 0.46f;

    /// <summary>The gunner fires from beside the trail, walks to the muzzle, rams the next ball in and walks back.</summary>
    public static GunDrill Drill(in UnitStrike strike)
    {
        var (since, left) = (Mathf.Max(0f, strike.Since), strike.Cooldown - strike.Since);
        var recoil = since < 0.05f ? since / 0.05f : 1f - Ease(0.25f, 1.10f, since);
        var there = Ease(0.70f, 1.45f, since) - Ease(-1.50f, -0.75f, -left);
        var walk = there * (1f - there) * 4f;
        var aside = Mathf.Sin(there * Mathf.Pi) * 0.20f;
        var pose = UnitPose.Lerp(GunnerReady, GunnerDucks, since < 0.08f ? since / 0.08f : 1f - Ease(0.30f, 0.70f, since));
        var ram = UnitPose.Lerp(RodOut, RodIn, 0.5f - 0.5f * Mathf.Cos((since - 1.45f) * Mathf.Tau * 1.1f));
        // At the muzzle he looks back at the gun.
        var turn = Ease(0.55f, 0.95f, there);
        var work = UnitPose.Lerp(pose, ram, Ease(0.80f, 1f, there));
        var (step, lift) = Mathf.SinCos(there * WayToMuzzle / GunnerStride * Mathf.Tau);
        work = work with
        {
            FootRight = work.FootRight + 0.10f * step * walk, FootLeft = work.FootLeft - 0.10f * step * walk, Sink = work.Sink + 0.02f * walk,
            LiftRight = 0.03f * Mathf.Max(0f, lift) * walk, LiftLeft = 0.03f * Mathf.Max(0f, -lift) * walk,
        };
        return new(AtTrail.Lerp(AtMuzzle, there) + new Vector2(-aside, 0f), Mathf.Pi * turn, recoil, work);
    }

    /// <summary>Where the gunner stands: at the bars of the cannon while it rolls.</summary>
    public static Vector2 GunnerPlace(float walking) => AtTrail.Lerp(PushPlace, walking);

    // ---------------------------------------------------------------- walking and standing

    /// <summary>Pose of a figure that walks or stands. <paramref name="time"/> is game time for its breath, <paramref name="seed"/> lets
    /// everybody breathe at another moment.</summary>
    public static UnitPose Walk(UnitKind kind, in UnitGait gait, float time, int seed)
    {
        var rest = kind switch
        {
            UnitKind.Rider => RiderCarried,
            UnitKind.Musketeer => MusketCarried,
            UnitKind.Gunner => UnitPose.Lerp(GunnerAtRest, GunnerPushing, gait.Walking),
            UnitKind.Warrior => SpearCarried,
            _ => SwordCarried,
        };
        var own = seed * 2.399f;
        var breath = Mathf.Sin(time * 1.7f + own);
        var idle = 1f - gait.Walking;
        rest = rest with
        {
            Lean = rest.Lean + 0.014f * breath * idle,
            Twist = rest.Twist + 0.07f * Mathf.Sin(time * 0.37f + own) * idle,
            Right = rest.Right + V(0.025f * breath * idle),
            Left = rest.Left + V(0.030f * breath * idle),
        };
        if (kind == UnitKind.Rider)
        {
            // Sits into the saddle and gives way to the horse.
            var beat = Mathf.Sin((gait.Phase * 2f + 0.1f) * Mathf.Tau) * gait.Walking * Mathf.Clamp(gait.Speed / 2.6f, 0f, 1f);
            return rest with { Lean = rest.Lean + 0.10f * gait.Walking * Mathf.Clamp(gait.Speed / 2.6f, 0f, 1f) + 0.05f * beat + 0.18f * gait.Push, Sink = 0.008f * beat, Right = rest.Right + V(0.10f * beat) };
        }
        var (right, left) = (gait.Step(kind, 0f), gait.Step(kind, 0.5f));
        var swing = (right.Ahead - left.Ahead) / 0.29f;
        var pace = gait.Walking * Mathf.Clamp(gait.Speed / 1.6f, 0f, 1.2f);
        // Loaded hands stay with the load, a free arm swings against the leg on its side.
        var free = kind switch { UnitKind.Swordsman => 0.75f, UnitKind.Warrior => 0.18f, UnitKind.Gunner => 0.04f, _ => 0.06f };
        var held = kind is UnitKind.Swordsman or UnitKind.Warrior ? 0.16f : free;
        // Heaviest just after a foot came down, never higher than when standing.
        var weight = 0.5f + 0.5f * Mathf.Cos((gait.Phase * 2f - 0.22f) * Mathf.Tau);
        var stance = right.Down == left.Down ? 0f : right.Down ? 1f : -1f;
        return rest with
        {
            Right = rest.Right + V(held * swing),
            Left = rest.Left + V(-free * swing + -0.18f * pace * (kind == UnitKind.Swordsman ? 1f : 0f)),
            Lean = rest.Lean + 0.11f * pace + 0.20f * gait.Push,
            Twist = rest.Twist - (kind == UnitKind.Gunner ? 0.04f : 0.17f) * swing,
            Roll = 0.030f * stance * gait.Walking * Mathf.Abs(Mathf.Sin(gait.Phase * Mathf.Tau * 2f)),
            Sink = gait.Walking * (0.018f + 0.016f * weight),
            FootRight = right.Ahead, FootLeft = left.Ahead, LiftRight = right.Lift, LiftLeft = left.Lift,
        };
    }

    /// <summary>Legs of the horse: front right, front left, back right, back left. Diagonal pairs at a trot, one after the other the faster it gets.</summary>
    public static float HoofOffset(int leg, float speed)
    {
        var fast = Mathf.SmoothStep(1.5f, 2.4f, speed);
        return leg switch { 0 => -0.22f * fast, 1 => 0.5f - 0.06f * fast, 2 => 0.5f - 0.12f * fast, _ => 0f };
    }

    /// <summary>A hit pushes a unit back a little. <paramref name="since"/> in seconds.</summary>
    public static UnitPose Flinch(in UnitPose pose, float since)
    {
        if (since is < 0f or >= HitSeconds) return pose;
        var push = Mathf.Sin(Mathf.Sqrt(since / HitSeconds) * Mathf.Pi);
        return pose with { Lean = pose.Lean - 0.20f * push, Ahead = pose.Ahead - 0.022f * push, Sink = pose.Sink + 0.012f * push };
    }

    public const float HitSeconds = 0.32f, DeathSeconds = 2.2f;
    private static readonly UnitPose Collapsed = new(V(-0.50f, -0.20f, -0.75f), V(-0.60f, 0.20f, 0.80f), V(0.80f), 0.30f, 0.20f, 0f, 0f, 0.050f, -0.050f, 0.060f);

    /// <summary>A killed unit gives way at the knees, falls to its side and later sinks into the ground: pose, fall (0 to 1) and depth.</summary>
    public static (UnitPose Pose, float Fall, float Depth) Death(in UnitPose last, float seconds)
    {
        var fall = Mathf.Clamp((seconds - 0.10f) / 0.42f, 0f, 1f);
        return (UnitPose.Lerp(last, Collapsed, Mathf.SmoothStep(0f, 0.28f, seconds)), fall * fall, 0.30f * Mathf.SmoothStep(1.3f, DeathSeconds, seconds));
    }
}
