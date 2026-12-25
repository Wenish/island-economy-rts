using Godot;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>What a worker does, decides clothes, tool and motion (DD-124). A carrier only walks.</summary>
internal enum Trade
{
    Carrier, Woodcutter, Planter, Reaper, CaneCutter, LeafPicker, CottonPicker, SpicePicker, VineDresser, CocoaPicker, Mason, Miner, Shepherd,
}

/// <summary>How far a piece of work has come. Everything shown follows from it, so it is right at every speed, while paused and
/// after loading.</summary>
internal readonly record struct WorkTime(Trade Trade, float Seconds, float Total)
{
    public float Progress => Total <= 0f ? 1f : Mathf.Clamp(Seconds / Total, 0f, 1f);
}

/// <summary>Turns of the joints of a working figure. The main arm holds the tool. Arms hang down at 0 and point ahead at -90 degrees (X),
/// Y brings the hands together. The tool points ahead of a hanging arm and up from an arm that points ahead.</summary>
internal readonly record struct WorkPose(Vector3 Main, Vector3 Other, Vector3 Grip, float Lean = 0f, float Twist = 0f, float Kneel = 0f, float Stand = 0f, bool Tool = true)
{
    public static WorkPose Lerp(in WorkPose a, in WorkPose b, float t) => new(a.Main.Lerp(b.Main, t), a.Other.Lerp(b.Other, t), a.Grip.Lerp(b.Grip, t),
        Mathf.Lerp(a.Lean, b.Lean, t), Mathf.Lerp(a.Twist, b.Twist, t), Mathf.Lerp(a.Kneel, b.Kneel, t), Mathf.Lerp(a.Stand, b.Stand, t), t < 0.5f ? a.Tool : b.Tool);
}

/// <summary>Where a worker stands on the tile of its plant and where it looks. <paramref name="Step"/>: how much it walks at the moment.</summary>
internal readonly record struct WorkSpot(Vector2 Offset, Vector2 Facing, float Step = 0f);

/// <summary>The motions of all trades. Strokes are fitted into the working time, so the last one always lands exactly at its end.</summary>
internal static class WorkMotion
{
    private static Vector3 V(float x, float y = 0f, float z = 0f) => new(x, y, z);

