using Godot;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>Where the pointer goes: a control of the HUD or a point in the world. <paramref name="OnlyOffScreen"/>: only the
/// way back to a place that is out of view, for example while the player picks a building site. <paramref name="Label"/>: a few
/// words next to the arrow where the place alone does not say what to do. <paramref name="Away"/>: the words at the screen edge while the
/// place is out of view.</summary>
public readonly record struct GuideSpot(Control? Control = null, Vector3? World = null, bool OnlyOffScreen = false, string? Label = null, string? Away = null);

/// <summary>DD-118: shows a beginner where to click next. A pulsing brass frame with an arrow around a control, a bouncing
/// arrow over a place in the world, or an arrow at the screen edge towards it. Lies above the HUD and below the match
/// menu, never takes a mouse click. A second one (<c>popups</c>) lies above the open lists and marks only their rows.</summary>
public sealed partial class GuidePointer : Control
{
    private static readonly StyleBoxFlat Frame = UiStyles.Box(Colors.Transparent, UiTokens.Brass, 3, UiTokens.RadiusCard);
    private static readonly StyleBoxFlat Plate = UiStyles.Box(UiTokens.Popup, UiTokens.Brass, 1, UiTokens.RadiusInput);
    private readonly CameraRig _camera;
    private readonly Func<GuideSpot> _spot;
    private readonly Func<Vector2, bool> _covered;
    private readonly bool _popups;
    private double _time;

    public GuidePointer(CameraRig camera, Func<GuideSpot> spot, Func<Vector2, bool> covered, bool popups = false)
    {
        _covered = covered;
        _popups = popups;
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
        if (InPopup(spot.Control) != _popups) spot = default;
        if (spot == default && Shown == default) return;
        Shown = spot;
        QueueRedraw();
    }

    /// <summary>The control belongs to an open list (<see cref="PopupLayer.Popups"/>).</summary>
    internal static bool InPopup(Control? control) =>
        control is not null && IsInstanceValid(control) && control.IsInsideTree() && control.GetCanvasLayerNode() == PopupLayer.Popups;

    /// <inheritdoc/>
    public override void _Draw()
    {
        var bounce = 5f * Mathf.Abs(Mathf.Sin((float)_time * 3.5f));
        if (Shown.Control is { } control && IsInstanceValid(control) && control.IsVisibleInTree()) DrawControl(control, bounce);
        else if (Shown.World is { } world) DrawWorld(world, bounce);
    }

    /// <summary>The whole open list around a row.</summary>
    private static Rect2 ListOf(Control row)
    {
        var list = row;
        for (var c = row; c is not null; c = c.GetParent() as Control)
            if (c is PanelContainer) list = c;
        return list.GetGlobalRect();
    }

    private void DrawControl(Control control, float bounce)
    {
        var rect = control.GetGlobalRect();
        var glow = 0.65f + 0.35f * Mathf.Sin((float)_time * 5);
        Frame.BorderColor = new Color(UiTokens.Brass, glow);
        DrawStyleBox(Frame, rect.Grow(5).Intersection(GetViewportRect().Grow(-2)));
        if (_popups)
        {
            // Beside the list, so the other rows stay readable. In a grid the arrow would point to the last column, there the frame is enough.
            var end = ListOf(control).End.X;
            var side = new Vector2(end + 14 + bounce, rect.GetCenter().Y);
            if (rect.End.X > end - 40) DrawArrow(side, Vector2.Left);
            else side.X = end - 24;
            var width = UiFonts.SemiBold.GetStringSize(Shown.Label ?? "", HorizontalAlignment.Left, -1, 16).X + 24;
            DrawLabel(side + new Vector2(38 + width / 2, 0), Shown.Label);
            return;
        }
        // From above where there is room, else from below (top bar).
        var above = rect.Position.Y > 90;
        var tip = new Vector2(rect.GetCenter().X, above ? rect.Position.Y - 9 - bounce : rect.End.Y + 9 + bounce);
        DrawArrow(tip, above ? Vector2.Down : Vector2.Up);
        DrawLabel(tip + new Vector2(0, above ? -30 - 20 : 30 + 20), Shown.Label);
    }

    /// <summary><paramref name="text"/> on a dark plate, centred at <paramref name="centre"/> and kept on the screen.</summary>
    private void DrawLabel(Vector2 centre, string? text)
    {
        if (text is not { Length: > 0 }) return;
        const int size = 16;
        var font = UiFonts.SemiBold;
        var plate = font.GetStringSize(text, HorizontalAlignment.Left, -1, size) + new Vector2(24, 12);
        var max = GetViewportRect().Size - plate - new Vector2(8, 8);
        var at = (centre - plate / 2).Clamp(new Vector2(8, 8), new Vector2(Mathf.Max(8, max.X), Mathf.Max(8, max.Y)));
        DrawStyleBox(Plate, new Rect2(at, plate));
        DrawString(font, at + new Vector2(12, 6 + font.GetAscent(size)), text, HorizontalAlignment.Left, -1, size, UiTokens.Text);
    }

    private void DrawWorld(Vector3 world, float bounce)
    {
        var cam = _camera.Camera;
        var canvas = GetViewportRect().Size;
        var p = cam.UnprojectPosition(world);
        // Free part of the view: below the top bar, above the build dock, left of the guide card and the map.
        var view = new Rect2(0, UiTokens.TopBarHeight, canvas.X, canvas.Y - UiTokens.TopBarHeight).Grow(-20);
        var free = new Rect2(60, UiTokens.TopBarHeight + 50, canvas.X - 60 - 360, canvas.Y - UiTokens.TopBarHeight - 50 - 130);
        var edge = GuideEdge.For(new(p.X, p.Y), new(view.Position.X, view.Position.Y), new(view.End.X, view.End.Y),
            new(free.Position.X, free.Position.Y), new(free.End.X, free.End.Y));
        if (edge.OnScreen)
        {
            if (Shown.OnlyOffScreen) return;
            DrawArrow(p - new Vector2(0, 6 + bounce), Vector2.Down);
            DrawLabel(p - new Vector2(0, 56), Shown.Label);
            return;
        }
        var at = new Vector2(edge.At.X, edge.At.Y);
        var dir = new Vector2(edge.Direction.X, edge.Direction.Y);
        if (_covered(at)) return;
        DrawCircle(at, 27, new Color(UiTokens.Popup, 0.75f));
        DrawArc(at, 27, 0, Mathf.Tau, 40, UiTokens.Brass, 2, true);
        DrawArrow(at + dir * (14 + bounce * 0.6f), dir);
        DrawLabel(at + new Vector2(0, dir.Y > 0 ? -50 : 50), Shown.Away);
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
