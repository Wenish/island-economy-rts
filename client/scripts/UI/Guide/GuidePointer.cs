using Godot;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>Where the pointer goes: a control of the HUD or a point in the world. <paramref name="OnlyOffScreen"/>: only the
/// way back to a place that is out of view, for example while the player picks a building site.</summary>
public readonly record struct GuideSpot(Control? Control = null, Vector3? World = null, bool OnlyOffScreen = false);

/// <summary>DD-118: shows a beginner where to click next. A pulsing brass frame with an arrow around a control, a bouncing
/// arrow over a place in the world, or an arrow at the screen edge towards it. Lies above the HUD and below the match
/// menu, never takes a mouse click.</summary>
public sealed partial class GuidePointer : Control
{
    private static readonly StyleBoxFlat Frame = UiStyles.Box(Colors.Transparent, UiTokens.Brass, 3, UiTokens.RadiusCard);
    private readonly CameraRig _camera;
    private readonly Func<GuideSpot> _spot;
    private double _time;

    public GuidePointer(CameraRig camera, Func<GuideSpot> spot)
    {
        _camera = camera;
        _spot = spot;
        Name = "GuidePointer";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    /// <summary>What was drawn last (smoke test, pictures).</summary>
    public GuideSpot Shown { get; private set; }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        _time += delta;
        var spot = _spot();
        if (spot == default && Shown == default) return;
        Shown = spot;
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var bounce = 5f * Mathf.Abs(Mathf.Sin((float)_time * 3.5f));
        if (Shown.Control is { } control && IsInstanceValid(control) && control.IsVisibleInTree()) DrawControl(control.GetGlobalRect(), bounce);
        else if (Shown.World is { } world) DrawWorld(world, bounce);
    }

    private void DrawControl(Rect2 rect, float bounce)
    {
        var glow = 0.65f + 0.35f * Mathf.Sin((float)_time * 5);
        Frame.BorderColor = new Color(UiTokens.Brass, glow);
        DrawStyleBox(Frame, rect.Grow(5).Intersection(GetViewportRect().Grow(-2)));
        // From above where there is room, else from below (top bar).
        var above = rect.Position.Y > 90;
        var tip = new Vector2(rect.GetCenter().X, above ? rect.Position.Y - 9 - bounce : rect.End.Y + 9 + bounce);
        DrawArrow(tip, above ? Vector2.Down : Vector2.Up);
    }

    private void DrawWorld(Vector3 world, float bounce)
    {
        var cam = _camera.Camera;
        var canvas = GetViewportRect().Size;
        var behind = cam.IsPositionBehind(world);
        var p = cam.UnprojectPosition(world);
        if (behind) p = canvas - p;
        // Free part of the view: below the top bar, above the build dock, left of the guide card and the map.
        var view = new Rect2(0, UiTokens.TopBarHeight, canvas.X, canvas.Y - UiTokens.TopBarHeight).Grow(-20);
        if (!behind && view.HasPoint(p))
        {
            if (!Shown.OnlyOffScreen) DrawArrow(p - new Vector2(0, 6 + bounce), Vector2.Down);
            return;
        }
        var free = new Rect2(60, UiTokens.TopBarHeight + 50, canvas.X - 60 - 360, canvas.Y - UiTokens.TopBarHeight - 50 - 130);
        var centre = free.GetCenter();
        var way = p - centre;
        if (way.LengthSquared() < 1) way = Vector2.Down;
        var scale = Mathf.Min(free.Size.X / 2 / Mathf.Max(1, Mathf.Abs(way.X)), free.Size.Y / 2 / Mathf.Max(1, Mathf.Abs(way.Y)));
        var at = centre + way * scale;
        var dir = way.Normalized();
        DrawCircle(at, 27, new Color(UiTokens.Popup, 0.75f));
        DrawArc(at, 27, 0, Mathf.Tau, 40, UiTokens.Brass, 2, true);
        DrawArrow(at + dir * (14 + bounce * 0.6f), dir);
    }

    /// <summary>Arrow whose point is at <paramref name="tip"/>, with a dark edge that reads on water, sand and panels.</summary>
    private void DrawArrow(Vector2 tip, Vector2 dir)
    {
        var side = new Vector2(-dir.Y, dir.X);
        Vector2 At(float back, float across) => tip - dir * back + side * across;
        Vector2[] shape = [tip, At(16, 14), At(16, 6), At(30, 6), At(30, -6), At(16, -6), At(16, -14)];
        DrawPolyline([.. shape, tip, shape[1]], UiTokens.Popup, 5, true);
        DrawColoredPolygon(shape, UiTokens.BrassHover);
    }
}