    // Blows: where the tool hits, and where it is raised.
    private static readonly WorkPose AxeHit = new(V(-1.30f, -0.35f), V(-1.25f, 0.45f), V(1.15f, 0f, 1.35f), 0.20f, -0.20f, 0f, 0.30f);
    private static readonly WorkPose AxeUp = new(V(-2.05f, 0.10f), V(-1.80f, 0.95f), V(0.35f, 0f, 1.10f), -0.06f, 0.95f, 0f, 0.30f);
    private static readonly WorkPose PickHit = new(V(-1.15f, -0.35f), V(-1.15f, 0.45f), V(1.25f), 0.38f, 0f, 0f, 0.30f);
    private static readonly WorkPose PickUp = new(V(-2.75f, -0.20f), V(-2.60f, 0.30f), V(0.55f), -0.12f, 0.12f, 0f, 0.30f);
    private static readonly WorkPose HammerHit = new(V(-1.30f, -0.62f), V(-1.30f, 0.30f), V(0.75f), 0.14f, 0f, 0f, 0.22f);
    private static readonly WorkPose HammerUp = new(V(-2.15f, -0.25f), V(-1.30f, 0.30f), V(0.35f), 0.02f, 0.18f, 0f, 0.22f);
    private static readonly WorkPose MacheteHit = new(V(-0.95f, -0.65f), V(-1.45f, 0.10f), V(1.10f, 0f, 0.90f), 0.42f, -0.30f, 0f, 0.28f);
    private static readonly WorkPose MacheteUp = new(V(-2.40f, 0.45f), V(-1.45f, -0.25f), V(0.50f, 0f, 0.60f), 0.12f, 0.50f, 0f, 0.28f);
    // The scythe hangs down to the ground in front, the body swings it.
    private static readonly WorkPose ScytheCut = new(V(-0.80f, -0.35f), V(-0.95f, 0.35f), V(1.50f), 0.24f, -0.95f, 0f, 0.26f);
    private static readonly WorkPose ScytheBack = new(V(-0.95f, -0.10f), V(-1.00f, 0.55f), V(1.55f), 0.12f, 0.95f, 0f, 0.26f);
    private static readonly WorkPose SpadeDown = new(V(-0.62f, -0.45f), V(-0.95f, 0.40f), V(1.75f), 0.42f, 0f, 0f, 0.24f);
    private static readonly WorkPose SpadeUp = new(V(-1.10f, -0.20f), V(-1.35f, 0.45f), V(1.35f), 0.10f, 0.70f, 0f, 0.24f);
    // Hands at the plant and at the chest, bowl or basket.
    private static readonly WorkPose LeafLow = new(V(-1.45f, -0.15f), V(-0.70f, 0.70f), V(0f), 0.56f, -0.22f, 0f, 0.20f);
    private static readonly WorkPose LeafHigh = new(V(-0.70f, -0.70f), V(-1.45f, 0.15f), V(0f), 0.44f, 0.22f, 0f, 0.20f);
    private static readonly WorkPose CottonMain = new(V(-1.45f, 0.05f), V(-0.95f, 0.75f), V(0f), 0.30f, -0.26f, 0f, 0.14f);
    private static readonly WorkPose CottonOther = new(V(-0.95f, -0.75f), V(-1.45f, -0.05f), V(0f), 0.30f, 0.26f, 0f, 0.14f);
    private static readonly WorkPose SpicePlant = new(V(-1.50f, -0.05f), V(-1.05f, 0.55f), V(0f), 0.36f, -0.10f, 0f, 0.14f);
    private static readonly WorkPose SpiceBowl = new(V(-1.15f, -0.85f), V(-1.05f, 0.55f), V(0f), 0.22f, 0.06f, 0f, 0.14f);
    private static readonly WorkPose GrapeCut = new(V(-1.40f, -0.45f), V(-1.45f, 0.20f), V(0.60f), 0.26f, 0f, 0f, 0.16f);
    private static readonly WorkPose GrapeBack = new(V(-1.05f, -0.15f), V(-2.75f, -0.15f), V(0.80f), 0.02f, -0.30f, 0f, 0.16f);
    private static readonly WorkPose PoleUp = new(V(-2.15f, -0.35f), V(-1.55f, 0.40f), V(0.82f), -0.08f, 0f, 0f, 0.18f);
    private static readonly WorkPose PoleDown = new(V(-1.75f, -0.35f), V(-1.10f, 0.40f), V(0.42f), 0.05f, 0f, 0f, 0.18f);
    private static readonly WorkPose PatDown = new(V(-1.30f, -0.30f), V(-1.10f, 0.30f), V(0f), 0.80f, 0f, 1f, 0f, false);
    private static readonly WorkPose PatUp = new(V(-1.05f, -0.30f), V(-1.35f, 0.30f), V(0f), 0.74f, 0f, 1f, 0f, false);

    // Kneels at the flank: one hand holds the sheep, the other one snips along it.
    private static readonly WorkPose ShearShut = new(V(-1.20f, -0.15f), V(-1.35f, 0.25f), V(0.95f), 0.42f, 0f, 1f);
    private static readonly WorkPose ShearOpen = new(V(-1.38f, -0.30f), V(-1.35f, 0.25f), V(0.75f), 0.40f, 0f, 1f);

    /// <summary>Share of the planting time that goes into the hole, the rest is for the sapling.</summary>
    private const float DigShare = 0.62f;

