using Godot;
using K = IslandEconomyRTS.Client.World.FigureKit;

namespace IslandEconomyRTS.Client.World;

/// <summary>Puts the parts of a land unit together: man, horse with rider, or cannon with gunner.</summary>
internal static class UnitFigure
{
    private const float LegSide = 0.052f, ShoulderSide = 0.112f;
    /// <summary>How far a cannon jumps back when it fires.</summary>
    private const float RecoilWay = 0.11f;

    private static Transform3D Turned(float x, Vector3 at) => new(new Basis(Vector3.Right, x), at);

    /// <summary>A leg from its foot up: the foot stands <paramref name="ahead"/> of the joint and <paramref name="lift"/> above the ground. The
    /// joint may move up into the body, but no foot ever leaves the place where it stands.</summary>
    public static Transform3D Leg(float x, float joint, float ahead, float lift, float length)
    {
        var turn = -Mathf.Asin(Mathf.Clamp(ahead / length, -0.94f, 0.94f));
        return Turned(turn, new Vector3(x, length * Mathf.Cos(turn) + lift, joint));
    }

    /// <returns>The weapon, for the muzzle of a musket.</returns>
    public static Transform3D Man(UnitBatch batch, UnitParts parts, in UnitPose pose, in Transform3D root)
    {
        batch.Add(parts.Leg, root * Leg(-LegSide, pose.Ahead, pose.FootRight - pose.Ahead, pose.LiftRight, K.Hip));
        batch.Add(parts.Leg, root * Leg(LegSide, pose.Ahead, pose.FootLeft - pose.Ahead, pose.LiftLeft, K.Hip));
        return Upper(batch, parts, pose, root * new Transform3D(UnitMotion.Torso(pose.Lean, pose.Twist, pose.Roll), new Vector3(0, K.Hip - pose.Sink, pose.Ahead)));
    }

    private static Transform3D Upper(UnitBatch batch, UnitParts parts, in UnitPose pose, in Transform3D upper)
    {
        batch.Add(parts.Upper, upper);
        var right = upper * new Transform3D(Basis.FromEuler(pose.Right), new Vector3(-ShoulderSide, K.Shoulder - K.Hip, 0));
        var left = upper * new Transform3D(Basis.FromEuler(pose.Left), new Vector3(ShoulderSide, K.Shoulder - K.Hip, 0));
        batch.Add(parts.Arm, right);
        batch.Add(parts.Arm, left);
        var weapon = right * new Transform3D(Basis.FromEuler(pose.Grip), K.Hand);
        batch.Add(parts.Weapon, weapon);
        // The shield covers the front whatever the arm behind it does.
        if (parts.Shield is { } shield) batch.Add(shield, new Transform3D(upper.Basis * new Basis(Vector3.Up, 0.30f), left * K.Hand + upper.Basis * new Vector3(0.012f, 0f, 0.030f)));
        return weapon;
    }

    public static void Rider(UnitBatch batch, UnitParts parts, in UnitPose pose, in UnitGait gait, float fight, in Transform3D root)
    {
        var pace = gait.Walking * Mathf.Clamp(gait.Speed / 2.6f, 0f, 1f);
        var turn = gait.Phase * Mathf.Tau;
        var fast = Mathf.SmoothStep(1.5f, 2.4f, gait.Speed) * pace;
        // The faster it goes, the more the horse rocks from its hind to its front legs.
        var rock = 0.055f * fast * Mathf.Sin(turn + 0.6f) - 0.06f * gait.Push;
        var body = root * Turned(rock, new Vector3(0, -0.014f * gait.Walking + 0.007f * gait.Walking * Mathf.Sin(2f * turn + 0.5f), 0));
        for (var leg = 0; leg < 4; leg++)
        {
            var step = gait.Step(UnitKind.Rider, UnitMotion.HoofOffset(leg, gait.Speed));
            batch.Add(parts.Leg, root * Leg((leg & 1) == 0 ? -K.HorseSide : K.HorseSide, leg < 2 ? K.HorseFront : K.HorseBack, step.Ahead, step.Lift, K.HorseHip));
        }
        batch.Add(parts.Horse!, body);
        batch.Add(parts.Neck!, body * Turned(-0.6f * rock + 0.05f * gait.Walking * Mathf.Sin(2f * turn) - 0.10f * fight, K.HorseNeck));
        batch.Add(parts.Tail!, body * new Transform3D(Basis.FromEuler(new Vector3(-0.35f * pace, 0f, 0.14f * Mathf.Sin(turn))), K.HorseTail));
        Upper(batch, parts, pose, body * new Transform3D(UnitMotion.Torso(pose.Lean - 0.5f * rock, pose.Twist, pose.Roll), K.Seat + new Vector3(0, -pose.Sink, pose.Ahead)));
    }

    /// <summary>Cannon at its place, <paramref name="recoil"/> 0 to 1. <paramref name="way"/>: tiles rolled so far.</summary>
    /// <returns>The muzzle.</returns>
    public static Vector3 Cannon(UnitBatch batch, UnitParts parts, float recoil, float way, in Transform3D root)
    {
        var back = recoil * RecoilWay;
        var carriage = root * Turned(-0.07f * recoil, new Vector3(0, 0, K.CannonAhead - back));
        batch.Add(parts.Carriage!, carriage);
        way -= back;
        batch.Add(parts.Axle!, root * Turned(way / K.FrontWheel, K.FrontAxle + new Vector3(0, 0, K.CannonAhead - back)));
        var small = K.BackWheel / K.FrontWheel;
        batch.Add(parts.Axle!, root * Turned(way / K.BackWheel, K.BackAxle + new Vector3(0, 0, K.CannonAhead - back)).ScaledLocal(new Vector3(1f, small, small)));
        return carriage * K.CannonMuzzle;
    }

    /// <summary>A unit that lies down: tipped over to one side around its feet, <paramref name="depth"/> below the ground.</summary>
    public static Transform3D Fallen(UnitKind kind, float fall, float side, float depth) =>
        new(new Basis(Vector3.Back, side * fall * 1.48f), new Vector3(0, (kind == UnitKind.Rider ? 0.11f : 0.085f) * fall - depth, 0));
}