    /// <summary>Seconds one stroke should take.</summary>
    private static float Period(Trade trade) => trade switch
    {
        Trade.Woodcutter => 1.0f, Trade.Reaper => 1.5f, Trade.CaneCutter => 0.8f, Trade.Planter => 1.2f, Trade.Mason => 0.55f, Trade.Miner => 1.25f,
        Trade.LeafPicker => 1.0f, Trade.CottonPicker => 0.67f, Trade.SpicePicker => 0.8f, Trade.VineDresser => 1.33f, Trade.CocoaPicker => 1.0f, Trade.Shepherd => 0.5f, _ => 1f,
    };

    /// <summary>Progress within the current stroke, 0 to 1. Strokes hit at 1.</summary>
    private static float Stroke(float seconds, float total, float period)
    {
        if (total <= 0f) return 1f;
        if (seconds >= total) return 1f;
        var strokes = Math.Max(1, Mathf.RoundToInt(total / period));
        return Mathf.PosMod(seconds / total * strokes, 1f);
    }

    /// <summary>Height of a tool: rests where it hit, is raised, waits and comes down fast.</summary>
    private static float Raised(float stroke) => stroke switch
    {
        < 0.14f => 0f,
        < 0.66f => Mathf.SmoothStep(0.14f, 0.66f, stroke),
        < 0.78f => 1f,
        _ => 1f - (stroke - 0.78f) / 0.22f * ((stroke - 0.78f) / 0.22f),
    };

    /// <summary>To and fro without a rest.</summary>
    private static float Wave(float stroke) => 0.5f - 0.5f * Mathf.Cos(stroke * Mathf.Tau);

    /// <summary>Seconds since the last blow of an axe, null before the first one.</summary>
    public static float? SinceBlow(in WorkTime work)
    {
        var strokes = Math.Max(1, Mathf.RoundToInt(work.Total / Period(work.Trade)));
        var length = work.Total / strokes;
        return work.Seconds < length ? null : work.Seconds % length;
    }

    public static WorkPose Pose(in WorkTime work)
    {
        var stroke = Stroke(work.Seconds, work.Total, Period(work.Trade));
        switch (work.Trade)
        {
            case Trade.Woodcutter: return WorkPose.Lerp(AxeHit, AxeUp, Raised(stroke));
            case Trade.Miner: return WorkPose.Lerp(PickHit, PickUp, Raised(stroke));
            case Trade.Mason: return WorkPose.Lerp(HammerHit, HammerUp, Raised(stroke));
            case Trade.CaneCutter: return WorkPose.Lerp(MacheteHit, MacheteUp, Raised(stroke));
            case Trade.Reaper: return WorkPose.Lerp(ScytheCut, ScytheBack, Raised(stroke));
            case Trade.LeafPicker: return WorkPose.Lerp(LeafLow, LeafHigh, Wave(stroke));
            case Trade.CottonPicker: return WorkPose.Lerp(CottonMain, CottonOther, Wave(stroke));
            case Trade.SpicePicker: return WorkPose.Lerp(SpicePlant, SpiceBowl, Wave(stroke));
            case Trade.VineDresser: return WorkPose.Lerp(GrapeCut, GrapeBack, Mathf.SmoothStep(0.45f, 0.70f, stroke) - Mathf.SmoothStep(0.80f, 1f, stroke));
            case Trade.CocoaPicker: return WorkPose.Lerp(PoleUp, PoleDown, 1f - Raised(1f - stroke));
            case Trade.Planter:
                var digging = work.Total * DigShare;
                if (work.Seconds < digging) return WorkPose.Lerp(SpadeDown, SpadeUp, Raised(Stroke(work.Seconds, digging, Period(work.Trade))));
                var pat = WorkPose.Lerp(PatDown, PatUp, Wave(Mathf.PosMod((work.Seconds - digging) * 2.6f, 1f)));
                return WorkPose.Lerp(SpadeDown with { Tool = false }, pat, Mathf.SmoothStep(0f, 0.3f, work.Seconds - digging));
            case Trade.Shepherd:
                return WorkPose.Lerp(ShearShut, ShearOpen, Wave(stroke)) with { Twist = 0.38f * Mathf.Sin(work.Progress * Mathf.Tau * 1.5f) };
            default: return default;
        }
    }

    /// <summary>Who works on a building's plants, rock or ore.</summary>
    public static Trade TradeOf(BuildingDefinition def, bool planting = false) => def switch
    {
        { Harvest: not null } when planting => Trade.Planter,
        { Harvest.Target: HarvestTarget.Tree } => Trade.Woodcutter,
        { Harvest.Crop: "grain" } => Trade.Reaper,
        { Harvest.Crop: "sugarcane" } => Trade.CaneCutter,
        { Harvest.Crop: "cotton" } => Trade.CottonPicker,
        { Harvest.Crop: "spices" } => Trade.SpicePicker,
        { Harvest.Crop: "grapes" } => Trade.VineDresser,
        { Harvest.Crop: "cocoa" } => Trade.CocoaPicker,
        { Harvest: not null } => Trade.LeafPicker,
        { QuarryRange: > 0 } => Trade.Mason,
        { Mining: not null } => Trade.Miner,
        _ => Trade.Carrier,
    };

    /// <summary>Place on the tile of a plant, as offset from its middle. Rows of crops run along X (<see cref="NatureMeshes.Crop"/>), so
    /// workers go along them.</summary>
    public static WorkSpot Spot(in WorkTime work, TilePos tile)
    {
        switch (work.Trade)
        {
            case Trade.Woodcutter: return AtTrunk(tile);
            // Mows along the edge that faces the camera at the start, in the middle of the corn nobody would see the scythe.
            case Trade.Reaper: return new(new Vector2(Mathf.Lerp(0.42f, 0f, work.Progress), 0.40f), new Vector2(-1f, -0.25f).Normalized(), 0.35f);
            case Trade.Planter: return new(new Vector2(-0.10f, -0.14f), new Vector2(0.35f, 1f).Normalized());
            case Trade.VineDresser or Trade.CocoaPicker: return Along(work.Progress, 2, 0.25f, 0f);
            default: return Along(work.Progress, 3, 0.32f, -0.17f);
        }
    }

    /// <summary>Some stops along a row, a few quick steps between them.</summary>
    private static WorkSpot Along(float progress, int stops, float reach, float z)
    {
        var at = Math.Min(progress * stops, stops - 0.001f);
        var stop = (int)at;
        var step = stop == 0 ? 1f : Mathf.SmoothStep(0f, 0.22f, at - stop);
        var x = Mathf.Lerp(-reach, reach, (stop - 1 + step) / (stops - 1));
        return new(new Vector2(x, z), Vector2.Down, step is > 0f and < 1f ? 0.8f : 0f);
    }

    /// <summary>Beside the first trunk of the tile, as far from the second one as possible.</summary>
    private static WorkSpot AtTrunk(TilePos tile)
    {
        const float distance = 0.34f;
        var (trunk, other) = (NatureRenderer.Trunk(tile.X, tile.Y, 0), NatureRenderer.Trunk(tile.X, tile.Y, 1));
        var middle = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
        var (best, spot) = (float.MinValue, new WorkSpot(Vector2.Zero, Vector2.Down));
        for (var i = 0; i < 12; i++)
        {
            var away = Vector2.FromAngle(Mathf.Tau * i / 12f);
            var at = trunk + away * distance;
            // Not on the neighbour's tile, and rather in front of the tree than behind it.
            var outside = Mathf.Max(0f, Mathf.Max(Mathf.Abs(at.X - middle.X), Mathf.Abs(at.Y - middle.Y)) - 0.42f);
            var score = Mathf.Min(at.DistanceTo(other), 0.4f) - 4f * outside + 0.08f * (away.X + away.Y);
            if (score > best) (best, spot) = (score, new WorkSpot(at - middle, -away));
        }
        return spot;
    }
}
